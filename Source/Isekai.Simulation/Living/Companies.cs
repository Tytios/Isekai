using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Common;
using Isekai.Simulation.Town;
using Isekai.Simulation.World;

namespace Isekai.Simulation.Living;

/// <summary>Une compagnie d'aventuriers qui vit dans le monde, sans le héros (demande de l'auteur du 25/12/2026).</summary>
/// <param name="Id">Identifiant stable, pour la sauvegarde.</param>
/// <param name="Name">Son nom.</param>
/// <param name="Rank">Rang de la guilde.</param>
/// <param name="Experience">Points vers le rang suivant.</param>
/// <param name="Size">Membres encore debout.</param>
/// <param name="Alive">Faux quand la compagnie est tombée.</param>
/// <param name="Reputation">Ce que le héros a gagné à leurs côtés (il peut être négatif).</param>
public sealed record CompanyState(string Id, string Name, AdventurerRank Rank, int Experience, int Size, bool Alive, int Reputation = 0)
{
    /// <summary>Affiliation qui découle de la réputation : une compagnie qu'on a aidée n'est plus une inconnue.</summary>
    public Affiliation Bond => Reputation switch
    {
        >= 30 => Affiliation.Allied,
        >= 10 => Affiliation.Known,
        <= -10 => Affiliation.Rival,
        _ => Affiliation.Neutral,
    };
}

/// <summary>Le lien entre le héros et une compagnie (il ne liste pas toutes les compagnies, seulement celles rencontrées).</summary>
public enum Affiliation
{
    /// <summary>Un nom croisé, rien de plus.</summary>
    Neutral,

    /// <summary>On a déjà combattu à côté d'eux, et ils s'en souviennent.</summary>
    Known,

    /// <summary>Ils comptent sur nous ; ils nous appellent en premier.</summary>
    Allied,

    /// <summary>On les a laissés tomber, ou on leur a pris une annonce.</summary>
    Rival,
}

/// <summary>Ce qu'une compagnie a fait d'une annonce qu'elle a prise.</summary>
/// <param name="Declined">Elle a jugé le risque trop grand et n'est pas partie.</param>
/// <param name="Won">Elle a réussi.</param>
/// <param name="Died">Elle est tombée là-bas.</param>
/// <param name="PromotedTo">Nouveau rang, si elle en a gagné un.</param>
/// <param name="Odds">Chance de réussite estimée, sur 100, avant le départ.</param>
public readonly record struct Engagement(bool Declined, bool Won, bool Died, AdventurerRank? PromotedTo, int Odds);

/// <summary>
/// Les compagnies du monde : elles recrutent au bas de l'échelle, gagnent de l'expérience, montent de rang, et
/// meurent quand elles prennent trop de risques. Le monde en garde toujours assez en vie.
/// </summary>
public sealed class Companies
{
    /// <summary>Compagnies vivantes que le monde entretient.</summary>
    public const int Wanted = 10;

    /// <summary>Membres d'une compagnie au complet.</summary>
    public const int FullSize = 4;

    /// <summary>Un nouveau monde a déjà son histoire : beaucoup de débutants, quelques noms connus.</summary>
    private static readonly AdventurerRank[] FirstRanks =
    {
        AdventurerRank.F, AdventurerRank.F, AdventurerRank.F, AdventurerRank.E, AdventurerRank.E,
        AdventurerRank.E, AdventurerRank.D, AdventurerRank.D, AdventurerRank.C, AdventurerRank.B,
    };

    private readonly List<CompanyState> _all;

    public Companies(IEnumerable<CompanyState>? saved = null)
    {
        _all = saved?.ToList() ?? new List<CompanyState>();
    }

    public IReadOnlyList<CompanyState> All => _all;

    /// <summary>Points d'expérience pour passer au rang suivant : chaque rang est nettement plus long que le précédent.</summary>
    public static int Threshold(AdventurerRank rank) => 12 * (1 << (int)rank);

    /// <summary>Les premières compagnies d'un monde neuf. Sans effet sur une partie chargée.</summary>
    public void Found(IRandom random)
    {
        if (_all.Count == 0)
        {
            Array.ForEach(FirstRanks, rank => Enlist(rank, random));
        }
    }

    /// <summary>
    /// Un quart de journée : les compagnies diminuées retrouvent du monde, et des débutants prennent la place de celles
    /// qui ne sont pas revenues.
    /// </summary>
    public void Rest(IRandom random)
    {
        for (int i = 0; i < _all.Count; i++)
        {
            if (_all[i] is { Alive: true, Size: < 3 } && random.Next(0, 100) < 15)
            {
                _all[i] = _all[i] with { Size = _all[i].Size + 1 };
            }
        }

        // On oublie les morts, sauf ceux que le héros a connus.
        _all.RemoveAll(c => !c.Alive && c.Reputation == 0);
        if (_all.Count(c => c.Alive) < Wanted && random.Next(0, 100) < 12)
        {
            Enlist(AdventurerRank.F, random);
        }
    }

