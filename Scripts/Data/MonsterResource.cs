using Godot;
using Isekai.Simulation.World;
using Isekai.Simulation.Combat;

namespace Isekai.Data;

/// <summary>Une espèce de monstre : caractéristiques, cartes, comportement et apparence.</summary>
[GlobalClass]
public partial class MonsterResource : Resource
{
    [ExportGroup("Identité")]
    [Export]
    public string Id { get; set; } = string.Empty;

    [Export]
    public string Name { get; set; } = string.Empty;

    /// <summary>Nom au pluriel (annonces de la guilde). Vide : le nom suivi d'un « s ».</summary>
    [Export]
    public string PluralName { get; set; } = string.Empty;

    public string Plural => PluralName.Length > 0 ? PluralName : Name + "s";

    /// <summary>Portrait carré (<c>Assets/Textures/Portraits/</c>), affiché dans la liste des ennemis.</summary>
    [Export]
    public Texture2D? Portrait { get; set; }

    /// <summary>Page du bestiaire.</summary>
    [Export(PropertyHint.MultilineText)]
    public string Lore { get; set; } = string.Empty;

    /// <summary>Le village autour duquel cette espèce vit, et nulle part ailleurs (vide : partout).</summary>
    [Export]
    public string Region { get; set; } = string.Empty;

    /// <summary>Rang de puissance, du niveau de l'espèce.</summary>
    public MonsterRank Rank => MonsterRanks.OfLevel(Level);

    /// <summary>Ce qu'on en accroche au mur (<c>null</c> : le trophée passe-partout du catalogue).</summary>
    [Export]
    public PackedScene? Trophy { get; set; }

    [ExportGroup("Combat")]
    [Export(PropertyHint.Range, "1,100")]
    public int Level { get; set; } = 1;

    /// <summary>Chef redoutable : son combat a sa propre musique.</summary>
    [Export]
    public bool IsBoss { get; set; }

    /// <summary>Très grande bête : la capitale en rend le noyau entier, un trésor (voir <c>ManaCores</c>).</summary>
    [Export]
    public bool GreatCore { get; set; }

    [Export(PropertyHint.Range, "1,999")]
    public int MaxHp { get; set; } = 12;

    [Export(PropertyHint.Range, "1,30")]
    public int DecisionPoints { get; set; } = 8;

    /// <summary>Pas par tour, à part des PD : 3 pour la plupart, 4 pour une bête rapide, 2 pour un lourdaud ou un tireur.</summary>
    [Export(PropertyHint.Range, "0,8")]
    public int Pace { get; set; } = 3;

    /// <summary>Dégâts retirés à chaque coup reçu (roche, armure).</summary>
    [Export(PropertyHint.Range, "0,10")]
    public int Armor { get; set; }

    /// <summary>Chance de coup critique, sur 100.</summary>
    [Export(PropertyHint.Range, "0,60")]
    public int CritChance { get; set; }

    /// <summary>Trop lourd ou trop bien planté pour qu'on le repousse.</summary>
    [Export]
    public bool IsHeavy { get; set; }

    /// <summary>Le feu au sol ne lui fait rien.</summary>
    [Export]
    public bool IsFireproof { get; set; }

    /// <summary>Marche sur les toiles sans s'y prendre.</summary>
    [Export]
    public bool WalksWebs { get; set; }

    [Export]
    public Godot.Collections.Array<CardResource> Deck { get; set; } = new();

    /// <summary>Sous cette part de PV, le monstre tente de fuir (0 = jamais).</summary>
    [ExportGroup("Comportement")]
    [Export(PropertyHint.Range, "0,1,0.05")]
    public float FleeHealthRatio { get; set; }

    /// <summary>Tireur ou lanceur de sorts : garde ses distances.</summary>
    [Export]
    public bool KeepsDistance { get; set; }

    /// <summary>Goût pour les cartes de statut (le slime adore cracher).</summary>
    [Export(PropertyHint.Range, "0,30")]
    public int StatusPreference { get; set; }

    /// <summary>Cherche toujours le contact (le slime, bête et affamé, veut dissoudre la chair).</summary>
    [Export]
    public bool SeeksContact { get; set; }

    /// <summary>Instinct : seul, il esquive les coups préparés (le loup).</summary>
    [Export]
    public bool Instinct { get; set; }

    /// <summary>En meute, il encercle sa proie et préfère le corps à corps, sans écouter son instinct.</summary>
    [Export]
    public bool PackTactics { get; set; }

    /// <summary>Encaisse pour les autres : prend le premier coup de chaque tour porté à un voisin.</summary>
    [Export]
    public bool Guards { get; set; }

    /// <summary>Chapardeur : ramasse les pierres et le reste, puis s'en sert.</summary>
    [Export]
    public bool Scavenges { get; set; }

    /// <summary>Ce qu'il fait en repérant le héros : charger, détaler, ou l'ignorer.</summary>
    [ExportGroup("Traque")]
    [Export]
    public Temperament Temperament { get; set; }

    /// <summary>Portée de la vue, en mètres (de jour).</summary>
    [Export(PropertyHint.Range, "2,40,0.5")]
    public float SightRange { get; set; } = 14f;

    /// <summary>Demi-angle de vision, en degrés : le reste est son angle mort.</summary>
    [Export(PropertyHint.Range, "10,180")]
    public float SightHalfAngle { get; set; } = 65f;

