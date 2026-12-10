namespace Isekai.Core;

/// <summary>Sons d'interface du jeu (voir <see cref="AudioService"/>).</summary>
public enum UiSound
{
    Hover,
    Click,
    Select,
    Cancel,
    Confirm,
    Error,

    /// <summary>Avis du « système » (statut imposé, début de combat).</summary>
    Notice,
    Victory,
    Defeat,
}
