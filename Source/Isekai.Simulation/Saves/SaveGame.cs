using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Text.Json.Serialization;
using Isekai.Simulation.Heroes;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Town;
using Isekai.Simulation.World;

namespace Isekai.Simulation.Saves;

/// <summary>
/// Contenu d'une sauvegarde : tout ce qui doit survivre à la fermeture du jeu.
/// </summary>
/// <remarks>
/// <para>
/// Ce sont de simples données (pas de règles) : elles passent telles quelles en JSON. Plus tard,
/// le serveur (local en solo, dédié en multi, §12) en sera le gardien ; le format restera le même.
/// </para>
/// <para>
/// Le numéro de <see cref="Version"/> permet de faire évoluer le format : une sauvegarde d'une
/// version plus récente que le jeu est refusée plutôt que lue à moitié.
/// </para>
/// </remarks>
public sealed record SaveGame
{
    /// <summary>Version actuelle du format.</summary>
    public const int CurrentVersion = 3;

    public int Version { get; init; } = CurrentVersion;

    /// <summary>Date de l'enregistrement (UTC), affichée dans le menu.</summary>
    public DateTime SavedAtUtc { get; init; }

    /// <summary>Nom donné par le joueur. Vide (anciennes sauvegardes) : nom par défaut de l'emplacement.</summary>
    public string Name { get; init; } = string.Empty;

    public HeroSave Hero { get; init; } = new();

    public WorldSave World { get; init; } = new();

    /// <summary>Guilde d'aventuriers (rang, quêtes). Absente des anciennes sauvegardes : rang F, aucune quête.</summary>
    public GuildSave Guild { get; init; } = new();
}

/// <summary>État du héros.</summary>
public sealed record HeroSave
{
    /// <summary>Expéditions, par donjon. Absentes des anciennes sauvegardes : aucune.</summary>
    public Dictionary<string, Living.OutingRecord> Outings { get; init; } = new();

    /// <summary>Bénédictions reçues des petits dieux : elles suivent le personnage, pas le monde. Absentes des anciennes sauvegardes : aucune.</summary>
    public List<World.Blessing> Blessings { get; init; } = new();

    /// <summary>Identité du personnage : le monde d'un ami le reconnaît à sa prochaine visite. Vide : ancienne sauvegarde.</summary>
    public string Id { get; init; } = string.Empty;

    /// <summary>Il sort de la création et n'a encore rien vécu : il reçoit l'équipement de départ.</summary>
    [JsonIgnore]
    public bool IsNew => Collection.Count == 0;

    public int Level { get; init; } = 1;

    public int Xp { get; init; }

    public int Hp { get; init; }

    public int Stamina { get; init; }

    /// <summary>Dalle du monde où se trouve le héros.</summary>
    public int CellQ { get; init; }

    public int CellR { get; init; }

    public List<string> Collection { get; init; } = new();

    public List<string> Deck { get; init; } = new();

    public List<CardSave> Cards { get; init; } = new();

    /// <summary>Contenu du sac (identifiant de l'objet → quantité). Absent des anciennes sauvegardes : sac vide.</summary>
    public Dictionary<string, int> Items { get; init; } = new();

    /// <summary>Rangement du sac. Absent des anciennes sauvegardes : une pile par objet.</summary>
    public List<BagPile> Piles { get; init; } = new();

    /// <summary>Coffre de la maison : objets, rangement, armes. Il appartient au personnage, pas au monde.</summary>
    public Dictionary<string, int> Chest { get; init; } = new();

    public List<BagPile> ChestPiles { get; init; } = new();

    public List<string> ChestWeapons { get; init; } = new();

    /// <summary>Têtes et souvenirs de la maison familiale. Absents des anciennes sauvegardes : murs nus.</summary>
    public Progression.TrophySave? Trophies { get; init; }

    /// <summary>Carnet de pêche. Absent des anciennes sauvegardes : vide.</summary>
    public World.FishingSave? Fishing { get; init; }

