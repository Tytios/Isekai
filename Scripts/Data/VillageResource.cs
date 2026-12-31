using Godot;
using Isekai.Simulation.Town;

namespace Isekai.Data;

/// <summary>
/// Un village, lieu sûr sans brouillard (notes de conception §5) : auberge, marchand et guilde
/// d'aventuriers (§10). Éditable dans <c>Data/Villages/*.tres</c>.
/// </summary>
[GlobalClass]
public partial class VillageResource : Resource
{
    /// <summary>Identifiant stable (sauvegarde).</summary>
    [Export]
    public string Id { get; set; } = string.Empty;

    /// <summary>Ses bâtiments et ses lieux (un <c>HamletView</c>).</summary>
    [Export]
    public PackedScene? Scene { get; set; }

    /// <summary>Ambiance de l'image (voir <see cref="PlaceLookResource"/>).</summary>
    [Export]
    public string Look { get; set; } = string.Empty;

    /// <summary>Le tracé de ses rues.</summary>
    [Export]
    public VillageLayout Layout { get; set; }

    /// <summary>Comment on y voit le héros au début : au village natal, on l'aime déjà bien.</summary>
    [Export]
    public int StartingStanding { get; set; }

    /// <summary>Ce qui est toujours cher (1,3) ou bon marché (0,7) ici, par objet.</summary>
    [Export]
    public Godot.Collections.Dictionary<string, float> LocalPrices { get; set; } = new();

    /// <summary>Ce que le village garde d'habitude en réserve, par marchandise (l'étal s'y ajoute).</summary>
    [Export]
    public Godot.Collections.Dictionary<string, float> Reserve { get; set; } = new();

    /// <summary>Ce qu'il fait (positif) ou consomme (négatif) chaque jour.</summary>
    [Export]
    public Godot.Collections.Dictionary<string, float> Flows { get; set; } = new();

    /// <summary>Ses artisans, qui transforment ce qu'on leur apporte.</summary>
    [Export]
    public Godot.Collections.Array<WorkshopResource> Workshops { get; set; } = new();

    /// <summary>Ce qu'on en dit ailleurs, avant d'y être allé (rumeur).</summary>
    [Export(PropertyHint.MultilineText)]
    public string Hearsay { get; set; } = string.Empty;

    /// <summary>Nom affiché (provisoire : le lore viendra de l'auteur).</summary>
    [Export]
    public string Name { get; set; } = string.Empty;

    /// <summary>Dalle centrale (place du village), en coordonnées axiales (X = Q, Y = R).</summary>
    [Export]
    public Vector2I Cell { get; set; }

    /// <summary>Rayon (en dalles) du village : toujours visible, interdit aux monstres.</summary>
    [Export(PropertyHint.Range, "0,12")]
    public int SafeRadius { get; set; } = 1;

    /// <summary>Grande ville lointaine (la capitale) : les colporteurs n'y vont pas, et on la voit d'avant ses portes.</summary>
    [Export]
    public bool IsRemote { get; set; }

    /// <summary>Son sanctuaire couvert d'Élumine (nœud <c>Buildings/Sanctuary</c> de la scène), s'il en a un.</summary>
    [Export]
    public ShrineResource? Sanctuary { get; set; }

    /// <summary>La salle du dépeceur, au fond du hall de la guilde (scène <c>HouseView</c>).</summary>
    [Export]
    public PackedScene? Knackery { get; set; }

    /// <summary>L'infirmerie, au fond du hall de la guilde (scène <c>HouseView</c>) : on y est ramené après une défaite.</summary>
    [Export]
    public PackedScene? Infirmary { get; set; }

    /// <summary>Une chambre de l'auberge (scène <c>HouseView</c>) : on s'y réveille après une défaite.</summary>
    [Export]
    public PackedScene? InnRoom { get; set; }

    /// <summary>Un maître y travaille : lui seul sait extraire un noyau (voir <c>ManaCores</c>).</summary>
    [Export]
    public bool HasMasterKnacker { get; set; }

    /// <summary>Prix d'une nuit à l'auberge (soins et endurance complets).</summary>
    [Export(PropertyHint.Range, "0,1000000")]
    public int InnPrice { get; set; } = 10;

    /// <summary>Prix d'un lit de la guilde, moins cher que l'auberge (0 : cette guilde n'en a pas).</summary>
    [Export(PropertyHint.Range, "0,1000000")]
    public int GuildBedPrice { get; set; }

