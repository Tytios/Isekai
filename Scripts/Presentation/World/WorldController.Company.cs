using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.UI;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Living;
using Isekai.Simulation.Network;
using Isekai.Simulation.Town;
using Isekai.Simulation.World;

namespace Isekai.Presentation.World;

/// <summary>
/// À deux en surface : se voir marcher, dehors comme au village, être traqués l'un comme l'autre, et partager les contrats.
/// </summary>
/// <remarks>
/// <para>
/// Chacun dit dix fois par seconde où il est et comment il avance. L'hôte s'en sert pour les monstres : ils chassent le plus
/// proche des deux héros. Quand l'hôte est ailleurs (village, combat, menu, souterrain), son propre monde est figé pour lui,
/// mais les monstres continuent de vivre autour de l'ami (<see cref="KeepWorldTurning"/>).
/// </para>
/// <para>
/// Les contrats restent à chacun : on les prend, on les signe et on les rend soi-même. Ce qui se partage, c'est l'exploit :
/// une salle vidée ou un alpha abattu ensemble compte pour les deux.
/// </para>
/// </remarks>
public partial class WorldController
{
    /// <summary>Hôte : la dernière position connue de l'ami en surface.</summary>
    private WalkerMessage? _friendWalk;

    /// <summary>Hôte : l'ami était du dernier combat.</summary>
    private bool _friendFought;

    /// <summary>Invité : les annonces du pays, à lire dès qu'on ne regarde plus le tableau.</summary>
    private NoticesMessage? _noticesToRead;

    /// <summary>Invité : où mènent les annonces nées du monde ; lui n'a pas les populations pour le savoir.</summary>
    private readonly Dictionary<string, PostedQuest> _told = new();
    private double _nextWalkAt;

    /// <summary>Quelqu'un que les monstres peuvent traquer.</summary>
    /// <param name="At">Où il est.</param>
    /// <param name="Cell">Sa dalle.</param>
    /// <param name="Pace">Son allure.</param>
    /// <param name="Level">Son niveau.</param>
    /// <param name="Safe">Hors d'atteinte pour l'instant.</param>
    /// <param name="Friend">L'ami ; <c>null</c> : le héros de ce jeu.</param>
    /// <param name="Hushed">Le vent emporte son bruit et son odeur.</param>
    private readonly record struct Prey(Vector3 At, HexCoord Cell, HeroPace Pace, int Level, bool Safe, WorldParty? Friend, bool Hushed);

    /// <summary>La salle où se tient le héros (vide : dehors) : on ne se voit que dans la même.</summary>
    private string RoomKey => InDen ? "den" : _room is null ? string.Empty : $"{_here?.Index}:{(InGuild ? "guild" : _room is Town.HouseView house ? house.Place : "tavern")}";

    /// <summary>Le héros de ce jeu n'est pas dehors : le monde l'attend.</summary>
    private bool HeroElsewhere => _combat is not null || InHamlet || Indoors || InDen || MenuOpen;

    // ───────────────────────────── Se voir ─────────────────────────────

    /// <summary>Invité : où je suis, et comment j'avance.</summary>
    private void SendWalk()
    {
        if (InDen || _combat is not null || _time < _nextWalkAt)
        {
            return;
        }

        _nextWalkAt = _time + CoopRules.SnapshotInterval;
        Vector3 at = _heroView.GlobalPosition;
        bool away = MenuOpen || _changingRoom || InHamlet || Indoors || InCart || _gathering;
        Game.Instance.Net.Send(1, new WalkerMessage(at.X, at.Y, at.Z, _heroView.Rotation.Y, Pace, _heroHp, RoomKey, away, _blessings.Has(Boon.Wind, PlaySeconds)), reliable: false);
    }

    /// <summary>Hôte : l'ami a bougé.</summary>
    private void MoveGuest(long peer, WalkerMessage walk)
    {
        if (_parties.FirstOrDefault(p => p.RemotePeer == peer) is not { Busy: false } guest || guest.Members.Count == 0 || IsBelow(guest))
        {
            return;
        }

        guest.Members[0].Hp = System.Math.Clamp(walk.Hp, 1, guest.Members[0].Data.MaxHp);
        HexCoord cell = Grid.WorldToCell(new Vector3(walk.X, walk.Y, walk.Z));
        if (walk.Room.Length == 0 && !IsLand(cell))
        {
            return;
        }

        _friendWalk = walk;
        if (walk.Room.Length == 0 && guest.Cell != cell)
        {
            guest.Cell = cell;
            RefreshChunks(walking: true);
        }
    }

