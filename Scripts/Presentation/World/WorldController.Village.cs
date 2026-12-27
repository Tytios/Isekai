using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.UI;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Saves;
using Isekai.Simulation.Town;
using Isekai.Simulation.World;

namespace Isekai.Presentation.World;

/// <summary>
/// Le premier village (étape 2 du plan de production) : un lieu sûr sans brouillard, avec une
/// auberge, un marchand et la guilde d'aventuriers (notes de conception §5, §10).
/// </summary>
/// <remarks>
/// <para>
/// Partie du <see cref="WorldController"/> mise à part pour la lisibilité. Les règles (quêtes,
/// rang, commerce, repos) viennent de <c>Isekai.Simulation.Town</c> ; ici, on place les
/// bâtiments, on tient la bourse et la guilde, et on ouvre la fenêtre du village.
/// </para>
/// <para>
/// Le village occupe sa dalle centrale (la place) et la couronne autour. Quatre dalles de la
/// couronne portent un bâtiment ; les deux tournées vers le départ restent libres : ce sont les
/// entrées. Les monstres n'y entrent jamais et aucun combat n'y éclate.
/// </para>
/// </remarks>
public partial class WorldController : IVillageHost
{
    private static readonly Color VillageLabelColor = new(1f, 0.82f, 0.35f);

    private Guild _guild = new(System.Array.Empty<QuestDefinition>(), System.Array.Empty<int>());
    private Purse _purse = new();
    private VillageMenu _villageMenu = null!;
    private bool _enteringVillage;
    private double _playSecondsAtLoad;

    /// <summary>Dalles occupées par des maisons : les chemins des groupes les évitent.</summary>
    private readonly HashSet<HexCoord> _villageBuildingCells = new();

    /// <summary>Obstacles de la marche au clavier (bâtiments) : centre (x, z) et rayon, en mètres.</summary>
    private readonly List<(Vector2 Center, float Radius)> _obstacles = new();

    // ───────────────────────────── IVillageHost ─────────────────────────────

    VillageResource IVillageHost.Village => Village!;

    Guild IVillageHost.Guild => _guild;

    double IVillageHost.PlaySeconds => PlaySeconds;

    (int Hp, int MaxHp) IVillageHost.Health => (_heroHp, MaxHeroHp);

    Stamina IVillageHost.Stamina => _stamina;

    bool IVillageHost.OwnsWeapon(string weaponId) => _loadout.Owned.Contains(weaponId);

    string? IVillageHost.BuyWeapon(string weaponId) => BuyWeapon(weaponId);

    IReadOnlyList<(string Name, string Members, int Price, bool Escorting)> IVillageHost.HireableParties => HireableParties();

    string? IVillageHost.HireParty(string partyName) => HireParty(partyName);

    double IVillageHost.Hour => Isekai.Simulation.Town.DayClock.Hour(PlaySeconds);

    IReadOnlyList<(TrainingResource Data, bool Learned, bool RankOk)> IVillageHost.Trainings => TrainingList();

    string? IVillageHost.Learn(string trainingId) => Learn(trainingId);

    string IVillageHost.GoalOf(QuestDefinition quest) => quest.Kind switch
    {
        QuestKind.Hunt => $"Chasse : {MonsterDisplayName(quest.TargetId)}",
        QuestKind.Gather => $"Rapporter : {ItemName(quest.TargetId)}",
        _ => TargetText(quest),
    };

    /// <summary>Ce qui est écrit sur le papier, sous le texte.</summary>
    private string TargetText(QuestDefinition quest) => quest.Kind switch
    {
        _ when IsGuest && _told.TryGetValue(quest.Id, out Simulation.Network.PostedQuest? told) => told.Goal,
        QuestKind.Hunt => $"{quest.Count} × {MonsterDisplayName(quest.TargetId)}",
        QuestKind.Gather => $"{quest.Count} × {ItemName(quest.TargetId)}",
        QuestKind.Alpha => $"L'alpha : {_living?.Wilds.Of(quest.TargetId)?.Land.Name ?? "disparu"}",
        QuestKind.Raid => "Le chef des bandits",
        QuestKind.Delve => $"{SiteOf(quest.TargetId)?.Data.Name ?? "Le donjon"} : {quest.Count} salles",
        _ => $"{(_living?.JourneyFor(quest.TargetId) is { } trip ? _living.PeddlerOf(trip)?.Name : null) ?? "Le marchand"}, à bon port",
    };

    string IVillageHost.MonsterName(string monsterId)
        => Species.FirstOrDefault(m => m.Id == monsterId)?.Name ?? monsterId;

    bool IVillageHost.SleepAtInn()
    {
        if (Inn.Rest(MaxHeroHp, _stamina, _purse, InnPrice) is not { } hp)
        {
            return false;
        }

        WakeUpRested(hp);
        Log.Info(LogCategory, $"Nuit à l'auberge : PV {_heroHp}, endurance {_stamina.Current}, bourse {_purse.Copper}.");
        return true;
    }

