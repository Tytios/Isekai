using Godot;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Living;

namespace Isekai.Data;

/// <summary>Un donjon du monde : où il s'ouvre, qui l'a bâti, qui l'occupe (voir <see cref="Dungeons"/>).</summary>
[GlobalClass]
public partial class DungeonResource : Resource
{
    [Export]
    public string Id { get; set; } = string.Empty;

    [Export]
    public string Name { get; set; } = string.Empty;

    /// <summary>Distance du départ, en dalles.</summary>
    [Export(PropertyHint.Range, "3,40")]
    public int Distance { get; set; } = 6;

    /// <summary>Niveau de ceux qui l'occupent.</summary>
    [Export(PropertyHint.Range, "1,50")]
    public int Level { get; set; } = 3;

    [Export(PropertyHint.Range, "3,6")]
    public int Rooms { get; set; } = 4;

    /// <summary>Occupants d'une salle ordinaire.</summary>
    [Export(PropertyHint.Range, "1,5")]
    public int Crowd { get; set; } = 2;

    [Export]
    public DenStyle Style { get; set; } = DenStyle.Camp;

    /// <summary>Ambiance de l'image (voir <see cref="PlaceLookResource"/>).</summary>
    [Export]
    public string Look { get; set; } = string.Empty;

    /// <summary>Ceux qu'on y croise.</summary>
    [Export]
    public Godot.Collections.Array<MonsterResource> Dwellers { get; set; } = new();

    /// <summary>Le maître des lieux, dans la dernière salle.</summary>
    [Export]
    public MonsterResource? Master { get; set; }

    /// <summary>PV des occupants, comparés à ceux de leur espèce au même niveau.</summary>
    [Export(PropertyHint.Range, "0.4,2,0.05")]
    public float DwellerToughness { get; set; } = 1f;

    /// <summary>PV du maître, comparés à ceux de son espèce au même niveau.</summary>
    [Export(PropertyHint.Range, "0.4,3,0.05")]
    public float MasterToughness { get; set; } = 1.3f;

    /// <summary>Son titre.</summary>
    [Export]
    public string MasterName { get; set; } = string.Empty;

    /// <summary>Son grand coup, annoncé au sol un tour d'avance (vide : il n'en a pas).</summary>
    [ExportGroup("Grand coup")]
    [Export]
    public string BlowName { get; set; } = string.Empty;

    [Export(PropertyHint.Range, "0,99")]
    public int BlowDamage { get; set; } = 10;

    /// <summary>Ce qu'il laisse au sol, et ce dont la salle se couvre à mi-vie.</summary>
    [Export]
    public GroundKind BlowGround { get; set; } = GroundKind.Rubble;

    [Export]
    public BlowShape BlowShape { get; set; }

    [Export(PropertyHint.Range, "0,3")]
    public int BlowReach { get; set; } = 1;

    /// <summary>Forme et ampleur, une fois le maître en colère.</summary>
    [Export]
    public BlowShape AngryShape { get; set; }

    [Export(PropertyHint.Range, "0,3")]
    public int AngryReach { get; set; } = 1;

    /// <summary>Dégâts que la colère ajoute à ses attaques ordinaires.</summary>
    [Export(PropertyHint.Range, "0,20")]
    public int Rage { get; set; } = 1;

    /// <summary>Ce qu'il dit à mi-vie.</summary>
    [Export]
    public string AngryCry { get; set; } = string.Empty;

    /// <summary>Le plan du maître pour un combat où il porte cet identifiant.</summary>
    public MasterPlan? PlanFor(int who) => BlowName.Length == 0 ? null : new MasterPlan(who, BlowName, BlowDamage, BlowGround, BlowShape, BlowReach, AngryShape, AngryReach, Rage, AngryCry);

    /// <summary>Son coup, que nul autre n'enseigne : on l'emporte la première fois qu'on ouvre le coffre.</summary>
    [ExportGroup("Trésors")]
    [Export]
    public CardResource? MasterCard { get; set; }

    /// <summary>Le souvenir qu'on en garde, sur l'étagère de la maison familiale.</summary>
    [Export]
    public PackedScene? Memento { get; set; }

    /// <summary>L'objet dont parle son histoire : quelqu'un, quelque part, l'attend (quête à rapporter).</summary>
    [Export]
    public ItemResource? Keepsake { get; set; }

    /// <summary>La pièce rare qui attend dans son coffre la première fois.</summary>
    [Export]
    public ItemResource? RarePiece { get; set; }

    /// <summary>Les étages sous la trappe du maître, du premier au plus bas (vide : il n'y en a pas), voir <see cref="Outings"/>.</summary>
    [ExportGroup("Expédition")]
    [Export]
    public Godot.Collections.Array<DungeonResource> Below { get; set; } = new();

    /// <summary>Le passage qui n'existe que dans ce donjon (<see cref="OutingWay.Crowd"/> : il n'en a pas).</summary>
    [Export]
    public OutingWay OwnWay { get; set; } = OutingWay.Crowd;

    /// <summary>Ce qu'on ramasse au bout de ce passage-là.</summary>
    [Export]
    public ItemResource? OwnPrize { get; set; }

    [Export(PropertyHint.Range, "0,20")]
    public int OwnPrizeCount { get; set; }

    /// <summary>La seconde route cache toujours la fissure vers la trappe : le premier donjon doit s'ouvrir même à qui ne bat pas son maître.</summary>
    [Export]
    public bool HasHiddenWay { get; set; }

    /// <summary>Ce qu'on voit autour de la trappe.</summary>
    [Export(PropertyHint.MultilineText)]
    public string HatchText { get; set; } = string.Empty;

    /// <summary>Le donjon dont on trouve le chemin en remontant d'assez bas (vide : aucun).</summary>
    [Export]
    public string LeadsTo { get; set; } = string.Empty;

    /// <summary>Les cartes qu'on ne trouve que là-dessous, chez ceux qui gardent un étage.</summary>
    [Export]
    public Godot.Collections.Array<CardResource> DeepCards { get; set; } = new();

    /// <summary>Ce qu'on voit depuis le seuil.</summary>
    [ExportGroup("Récit")]
    [Export(PropertyHint.MultilineText)]
    public string Threshold { get; set; } = string.Empty;

    /// <summary>Ce qu'on en raconte à la taverne. {lieu} : la direction.</summary>
    [Export(PropertyHint.MultilineText)]
    public string Hearsay { get; set; } = string.Empty;

    /// <summary>Ce qu'on comprend du lieu, une fois au fond.</summary>
    [Export(PropertyHint.MultilineText)]
    public string Story { get; set; } = string.Empty;
}
