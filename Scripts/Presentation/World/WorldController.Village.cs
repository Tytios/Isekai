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

    /// <summary>Le village de la zone (aucun si vide).</summary>
    [ExportGroup("Village")]
    [Export]
    public VillageResource? Village { get; set; }

    private HexCoord _village;
    private Label3D? _villageLabel;
    private Guild _guild = new(System.Array.Empty<QuestDefinition>(), System.Array.Empty<int>());
    private Purse _purse = new();
    private VillageMenu _villageMenu = null!;
    private bool _enteringVillage;
    private double _playSecondsAtLoad;

    /// <summary>Temps réel écoulé depuis la sauvegarde chargée (plafonné), rattrapé par le monde.</summary>
    private double _catchUpSeconds;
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

    IReadOnlyList<(string Id, string Name, string Role, string Activity, bool Present)> IVillageHost.Villagers => VillagerList();

    string IVillageHost.Talk(string villagerId) => Talk(villagerId);

    IReadOnlyList<(TrainingResource Data, bool Learned, bool RankOk)> IVillageHost.Trainings => TrainingList();

    string? IVillageHost.Learn(string trainingId) => Learn(trainingId);

    string IVillageHost.MonsterName(string monsterId)
        => Species.FirstOrDefault(m => m.Id == monsterId)?.Name ?? monsterId;

    bool IVillageHost.SleepAtInn()
    {
        if (Inn.Rest(MaxHeroHp, _stamina, _purse, Village!.InnPrice) is not { } hp)
        {
            return false;
        }

        _heroHp = hp;
        _magic.Rest();
        _marks.Wash();
        SleepUntilMorning();
        Log.Info(LogCategory, $"Nuit à l'auberge : PV {_heroHp}, endurance {_stamina.Current}, bourse {_purse.Copper}.");
        return true;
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

    string? IVillageHost.TurnInQuest(string questId)
    {
        QuestDefinition? quest = _guild.Quests.FirstOrDefault(q => q.Id == questId);
        if (quest is null || _guild.TurnIn(questId, _inventory, PlaySeconds) is not { } reward)
        {
            return null;
        }

        // La prime relevée par les échecs des autres revient à celui qui réussit.
        reward = reward with { Gold = reward.Gold + _fates.GoldFor(quest) - quest.RewardGold };
        _fates.Clear(questId);
        _questsDone++;
        _purse.Earn(reward.Gold);
        ProgressReport report = _progress.Apply(new CombatRewards(reward.Xp, new Dictionary<string, CardReward>()));
        // Les PV gagnés avec un niveau s'ajoutent aussi aux PV actuels, comme après un combat.
        _heroHp = System.Math.Min(MaxHeroHp, _heroHp + report.LevelsGained * _progress.Rules.HpPerLevel);
        Log.Info(LogCategory, $"Quête rendue : {questId} (+{reward.Gold} cuivre, +{reward.Xp} XP, +{reward.RankPoints} pts).");

        var lines = new List<string>();
        if (Village!.Quests.FirstOrDefault(q => q.Id == questId) is { Thanks.Length: > 0 } source)
        {
            lines.Add($"{source.Author} : « {source.Thanks} »");
        }

        lines.Add($"Quête rendue : +{Coins.Text(reward.Gold)}, +{reward.Xp} XP, +{reward.RankPoints} points de rang.");
        if (reward.NewRank is { } rank)
        {
            lines.Add($"[ SYSTÈME ]  Rang d'aventurier {rank} atteint ! De nouvelles quêtes sont ouvertes.");
        }

        if (report.LevelsGained > 0)
        {
            lines.Add($"NIVEAU {_progress.Level} ATTEINT.");
        }

        if (report.DeckSlotsGained > 0)
        {
            lines.Add($"+{report.DeckSlotsGained} emplacement de deck : à remplir au feu de camp.");
        }

        return string.Join("\n", lines);
    }

    void IVillageHost.AbandonQuest(string questId)
    {
        if (_guild.Abandon(questId))
        {
            // Le papier retourne au tableau, froissé et annoté, s'il y reste une place.
            _fates.Mark(questId, QuestFate.GivenUp, _boardRandom.Next(0, 100000));
            _board.Pin(questId);
            RefreshBoard();
        }
    }

    void IVillageHost.VillageChanged()
    {
        RefreshExplorationHud();
        SaveNow();
    }

    // ───────────────────────────── Mise en place ─────────────────────────────

    /// <summary>Temps de jeu cumulé depuis le début de la partie (horloge des quêtes).</summary>
    private double PlaySeconds => _playSecondsAtLoad + _time;

    /// <summary>Case du village à garder en prairie à la génération (le village lui-même et sa couronne).</summary>
    private HexCoord[] VillageClearings() => Village is null ? System.Array.Empty<HexCoord>() : new[] { new HexCoord(Village.Cell.X, Village.Cell.Y) };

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
            RefreshExplorationHud();
            SaveNow();
        };

        if (Village is null)
        {
            return;
        }

        _village = new HexCoord(Village.Cell.X, Village.Cell.Y);
        _guild = NewGuild(null);
        _purse = new Purse(Village.StartingGold);
        foreach (ItemResource item in Village.ExtraItems.Concat(Village.Stock))
        {
            _itemsById[item.Id] = item;
        }

        // Quêtes de collecte : leurs objets doivent être connus (nom, icône, prix).
        foreach (QuestResource quest in Village.Quests)
        {
            if (quest.Item is { } item)
            {
                _itemsById[item.Id] = item;
            }
        }

        // Pas de brouillard sur un village (§5) : on le voit de loin, même jamais visité.
        _fog.AddAlwaysVisible(VillageCells());
        BuildVillage();
    }

    private Guild NewGuild(GuildSave? save)
        => new(Village!.Quests.Select(q => q.ToDefinition()), Village.RankThresholds, Village.MaxActiveQuests, save);

    /// <summary>Reprend bourse, guilde et horloge d'une sauvegarde.</summary>
    private void LoadVillageSave(SaveGame save)
    {
        // Rattrapage (§12) : le monde a continué pendant l'absence du joueur, avec un plafond.
        _catchUpSeconds = WorldCatchUp.Seconds(save.SavedAtUtc, System.DateTime.UtcNow);
        _playSecondsAtLoad = save.World.PlaySeconds + _catchUpSeconds;
        if (Village is null)
        {
            return;
        }

        _purse = new Purse(save.Hero.Gold ?? Village.StartingGold);
        _guild = NewGuild(save.Guild);
        _board = new QuestBoard(save.Guild.Board);
        _fates = new QuestFates(save.Guild.Fates);
        _marks = new HandMarks(save.Hero.Hands);
    }

    private IEnumerable<HexCoord> VillageCells() => Village is null ? Enumerable.Empty<HexCoord>() : HexCoord.Range(_village, Village.SafeRadius).Where(IsLand);

    private bool InVillage(HexCoord cell) => Village is not null && cell.DistanceTo(_village) <= Village.SafeRadius;

    /// <summary>Pose le hameau et écrit son nom au-dessus.</summary>
    private void BuildVillage()
    {
        PlaceHamlet();
        PlaceGuildHall();
        if (_hamlet is not null)
        {
            _villageBuildingCells.UnionWith(VillageCells().Where(c => c != _village && !_hamlet.IsClear(Grid.CellToWorld(c))));
        }

        // Le nom se lit de loin ; une fois sur place, il cacherait les maisons.
        _villageLabel = new Label3D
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
        Grid.AddChild(_villageLabel);
        _villageLabel.Position = Grid.ToLocal(Grid.CellToWorld(_village)) + new Vector3(0f, 14f, 0f);
    }

    /// <summary>Le point est-il hors des maisons du village et des mâts des lampadaires ?</summary>
    private bool ClearOfBuildings(Vector3 point)
        => _obstacles.All(o => new Vector2(point.X, point.Z).DistanceTo(o.Center) > o.Radius)
            && (_hamlet is null || !_hamlet.Holds(point) || _hamlet.IsClear(point));

    // ───────────────────────────── Visite ─────────────────────────────

    /// <summary>Clic sur le village : marche jusqu'au porche, puis entre dans l'allée (§11.1).</summary>
    private void GoToVillage()
    {
        _enteringVillage = true;
        WalkTo(_hamlet!.GatePosition, EnterHamlet);
    }

    private void OpenVillage()
    {
        _villageMenu.Open(this);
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
            touched.Add(monster.DefinitionId);
        }

        touched.UnionWith(loot.Keys);
        foreach (QuestDefinition quest in _guild.DiscoverLies(_inventory))
        {
            touched.Remove(quest.TargetId);
            lines.Add($"« {quest.Title} » : ON T'A MENTI. {quest.Reveal} ({_guild.Progress(quest, _inventory)} / {quest.TrueCount})");
        }

        foreach (QuestDefinition quest in _guild.ActiveQuests.Where(q => touched.Contains(q.TargetId)))
        {
            int done = _guild.Progress(quest, _inventory);
            lines.Add(done >= _guild.CountOf(quest)
                ? $"QUÊTE REMPLIE : {quest.Title}. À rendre à la guilde."
                : $"Quête « {quest.Title} » : {done} / {_guild.CountOf(quest)}.");
        }

        return lines;
    }

    /// <summary>Résumé pour l'interface d'exploration : bourse, rang, quêtes en cours.</summary>
    private string VillageHudText()
    {
        if (Village is null)
        {
            return string.Empty;
        }

        string quests = string.Join(", ", _guild.ActiveQuests.OrderByDescending(q => q.Urgent).Select(q => $"{q.Title} {_guild.Progress(q, _inventory)}/{_guild.CountOf(q)}"));
        return $"{Coins.Text(_purse.Copper).ToUpperInvariant()}   ·   RANG {_guild.Rank}" + (quests.Length > 0 ? $"\nQUÊTES : {quests}" : string.Empty)
            + (_hunt is not null ? $"\nCHASSE EN GROUPE : {HuntText()}" : string.Empty);
    }
}
