using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Simulation.Common;
using Isekai.Simulation.Heroes;
using Isekai.Simulation.Progression;

namespace Isekai.Data;

/// <summary>
/// Tout ce que le joueur peut choisir pour son héros (<c>Data/Heroes/looks.tres</c>). La première option de chaque
/// liste est celle proposée au départ.
/// </summary>
[GlobalClass]
public partial class HeroLooksResource : Resource
{
    /// <summary>Modèles des silhouettes « type 1 » et « type 2 ».</summary>
    [Export]
    public Godot.Collections.Array<PackedScene> Bodies { get; set; } = new();

    /// <summary>Maillage toujours montré.</summary>
    [Export]
    public string BodyPart { get; set; } = "Corps";

    /// <summary>Forme du modèle de chaque visage (vide : celui d'origine).</summary>
    [Export]
    public string[] FaceShapes { get; set; } = System.Array.Empty<string>();

    [Export]
    public string SlimShape { get; set; } = "Mince";

    [Export]
    public string StoutShape { get; set; } = "Fort";

    [Export]
    public string MuscleShape { get; set; } = "Muscle";

    /// <summary>Une pièce portée : ce préfixe, puis l'identifiant de l'objet (<c>Tools/blender/tenues.py</c>).</summary>
    public const string WornPart = "Porte_";

    /// <summary>Boucles d'oreilles : un maillage par côté.</summary>
    private const string LeftSide = "_g";
    private const string RightSide = "_d";

    /// <summary>Coiffure aplatie, pour ne pas percer le chapeau.</summary>
    private const string UnderHat = "_couvert";

    /// <summary>Ce qu'on voit tant que rien ne le couvre : chemise, mains, chausses, pieds nus.</summary>
    private static readonly Dictionary<WornSlot, string> Bare = new()
    {
        [WornSlot.Chest] = "Nu_torse",
        [WornSlot.Gloves] = "Nu_mains",
        [WornSlot.Pants] = "Nu_jambes",
        [WornSlot.Boots] = "Nu_pieds",
    };

    /// <summary>Chapeaux ouverts (couronnes) : les cheveux gardent leur volume.</summary>
    [Export]
    public string[] OpenHats { get; set; } = System.Array.Empty<string>();

    /// <summary>Couleur du sillage de l'arme, de la plus simple à la meilleure.</summary>
    [Export]
    public Gradient? TrailColors { get; set; }

    /// <summary>Échelle du héros le plus petit et du plus grand, par rapport à celle de hero.tres.</summary>
    [Export]
    public Vector2 HeightRange { get; set; } = new(0.92f, 1.08f);

    /// <summary>Noms des matières à recolorer.</summary>
    [ExportGroup("Matières")]
    [Export]
    public string SkinMaterial { get; set; } = string.Empty;

    [Export]
    public string EyeMaterial { get; set; } = string.Empty;

    [Export]
    public string HairMaterial { get; set; } = string.Empty;

    [ExportGroup("Choix")]
    [Export]
    public Godot.Collections.Array<HeroOptionResource> Skins { get; set; } = new();

    [Export]
    public Godot.Collections.Array<HeroOptionResource> Eyes { get; set; } = new();

    [Export]
    public Godot.Collections.Array<HeroOptionResource> Hairs { get; set; } = new();

    [Export]
    public Godot.Collections.Array<HeroOptionResource> HairColors { get; set; } = new();

    [Export]
    public Godot.Collections.Array<HeroOptionResource> Beards { get; set; } = new();

    [Export]
    public Godot.Collections.Array<HeroOptionResource> Scars { get; set; } = new();

    /// <summary>Les identifiants seuls, pour les règles (choix par défaut, hasard, sauvegarde abîmée).</summary>
    public HeroLookOptions Options => new(Bodies.Count, FaceShapes.Length, Ids(Skins), Ids(Eyes), Ids(Hairs), Ids(HairColors), Ids(Beards), Ids(Scars));

