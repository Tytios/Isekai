using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Combat;

namespace Isekai.Simulation.Progression;

/// <summary>Ce qu'une compétence de l'arbre change. Les valeurs sont dans les données (<c>Data/Skills/</c>).</summary>
/// <remarks>Ajouter un effet : une valeur à la fin d'ici (les données gardent le numéro), et l'endroit qui la lit.</remarks>
public enum SkillEffect
{
    // En combat (voir Perks).
    Opening,
    Critical,
    KillPoints,
    LastStand,
    Combo,
    Block,
    Guard,
    Counter,
    StatusWard,
    Survive,
    FreeSteps,
    SwapDiscount,
    Momentum,
    Heights,
    KeptPoints,
    Remedies,

    // Hors combat.
    MaxHp,
    Finds,
    WearCare,
    Stamina,
    Carry,
    Luck,

    /// <summary>Une arme dans chaque main, et la seconde attaque du tour coûte 1 PD de moins.</summary>
    Ambidexterity,
}

/// <summary>Une compétence à apprendre.</summary>
/// <param name="Id">Identifiant.</param>
/// <param name="Branch">Branche de l'arbre.</param>
/// <param name="Cost">Points demandés.</param>
/// <param name="Requires">Il en faut au moins une de celles-ci (vide : au pied de la branche).</param>
/// <param name="Effect">Ce qu'elle change.</param>
/// <param name="Amount">De combien.</param>
public sealed record SkillNode(string Id, int Branch, int Cost, IReadOnlyList<string> Requires, SkillEffect Effect, int Amount);

/// <summary>Pourquoi une compétence ne s'apprend pas encore.</summary>
public enum SkillState
{
    Learned,
    Open,

    /// <summary>Le chemin est ouvert, il manque des points.</summary>
    TooDear,

    /// <summary>Il faut d'abord apprendre ce qui y mène.</summary>
    Locked,
}

/// <summary>
/// L'arbre de compétences (§6.2) : un point par niveau, à dépenser de proche en proche. Tout peut s'oublier et se
/// recommencer : essayer une façon de jouer ne doit rien coûter.
/// </summary>
public sealed class SkillTree
{
    private readonly Dictionary<string, SkillNode> _nodes;

    public SkillTree(IEnumerable<SkillNode> nodes) => _nodes = nodes.ToDictionary(n => n.Id, StringComparer.Ordinal);

    public IReadOnlyCollection<SkillNode> Nodes => _nodes.Values;

    /// <summary>Points gagnés à ce niveau : un à chaque montée.</summary>
    public static int PointsAt(int level) => Math.Max(0, level - 1);

    public int Spent(IEnumerable<string> learned) => learned.Sum(id => _nodes.TryGetValue(id, out SkillNode? node) ? node.Cost : 0);

    public int Left(int level, IEnumerable<string> learned) => PointsAt(level) - Spent(learned);

    public SkillState StateOf(string id, int level, IReadOnlyCollection<string> learned)
    {
        SkillNode node = _nodes[id];
        return learned.Contains(id) ? SkillState.Learned
            : node.Requires.Count > 0 && !node.Requires.Any(learned.Contains) ? SkillState.Locked
            : node.Cost > Left(level, learned) ? SkillState.TooDear
            : SkillState.Open;
    }

    public int Total(SkillEffect effect, IEnumerable<string> learned)
        => learned.Sum(id => _nodes.TryGetValue(id, out SkillNode? node) && node.Effect == effect ? node.Amount : 0);

    /// <summary>
    /// Compétences encore valables d'une sauvegarde : connues, reliées au pied de l'arbre et payées. Si les données ont
    /// changé, les points des autres reviennent au joueur.
    /// </summary>
    public List<string> Repair(IEnumerable<string> learned, int level)
    {
        var wanted = learned.Where(_nodes.ContainsKey).Distinct().ToList();
        var kept = new List<string>();
        while (wanted.FirstOrDefault(id => StateOf(id, level, kept) == SkillState.Open) is { } next)
        {
            kept.Add(next);
            wanted.Remove(next);
        }

        return kept;
    }

    public Perks PerksOf(IReadOnlyCollection<string> learned)
    {
        int Sum(SkillEffect effect) => Total(effect, learned);
        return learned.Count == 0 ? Perks.None : new Perks
        {
            Opening = Sum(SkillEffect.Opening),
            KillPoints = Sum(SkillEffect.KillPoints),
            LastStand = Sum(SkillEffect.LastStand),
            Combo = Sum(SkillEffect.Combo),
            Block = Sum(SkillEffect.Block),
            Guard = Sum(SkillEffect.Guard),
            Counter = Sum(SkillEffect.Counter),
            StatusWard = Sum(SkillEffect.StatusWard),
            Survive = Sum(SkillEffect.Survive),
            FreeSteps = Sum(SkillEffect.FreeSteps),
            SwapDiscount = Sum(SkillEffect.SwapDiscount),
            Momentum = Sum(SkillEffect.Momentum),
            Heights = Sum(SkillEffect.Heights),
            Remedies = Sum(SkillEffect.Remedies),
        };
    }
}