    /// <summary>Carnet de collection. Absent des anciennes sauvegardes : <c>null</c>, on part de ce qu'il y a dans le sac.</summary>
    public Progression.CollectionSave? Finds { get; init; }

    /// <summary>Contenu de la bourse (en cuivre). Absent des anciennes sauvegardes : <c>null</c>, la bourse de départ.</summary>
    public int? Gold { get; init; }

    /// <summary>Armes possédées (§7.1). Absent des anciennes sauvegardes : <c>null</c>, l'équipement de départ.</summary>
    public List<string>? Weapons { get; init; }

    public string? MainHand { get; init; }

    public string? OffHand { get; init; }

    /// <summary>Arme dans le dos, et ce qui va avec dans la main gauche. Absents des anciennes sauvegardes : rien.</summary>
    public string? BackMain { get; init; }

    public string? BackOff { get; init; }

    /// <summary>Deck de chaque équipement qu'on ne tient pas. Absent des anciennes sauvegardes : aucun.</summary>
    public Dictionary<string, List<string>> Decks { get; init; } = new();

    /// <summary>Usure, par arme ou pièce de tenue. Absente des anciennes sauvegardes : tout est neuf.</summary>
    public Dictionary<string, int> Wear { get; init; } = new();

    /// <summary>Pièces martelées à la perfection. Absent des anciennes sauvegardes : aucune.</summary>
    public List<string> Perfect { get; init; } = new();

    /// <summary>Belles pièces, un cran en dessous. Absent des anciennes sauvegardes : aucune.</summary>
    public List<string> Fine { get; init; } = new();

    /// <summary>Cartes jouées avec les armes de fortune, pour leur prochaine étape.</summary>
    public Dictionary<string, int> Handled { get; init; } = new();

    /// <summary>Entraînements suivis au village. Absent des anciennes sauvegardes : aucun.</summary>
    public List<string> Training { get; init; } = new();

    /// <summary>Enchaînements cachés déjà réussis (§7.11). Absent des anciennes sauvegardes : aucun.</summary>
    public List<string> DiscoveredCombos { get; init; } = new();

    /// <summary>Compétences apprises dans l'arbre. Absentes des anciennes sauvegardes : tous les points sont à placer.</summary>
    public List<string> Skills { get; init; } = new();

    /// <summary>Pouvoirs choisis tous les cinq niveaux. Absents des anciennes sauvegardes : ils restent à choisir.</summary>
    public HeroPower Powers { get; init; }

    /// <summary>Pièces portées, par emplacement. Absent des anciennes sauvegardes : <c>null</c>, la tenue de débutant.</summary>
    public Dictionary<WornSlot, string>? Worn { get; init; }

    /// <summary>Consommables accrochés à la ceinture, dans l'ordre.</summary>
    public List<string?> Belt { get; init; } = new();

    /// <summary>XP des métiers. Absent des anciennes sauvegardes : aucun.</summary>
    public Dictionary<string, int> Professions { get; init; } = new();

    /// <summary>Gestes déjà faits, dont la touche n'explique plus rien. Absent des anciennes sauvegardes : aucun.</summary>
    public Dictionary<string, int> Habits { get; init; } = new();

    /// <summary>Dernier coup de main donné à un maître, par métier (jour du monde). Absent des anciennes sauvegardes : aucun.</summary>
    public Dictionary<string, int> Helped { get; init; } = new();

    /// <summary>Recettes secrètes apprises.</summary>
    public List<string> Recipes { get; init; } = new();

    /// <summary>Traces sur les mains. Absent des anciennes sauvegardes : <c>null</c>, des mains neuves.</summary>
    public HandMarksSave? Hands { get; init; }

    /// <summary>Étape de la formation. Absent des anciennes sauvegardes : <c>null</c>, terminée.</summary>
    public TutorialStep? Tutorial { get; init; }

    /// <summary>Explications déjà données (<see cref="LessonBook"/>).</summary>
    public List<string>? Lessons { get; init; }

