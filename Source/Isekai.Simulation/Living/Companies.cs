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
    /// <summary>Ce que le héros et elle ont vécu, du plus ancien au plus récent.</summary>
    public IReadOnlyList<CompanyMemory> Memories { get; init; } = Array.Empty<CompanyMemory>();

    /// <summary>Affiliation qui découle de la réputation : une compagnie qu'on a aidée n'est plus une inconnue.</summary>
    public Affiliation Bond => Reputation switch
    {
        >= Companies.AlliedFrom => Affiliation.Allied,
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

    /// <summary>On les a abandonnés, ou trop des leurs sont morts à nos côtés.</summary>
    Rival,
}

/// <summary>Ce qui rapproche ou éloigne une compagnie du héros.</summary>
public enum CompanyDeed
{
    /// <summary>Ils sont venus dans le combat du héros, et ils ont gagné.</summary>
    FoughtTogether,

    /// <summary>Le héros est entré dans le leur, et ils ont gagné.</summary>
    CameToHelp,

    /// <summary>Le héros a pansé leurs blessés.</summary>
    Tended,

    /// <summary>L'un des leurs est mort à ses côtés.</summary>
    LostOne,

    /// <summary>Le héros est entré dans leur combat, puis il s'est enfui.</summary>
    Abandoned,

    /// <summary>Ils ont gagné un rang.</summary>
    Promoted,

    /// <summary>Ils sont tombés.</summary>
    Fell,
}

/// <summary>Un souvenir partagé.</summary>
/// <param name="Day">Jour du monde.</param>
/// <param name="Kind">Ce qui s'est passé.</param>
/// <param name="Subject">Contre qui, qui est tombé, ou quel rang (vide si cela ne se dit pas).</param>
public sealed record CompanyMemory(int Day, CompanyDeed Kind, string Subject);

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

    /// <summary>Souvenirs gardés par compagnie : au-delà, le plus ancien s'efface.</summary>
    public const int MaxMemories = 5;

    /// <summary>Réputation à partir de laquelle une compagnie devient une alliée.</summary>
    public const int AlliedFrom = 30;

    private readonly List<CompanyState> _all;

    public Companies(IEnumerable<CompanyState>? saved = null)
    {
        _all = saved?.ToList() ?? new List<CompanyState>();
    }

    public IReadOnlyList<CompanyState> All => _all;

    /// <summary>
    /// Celles qui comptent pour le héros, les plus proches d'abord, les disparues à la fin. Les neutres n'y sont pas :
    /// le joueur n'a pas à lire la liste de tout le monde.
    /// </summary>
    public IReadOnlyList<CompanyState> Bonded
        => _all.Where(c => c.Bond != Affiliation.Neutral).OrderByDescending(c => c.Alive).ThenByDescending(c => c.Reputation).ThenBy(c => c.Name, StringComparer.Ordinal).ToList();

    /// <summary>Ce que le héros a gagné, ou perdu, auprès de cette compagnie.</summary>
    public int ReputationOf(string name) => _all.LastOrDefault(c => c.Name == name)?.Reputation ?? 0;

    public Affiliation BondWith(string name) => _all.LastOrDefault(c => c.Name == name)?.Bond ?? Affiliation.Neutral;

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

        // On oublie les morts, sauf ceux qui comptaient pour le héros.
        _all.RemoveAll(c => !c.Alive && c.Bond == Affiliation.Neutral);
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

    /// <summary>Points de réputation de chaque chose vécue. Abandonner les gens coûte plus que les aider ne rapporte.</summary>
    public static int Weight(CompanyDeed deed) => deed switch
    {
        CompanyDeed.CameToHelp => 8,
        CompanyDeed.FoughtTogether => 4,
        CompanyDeed.Tended => 3,
        CompanyDeed.LostOne => -6,
        CompanyDeed.Abandoned => -12,
        _ => 0,
    };

    /// <summary>Le héros et cette compagnie ont vécu quelque chose : la réputation bouge, et on s'en souvient.</summary>
    /// <param name="name">La compagnie.</param>
    /// <param name="deed">Ce qui s'est passé.</param>
    /// <param name="day">Jour du monde.</param>
    /// <param name="subject">Contre qui, ou qui est tombé.</param>
    public void Live(string name, CompanyDeed deed, int day, string subject = "")
        => Change(name, c => Remember(c with { Reputation = Math.Clamp(c.Reputation + Weight(deed), -100, 100) }, new CompanyMemory(day, deed, subject)));

    /// <summary>Le groupe visible a péri sur la carte : sa compagnie tombe aussi.</summary>
    public void Perish(string name, int day) => Change(name, c => Fall(c, day));

    /// <summary>Membres encore debout du groupe visible : sa compagnie suit.</summary>
    public void Count(string name, int size) => Change(name, c => c with { Size = Math.Max(1, size) });

    /// <summary>Le groupe visible a gagné un vrai combat sur la carte. Renvoie son nouveau rang, s'il en gagne un.</summary>
    public AdventurerRank? Triumph(string name, int foes, int day)
    {
        AdventurerRank? promoted = null;
        Change(name, c => Learn(c, foes, day, out promoted));
        return promoted;
    }

    private static CompanyState Remember(CompanyState company, CompanyMemory memory)
        => company with { Memories = company.Memories.Append(memory).TakeLast(MaxMemories).ToList() };

    /// <summary>Ce qu'une compagnie vit sans le héros ne l'intéresse que s'ils ont déjà partagé quelque chose.</summary>
    private static CompanyState Hear(CompanyState company, CompanyMemory memory)
        => company.Memories.Count > 0 ? Remember(company, memory) : company;

    private static CompanyState Fall(CompanyState company, int day)
        => Hear(company with { Alive = false }, new CompanyMemory(day, CompanyDeed.Fell, string.Empty));

    private void Change(string name, Func<CompanyState, CompanyState> change)
    {
        int index = _all.FindIndex(c => c.Name == name && c.Alive);
        if (index >= 0)
        {
            _all[index] = change(_all[index]);
        }
    }

    private static CompanyState Learn(CompanyState company, int foes, int day, out AdventurerRank? promoted)
    {
        int experience = company.Experience + 2 + foes;
        promoted = company.Rank < AdventurerRank.S && experience >= Threshold(company.Rank) ? company.Rank + 1 : null;
        return promoted is { } rank
            ? Hear(company with { Experience = 0, Rank = rank }, new CompanyMemory(day, CompanyDeed.Promoted, rank.ToString()))
            : company with { Experience = experience };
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
    public Engagement Engage(CompanyState company, IReadOnlyList<CrewBattle.Fighter> foes, IRandom random, int day)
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
            ? Learn(c, foes.Count, day, out promoted) with { Size = Math.Max(1, fight.Survivors) }
            : fight.Survivors > 0 ? c with { Size = fight.Survivors } : Fall(c, day));
        return new Engagement(Declined: false, fight.Won, Died: fight.Survivors == 0, promoted, odds);
    }
}
