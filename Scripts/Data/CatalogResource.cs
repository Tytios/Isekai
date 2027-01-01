using Godot;

namespace Isekai.Data;

/// <summary>
/// Tout ce qui existe dans le jeu (<c>Data/catalog.tres</c>) : objets, armes, recettes, ressources.
/// Une seule liste, pour qu'une sauvegarde ou une recette retrouve toujours ce qu'elle nomme.
/// </summary>
[GlobalClass]
public partial class CatalogResource : Resource
{
    [Export]
    public Godot.Collections.Array<ItemResource> Items { get; set; } = new();

    [Export]
    public Godot.Collections.Array<WeaponResource> Weapons { get; set; } = new();

    [Export]
    public Godot.Collections.Array<RecipeResource> Recipes { get; set; } = new();

    /// <summary>Ensembles d'armure et leurs bonus (§7.19 bis).</summary>
    [Export]
    public Godot.Collections.Array<GearSetResource> GearSets { get; set; } = new();

    /// <summary>Bestiaire : toutes les espèces des terres sauvages (chacune à partir de sa distance).</summary>
    [Export]
    public Godot.Collections.Array<MonsterResource> Monsters { get; set; } = new();

    /// <summary>La bête qui te bat (§9.4 bis) : elle rôde près du village de départ, bien trop forte. <c>Signs</c> : ce qui reste d'une défaite, de la pire à la moins pire.</summary>
    [Export]
    public GreatBeastResource? Rival { get; set; }

    /// <summary>Les grandes bêtes rares, une par région.</summary>
    [Export]
    public Godot.Collections.Array<ClauseResource> Clauses { get; set; } = new();

    [Export]
    public Godot.Collections.Array<GreatBeastResource> Greats { get; set; } = new();

    [Export]
    public Godot.Collections.Array<GatherNodeResource> Gathering { get; set; } = new();

    /// <summary>Les pages du carnet de collection.</summary>
    [Export]
    public Godot.Collections.Array<CollectionPageResource> Collection { get; set; } = new();

    [Export]
    public Godot.Collections.Array<FishResource> Fish { get; set; } = new();

    /// <summary>Le monde vivant : populations, marchands, bandits.</summary>
    [Export]
    public LivingWorldResource? Living { get; set; }

    /// <summary>L'arbre de compétences.</summary>
    [Export]
    public SkillTreeResource? Skills { get; set; }

    /// <summary>Les donjons, du plus proche au plus lointain.</summary>
    [Export]
    public Godot.Collections.Array<DungeonResource> Dungeons { get; set; } = new();

    /// <summary>Les lieux de croyance : la Spire d'abord, puis les petits autels.</summary>
    [Export]
    public Godot.Collections.Array<ShrineResource> Shrines { get; set; } = new();

    /// <summary>Ce que les noyaux de monstres peuvent graver dans une carte.</summary>
    [Export]
    public Godot.Collections.Array<CardTraitResource> CardTraits { get; set; } = new();

    /// <summary>Rencontres de voyage.</summary>
    [Export]
    public Godot.Collections.Array<EncounterResource> Encounters { get; set; } = new();

    /// <summary>Histoires en plusieurs étapes.</summary>
    [Export]
    public Godot.Collections.Array<TaleResource> Stories { get; set; } = new();

    /// <summary>Gestes vus à la première personne (forge, pansement).</summary>
    [Export]
    public GesturesResource? Gestures { get; set; }

    /// <summary>Ce que les maîtres demandent avant d'ouvrir leur atelier.</summary>
    [Export]
    public Godot.Collections.Array<MasterTrialResource> Trials { get; set; } = new();

    /// <summary>Trophée des espèces qui n'ont pas le leur.</summary>
    [Export]
    public PackedScene? DefaultTrophy { get; set; }

    /// <summary>Les épreuves de la guilde, une par rang.</summary>
    [Export]
    public Godot.Collections.Array<RankExamResource> RankExams { get; set; } = new();

    /// <summary>Tenue de départ, portée d'office.</summary>
    [Export]
    public Godot.Collections.Array<ItemResource> StartingGear { get; set; } = new();

    /// <summary>Consommables de départ (le premier est accroché à la ceinture).</summary>
    [Export]
    public Godot.Collections.Array<ItemResource> StartingItems { get; set; } = new();

    /// <summary>Les premiers jours après la formation, pas à pas.</summary>
    [Export]
    public Godot.Collections.Array<FirstDayResource> FirstDays { get; set; } = new();

    /// <summary>Lame d'entraînement, prêtée pendant la formation.</summary>
    [Export]
    public WeaponResource? TrainingWeapon { get; set; }

    /// <summary>Armes à essayer au râtelier de la formation.</summary>
    [Export]
    public Godot.Collections.Array<WeaponResource> TrialWeapons { get; set; } = new();

    /// <summary>Mannequin à vaincre pendant la formation.</summary>
    [Export]
    public MonsterResource? TrainingDummy { get; set; }

    /// <summary>Les poings nus, pour les bagarres : des cartes à elles, et rien dans les mains.</summary>
    [Export]
    public WeaponResource? Fists { get; set; }

    /// <summary>Ce qui traîne sur un champ de bataille, selon le terrain.</summary>
    [Export]
    public Godot.Collections.Array<FindResource> Finds { get; set; } = new();

    /// <summary>Comment le dernier debout demande grâce.</summary>
    [Export]
    public Godot.Collections.Array<PleaResource> Pleas { get; set; } = new();

    /// <summary>Signes laissés le long d'une piste : des pas, une terre piétinée, des affaires semées.</summary>
    [Export]
    public PackedScene? TrailSteps { get; set; }

    [Export]
    public PackedScene? TrailScuffle { get; set; }

    [Export]
    public PackedScene? TrailSpilled { get; set; }

    /// <summary>Ce que seul un métier fait voir pendant un combat (l'herboriste et ses plantes).</summary>
    [Export]
    public Godot.Collections.Array<FindResource> TradeFinds { get; set; } = new();

    /// <summary>L'adversaire d'une bagarre ; il prend l'apparence du client qu'on défie.</summary>
    [Export]
    public MonsterResource? Brawler { get; set; }

    /// <summary>Rumeurs, commentaires et chansons.</summary>
    [Export]
    public TownTalkResource? Talk { get; set; }

    /// <summary>Bâtiment du centre de formation.</summary>
    [Export]
    public PackedScene? TrainingHall { get; set; }

    /// <summary>Râtelier vide : les armes à essayer y sont posées par le jeu.</summary>
    [Export]
    public PackedScene? WeaponRack { get; set; }

    [Export]
    public Godot.Collections.Array<AdventurerResource> Companions { get; set; } = new();

    [Export]
    public UnitVisualResource? Instructor { get; set; }

    /// <summary>Celle qui porte son nom après la première mort.</summary>
    [Export]
    public PackedScene? InstructorOther { get; set; }

    /// <summary>L'allure du rôdeur qu'elle a payé : on ne le voit que de dos, ou presque.</summary>
    [Export]
    public UnitVisualResource? Watcher { get; set; }
}
