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
    // Bâtiments low poly générés par Tools/blender/generer_decor.py (porte tournée vers -Z, comme KayKit).
    private const string BuildingsPath = "res://Assets/Models/Generated/village/";

    /// <summary>Bâtiments de la couronne, dans l'ordre où ils sont posés.</summary>
    private static readonly string[] RingBuildings =
    {
        "blacksmith.glb",
        "home_a.glb",
        "church.glb",
        "home_b.glb",
    };

    private static readonly Color VillageLabelColor = new(1f, 0.82f, 0.35f);

    /// <summary>Le village de la zone (aucun si vide).</summary>
    [ExportGroup("Village")]
    [Export]
    public VillageResource? Village { get; set; }

    private HexCoord _village;
    private Guild _guild = new(System.Array.Empty<QuestDefinition>(), System.Array.Empty<int>());
    private Purse _purse = new();
    private VillageMenu _villageMenu = null!;
    private bool _openVillageOnArrival;
    private bool _heroInVillage;
    private double _playSecondsAtLoad;

    /// <summary>Temps réel écoulé depuis la sauvegarde chargée (plafonné), rattrapé par le monde.</summary>
    private double _catchUpSeconds;
    private readonly HashSet<HexCoord> _villageBuildingCells = new();

    /// <summary>Obstacles de la marche au clavier (bâtiments) : centre (x, z) et rayon, en mètres.</summary>
    private readonly List<(Vector2 Center, float Radius)> _obstacles = new();

    // ───────────────────────────── IVillageHost ─────────────────────────────

    VillageResource IVillageHost.Village => Village!;

    Guild IVillageHost.Guild => _guild;

    Purse IVillageHost.Purse => _purse;

    Inventory IVillageHost.Inventory => _inventory;

    IReadOnlyDictionary<string, ItemResource> IVillageHost.Items => _itemsById;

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
        => Spawns.Select(s => s.Monster).FirstOrDefault(m => m?.Id == monsterId)?.Name ?? monsterId;

    bool IVillageHost.SleepAtInn()
    {
        if (Inn.Rest(MaxHeroHp, _stamina, _purse, Village!.InnPrice) is not { } hp)
        {
            return false;
        }

        _heroHp = hp;
        Log.Info(LogCategory, $"Nuit à l'auberge : PV {_heroHp}, endurance {_stamina.Current}, bourse {_purse.Gold}.");
        return true;
    }

    string? IVillageHost.TurnInQuest(string questId)
    {
        if (_guild.TurnIn(questId, _inventory, PlaySeconds) is not { } reward)
        {
            return null;
        }

        _purse.Earn(reward.Gold);
        ProgressReport report = _progress.Apply(new CombatRewards(reward.Xp, new Dictionary<string, CardReward>()));
        // Les PV gagnés avec un niveau s'ajoutent aussi aux PV actuels, comme après un combat.
        _heroHp = System.Math.Min(MaxHeroHp, _heroHp + report.LevelsGained * _progress.Rules.HpPerLevel);
        Log.Info(LogCategory, $"Quête rendue : {questId} (+{reward.Gold} couronnes, +{reward.Xp} XP, +{reward.RankPoints} pts).");

        var lines = new List<string> { $"Quête rendue : +{reward.Gold} couronnes, +{reward.Xp} XP, +{reward.RankPoints} points de rang." };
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
    }

    private IEnumerable<HexCoord> VillageCells() => Village is null ? Enumerable.Empty<HexCoord>() : HexCoord.Range(_village, Village.SafeRadius).Where(IsLand);

    private bool InVillage(HexCoord cell) => Village is not null && cell.DistanceTo(_village) <= Village.SafeRadius;

    /// <summary>
    /// Pose le village : l'auberge (qui abrite aussi la guilde), le marché et le puits sur la place,
    /// un bâtiment sur quatre dalles de la couronne, et le nom du village au-dessus.
    /// </summary>
    private void BuildVillage()
    {
        float s = Grid.TileScale;
        AddBuilding("tavern.glb", _village, new Vector3(0f, 0f, -0.34f) * s * 2f, 180f, s * 0.55f);
        AddBuilding("market.glb", _village, new Vector3(-0.34f, 0f, 0.16f) * s * 2f, 90f, s * 0.42f);
        AddBuilding("well.glb", _village, new Vector3(0.3f, 0f, 0.15f) * s * 2f, 0f, s * 0.34f);

        // Les deux dalles de la couronne tournées vers le départ restent libres : les entrées.
        // IsLand et non _map.Contains : le village est posé avant le chargement des chunks qui l'entourent.
        List<HexCoord> ring = _village.Neighbors().Where(IsLand).OrderByDescending(c => c.DistanceTo(HexCoord.Zero)).ThenBy(c => c.Q).ThenBy(c => c.R).ToList();
        for (int i = 0; i < RingBuildings.Length && i < ring.Count - 2; i++)
        {
            AddBuilding(RingBuildings[i], ring[i], Vector3.Zero, 60f * i, s * 0.78f);
            _villageBuildingCells.Add(ring[i]);
        }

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
        label.Position = Grid.ToLocal(Grid.CellToWorld(_village)) + new Vector3(0f, 9f, 0f);
    }

    /// <summary>Pose un bâtiment et l'inscrit comme obstacle pour la marche au clavier.</summary>
    private void AddBuilding(string file, HexCoord cell, Vector3 offset, float yaw, float scale)
    {
        if (GD.Load<PackedScene>(BuildingsPath + file) is not { } scene)
        {
            Log.Error(LogCategory, $"Bâtiment introuvable : {file}.");
            return;
        }

        Grid.AddProp(scene, cell, offset, yaw, scale);
        Vector3 at = Grid.CellToWorld(cell) + offset;
        // Un bâtiment KayKit tient dans un hexagone de 2 m : rayon d'environ 0,8 m à l'échelle 1.
        _obstacles.Add((new Vector2(at.X, at.Z), 0.8f * scale));
    }

    /// <summary>Le point est-il hors des bâtiments du village ?</summary>
    private bool ClearOfBuildings(Vector3 point)
        => _obstacles.All(o => new Vector2(point.X, point.Z).DistanceTo(o.Center) > o.Radius);

    // ───────────────────────────── Visite ─────────────────────────────

    /// <summary>Clic sur le village : marche jusqu'à la place, puis entre dans le hameau (§11.1).</summary>
    private void GoToVillage()
    {
        if (_heroStepTarget is null && InVillage(_heroCell))
        {
            EnterHamlet();
            return;
        }

        _openVillageOnArrival = true;
        _openCampOnArrival = false;
        WalkTo(_village);
    }

    private void OpenVillage()
    {
        _openVillageOnArrival = false;
        _heroView.PlayIdle();
        _villageMenu.Open(this);
    }

    /// <summary>Le héros arrive sur une dalle : à l'entrée du village, on le lui signale.</summary>
    private void NoteVillageEntry(HexCoord cell)
    {
        bool inside = InVillage(cell);
        if (inside && !_heroInVillage && !_openVillageOnArrival)
        {
            Hud.Flash(Village!.Name.ToUpperInvariant(), "Lieu sûr. Clique sur le village pour y entrer\n(guilde, marchand, auberge, habitants).", 2.2);
        }

        _heroInVillage = inside;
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
        foreach (QuestDefinition quest in _guild.ActiveQuests.Where(q => touched.Contains(q.TargetId)))
        {
            int done = _guild.Progress(quest, _inventory);
            lines.Add(done >= quest.Count
                ? $"QUÊTE REMPLIE : {quest.Title}. À rendre à la guilde."
                : $"Quête « {quest.Title} » : {done} / {quest.Count}.");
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

        string quests = string.Join(", ", _guild.ActiveQuests.Select(q => $"{q.Title} {_guild.Progress(q, _inventory)}/{q.Count}"));
        return $"{_purse.Gold} COURONNES   ·   RANG {_guild.Rank}" + (quests.Length > 0 ? $"\nQUÊTES : {quests}" : string.Empty);
    }
}