    /// <summary>Hôte, à chaque image : l'ami glisse jusqu'à sa dernière position connue.</summary>
    private void WalkFriend(WorldParty guest, float delta)
    {
        if (_combat is not null || guest.Busy || guest.Members.Count == 0 || IsBelow(guest) || _friendWalk is not { } walk)
        {
            return;
        }

        UnitView view = guest.Members[0].View;
        Glide(view, new Vector3(walk.X, walk.Y, walk.Z), walk.Yaw, delta);
        view.Sneaking = walk.Pace is HeroPace.Crouching or HeroPace.Hiding;
        view.Visible = walk.Room == RoomKey && (walk.Room.Length > 0 || InHamlet || _fog.IsVisible(guest.Cell));
    }

    /// <summary>Hôte : où l'autre joueur doit voir cette créature. Pendant un combat, son corps est sur la carte du combat.</summary>
    private NetEntity Placed(NetEntity entity, UnitView view, HexCoord cell, bool fighting)
    {
        Vector3 at = fighting && _combat is not null ? Grid.CellToWorld(cell) : view.GlobalPosition;
        // Au centimètre : plus de décimales alourdiraient le message pour rien.
        return entity with
        {
            X = System.MathF.Round(at.X, 2), Y = System.MathF.Round(at.Y, 2), Z = System.MathF.Round(at.Z, 2),
            Yaw = System.MathF.Round(view.Rotation.Y, 2), Wary = System.MathF.Round(entity.Wary, 2),
        };
    }

    /// <summary>Invité, à chaque image : tout le monde glisse à sa place, et les monstres montrent ce qu'ils ont remarqué.</summary>
    private void WalkPuppets(float delta)
    {
        if (_combat is not null || InDen)
        {
            return;
        }

        Vector3 hero = _heroView.GlobalPosition;
        foreach (Puppet puppet in _puppets.Values)
        {
            NetEntity entity = puppet.Entity;
            Glide(puppet.View, new Vector3(entity.X, entity.Y, entity.Z), entity.Yaw, delta);
            puppet.View.Sneaking = entity.Sneaking;
            puppet.View.Visible = entity.Room == RoomKey && (entity.Room.Length > 0 || InHamlet || _fog.IsVisible(puppet.Cell));
            if (puppet.Beast is { } beast)
            {
                MirrorAwareness(beast, entity.Wary, entity.Alerted);
                ShowAwareness(beast, entity.Busy ? float.MaxValue : Flat2(puppet.View.GlobalPosition - hero).Length(), SensesOf(beast));
            }
        }
    }

    /// <summary>Invité : c'est l'hôte qui sait ce que remarque une créature ; ici, on le montre.</summary>
    private void MirrorAwareness(WorldMonster beast, float wary, bool alerted)
    {
        bool cry = alerted && !beast.Awareness.Alerted;
        beast.Awareness.Mirror(wary, alerted);
        if (cry)
        {
            Game.Instance.Audio.PlayUi(UiSound.Notice);
            ShowAwareness(beast, 0f, SensesOf(beast));
            PopMark(beast);
        }
    }

    // ───────────────────────────── Être traqués ─────────────────────────────

    /// <summary>Ceux que les monstres de la surface peuvent remarquer.</summary>
    private List<Prey> SurfacePreys()
    {
        var preys = new List<Prey>();
        if (!HeroElsewhere)
        {
            // En carriole, rien que l'embuscade prévue : les bêtes laissent passer les roues. Rideau baissé, personne n'attaque.
            preys.Add(new Prey(_heroView.GlobalPosition, _heroCell, Pace, _progress.Level, InCampZone(_heroCell) || InCart || Perched || _changingRoom || _time < _engageAllowedAt, null, _blessings.Has(Boon.Wind, PlaySeconds)));
        }

        if (_role == NetRole.Host && _friendWalk is { Away: false, Room.Length: 0 } walk
            && _parties.FirstOrDefault(p => p.RemotePeer is not null) is { Busy: false, Members.Count: > 0 } friend && !IsBelow(friend))
        {
            preys.Add(new Prey(new Vector3(walk.X, walk.Y, walk.Z), friend.Cell, walk.Pace, friend.Members[0].Data.Level, InCampZone(friend.Cell) || _time < _guestSafeUntil, friend, walk.Hushed));
        }

        return preys;
    }

    /// <summary>Hôte : je suis au village, en combat, sous terre ou dans un menu ; autour de l'ami, les monstres vivent toujours.</summary>
    private void KeepWorldTurning(float delta)
    {
        if (!HeroElsewhere || SurfacePreys().Count == 0)
        {
            return;
        }

        // Un combat accélère ou ralentit le temps chez moi, pas chez lui.
        Stalk(delta / (float)System.Math.Max(0.05, Engine.TimeScale));
        if (_combat is not null)
        {
            // Le sol est celui de la carte du combat : les flâneries attendront.
            return;
        }

        foreach (WorldMonster monster in _monsters.Where(m => !m.IsMoving && !m.Busy && !m.Hunting && _time >= m.NextThinkAt).ToList())
        {
            Think(monster);
        }
    }

    // ───────────────────────────── Contrats ─────────────────────────────