    /// <summary>Pas en cours des premiers jours. <c>null</c> (anciennes sauvegardes comprises) : ils sont passés.</summary>
    public string? FirstDay { get; init; }

    /// <summary>Ce qui a déjà été fait une première fois.</summary>
    public List<FirstDeed>? FirstDeeds { get; init; }

    /// <summary>Façons de se battre, d'après les cartes jouées ; <c>null</c> : ancienne sauvegarde.</summary>
    public Dictionary<string, float>? Career { get; init; }

    /// <summary>Quêtes rendues à la guilde et chasses faites en groupe.</summary>
    public int QuestsDone { get; init; }

    public int GroupHunts { get; init; }

    /// <summary>Noyau de mana et XP de magie ; <c>null</c> : la magie n'est pas éveillée.</summary>
    public MagicSave? Magic { get; init; }

    /// <summary>Dernier repas pris à la taverne ; <c>null</c> : rien au ventre.</summary>
    public Town.MealSave? Meal { get; init; }

    /// <summary>Il a acheté un cheval.</summary>
    public bool Horse { get; init; }

    /// <summary>Plus longue série de vagues tenue au terrain d'essai de Hilda.</summary>
    public int PracticeRecord { get; init; }

    /// <summary>Apparence et nom choisis à la création. Absent des anciennes sauvegardes : <c>null</c>, le héros par défaut.</summary>
    public HeroLook? Look { get; init; }

    [JsonIgnore]
    public HexCoord Cell => new(CellQ, CellR);
}

/// <summary>Progression d'une carte.</summary>
/// <param name="Id">Carte.</param>
/// <param name="Xp">XP cumulée.</param>
/// <param name="Level">Niveau.</param>
/// <param name="Uses">Utilisations.</param>
/// <param name="HighUses">Utilisations depuis une hauteur (absent des anciennes sauvegardes : 0).</param>
/// <param name="Trait">Trait gravé (absent des anciennes sauvegardes : aucun).</param>
public sealed record CardSave(string Id, int Xp, int Level, int Uses, int HighUses = 0, string? Trait = null);

/// <summary>État du monde.</summary>
public sealed record WorldSave
{
    /// <summary>Monstres vaincus (clés d'apparition), qui ne reviennent pas au chargement.</summary>
    public List<string> DefeatedSpawns { get; init; } = new();

    /// <summary>Ruines déjà fouillées par le héros (cases « q,r »), qui ne redonnent plus de butin.</summary>
    public List<string> ExploredRuins { get; init; } = new();

    /// <summary>Lieux de croyance : jour de la dernière visite, par dalle « q,r ». Absent des anciennes sauvegardes : aucune.</summary>
    public Dictionary<string, int> ShrineDays { get; init; } = new();

    /// <summary>Grands repères dont on a atteint le sommet (« q,r »).</summary>
    public List<string> Climbed { get; init; } = new();

    /// <summary>Coffres des sommets déjà ouverts, avec ce qu'on y a laissé.</summary>
    public List<LootHeap> SummitHeaps { get; init; } = new();

    /// <summary>Cases déjà vues (carte du monde), voir <see cref="World.CellRuns"/>. Vide dans les anciennes sauvegardes.</summary>
    public List<string> Explored { get; init; } = new();

    /// <summary>Histoires commencées, et les choix faits.</summary>
    public Dictionary<string, Town.StorySave> Stories { get; init; } = new();

    /// <summary>Ceux dont un autre a pris la place (<see cref="Town.Erasures"/>). Absent des anciennes sauvegardes : personne.</summary>
    public List<string> Erased { get; init; } = new();

    /// <summary>Fin de la garde du rôdeur (<see cref="Town.Watcher"/>), en secondes de partie. Zéro : réglé. <c>null</c> : pas engagé, ou partie plus ancienne que lui.</summary>
    public double? WatchedUntil { get; init; }

    /// <summary>Rencontres de voyage.</summary>
    public World.EncounterState Encounters { get; init; } = new();

