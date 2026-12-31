using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.Hands;
using Isekai.Presentation.UI;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Town;
using Isekai.Simulation.World;

namespace Isekai.Presentation.World;

/// <summary>
/// Le sac et le campement (notes de conception §7.1, §7.8) : utiliser les consommables en
/// exploration, établir un camp en pleine nature avec un kit, et y passer la nuit au risque d'être
/// réveillé par une bête.
/// </summary>
/// <remarks>
/// Le jeu n'a qu'un seul campement à la fois : en établir un nouveau, c'est replier l'ancien
/// (sa position est sauvegardée). Les règles viennent de <see cref="Consumables"/> et <see cref="CampRest"/>.
/// </remarks>
public partial class WorldController
{
    /// <summary>Distance (en dalles) à laquelle un monstre hostile menace le repos au camp.</summary>
    private const int CampThreatRange = 3;

    private BagMenu _bagMenu = null!;

    private void SetUpBag()
    {
        _bagMenu = new BagMenu { Name = "BagMenu" };
        AddChild(_bagMenu);
        _bagMenu.Closed += () =>
        {
            CheckDressed();
            RefreshExplorationHud();
            SaveNow();
        };
    }

    private void OpenBag()
    {
        StopWalking();
        _bagMenu.Open(this);
    }

    /// <summary>Utilise un objet du sac ; renvoie le message à afficher, ou <c>null</c> si refusé.</summary>
    private string? UseItem(string itemId)
    {
        if (!_itemsById.TryGetValue(itemId, out ItemResource? item))
        {
            return null;
        }

        if (item.TeachesRecipe)
        {
            return StudyRareRecipe(itemId);
        }

        if (item.Mends > 0f)
        {
            return UseMendingKit(item) ?? "Rien à remettre en état : tout tient encore debout.";
        }

        HexCoord? campSpot = CampSpotNearHero();
        if (Consumables.Use(itemId, item.ToUse(), _inventory, _heroHp, MaxHeroHp, _stamina, campSpot is not null) is not { } result)
        {
            return item.EstablishesCamp ? "Impossible de camper ici : trop près d'un monstre, d'un village ou de l'eau." : null;
        }

        if (item.IsDressing && result.Healed > 0)
        {
            HandWear before = HeroHands;
            _marks.Dress(PlaySeconds);
            if (_stage is { IsOpen: false } stage)
            {
                _ = stage.Dress(before, HeroHands);
            }
        }

        _heroHp = result.HpAfter;
        if (result.CampRequested && campSpot is { } spot)
        {
            MoveCamp(spot);
            return "Campement établi. Clique sur le feu pour t'y reposer ou composer ton deck.";
        }

        Log.Info(LogCategory, $"Objet utilisé : {itemId} (PV +{result.Healed}, endurance +{result.StaminaRecovered}).");
        return $"{item.Name} : " + string.Join(", ", new[]
        {
            result.Healed > 0 ? $"+{result.Healed} PV" : null,
            result.StaminaRecovered > 0 ? $"+{result.StaminaRecovered} endurance" : null,
        }.Where(s => s is not null)) + ".";
    }

    /// <summary>
    /// Dalle voisine du héros où planter un camp : praticable, libre, hors du village et d'une
    /// ruine, et sans monstre au contact.
    /// </summary>
    private HexCoord? CampSpotNearHero()
    {
        if (_combat is not null || HeroMoving)
        {
            return null;
        }

        return _heroCell.Neighbors()
            .Where(c => _map.IsWalkable(c) && c != _camp && !InVillage(c) && !_ruins.Contains(c) && PartyAt(c) is null)
            .Where(c => _monsters.All(m => m.Cell.DistanceTo(c) > 1))
            // Un feu, une tente : il leur faut du plat, pas une berge.
            .Select(c => (Cell: c, Ground: Grid.FootingAt(Grid.CellToWorld(c), CampObstacleRadius, 0f)))
            .Where(c => c.Ground.IsDry)
            .OrderBy(c => c.Ground.Drop).ThenBy(c => c.Cell.Q).ThenBy(c => c.Cell.R)
            .Select(c => c.Cell)
            .Cast<HexCoord?>()
            .FirstOrDefault();
    }

    /// <summary>Déplace le campement (le feu, la tente, la zone protégée) sur une autre dalle.</summary>
    private void MoveCamp(HexCoord cell)
    {
        _camp = cell;
        _campfire.GlobalPosition = Grid.SetDown(Grid.CellToWorld(cell), 1.6f, 0f);
        RebuildChunkOf(cell);
        Log.Info(LogCategory, $"Campement établi en {cell}.");
        RefreshFog();
        SaveNow();
    }