    /// <summary>Un exploit avance les contrats du héros, et ceux de l'ami s'il y était.</summary>
    private void Credit(QuestKind kind, string target, int times, bool withFriend, Spoil? spoil = null)
    {
        for (int i = 0; i < times; i++)
        {
            _guild.Record(kind, target);
        }

        if (withFriend)
        {
            TellGuest(new CreditMessage(kind, target, times, spoil));
        }
    }

    /// <summary>Invité : l'exploit compte aussi pour lui.</summary>
    private void OnCredit(CreditMessage credit)
    {
        for (int i = 0; i < credit.Times; i++)
        {
            _guild.Record(credit.Kind, credit.Target);
        }

        foreach (QuestDefinition quest in _guild.ActiveQuests.Where(q => q.Kind == credit.Kind && q.TargetId == credit.Target))
        {
            int done = _guild.Progress(quest, _inventory), count = _guild.CountOf(quest);
            _toasts.Show(null, done >= count ? $"« {quest.Title} » : rempli, à rendre à la guilde" : $"« {quest.Title} » : {done} / {count}");
            Log.Info(LogCategory, $"Contrat avancé avec l'hôte : {quest.Id} {done}/{count}.");
        }

        if (credit.Kind == QuestKind.Alpha && _lairsOf.TryGetValue(credit.Target, out (MonsterResource Data, List<HexCoord> Lairs) lair))
        {
            HangTrophy(lair.Data, lair.Data.Name, lair.Data.Level);
        }

        if (credit.Spoil is { } spoil && _weaponsById.ContainsKey(spoil.WeaponId))
        {
            _spoils.Add(spoil);
            _toasts.Show(null, $"Plantée dans son dos, une arme : {WeaponName(spoil.WeaponId)}, qui était à {spoil.Party}");
        }

        RefreshExplorationHud();
        SaveNow();
    }

    /// <summary>
    /// Hôte : l'ami lit les mêmes ennuis du pays sur ses tableaux. Les escortes n'y sont pas : le marchand n'attend que
    /// celui dont c'est le monde.
    /// </summary>
    private void TellNotices()
    {
        if (_role == NetRole.Host)
        {
            TellGuest(new NoticesMessage(_guild.Quests.Where(q => _guild.IsPosted(q.Id) && q.Kind != QuestKind.Escort)
                .Select(q => (Quest: q, Place: PlaceOf(q)))
                .Select(q => new PostedQuest(q.Quest, TargetText(q.Quest), q.Place?.Q, q.Place?.R)).ToList()));
        }
    }

    /// <summary>Invité : met ses tableaux d'accord avec les annonces de l'hôte. Un contrat rempli reste à rendre.</summary>
    private void ReadNotices()
    {
        // Les papiers ne changent pas sous les yeux.
        if (_noticesToRead is not { } notices || Hall?.Board.IsOpen == true || _villageMenu.IsOpen)
        {
            return;
        }

        _noticesToRead = null;
        notices.Posted.ForEach(p => _told[p.Quest.Id] = p);
        HashSet<string> wanted = notices.Posted.Select(p => p.Quest.Id).ToHashSet();
        foreach (QuestDefinition gone in _guild.Quests.Where(q => _guild.IsPosted(q.Id) && !wanted.Contains(q.Id) && StatusNow(q) != QuestStatus.Ready).ToList())
        {
            if (_guild.Abandon(gone.Id))
            {
                OwnerOf(gone.Id)?.Board.Forget(gone.Id);
                _lapsed.Add(gone.Title);
            }

            OwnerOf(gone.Id)?.Board.Remove(gone.Id);
            _guild.Withdraw(gone.Id);
        }

        foreach (QuestDefinition quest in notices.Posted.Select(p => p.Quest))
        {
            _guild.Post(quest);
            OwnerOf(quest.Id)?.Board.Pin(quest.Id);
        }
    }

    /// <summary>L'objet d'une histoire attend au fond de son donjon ; chacun prend celui de son propre contrat.</summary>
    private bool TakeKeepsake(DungeonSite site)
    {
        if (site.Data.Keepsake is not { } keepsake || _inventory.Count(keepsake.Id) > 0
            || _guild.Quests.FirstOrDefault(q => q.Once && q.TargetId == keepsake.Id) is not { } contract || _guild.IsClosed(contract.Id))
        {
            return false;
        }

        _inventory.Add(keepsake.Id, 1);
        return true;
    }

    /// <summary>Le coup du maître des lieux, pour qui l'a vaincu.</summary>
    private string LearnFromMaster(DungeonSite site)
        => site.Data.MasterCard is { } gift && _progress.TryAddToCollection(gift.Id)
            ? $"\n[ SYSTÈME ]  Compétence acquise : {gift.Name.ToUpperInvariant()}. À placer dans le deck au feu de camp." : string.Empty;
}