    private void Enlist(AdventurerRank rank, IRandom random)
    {
        string name = AdventurerNames.Company(random, _all.Select(c => c.Name).ToList());
        int number = _all.Select(c => c.Id.StartsWith("co", StringComparison.Ordinal) && int.TryParse(c.Id[2..], out int n) ? n + 1 : 0).DefaultIfEmpty(0).Max();
        _all.Add(new CompanyState($"co{number}", name, rank, 0, random.Next(2, FullSize + 1), true));
    }

    /// <summary>
    /// Un groupe visible sur la carte devient une compagnie du monde, sous le même nom. Sans effet si elle existe déjà,
    /// par exemple après une sauvegarde.
    /// </summary>
    public void Adopt(string name, int size)
    {
        if (_all.All(c => c.Name != name))
        {
            _all.Add(new CompanyState($"party:{name}", name, AdventurerRank.F, 0, Math.Max(1, size), true));
        }
    }

    /// <summary>
    /// Le héros a gagné un combat à côté de cette compagnie : sa réputation monte, davantage s'il est venu dans le leur
    /// (<paramref name="cameToHelp"/>).
    /// </summary>
    public void Befriend(string name, bool cameToHelp)
        => Change(name, c => c with { Reputation = Math.Min(100, c.Reputation + (cameToHelp ? 8 : 4)) });

    /// <summary>Le groupe visible a péri sur la carte : sa compagnie tombe aussi.</summary>
    public void Perish(string name) => Change(name, c => c with { Alive = false });

    /// <summary>Le groupe visible a gagné un vrai combat sur la carte. Renvoie son nouveau rang, s'il en gagne un.</summary>
    public AdventurerRank? Triumph(string name, int foes)
    {
        AdventurerRank? promoted = null;
        Change(name, c => Learn(c, foes, out promoted));
        return promoted;
    }

    private void Change(string name, Func<CompanyState, CompanyState> change)
    {
        int index = _all.FindIndex(c => c.Name == name && c.Alive);
        if (index >= 0)
        {
            _all[index] = change(_all[index]);
        }
    }

    private static CompanyState Learn(CompanyState company, int foes, out AdventurerRank? promoted)
    {
        int experience = company.Experience + 2 + foes;
        promoted = company.Rank < AdventurerRank.S && experience >= Threshold(company.Rank) ? company.Rank + 1 : null;
        return company with { Experience = promoted is null ? experience : 0, Rank = promoted ?? company.Rank };
    }

    /// <summary>
    /// Qui prendrait cette annonce ? Une compagnie du bon rang, ou d'un rang en dessous si elle voit grand. Les plus
    /// fortes laissent les petites annonces aux débutants, sauf s'il n'y a personne d'autre.
    /// </summary>
    /// <param name="wanted">Rang de l'annonce.</param>
    /// <param name="onMap">Groupes visibles sur la carte : ils s'y battent pour de vrai, le calcul n'y touche pas.</param>
    /// <param name="random">Hasard à graine.</param>
    public CompanyState? Pick(AdventurerRank wanted, Func<string, bool> onMap, IRandom random)
    {
        List<CompanyState> able = _all.Where(c => c.Alive && c.Rank >= wanted - 1 && !onMap(c.Name)).ToList();
        if (able.Count == 0)
        {
            return null;
        }

        int closest = Math.Max(1, able.Min(c => c.Rank - wanted));
        List<CompanyState> fit = able.Where(c => c.Rank - wanted <= closest).ToList();
        return fit[random.Next(0, fit.Count)];
    }

    /// <summary>
    /// Une compagnie affronte une annonce. Elle regarde d'abord ses chances : si elle refuse, rien ne change. Sinon
    /// elle se bat, puis gagne de l'expérience, monte de rang, ou perd des membres, voire toute la compagnie.
    /// </summary>
    public Engagement Engage(CompanyState company, IReadOnlyList<CrewBattle.Fighter> foes, IRandom random)
    {
        IReadOnlyList<CrewBattle.Fighter> crew = CrewBattle.CrewOf(company.Rank, company.Size, random);
        int odds = CrewBattle.Odds(crew, foes, random);
        if (!CrewBattle.Accepts(odds, random))
        {
            return new Engagement(Declined: true, Won: false, Died: false, PromotedTo: null, Odds: odds);
        }

        CrewBattle.Outcome fight = CrewBattle.Fight(crew, foes, random);
        AdventurerRank? promoted = null;
        Change(company.Name, c => fight.Won
            ? Learn(c, foes.Count, out promoted) with { Size = Math.Max(1, fight.Survivors) }
            : c with { Size = Math.Max(1, fight.Survivors), Alive = fight.Survivors > 0 });
        return new Engagement(Declined: false, fight.Won, Died: fight.Survivors == 0, promoted, odds);
    }
}