    /// <summary>La piste à suivre, s'il y en a une.</summary>
    public World.TrailLog Trails { get; init; } = new();

    /// <summary>Temps de jeu cumulé (s), horloge des quêtes qui se renouvellent.</summary>
    public double PlaySeconds { get; init; }

    /// <summary>Chasse en groupe en cours.</summary>
    public Town.GroupHunt? Hunt { get; init; }

    /// <summary>Annonce de groupe déjà honorée ou abandonnée (« jour:rang ») : elle ne se reprend pas.</summary>
    public string? LastHunt { get; init; }

    /// <summary>Bestiaire : espèces croisées et nombre de victimes.</summary>
    public Dictionary<string, int> Bestiary { get; init; } = new();

    /// <summary>Case du campement, s'il a été déplacé avec un kit (absente : camp d'origine).</summary>
    /// <summary>Mémoire des monstres : coups préparés encaissés, par espèce (§9). Absent : aucune.</summary>
    public Dictionary<string, int> MonsterLessons { get; init; } = new();

    /// <summary>Marché du village : surplus (positif) ou manque (négatif) par objet.</summary>
    public Dictionary<string, double> Market { get; init; } = new();

    /// <summary>Ressources récoltées : dalle « q,r » → temps de jeu où elles repoussent.</summary>
    public Dictionary<string, double> Gathered { get; init; } = new();

    /// <summary>Groupes d'aventuriers qui ont péri (ils ne reviennent pas).</summary>
    public List<string> DeadParties { get; init; } = new();

    /// <summary>Humeur de chaque groupe envers le héros (absent : neutre).</summary>
    public Dictionary<string, int> PartyMoods { get; init; } = new();

    /// <summary>Groupes formés par la guilde en cours de partie.</summary>
    public List<RecruitedPartySave> RecruitedParties { get; init; } = new();

    /// <summary>Monstres vétérans, par repaire (« q,r »).</summary>
    public Dictionary<string, VeteranRecord> Veterans { get; init; } = new();

    /// <summary>Ruines où le héros a réveillé un alpha qui garde encore le butin.</summary>
    public List<string> WokenRuins { get; init; } = new();

    /// <summary>Rumeurs notées sur la carte, et nouvelles du pays pas encore entendues.</summary>
    public List<Town.Rumor> Rumors { get; init; } = new();

    public List<string> News { get; init; } = new();

    /// <summary>Bandits et gobelins échappés, qui reviendront. Absents des anciennes sauvegardes : personne.</summary>
    public List<World.Fugitive> Fugitives { get; init; } = new();

    /// <summary>Combien il y en a eu en tout (pour ne pas reprendre les mêmes noms).</summary>
    public int FugitiveCount { get; init; }

    /// <summary>Les grandes bêtes : où en est la piste de chacune.</summary>
    public Dictionary<string, World.GreatBeastState> Greats { get; init; } = new();

    /// <summary>Ce que le monde retient du héros.</summary>
    public Town.ChronicleSave Chronicle { get; init; } = new();

    /// <summary>
    /// Ce qui est propre à chaque village, par identifiant. Absent des anciennes sauvegardes : le premier
    /// village reprend le marché d'avant (<see cref="Market"/>).
    /// </summary>
    public Dictionary<string, VillageSave> Villages { get; init; } = new();

    /// <summary>Armes reprises à des alphas, pas encore rendues à la guilde ni gardées.</summary>
    public List<Spoil> Spoils { get; init; } = new();

    /// <summary>Grosses bêtes tuées, pas encore débitées.</summary>
    public List<Town.Carcass> Carcasses { get; init; } = new();

    /// <summary>Butins laissés sur place.</summary>
    public List<Town.LootHeap> Heaps { get; init; } = new();

    /// <summary>Ruines visitées : elles se remplissent de nouveau au bout de quelques jours.</summary>
    public List<Town.RuinRecord> RuinRecords { get; init; } = new();