    /// <summary>Distance à laquelle il entend un marcheur, en mètres (une course : 2,5 fois plus loin).</summary>
    [Export(PropertyHint.Range, "0,20,0.5")]
    public float HearingRange { get; set; } = 4f;

    /// <summary>
    /// Distance à laquelle il flaire le héros, en mètres, même accroupi dans son dos (0 : pas de flair). C'est ce qui rend
    /// une bête bien plus difficile à surprendre qu'un homme.
    /// </summary>
    [Export(PropertyHint.Range, "0,20,0.5")]
    public float SmellRange { get; set; }

    /// <summary>Vitesse de charge ou de fuite, en m/s (le héros : 4,2 en marchant, 7,1 en sprintant).</summary>
    [Export(PropertyHint.Range, "1,15,0.1")]
    public float ChaseSpeed { get; set; } = 5.5f;

    /// <summary>Secondes avant de renoncer quand il ne perçoit plus rien.</summary>
    [Export(PropertyHint.Range, "0.5,20,0.5")]
    public float Memory { get; set; } = 4f;

    public Senses Senses => new(SightRange, SightHalfAngle, HearingRange, SmellRange);

    /// <summary>Écart de niveau à partir duquel il évite le héros au lieu de l'attaquer.</summary>
    [ExportGroup("Comportement")]
    [Export(PropertyHint.Range, "1,50")]
    public int AvoidLevelGap { get; set; } = 6;

    /// <summary>Distance maximale à son repaire quand il flâne, en grandes dalles.</summary>
    [Export(PropertyHint.Range, "0,10")]
    public int WanderRadius { get; set; } = 2;

    /// <summary>Distance du point de départ (en dalles) à partir de laquelle on le croise dans les terres sauvages.</summary>
    [Export(PropertyHint.Range, "0,60")]
    public int WildDistance { get; set; }

    /// <summary>Part des repaires sauvages qu'elle occupe, comparée aux autres (1 : comme tout le monde). Les bêtes des premières quêtes sont courantes.</summary>
    [Export]
    public int WildShare { get; set; } = 1;

    /// <summary>Espèces qui vivent ensemble : un clan ne se dispute pas son propre territoire (vide : aucun).</summary>
    [Export]
    public string Clan { get; set; } = string.Empty;

    /// <summary>Espèce qui partage son repaire (les gobelins autour de leur chef).</summary>
    [Export]
    public Resource? Companion { get; set; }

    [Export(PropertyHint.Range, "0,4")]
    public int CompanionCount { get; set; }

    /// <summary>Ce que son rituel appelle, s'il est accompagné et qu'on le laisse finir (une autre espèce).</summary>
    [Export]
    public Resource? Calls { get; set; }

    /// <summary>Carte de compétence rare que le monstre peut lâcher en mourant (§7.1).</summary>
    [ExportGroup("Butin")]
    [Export]
    public CardResource? SkillCard { get; set; }

    /// <summary>Chance d'obtenir la carte (0,05 = 5 %) : très rare.</summary>
    [Export(PropertyHint.Range, "0,1,0.01")]
    public float SkillDropChance { get; set; } = 0.05f;

    /// <summary>Poids de la bête, en kilos (0 : on ne la débite pas).</summary>
    [Export(PropertyHint.Range, "0,2000")]
    public float CarcassKilos { get; set; }

    /// <summary>Objets laissés par le monstre tué (peau, croc, gelée…), tirés chacun à part.</summary>
    [Export]
    public Godot.Collections.Array<LootEntryResource> Loot { get; set; } = new();

    /// <summary>Armes que porte l'espèce : l'une d'elles survit parfois à son propriétaire, en piteux état.</summary>
    [Export]
    public Godot.Collections.Array<WeaponResource> WeaponDrops { get; set; } = new();

    /// <summary>Chance de ramasser l'une de ces armes sur chaque vaincu.</summary>
    [Export(PropertyHint.Range, "0,1,0.01")]
    public float WeaponDropChance { get; set; }

    /// <summary>
    /// Rayon du territoire défendu autour du repaire (0 : aucun). Un monstre territorial attaque
    /// tout intrus qu'il voit dans son domaine, sans jamais l'éviter (gros monstre solitaire, §9).
    /// </summary>
    [ExportGroup("Territoire")]
    [Export(PropertyHint.Range, "0,6")]
    public int TerritoryRadius { get; set; }

    /// <summary>
    /// Espèce vers laquelle évolue un vétéran de celle-ci (après plusieurs victoires sur le héros ou
    /// des aventuriers). Vide : il gagne des niveaux sans changer d'espèce.
    /// </summary>
    [ExportGroup("Vétéran")]
    [Export]
    public MonsterResource? EvolvesInto { get; set; }

    [ExportGroup("Affichage")]
    [Export]
    public UnitVisualResource? Visual { get; set; }

    public AiProfile ToAiProfile() => new()
    {
        FleeHealthRatio = FleeHealthRatio,
        StatusPreference = StatusPreference,
        SeeksContact = SeeksContact,
        Instinct = Instinct,
        KeepsDistance = KeepsDistance,
        PackTactics = PackTactics,
        Guards = Guards,
        Scavenges = Scavenges,
    };
}