    /// <summary>L'apparence demandée, sous la forme que le moteur sait afficher.</summary>
    /// <param name="from">Apparence de base du héros : échelle, animations, arme.</param>
    /// <param name="wanted">Choix du joueur.</param>
    /// <param name="edge">Qualité de l'arme en main, de 0 à 1 : une bonne lame laisse un sillage.</param>
    public UnitVisualResource Compose(UnitVisualResource from, HeroLook wanted, float edge = 0f)
    {
        HeroLook look = Options.Clean(wanted);
        var visual = (UnitVisualResource)from.Duplicate();
        visual.Model = Bodies[look.Body - 1];
        float height = Mathf.Lerp(HeightRange.X, HeightRange.Y, look.Height);
        visual.Scale = from.Scale * height;
        visual.LabelHeight = from.LabelHeight * height;
        IReadOnlyDictionary<WornSlot, string> clothes = look.Clothes();
        string? hair = Find(Hairs, look.Hair)?.Part;
        if (!string.IsNullOrEmpty(hair) && clothes.TryGetValue(WornSlot.Hat, out string? hat) && !OpenHats.Contains(hat))
        {
            hair += UnderHat;
        }

        visual.Parts = new[] { BodyPart, hair, Find(Beards, look.Beard)?.Part, Find(Scars, look.Scar)?.Part }
            .Concat(clothes.Select(c => PartOf(c.Key, c.Value)))
            .Concat(Bare.Where(b => !clothes.ContainsKey(b.Key)).Select(b => b.Value))
            .Where(p => !string.IsNullOrEmpty(p)).Select(p => p!).ToArray();
        visual.Trail = edge;
        visual.TrailColor = TrailColors?.Sample(edge) ?? Colors.White;
        visual.Shapes = new Godot.Collections.Dictionary<string, float>
        {
            [SlimShape] = Mathf.Max(0f, -look.Build),
            [StoutShape] = Mathf.Max(0f, look.Build),
            [MuscleShape] = look.Muscle,
        };
        foreach (string face in FaceShapes.Where(f => f.Length > 0))
        {
            visual.Shapes[face] = face == FaceShapes[look.Face - 1] ? 1f : 0f;
        }

        visual.MaterialColors = new Godot.Collections.Dictionary<string, Color>(from.MaterialColors)
        {
            [SkinMaterial] = Find(Skins, look.Skin)!.Color,
            [EyeMaterial] = Find(Eyes, look.Eyes)!.Color,
            [HairMaterial] = Find(HairColors, look.HairColor)!.Color,
        };
        return visual;
    }

    /// <summary>La même personne, avec la peau du héros : ses parents lui ressemblent, quel que soit le choix du joueur.</summary>
    public UnitVisualResource AsKin(UnitVisualResource visual, HeroLook look)
    {
        var kin = (UnitVisualResource)visual.Duplicate();
        kin.MaterialColors = new Godot.Collections.Dictionary<string, Color>(visual.MaterialColors)
        {
            [SkinMaterial] = Find(Skins, Options.Clean(look).Skin)!.Color,
        };
        return kin;
    }

    /// <summary>Outil de développement : « --look=12 » impose ce tirage au sort (création, ou monde lancé directement).</summary>
    public HeroLook? DevLook()
    {
        const string prefix = "--look=";
        string? asked = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith(prefix, System.StringComparison.Ordinal));
        return asked is not null && int.TryParse(asked[prefix.Length..], out int seed) ? Options.Random(new SeededRandom(seed)) : null;
    }

    /// <summary>Maillage d'une pièce portée à cet endroit.</summary>
    public static string PartOf(WornSlot slot, string item) => WornPart + item + slot switch { WornSlot.LeftEar => LeftSide, WornSlot.RightEar => RightSide, _ => string.Empty };

    private static HeroOptionResource? Find(IEnumerable<HeroOptionResource> options, string id) => options.FirstOrDefault(o => o.Id == id);

    private static List<string> Ids(IEnumerable<HeroOptionResource> options) => options.Select(o => o.Id).ToList();
}