    /// <summary>Couronnes dans la bourse d'un nouveau héros.</summary>
    [Export(PropertyHint.Range, "0,1000000")]
    public int StartingGold { get; set; } = 15;

    /// <summary>Points de guilde nécessaires pour atteindre les rangs E, D, C, B, A, S.</summary>
    [Export]
    public int[] RankThresholds { get; set; } = { 20, 60, 150, 300, 600, 1000 };

    /// <summary>Nombre de quêtes qu'on peut mener en même temps.</summary>
    [Export(PropertyHint.Range, "1,10")]
    public int MaxActiveQuests { get; set; } = 3;

    [Export]
    public Godot.Collections.Array<QuestResource> Quests { get; set; } = new();

    /// <summary>Entraînements proposés (§4 : spécialisation).</summary>
    [Export]
    public Godot.Collections.Array<TrainingResource> Trainings { get; set; } = new();

    /// <summary>Ce que dit la réceptionniste, au comptoir de la guilde.</summary>
    [Export]
    public CounterTalkResource? Counter { get; set; }

    /// <summary>Sa taverne (§10.5.1) : où l'on boit, où l'on dort.</summary>
    [Export]
    public TavernResource? Tavern { get; set; }

    /// <summary>Ses maisons où l'on entre (scènes <c>HouseView</c>) ; les autres restent des façades.</summary>
    [Export]
    public Godot.Collections.Array<PackedScene> Houses { get; set; } = new();

    /// <summary>Habitants (§11) : routines et répliques.</summary>
    [Export]
    public Godot.Collections.Array<VillagerResource> Villagers { get; set; } = new();

    /// <summary>Ce que le village aimerait bâtir, avec l'aide du héros.</summary>
    [Export]
    public Godot.Collections.Array<VillageWorkResource> Works { get; set; } = new();

    /// <summary>Village mort : chaque chantier est la quête d'un lieu en ruine (voir <c>VillageRevival</c>).</summary>
    [Export]
    public bool IsFallen { get; set; }

    /// <summary>Village d'où vient son chemin (vide : du point de départ).</summary>
    [Export]
    public string RoadFrom { get; set; } = string.Empty;

    /// <summary>Son décor à chaque étape de sa vie, du silence au bourg.</summary>
    [Export]
    public Godot.Collections.Array<PackedScene> LifeScenes { get; set; } = new();

    /// <summary>Les passants à chaque étape : on y compte les gens d'un coup d'œil.</summary>
    [Export]
    public Godot.Collections.Array<UnitVisualResource> Folk { get; set; } = new();

    /// <summary>L'arrêt de la carriole des voyageurs (décor dans le repère du village).</summary>
    [Export]
    public PackedScene? CoachScene { get; set; }

    /// <summary>Petites suites de services de ses habitants.</summary>
    [Export]
    public Godot.Collections.Array<FavourResource> Favours { get; set; } = new();

    /// <summary>L'habitant qui tient les comptes des travaux.</summary>
    [Export]
    public string WorksKeeper { get; set; } = string.Empty;

    /// <summary>Ce qu'il dit en ouvrant ses comptes.</summary>
    [Export(PropertyHint.MultilineText)]
    public string WorksHello { get; set; } = string.Empty;

    /// <summary>Jour de ses fêtes dans la saison (0 : le premier). La marchande et la musique vont d'un village à l'autre.</summary>
    [Export(PropertyHint.Range, "0,6")]
    public int FeastDay { get; set; } = Simulation.Town.FestivalClock.FeastDay;

    /// <summary>Ses fêtes, une par saison.</summary>
    [Export]
    public Godot.Collections.Array<FestivalResource> Festivals { get; set; } = new();

    /// <summary>Armes et boucliers que vend le marchand (au prix de chacun).</summary>
    [Export]
    public Godot.Collections.Array<WeaponResource> WeaponStock { get; set; } = new();

    /// <summary>Ce que vend le marchand (au prix d'achat de chaque objet).</summary>
    [Export]
    public Godot.Collections.Array<ItemResource> Stock { get; set; } = new();

    /// <summary>Objets que rachète le marchand en plus du butin de la zone (le prix est celui de l'objet).</summary>
    [Export]
    public Godot.Collections.Array<ItemResource> ExtraItems { get; set; } = new();
}
