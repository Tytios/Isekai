namespace Isekai.Simulation.Combat;

/// <summary>
/// Personnalité d'un monstre en combat (notes de conception §9). Lue depuis les données.
/// </summary>
/// <remarks>
/// Exemples : le slime est bête et affamé, il fonce au contact pour dissoudre la chair
/// (<see cref="SeeksContact"/>). Le loup seul se fie à son instinct et esquive les coups
/// puissants (<see cref="Instinct"/>) ; en meute, il perd cette prudence et cherche à encercler
/// sa proie pour la mordre (<see cref="PackTactics"/>).
/// </remarks>
public sealed record AiProfile
{
    /// <summary>Sous cette fraction de PV, le monstre cherche à fuir (0 = ne fuit jamais).</summary>
    public float FleeHealthRatio { get; init; }

    /// <summary>Bonus de score des cartes de statut.</summary>
    public int StatusPreference { get; init; }

    /// <summary>Cherche toujours le contact : va au corps à corps avant toute autre action.</summary>
    public bool SeeksContact { get; init; }

    /// <summary>Instinct : sort de la portée d'un coup préparé qui le vise. Perdu en meute.</summary>
    public bool Instinct { get; init; }

    /// <summary>
    /// Chasse en meute : avec au moins un allié sur le terrain, il encercle la cible (se place à
    /// l'opposé de ses alliés) et préfère le corps à corps.
    /// </summary>
    public bool PackTactics { get; init; }

    /// <summary>Ne sait pas se battre : il se terre et attend qu'on le tire de là.</summary>
    public bool IsHelpless { get; init; }

    /// <summary>Tireur ou mage : frappe de loin et s'écarte de ceux qui viennent au contact.</summary>
    public bool KeepsDistance { get; init; }

    /// <summary>Encaisse pour les siens : prend à sa place le premier coup de chaque tour porté à un voisin.</summary>
    public bool Guards { get; init; }

    /// <summary>Chapardeur : ramasse ce qui traîne sur son chemin, et s'en sert contre le héros.</summary>
    public bool Scavenges { get; init; }

    /// <summary>
    /// Mémoire (§9) : l'espèce a appris à se méfier des coups préparés. Même sans instinct, même
    /// en meute, le monstre sort de leur portée.
    /// </summary>
    public bool WaryOfPreparedStrikes { get; init; }
}