    /// <summary>Une nuit complète, à l'auberge ou chez soi : le héros se réveille au matin, remis à neuf.</summary>
    private void WakeUpRested(int hp)
    {
        _heroHp = hp;
        _magic.Rest();
        _marks.Wash();
        SleepUntilMorning();
    }

    bool IVillageHost.SleepInHayloft()
    {
        if (!Inn.WorkForHayloft(_stamina))
        {
            return false;
        }

        PassTime(4);
        Log.Info(LogCategory, $"Plonge et foin : endurance {_stamina.Current}.");
        return true;
    }

    /// <summary>Heure du réveil, après une nuit à l'auberge.</summary>
    private const double WakeHour = 7;

    /// <summary>La nuit passe : le héros se réveille au prochain matin (quêtes, étal et méditations avancent).</summary>
    private void SleepUntilMorning()
    {
        double hours = WakeHour - DayClock.Hour(PlaySeconds);
        PassTime(hours <= 0.5 ? hours + 24 : hours);
    }

    /// <summary>Avance l'horloge du jeu. À deux, c'est l'hôte qui tient l'heure.</summary>
    private void PassTime(double hours)
    {
        if (!IsGuest)
        {
            _playSecondsAtLoad += hours / 24.0 * DayClock.DayLengthSeconds;
        }
    }

    int IVillageHost.BountyOf(QuestDefinition quest) => _guild.GoldOf(quest) + _fates.GoldFor(quest) - quest.RewardGold;

    void IVillageHost.VillageChanged()
    {
        RefreshExplorationHud();
        SaveNow();
    }

    // ───────────────────────────── Mise en place ─────────────────────────────

    /// <summary>Temps de jeu cumulé depuis le début de la partie (horloge des quêtes).</summary>
    private double PlaySeconds => _playSecondsAtLoad + _time;

    /// <summary>Dalles déboisées au-delà des murs de la capitale : on doit voir la muraille en arrivant.</summary>
    private const int CityGlacis = 3;

    /// <summary>Dalles à garder en prairie à la génération : les villages, la capitale et son glacis.</summary>
    private HexCoord[] VillageClearings() => _settlements.SelectMany(s => s.Data.IsRemote ? HexCoord.Range(s.Cell, s.Data.SafeRadius + CityGlacis) : s.Data.IsFallen ? HexCoord.Range(s.Cell, s.Data.SafeRadius) : new[] { s.Cell }).ToArray();

    /// <summary>
    /// Crée la guilde et la bourse de départ, la fenêtre du village, et pose les bâtiments.
    /// Appelé avant la lecture de la sauvegarde, qui remplace ensuite guilde et bourse.
    /// </summary>
    private void SetUpVillage()
    {
        _villageMenu = new VillageMenu { Name = "VillageMenu" };
        AddChild(_villageMenu);
        _villageMenu.Closed += () =>
        {
            Store.Settle();
            RefreshExplorationHud();
            SaveNow();
        };

        if (Village is null)
        {
            return;
        }

        _guild = NewGuild(null);
        _purse = new Purse(Village.StartingGold);
        foreach (ItemResource item in _settlements.SelectMany(s => s.Data.ExtraItems.Concat(s.Data.Stock)))
        {
            _itemsById[item.Id] = item;
        }

        // Quêtes de collecte : leurs objets doivent être connus (nom, icône, prix).
        foreach (QuestResource quest in _settlements.SelectMany(s => s.Data.Quests))
        {
            if (quest.Item is { } item)
            {
                _itemsById[item.Id] = item;
            }
        }

        HangCurtain();
        // Pas de brouillard sur un village connu (§5) : on le voit de loin. Les autres se découvrent.
        InEachVillage(settlement =>
        {
            if (settlement.Known)
            {
                Discover(settlement);
            }

            BuildVillage();
        });
        PlantSignposts();
    }

    private Guild NewGuild(GuildSave? save)
        => new(_settlements.SelectMany(s => s.Data.Quests).DistinctBy(q => q.Id).Select(q => q.ToDefinition()), Villages[0].RankThresholds, Villages[0].MaxActiveQuests, save);

    /// <summary>Reprend bourse, guilde et horloge d'une sauvegarde.</summary>
    private void LoadVillageSave(SaveGame save)
    {
        _playSecondsAtLoad = save.World.PlaySeconds;
        if (Village is null)
        {
            return;
        }

        _purse = new Purse(save.Hero.Gold ?? Village.StartingGold);
        _guild = NewGuild(save.Guild);
        LoadVillages(save);
        _fates = new QuestFates(save.Guild.Fates);
        _marks = new HandMarks(save.Hero.Hands);
    }

    private IEnumerable<HexCoord> VillageCells() => _settlements.SelectMany(CellsOf);

    private bool InVillage(HexCoord cell) => _settlements.Any(s => cell.DistanceTo(s.Cell) <= s.Data.SafeRadius);