    /// <summary>Donjons où le héros a déjà fait du vide.</summary>
    public List<Living.DungeonState> Dungeons { get; init; } = new();

    /// <summary>Grosses bêtes ramenées par la guilde, qui attendent chez le dépeceur.</summary>
    public List<Town.Carcass> Hauled { get; init; } = new();

    /// <summary>Noyaux partis pour la capitale, dans les anciennes parties : plus rien ne s'envoie, ils reviennent au chargement.</summary>
    public List<Town.CoreShipment> Cores { get; init; } = new();

    /// <summary>Quêtes réglées par d'autres, dont la guilde doit encore parler au héros.</summary>
    public List<string> Lapsed { get; init; } = new();

    /// <summary>Populations, marchands en route, bandits. Absent des anciennes sauvegardes : <c>null</c>, un monde neuf.</summary>
    public Living.LivingSave? Living { get; init; }

    /// <summary>Ce que ce monde retient des amis de passage, par personnage (<see cref="HeroSave.Id"/>).</summary>
    public Dictionary<string, VisitorSave> Visitors { get; init; } = new();

    public int? CampQ { get; init; }

    public int? CampR { get; init; }
}

/// <summary>État d'un village.</summary>
public sealed record VillageSave
{
    /// <summary>Le héros y est déjà venu, ou on lui a dit où il se trouve.</summary>
    public bool Known { get; init; }

    /// <summary>Le héros y est déjà entré.</summary>
    public bool Visited { get; init; }

    /// <summary>Comment on y voit le héros (<see cref="Town.Standing"/>).</summary>
    public int Standing { get; init; }

    public Dictionary<string, double> Market { get; init; } = new();

    public Town.QuestBoardSave? Board { get; init; }

    /// <summary>Parties de dés jouées ce jour-là.</summary>
    public int DiceDay { get; init; } = -1;

    public int DiceGames { get; init; }

    /// <summary>Ses chantiers (absent des anciennes sauvegardes : rien n'est commencé).</summary>
    public Town.VillageWorksSave? Works { get; init; }

    /// <summary>Services rendus à ses habitants.</summary>
    public Dictionary<string, Town.FavourSave>? Favours { get; init; }

    /// <summary>Ce que le héros a fait à la dernière fête.</summary>
    public Town.FestivalSave? Festival { get; init; }
}

/// <summary>État de la guilde d'aventuriers.</summary>
public sealed record GuildSave
{
    public int RankPoints { get; init; }

    /// <summary>Quêtes de son rang rendues depuis la dernière promotion.</summary>
    public int RankQuests { get; init; }

    /// <summary>Rang acquis (<c>null</c> : partie d'avant les épreuves, il se déduit des points).</summary>
    public Town.AdventurerRank? Rank { get; init; }

    /// <summary>Épreuve de rang commencée.</summary>
    public Town.ExamSave? Exam { get; init; }

    public List<QuestProgressSave> Active { get; init; } = new();

    /// <summary>Quête rendue → temps de jeu (s) où elle revient au tableau.</summary>
    public Dictionary<string, double> RenewAt { get; init; } = new();

    /// <summary>Quêtes affichées par le directeur du monde (elles ne sont pas dans les données).</summary>
    public List<Isekai.Simulation.Town.QuestDefinition> Posted { get; init; } = new();

    /// <summary>Tableau du hall ; absent des anciennes sauvegardes, il est alors regarni.</summary>
    public Isekai.Simulation.Town.QuestBoardSave? Board { get; init; }

    /// <summary>Groupes partis en quête et papiers marqués par un échec.</summary>
    public Isekai.Simulation.Town.QuestFatesSave? Fates { get; init; }

    /// <summary>Clauses acceptées avec leur papier, par quête (<c>null</c> : ancienne partie).</summary>
    public Dictionary<string, Isekai.Simulation.Town.ClauseSave>? Clauses { get; init; }

