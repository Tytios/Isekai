using Godot;

namespace Isekai.Data;

/// <summary>
/// Apparence d'une unité (héros ou monstre) : modèle, échelle, animations, arme tenue.
/// Partagée par <see cref="HeroResource"/> et <see cref="MonsterResource"/> (composition).
/// </summary>
[GlobalClass]
public partial class UnitVisualResource : Resource
{
    [Export]
    public PackedScene? Model { get; set; }

    [Export(PropertyHint.Range, "0.05,5")]
    public float Scale { get; set; } = 1f;

    /// <summary>Vu comme dans un miroir : l'arme dans l'autre main, la tenue qui penche de l'autre côté.</summary>
    [Export]
    public bool Mirrored { get; set; }

    public Vector3 Size => new(Mirrored ? -Scale : Scale, Scale, Scale);

    /// <summary>
    /// Fichiers dont on reprend les animations (même squelette que le modèle : voir Tools/blender/generer_personnages.py).
    /// Vide : on utilise les animations du modèle lui-même.
    /// </summary>
    [Export]
    public Godot.Collections.Array<PackedScene> AnimationSources { get; set; } = new();

    [Export]
    public string IdleAnimation { get; set; } = string.Empty;

    /// <summary>Autres attentes, prises de temps en temps : personne ne reste figé dans la même pose.</summary>
    [Export]
    public string[] IdleVariants { get; set; } = System.Array.Empty<string>();

    [Export]
    public string WalkAnimation { get; set; } = string.Empty;

    /// <summary>Allure rapide (facultatif) : jouée quand l'unité dépasse sa vitesse de marche.</summary>
    [Export]
    public string RunAnimation { get; set; } = string.Empty;

    /// <summary>Vitesse (m/s, à l'échelle 1) à laquelle les pieds de la marche ne glissent pas ; 0 : cadence fixe.</summary>
    [Export]
    public float WalkPace { get; set; }

    /// <summary>Même mesure pour <see cref="RunAnimation"/> ; 0 : pas d'allure rapide.</summary>
    [Export]
    public float RunPace { get; set; }

    /// <summary>Allure la plus rapide (facultatif).</summary>
    [Export]
    public string SprintAnimation { get; set; } = string.Empty;

    /// <summary>Même mesure pour <see cref="SprintAnimation"/> ; 0 : pas de sprint.</summary>
    [Export]
    public float SprintPace { get; set; }

    /// <summary>Allure et attente accroupies (facultatif).</summary>
    [Export]
    public string SneakAnimation { get; set; } = string.Empty;

    [Export]
    public string SneakIdleAnimation { get; set; } = string.Empty;

    /// <summary>Même mesure que <see cref="WalkPace"/>, accroupi.</summary>
    [Export]
    public float SneakPace { get; set; }

    /// <summary>Garde au combat (facultatif) : passe avant celle de l'arme. Un gobelin ne se tient pas comme un soldat.</summary>
    [Export]
    public string GuardAnimation { get; set; } = string.Empty;

    /// <summary>Coup reçu de face, ou par défaut.</summary>
    [Export]
    public string HitAnimation { get; set; } = string.Empty;

    /// <summary>Coup venu de sa gauche, de sa droite, et coup qui l'ébranle (facultatifs).</summary>
    [Export]
    public string HitLeftAnimation { get; set; } = string.Empty;

    [Export]
    public string HitRightAnimation { get; set; } = string.Empty;

    [Export]
    public string HitHeavyAnimation { get; set; } = string.Empty;

    [Export]
    public string DeathAnimation { get; set; } = string.Empty;

    /// <summary>Autres façons de tomber : deux ennemis ne meurent pas du même geste.</summary>
    [Export]
    public string[] DeathVariants { get; set; } = System.Array.Empty<string>();

    /// <summary>Emporté par un coup très violent (facultatif).</summary>
    [Export]
    public string DeathHeavyAnimation { get; set; } = string.Empty;

    /// <summary>
    /// Recoloration de matériaux du modèle, par nom de matériau (ex. « Green_Main » → vert gelée).
    /// Utile quand un modèle libre a des couleurs trop sombres pour notre éclairage.
    /// </summary>
    [Export]
    public Godot.Collections.Dictionary<string, Color> MaterialColors { get; set; } = new();

    /// <summary>
    /// Maillages à montrer, par nom (corps, une coiffure, une barbe…), quand le modèle contient des pièces au choix.
    /// Vide : tout le modèle.
    /// </summary>
    [Export]
    public string[] Parts { get; set; } = System.Array.Empty<string>();

    /// <summary>Dosage des formes du modèle, par nom (« Mince », « Muscle »…), de 0 à 1.</summary>
    [Export]
    public Godot.Collections.Dictionary<string, float> Shapes { get; set; } = new();

    /// <summary>Matières de sa cape, s'il en porte une : ce qui pend dans le dos flotte. Vide : rien ne bouge.</summary>
    [Export]
    public string[] Cloak { get; set; } = System.Array.Empty<string>();

    /// <summary>Sillage de sa lame quand il frappe, de 0 (aucun) à 1.</summary>
    [Export(PropertyHint.Range, "0,1,0.05")]
    public float Trail { get; set; }

    [Export]
    public Color TrailColor { get; set; } = Colors.White;

    /// <summary>Arme portée (facultatif) : en main au combat, rangée sinon.</summary>
    [Export]
    public HeldItemResource? Weapon { get; set; }

    /// <summary>Couleur des éclats à l'impact d'un coup (étincelles, gouttes de gelée…), §4.1.</summary>
    [ExportGroup("Ressenti")]
    [Export]
    public Color ImpactColor { get; set; } = new(1f, 0.93f, 0.78f);

    /// <summary>De quoi elle est faite : ce qu'on entend quand on la frappe.</summary>
    [Export]
    public Isekai.Core.BodySound Body { get; set; }

    /// <summary>Voix de l'espèce (<c>Assets/Sfx/Voices/voix_attack_1.ogg</c>…) ; vide : muette.</summary>
    [Export]
    public string Voice { get; set; } = string.Empty;

    /// <summary>Hauteur des sons de la créature (moins de 1 = plus grave, pour les grosses bêtes).</summary>
    [Export(PropertyHint.Range, "0.5,2,0.05")]
    public float SoundPitch { get; set; } = 1f;

    /// <summary>Hauteur de l'étiquette (nom, PV) au-dessus de l'unité, en mètres.</summary>
    [Export]
    public float LabelHeight { get; set; } = 2.6f;
}
