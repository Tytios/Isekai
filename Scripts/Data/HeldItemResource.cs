using Godot;

namespace Isekai.Data;

/// <summary>
/// Apparence d'une arme ou d'un bouclier sur un personnage : en main pendant un combat, rangé le
/// reste du temps (au fourreau, dans le dos). Partagé par le héros, les aventuriers et le marchand
/// (<c>Data/Held/*.tres</c>).
/// </summary>
/// <remarks>
/// Les positions de rangement sont données debout, bras en croix, en unités de personnage (2,35 de
/// haut) : X vers sa gauche, Y vers le haut, Z devant lui. L'objet suit ensuite l'os choisi.
/// </remarks>
[GlobalClass]
public partial class HeldItemResource : Resource
{
    [Export]
    public PackedScene? Model { get; set; }

    /// <summary>Os de la main (« handslot.r », « handslot.l »).</summary>
    [Export]
    public string Bone { get; set; } = "handslot.r";

    /// <summary>Garde en combat avec cette arme (vide : le repos ordinaire).</summary>
    [Export]
    public string GuardAnimation { get; set; } = string.Empty;

    /// <summary>Os qui porte l'arme rangée (« hips » : à la ceinture, « chest » : dans le dos).</summary>
    [ExportGroup("Rangé")]
    [Export]
    public string StowBone { get; set; } = "chest";

    [Export]
    public Vector3 StowPosition { get; set; }

    /// <summary>En degrés.</summary>
    [Export]
    public Vector3 StowRotation { get; set; }

    /// <summary>Fourreau ou carquois, toujours porté avec l'arme (facultatif).</summary>
    [ExportGroup("Fourreau")]
    [Export]
    public PackedScene? Sheath { get; set; }

    [Export]
    public Vector3 SheathPosition { get; set; }

    [Export]
    public Vector3 SheathRotation { get; set; }

    private HeldItemResource? _left;

    /// <summary>La même arme dans l'autre main, et de l'autre côté une fois rangée (héros ambidextre).</summary>
    public HeldItemResource ForLeftHand() => _left ??= Bone == "handslot.l" ? this : new HeldItemResource
    {
        Model = Model,
        Bone = "handslot.l",
        GuardAnimation = "Guard_Dual",
        StowBone = StowBone,
        StowPosition = StowPosition with { X = -StowPosition.X },
        StowRotation = StowRotation * new Vector3(1f, -1f, -1f),
        Sheath = Sheath,
        SheathPosition = SheathPosition with { X = -SheathPosition.X },
        SheathRotation = SheathRotation * new Vector3(1f, -1f, -1f),
    };
}