    /// <summary>Quêtes gardées à l'écran (<c>null</c> : ancienne partie, les premières s'y mettent).</summary>
    public Isekai.Simulation.Town.QuestTrackingSave? Tracking { get; init; }
}

/// <summary>Une quête acceptée et son avancement (monstres tués, pour une chasse).</summary>
public sealed record QuestProgressSave(string Id, int Progress, bool Revealed = false);

/// <summary>Lecture et écriture des sauvegardes en JSON, et passage depuis/vers les objets du jeu.</summary>
public static class SaveCodec
{
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static string ToJson(SaveGame save) => JsonSerializer.Serialize(save, Options);

    /// <summary>
    /// Lit une sauvegarde. Renvoie <c>null</c> (sans lever d'exception) si le texte est abîmé ou
    /// vient d'une version plus récente du jeu : le menu proposera alors une nouvelle partie.
    /// </summary>
    public static SaveGame? FromJson(string json)
    {
        try
        {
            SaveGame? save = JsonSerializer.Deserialize<SaveGame>(json, Options);
            return save is null || save.Version > SaveGame.CurrentVersion ? null : save;
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>Photographie de la progression du héros.</summary>
    /// <param name="progress">Progression (niveau, cartes, deck).</param>
    /// <param name="hp">PV actuels.</param>
    /// <param name="stamina">Endurance actuelle.</param>
    /// <param name="cell">Dalle du monde.</param>
    /// <param name="inventory">Sac du héros (facultatif).</param>
    /// <param name="gold">Contenu de la bourse, en cuivre.</param>
    /// <param name="loadout">Équipement (facultatif).</param>
    public static HeroSave Capture(HeroProgress progress, int hp, int stamina, HexCoord cell, Inventory? inventory = null, int gold = 0, Loadout? loadout = null) => new()
    {
        Level = progress.Level,
        Xp = progress.Xp,
        Hp = hp,
        Stamina = stamina,
        CellQ = cell.Q,
        CellR = cell.R,
        Collection = progress.Collection.ToList(),
        Deck = progress.Deck.ToList(),
        Cards = progress.Collection
            .Select(id => progress.Card(id))
            .Where(c => c.Xp > 0 || c.Uses > 0 || c.Trait is not null)
            .Select(c => new CardSave(c.CardId, c.Xp, c.Level, c.Uses, c.HighUses, c.Trait))
            .ToList(),
        Items = inventory?.Items.ToDictionary(kv => kv.Key, kv => kv.Value) ?? new Dictionary<string, int>(),
        Gold = gold,
        Weapons = loadout?.Owned.Order(StringComparer.Ordinal).ToList(),
        MainHand = loadout?.MainHand?.Id,
        OffHand = loadout?.OffHand?.Id,
        BackMain = loadout?.BackMain?.Id,
        BackOff = loadout?.BackOff?.Id,
        Decks = progress.Decks.ToDictionary(kv => kv.Key, kv => kv.Value.ToList()),
        DiscoveredCombos = progress.DiscoveredCombos.Order(StringComparer.Ordinal).ToList(),
        Skills = progress.Skills.ToList(),
        Powers = progress.Powers,
    };

    /// <summary>
    /// Reconstruit la progression du héros. Les niveaux sont recalculés depuis l'XP avec les règles
    /// actuelles : si les seuils changent entre deux versions, la sauvegarde suit.
    /// </summary>
    public static HeroProgress Restore(ProgressionRules rules, HeroSave save) => HeroProgress.FromSave(rules, save);

    /// <summary>Clé stable d'une apparition de monstre (son type et sa dalle de départ).</summary>
    public static string SpawnKey(string monsterId, HexCoord home) => $"{monsterId}@{home.Q},{home.R}";
}

/// <summary>Un groupe d'aventuriers formé en cours de partie.</summary>
public sealed record RecruitedPartySave(string Name, List<RecruitSave> Members);

/// <summary>Une recrue : le modèle dont elle reprend le métier, son nom, son niveau.</summary>
public sealed record RecruitSave(string TemplateId, string Name, int Level);