    /// <summary>Pose le hameau et écrit son nom au-dessus.</summary>
    private void BuildVillage()
    {
        PlaceHamlet();
        if (!Village!.IsFallen)
        {
            PlaceGuildHall();
        }

        if (Hamlet is not null)
        {
            _villageBuildingCells.UnionWith(CellsOf(_here!).Where(c => c != VillageCell && !Hamlet.IsClear(Grid.CellToWorld(c))));
        }

        // Le nom se lit de loin ; une fois sur place, il cacherait les maisons.
        var label = new Label3D
        {
            Name = "VillageName",
            Text = Village!.Name.ToUpperInvariant(),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            NoDepthTest = true,
            FontSize = 64,
            OutlineSize = 14,
            PixelSize = 0.02f,
            Modulate = VillageLabelColor,
            OutlineModulate = new Color(0.027f, 0.04f, 0.07f, 0.9f),
        };
        Grid.AddChild(label);
        _here!.Label = label;
        label.Position = Grid.ToLocal(Grid.CellToWorld(VillageCell)) + new Vector3(0f, Village.IsRemote ? 52f : 14f, 0f);
    }

    /// <summary>Le point est-il hors des maisons du village et des mâts des lampadaires ?</summary>
    private bool ClearOfBuildings(Vector3 point)
        => _obstacles.All(o => new Vector2(point.X, point.Z).DistanceTo(o.Center) > o.Radius)
            && _settlements.All(s => s.Hamlet is not { } hamlet || !hamlet.Holds(point) || hamlet.IsClear(point));

    // ───────────────────────────── Visite ─────────────────────────────

    /// <summary>Clic sur le village : marche jusqu'au porche, puis entre dans l'allée (§11.1).</summary>
    private void GoToVillage()
    {
        _enteringVillage = true;
        WalkTo(Hamlet!.GatePosition, EnterHamlet);
    }

    // ───────────────────────────── Quêtes ─────────────────────────────

    /// <summary>
    /// Après une victoire : les monstres tués font avancer les quêtes de chasse, le butin celles
    /// de collecte. Renvoie les lignes à ajouter au message de fin de combat.
    /// </summary>
    private IEnumerable<string> AdvanceQuests(CombatSession session, Combatant hero, IReadOnlyDictionary<string, int> loot)
    {
        var lines = new List<string>();
        var touched = new HashSet<string>();
        foreach (Combatant monster in session.Combatants.Where(c => c.Team == Team.Monsters && c.Team != hero.Team && !c.IsAlive))
        {
            _guild.RecordKill(monster.DefinitionId);
            _stories.Slay(Stories.Select(s => s.Plan), monster.DefinitionId);
            touched.Add(monster.DefinitionId);
        }

        touched.UnionWith(loot.Keys);
        foreach (QuestDefinition quest in _guild.DiscoverLies(_inventory))
        {
            touched.Remove(quest.TargetId);
            lines.Add($"« {quest.Title} » : ON T'A MENTI. {quest.Reveal} ({_guild.Progress(quest, _inventory)} / {quest.TrueCount})");
        }

        foreach (QuestDefinition quest in _guild.ActiveQuests.Where(q => touched.Contains(q.TargetId) && !_guild.IsUnsigned(q.Id)))
        {
            int done = _guild.Progress(quest, _inventory);
            lines.Add(done >= _guild.CountOf(quest)
                ? $"QUÊTE REMPLIE : {quest.Title}. À rendre à la guilde."
                : $"Quête « {quest.Title} » : {done} / {_guild.CountOf(quest)}.");
        }

        List<string> slain = session.Combatants.Where(c => c.Team == Team.Monsters && c.Team != hero.Team && !c.IsAlive).Select(c => c.DefinitionId).ToList();
        lines.AddRange(AdvanceRuins(slain));
        lines.AddRange(AdvanceFavours(slain));
        return lines;
    }

    /// <summary>Résumé pour l'interface d'exploration : bourse, rang, quêtes en cours.</summary>
    private string VillageHudText()
    {
        if (Village is null)
        {
            return string.Empty;
        }

        string weather = WeatherText();
        string quests = string.Join(", ", _guild.ActiveQuests.OrderByDescending(q => q.Urgent).Select(q => _guild.IsUnsigned(q.Id) ? $"{q.Title} (à valider au comptoir)" : $"{q.Title} {_guild.Progress(q, _inventory)}/{_guild.CountOf(q)}")
            .Concat(RuinRequests(nearOnly: true).Take(3).Select(r => $"{r.Work.Name} {Advance(r.Town, r.Work).Done}/{Advance(r.Town, r.Work).Count}")));
        return $"{Coins.Text(_purse.Copper).ToUpperInvariant()}   ·   RANG {_guild.Rank}" + (quests.Length > 0 ? $"\nQUÊTES : {quests}" : string.Empty)
            + (weather.Length > 0 ? $"\n{weather}" : string.Empty)
            + (ActiveMeal is { } meal ? $"\nREPAS : {meal.Name}" : string.Empty)
            + (_hunt is not null ? $"\nCHASSE : {HuntText().Replace(" : ", ",\n", System.StringComparison.Ordinal)}" : string.Empty)
            + (_guild.Exam is { } exam ? $"\nÉPREUVE DU RANG {exam.Rank} : {ExamText()}" : string.Empty);
    }
}
