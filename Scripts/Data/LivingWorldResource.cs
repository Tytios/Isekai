using Godot;
using Isekai.Simulation.Living;

namespace Isekai.Data;

/// <summary>Réglages du monde vivant : populations, aventuriers, marchands, bandits (voir <see cref="LivingWorld"/>).</summary>
[GlobalClass]
public partial class LivingWorldResource : Resource
{
    /// <summary>Petits par tête et par jour, tant que la place ne manque pas.</summary>
    [ExportGroup("Populations")]
    [Export(PropertyHint.Range, "0,2,0.01")]
    public float BirthsPerDay { get; set; } = 0.4f;

    /// <summary>Monstres qu'un repaire nourrit sans déborder.</summary>
    [Export(PropertyHint.Range, "1,6")]
    public int PerLair { get; set; } = 2;

    /// <summary>Au-delà de tant de fois la capacité, plus rien ne naît.</summary>
    [Export(PropertyHint.Range, "1,4,0.1")]
    public float MaxCrowding { get; set; } = 2f;

    /// <summary>Jours avant qu'un territoire vidé soit repris (de un à deux fois ce temps).</summary>
    [Export(PropertyHint.Range, "0,10,0.1")]
    public float ReturnDays { get; set; } = 1f;

    /// <summary>La même chose pour un chef de zone.</summary>
    [Export(PropertyHint.Range, "0,20,0.1")]
    public float LonerReturnDays { get; set; } = 3f;

    [Export(PropertyHint.Range, "1,40")]
    public int RaidRange { get; set; } = 16;

    /// <summary>Chance d'incursion par quart de journée, sur 100, pour chaque tête en trop.</summary>
    [Export(PropertyHint.Range, "0,100")]
    public int RaidChance { get; set; } = 12;

    [ExportGroup("Annonces et aventuriers")]
    [Export(PropertyHint.Range, "1,20")]
    public int MaxPosted { get; set; } = 6;

    [Export(PropertyHint.Range, "1,20")]
    public int MaxPerTown { get; set; } = 4;

    /// <summary>Annonces d'une même sorte à la fois.</summary>
    [Export(PropertyHint.Range, "1,10")]
    public int MaxPerKind { get; set; } = 2;

    /// <summary>Jours laissés au héros avant que d'autres se chargent d'un ennui.</summary>
    [Export(PropertyHint.Range, "0,5,0.1")]
    public float HeroFirstDays { get; set; } = 1f;

    /// <summary>Portée des aventuriers autour d'un village, en dalles.</summary>
    [Export(PropertyHint.Range, "4,40")]
    public int Reach { get; set; } = 14;

    [Export(PropertyHint.Range, "0,10,0.1")]
    public float CalmCrews { get; set; } = 0.6f;

    [Export(PropertyHint.Range, "0,20,0.1")]
    public float PanicCrews { get; set; } = 5f;

    [Export(PropertyHint.Range, "1,2,0.05")]
    public float ShortageFactor { get; set; } = 1.3f;

    /// <summary>Ceux qui vont d'un village à l'autre.</summary>
    [ExportGroup("Marchands")]
    [Export]
    public Godot.Collections.Array<PeddlerResource> Peddlers { get; set; } = new();

    /// <summary>Qui mène la carriole des voyageurs.</summary>
    [Export]
    public PeddlerResource? Coach { get; set; }

    /// <summary>Allure d'une carriole, en mètres par seconde.</summary>
    [Export(PropertyHint.Range, "0.5,6,0.1")]
    public float CartSpeed { get; set; } = 1.9f;

    [Export(PropertyHint.Range, "0,5,0.1")]
    public float RestDays { get; set; } = 0.7f;

    /// <summary>Une marchandise plus chère que cela ne voyage pas en carriole.</summary>
    [Export(PropertyHint.Range, "1,1000")]
    public int DearestFreight { get; set; } = 60;

    /// <summary>Chance par jour que des bandits s'installent quand la région n'en a pas, sur 100.</summary>
    [ExportGroup("Bandits")]
    [Export(PropertyHint.Range, "0,100")]
    public int BanditChance { get; set; } = 28;

    [Export(PropertyHint.Range, "0,30")]
    public int BanditsFromDay { get; set; } = 3;

    [Export(PropertyHint.Range, "2,12")]
    public int BanditMax { get; set; } = 8;

    /// <summary>Le débutant : on le croise dehors, quand la région est encore calme ou le héros encore neuf.</summary>
    [ExportSubgroup("Les bandits eux-mêmes")]
    [Export]
    public MonsterResource? Rookie { get; set; }

    [Export]
    public MonsterResource? Thug { get; set; }

    [Export]
    public MonsterResource? Archer { get; set; }

    [Export]
    public MonsterResource? Chief { get; set; }

    /// <summary>Le cheval : celui des carrioles, et celui qu'on achète.</summary>
    [ExportGroup("Montures et dépeçage")]
    [Export]
    public UnitVisualResource? Horse { get; set; }

    [Export]
    public Texture2D? HorseIcon { get; set; }

    [Export(PropertyHint.Range, "0,100000")]
    public int HorsePrice { get; set; } = 1500;

    /// <summary>Vitesse en selle, par rapport à la marche.</summary>
    [Export(PropertyHint.Range, "1,3,0.05")]
    public float HorseSpeed { get; set; } = 1.5f;

    /// <summary>Souffle du cheval, par rapport à celui du héros.</summary>
    [Export(PropertyHint.Range, "1,10,0.5")]
    public float HorseBreath { get; set; } = 4f;

    /// <summary>Ce que portent ses sacoches, en kilos.</summary>
    [Export(PropertyHint.Range, "0,500")]
    public float SaddleKilos { get; set; } = 60f;

    /// <summary>Noms des bandits qui reviennent.</summary>
    [Export]
    public string[] BanditNames { get; set; } = System.Array.Empty<string>();

    [Export]
    public string[] GoblinNames { get; set; } = System.Array.Empty<string>();

    /// <summary>Surnom et marque de ceux qui reviennent : « le Boiteux|avec une jambe qui traîne ».</summary>
    [Export]
    public string[] Marks { get; set; } = System.Array.Empty<string>();

    [Export]
    public Texture2D? CarcassIcon { get; set; }

    public LivingRules ToRules() => new()
    {
        Wild = new WildRules
        {
            BirthsPerDay = BirthsPerDay,
            PerLair = PerLair,
            MaxCrowding = MaxCrowding,
            ReturnDays = ReturnDays,
            LonerReturnDays = LonerReturnDays,
            RaidRange = RaidRange,
            RaidChance = RaidChance,
        },
        MaxPosted = MaxPosted,
        MaxPerTown = MaxPerTown,
        MaxPerKind = MaxPerKind,
        HeroFirstDays = HeroFirstDays,
        Reach = Reach,
        CalmCrews = CalmCrews,
        PanicCrews = PanicCrews,
        ShortageFactor = ShortageFactor,
        CartSpeed = CartSpeed,
        RestDays = RestDays,
        BanditChance = BanditChance,
        BanditsFromDay = BanditsFromDay,
        BanditMax = BanditMax,
    };
}
