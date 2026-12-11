using Godot;

namespace Isekai.Data;

/// <summary>
/// Contenu de l'écran de crédits (<c>Data/credits.tres</c>), tenu à jour avec <c>CREDITS.md</c>.
/// </summary>
/// <remarks>
/// Les textes de licence sont recopiés ici plutôt que lus dans les fichiers <c>.txt</c> du dépôt :
/// un export Godot n'embarque pas les fichiers texte bruts, alors qu'une ressource l'est toujours.
/// La licence de Godot et celles de ses composants tiers sont, elles, lues dans le moteur.
/// </remarks>
[GlobalClass]
public partial class CreditsResource : Resource
{
    /// <summary>Crédits, en BBCode (RichTextLabel).</summary>
    [Export(PropertyHint.MultilineText)]
    public string Text { get; set; } = string.Empty;

    /// <summary>Textes complets des licences à reproduire (MIT, OFL…), en texte brut.</summary>
    [Export(PropertyHint.MultilineText)]
    public string LicenseTexts { get; set; } = string.Empty;
}
