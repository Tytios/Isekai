using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Presentation.World;
using Isekai.Simulation.Town;

namespace Isekai.Presentation.Town;

/// <summary>Une tablée qu'on peut aborder.</summary>
/// <param name="Table">Numéro de la table.</param>
/// <param name="Size">Combien ils sont.</param>
/// <param name="Local">Des gens du pays (sinon, des voyageurs et des aventuriers).</param>
/// <param name="At">Milieu de la table.</param>
/// <param name="Speaker">Celui qui répond.</param>
public sealed record TableParty(int Table, int Size, bool Local, Vector3 At, UnitView Speaker);

/// <summary>Ce que le héros peut faire avec les clients : offrir à boire, s'asseoir pour jouer, se mêler d'une bagarre.</summary>
public partial class HallCrowd
{
    /// <summary>Les tablées d'humeur à parler. Pendant une bagarre, personne n'écoute.</summary>
    public IReadOnlyList<TableParty> Parties => _fight is not null
        ? Array.Empty<TableParty>()
        : _patrons.Where(p => p.Kind == SeatKind.Table && !p.Sombre).GroupBy(p => p.TableIndex)
            .Where(t => t.All(p => p.Seated && !p.Going) && t.Any(p => p.Posture != "Sit_Doze"))
            .Select(t => new TableParty(t.Key, t.Count(), t.First().Local, t.First().Table, t.First(p => p.Posture != "Sit_Doze").View))
            .ToList();

    /// <summary>Le héros régale cette table : une chope pour chacun, et l'on trinque.</summary>
    public void Treat(int table)
    {
        foreach (Patron patron in _patrons.Where(p => p.TableIndex == table && p.Seated && !p.Going).ToList())
        {
            if (MugOf(patron) is null)
            {
                PutDish(patron.TableIndex, patron.Index, Dish.Mug);
            }

            Later(0.3 + (patron.Index * 0.12), () => Act(patron, patron.Posture == "Sit_Doze" ? TalkMove.Nod : TalkMove.Cheers, null));
        }
    }

    // ───────────────────────────── Bagarre ─────────────────────────────

    /// <summary>La bagarre attend que le héros se décide.</summary>
    public bool Held { get; set; }

    /// <summary>Le tenancier vient de séparer les deux hommes : qui a eu le dessus (−1 : personne).</summary>
    public event Action<int>? FightOver;

    /// <summary>Peut-on encore s'en mêler ? Une fois debout, et avant que le tenancier n'arrive.</summary>
    public bool CanStepIn => _fight is { } fight && fight.Next > IndexOf(fight, BrawlMove.StandUp) && fight.Next <= IndexOf(fight, BrawlMove.Part);

    /// <summary>Aucun vrai coup n'a encore été donné : on prend les paris.</summary>
    public bool CanBet => CanStepIn && _fight!.Beats.Take(_fight.Next).All(b => b.Move is not (BrawlMove.Punch or BrawlMove.Kick));

    public Vector3 FightAt => _fight?.Middle ?? Vector3.Zero;

    private static int IndexOf(Fight fight, BrawlMove move) => fight.Beats.ToList().FindIndex(b => b.Move == move);

    /// <summary>Quelqu'un les sépare : on passe tout de suite aux excuses et à la tournée.</summary>
    public void BreakUp()
    {
        if (_fight is not { } fight)
        {
            return;
        }

        int part = IndexOf(fight, BrawlMove.Part);
        fight.Next = Math.Max(fight.Next, part);
        fight.StartedAt = _talkTime - fight.Beats[part].At;
    }
}