    // ───────────────────────────── La nuit au bivouac ─────────────────────────────

    /// <summary>Ce qu'on a choisi au coin du feu : quoi manger, et de quoi s'occuper avant de dormir.</summary>
    private string? _supper;
    private string? _careFor;

    /// <summary>Heure du monde du dernier entretien au coin du feu (−1 : jamais).</summary>
    private double _caredAt = -1;

    /// <summary>Une bête est entrée dans le camp : le feu ne protège plus.</summary>
    private bool _campBreached;

    private static readonly string[] NightMoods =
    {
        "Rien à l'horizon. Même les grillons dorment.",
        "Un craquement au loin. Sûrement une branche.",
        "Ça rôde. Dors d'un œil.",
        "Ça grogne, et ce n'est pas ton ventre.",
    };

    private List<string> Suppers() => Catalog.Items.Where(i => i.IsFood && _inventory.Count(i.Id) > 0).OrderBy(i => i.RestoreStamina).ThenBy(i => i.Id, System.StringComparer.Ordinal).Select(i => i.Id).ToList();

    private List<string> CareNeeds() => Damaged().Where(id => _upkeep.Ratio(id, SolidityOf(id)) < CampRest.CareCeiling).ToList();

    private List<WorldMonster> CampThreats() => _monsters
        .Where(m => !m.Busy && !IsRival(m) && m.Cell.DistanceTo(_camp) <= CampThreatRange && TemperOf(m) == Temperament.Aggressive)
        .Where(m => !ExplorationAi.Avoids(m.Level, _progress.Level, m.Data.AvoidLevelGap)).ToList();

    /// <summary>Chance d'être réveillé. Chez un ami, c'est lui qui tient les bêtes : la nuit reste calme.</summary>
    private int WakeChance() => IsGuest ? 0 : CampRest.WakeChance(CampThreats().Count, _settlements.Count == 0 ? 0 : _settlements.Min(s => s.Cell.DistanceTo(_camp)));

    /// <summary>Le feu de camp, tel que son menu le montre.</summary>
    private BivouacView ReadBivouac()
    {
        List<string> foods = Suppers(), worn = CareNeeds();
        _supper = _supper is { Length: 0 } || (_supper is not null && foods.Contains(_supper)) ? _supper : foods.FirstOrDefault();
        bool canCare = CampRest.CanCare(_caredAt, HoursNow);
        // Le plus usé d'abord. Une fois fait, le bouton garde ce qu'on vient d'entretenir : on voit ce que ça a donné.
        _careFor = canCare ? worn.OrderBy(id => _upkeep.Ratio(id, SolidityOf(id))).ThenBy(id => id, System.StringComparer.Ordinal).FirstOrDefault() : _careFor;
        ItemResource? food = _supper is { Length: > 0 } ? _itemsById[_supper] : null;
        return new BivouacView(
            foods.Count == 0 ? null : food is null ? string.Empty : ItemName(food.Id),
            food?.Icon,
            _careFor is null ? null : $"{NameOfGear(_careFor)} {_upkeep.Left(_careFor, SolidityOf(_careFor))}/{SolidityOf(_careFor)}",
            NightMoods[CampRest.Mood(WakeChance())],
            CampRest.Mood(WakeChance()),
            canCare);
    }

    private double HoursNow => PlaySeconds / DayClock.DayLengthSeconds * 24;

    /// <summary>Le clic entretient tout de suite ce qui est le plus usé, et dit ce que ça a rendu.</summary>
    private void CareNow()
    {
        if (!CampRest.CanCare(_caredAt, HoursNow) || _careFor is not { } worn)
        {
            return;
        }

        int solid = SolidityOf(worn), before = _upkeep.Left(worn, solid);
        _upkeep.Mend(worn, solid, CampRest.CareShare, CampRest.CareCeiling);
        _caredAt = HoursNow;
        Game.Instance.Audio.Play(Sfx.Craft, -4f);
        _campMenu.Tell($"{NameOfGear(worn)} : {before} → {_upkeep.Left(worn, solid)} sur {solid}.");
        Log.Info(LogCategory, $"Entretien au camp : {worn}, {before} → {_upkeep.Left(worn, solid)}.");
        RefreshExplorationHud();
        SaveNow();
    }

    private static string? Next(List<string> all, string? now, bool orNone)
    {
        List<string> turn = orNone ? all.Append(string.Empty).ToList() : all;
        return turn.Count == 0 ? null : turn[(turn.IndexOf(now ?? string.Empty) + 1) % turn.Count];
    }

