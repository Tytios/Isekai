using System;
using System.Collections.Generic;
using System.Linq;

namespace Isekai.Simulation.Town;

/// <summary>Sauvegarde du suivi.</summary>
/// <param name="Followed">Quêtes suivies, dans l'ordre d'affichage.</param>
/// <param name="Seen">Quêtes déjà connues : elles ne se remettent pas à l'écran toutes seules.</param>
public sealed record QuestTrackingSave(List<string> Followed, List<string> Seen);

/// <summary>
/// La quête que le héros garde sous les yeux en explorant : une seule, de n'importe quelle sorte (guilde, village à relever,
/// service), pour qu'un seul repère le guide. Une quête neuve se met à l'écran si rien n'est suivi ; ensuite, c'est le
/// joueur qui choisit, et la nouvelle prend la place de l'ancienne (demande de l'auteur, 30/12/2026).
/// </summary>
public sealed class QuestTracking
{
    public const int Max = 1;

    private readonly List<string> _followed;
    private readonly HashSet<string> _seen;

    public QuestTracking(QuestTrackingSave? save = null)
    {
        _followed = (save?.Followed ?? new List<string>()).Distinct(StringComparer.Ordinal).Take(Max).ToList();
        _seen = (save?.Seen ?? new List<string>()).Concat(_followed).ToHashSet(StringComparer.Ordinal);
    }

    public IReadOnlyList<string> Followed => _followed;

    public bool IsFull => _followed.Count >= Max;

    public bool Follows(string id) => _followed.Contains(id);

    /// <summary>Met le suivi à jour : ce qui est fini s'en va, ce qui est nouveau arrive s'il y a de la place.</summary>
    /// <param name="open">Toutes les quêtes en cours, les plus proches d'abord.</param>
    public void Refresh(IReadOnlyCollection<string> open)
    {
        _followed.RemoveAll(id => !open.Contains(id));
        // Une quête reprise plus tard sera de nouveau une nouveauté.
        _seen.RemoveWhere(id => !open.Contains(id));
        foreach (string id in open.Where(_seen.Add).ToList())
        {
            if (!IsFull)
            {
                _followed.Add(id);
            }
        }
    }

    /// <summary>Suit une quête à la place de l'autre, ou cesse de la suivre.</summary>
    public void Toggle(string id)
    {
        if (_followed.Remove(id))
        {
            return;
        }

        _followed.Clear();

        _seen.Add(id);
        _followed.Add(id);
    }

    public QuestTrackingSave Capture() => new(_followed.ToList(), _seen.OrderBy(s => s, StringComparer.Ordinal).ToList());
}
