using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.Hands;
using Isekai.Presentation.UI;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Progression;
using Isekai.Simulation.World;

namespace Isekai.Presentation.World;

/// <summary>
/// Le sac et le campement (notes de conception §7.1, §7.8) : utiliser les consommables en
/// exploration, établir un camp en pleine nature avec un kit, et s'y reposer au risque d'une
/// attaque nocturne si des monstres rôdent autour.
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

    /// <summary>
    /// Repos au camp : soins complets, endurance jusqu'au plafond du campement (§7.8). Des monstres
    /// hostiles autour peuvent interrompre la nuit : le repos ne rend que la moitié, et les
    /// rôdeurs, en alerte, guettent le héros.
    /// </summary>
    private string? RestAtCamp()
    {
        int hpBefore = _heroHp;
        int staminaBefore = _stamina.Current;
        _heroHp = MaxHeroHp;
        _stamina.RestAtCamp();

        var threats = _monsters
            .Where(m => !m.Busy && m.Cell.DistanceTo(_camp) <= CampThreatRange)
            .Where(m => !ExplorationAi.Avoids(m.Level, _progress.Level, m.Data.AvoidLevelGap))
            .ToList();
        string? message = null;
        if (CampRest.Interrupted(threats.Count, _random))
        {
            _heroHp = hpBefore + (_heroHp - hpBefore) / 2;
            _stamina.Spend((_stamina.Current - staminaBefore + 1) / 2);
            foreach (WorldMonster monster in threats)
            {
                monster.AlertUntil = _time + PursuitDuration;
            }

            message = $"Attaque nocturne ! {threats[0].Data.Name} rôde autour du camp : ton repos est écourté.";
            Log.Info(LogCategory, $"Repos interrompu ({threats.Count} menace(s)).");
        }

        Log.Info(LogCategory, $"Repos au camp : PV {_heroHp}, endurance {_stamina.Current} / {_stamina.Max}.");
        RefreshExplorationHud();
        SaveNow();
        return message;
    }
}