    /// <summary>
    /// Une nuit dehors : le repas, un moment passé sur son arme, puis le sommeil jusqu'au matin. Si une bête vient, on n'a
    /// repris que la moitié, il fait nuit noire, et elle frappe la première.
    /// </summary>
    /// <param name="woken">Vérifications : la nuit est tranquille ou non, au lieu de la tirer au sort.</param>
    private async void SleepOutside(bool? woken = null)
    {
        if (_changingRoom || _combat is not null)
        {
            return;
        }

        _changingRoom = true;
        ReadBivouac();
        int chance = WakeChance();
        WorldMonster? visitor = (woken ?? _random.Next(0, 100) < chance) ? NightVisitor() : null;
        if (visitor is not null)
        {
            // Elle vient pour lui : qu'une querelle entre bêtes ne la retienne pas pendant que le rideau tombe.
            visitor.Busy = true;
        }

        await Curtain(1f, 0.6);
        bool fed = _supper is { Length: > 0 } supper && _inventory.TryRemove(supper, 1);
        if (fed)
        {
            Game.Instance.Audio.Play(_itemsById[_supper!].UseSound);
        }

        // Qui n'y a pas pensé le fait avant de fermer l'œil.
        CareNow();
        _caredAt = -1;
        int before = _stamina.Current;
        _stamina.RestAtCamp();
        if (fed)
        {
            _stamina.Recover(_itemsById[_supper!].RestoreStamina);
        }

        _heroHp = CampRest.HpAfter(_heroHp, MaxHeroHp, fed, visitor is not null);
        if (visitor is null)
        {
            _magic.Rest();
            SleepUntilMorning();
        }
        else
        {
            _stamina.Spend((_stamina.Current - before + 1) / 2);
            // Deux heures du matin : l'heure où personne n'a envie de voir personne.
            double hours = 2 - DayClock.Hour(PlaySeconds);
            PassTime(hours <= 0.5 ? hours + 24 : hours);
        }

        Log.Info(LogCategory, $"Nuit au bivouac : PV {_heroHp} / {MaxHeroHp}, endurance {_stamina.Current}, risque {chance} %, {(visitor is null ? "tranquille" : visitor.Data.Id)}.");
        RefreshExplorationHud();
        SaveNow();
        await ToSignal(GetTree().CreateTimer(0.5), SceneTreeTimer.SignalName.Timeout);
        if (visitor is not null)
        {
            Game.Instance.Audio.PlayVoice(visitor.Data.Visual!.Voice, VoiceCue.Alert, 2f, visitor.Data.Visual.SoundPitch);
        }

        await Curtain(0f, visitor is null ? 0.9 : 0.25);
        _changingRoom = false;
        if (visitor is null)
        {
            OpenCamp();
            _campMenu.Tell(fed ? "Bien dormi. Tu as même ronflé, d'après les traces de fuite autour du camp." : "Réveillé par ton ventre. Il n'a pas digéré qu'on l'oublie.");
            return;
        }

        visitor.Busy = false;
        _campBreached = true;
        TryEngage(false, visitor);
        _campBreached = false;
    }

    /// <summary>Qui vient : une bête qui rôdait, sinon une de celles qui vivent dans le coin.</summary>
    private WorldMonster? NightVisitor()
    {
        if (CampThreats().OrderBy(m => m.Cell.DistanceTo(_camp)).ThenBy(m => m.NetId).FirstOrDefault() is { } prowler)
        {
            return prowler;
        }

        MonsterResource? kind = _monsters
            .Where(m => m.Herd is not null && !IsRival(m) && TemperOf(m) == Temperament.Aggressive && m.Level <= _progress.Level + 1)
            .OrderBy(m => m.Cell.DistanceTo(_camp)).ThenBy(m => m.NetId).FirstOrDefault()?.Data;
        HexCoord? spot = _heroCell.Neighbors().Where(c => _map.IsWalkable(c) && c != _camp && _monsters.All(m => m.Cell != c)).Cast<HexCoord?>().FirstOrDefault();
        if (kind is null || spot is not { } cell)
        {
            return null;
        }

        SpawnMonster(kind, cell);
        return _monsters[^1];
    }
}

/// <summary>Le bivouac, tel que son menu le montre.</summary>
/// <param name="Supper">Ce qu'on va manger (vide : on se couche sans rien ; <c>null</c> : rien à manger).</param>
/// <param name="SupperIcon">Son image.</param>
/// <param name="Care">Ce qu'on va entretenir (<c>null</c> : tout va bien).</param>
/// <param name="Mood">Comment la nuit s'annonce.</param>
/// <param name="Danger">De 0 à 3.</param>
/// <param name="CanCare">On n'a encore rien entretenu ce soir.</param>
public sealed record BivouacView(string? Supper, Texture2D? SupperIcon, string? Care, string Mood, int Danger, bool CanCare);
