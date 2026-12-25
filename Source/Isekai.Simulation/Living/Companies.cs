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

    private readonly List<CompanyState> _all;
    private readonly List<string> _fallen = new();

    public Companies(IEnumerable<CompanyState>? saved = null)
    {
        _all = saved?.ToList() ?? new List<CompanyState>();
    }

    /// <summary>Toutes les compagnies, vivantes ou tombées.</summary>
    public IReadOnlyList<CompanyState> All => _all;

    /// <summary>Points d'expérience pour passer du rang suivant : plus haut, plus long.</summary>
    public static int Threshold(AdventurerRank rank) => 3 + (2 * (int)rank);

    /// <summary>Recrute des compagnies de rang F jusqu'à en avoir assez vivantes.</summary>
    public void Recruit(IRandom random, int wanted = Wanted)
    {
        int alive = _all.Count(c => c.Alive);
        while (alive < wanted)
        {
            string name = AdventurerNames.Company(random, _all.Select(c => c.Name).ToList());
            _all.Add(new CompanyState($"co{_all.Count}", name, AdventurerRank.F, 0, 2 + random.Next(0, 3), true));
            alive++;
        }
    }

    /// <summary>
    /// Le héros a combattu à côté de cette compagnie et a gagné : sa réputation monte, plus fort si la compagnie
    /// était en difficulté (<paramref name="inDanger"/>). Rien ne se passe si la compagnie n'existe plus.
    /// </summary>
    public void Befriend(string companyId, bool inDanger)
    {
        int index = _all.FindIndex(c => c.Id == companyId);
        if (index >= 0)
        {
            _all[index] = _all[index] with { Reputation = Math.Min(100, _all[index].Reputation + (inDanger ? 8 : 4)) };
        }
    }

    /// <summary>
    /// Un groupe visible sur la carte devient une compagnie du monde, sous le même nom. Sans effet si elle existe déjà,
    /// par exemple après une sauvegarde.
    /// </summary>
    public void Adopt(string name, int size)
    {
        if (_all.Any(c => c.Name == name))
        {
            return;
        }

        _all.Add(new CompanyState($"party:{name}", name, AdventurerRank.F, 0, Math.Max(1, size), true));
    }

    /// <summary>Le groupe visible a péri sur la carte : sa compagnie tombe aussi. Retourne faux s'il n'y en avait pas.</summary>
    public bool Perish(string name)
    {
        int index = _all.FindIndex(c => c.Name == name && c.Alive);
        if (index < 0)
        {
            return false;
        }

        _all[index] = _all[index] with { Alive = false };
        return true;
    }

    /// <summary>Les compagnies tombées depuis le dernier appel, pour que la carte retire les groupes visibles.</summary>
    public IReadOnlyList<string> TakeFallen()
    {
        List<string> fallen = _fallen.ToList();
        _fallen.Clear();
        return fallen;
    }

    /// <summary>Une compagnie vivante au hasard, ou <c>null</c> s'il n'y en a plus.</summary>
    public CompanyState? Pick(IRandom random)
    {
        List<CompanyState> alive = _all.Where(c => c.Alive).ToList();
        return alive.Count == 0 ? null : alive[random.Next(0, alive.Count)];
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
        int index = _all.FindIndex(c => c.Id == company.Id);
        if (index < 0)
        {
            return new Engagement(Declined: false, Won: fight.Won, Died: false, PromotedTo: null, Odds: odds);
        }

        CompanyState now = _all[index];
        if (!fight.Won)
        {
            // Une défaite coûte des membres ; une déroute totale fait disparaître la compagnie.
            bool died = fight.Survivors == 0;
            _all[index] = now with { Size = Math.Max(1, fight.Survivors), Alive = !died };
            if (died)
            {
                _fallen.Add(now.Name);
            }

            return new Engagement(Declined: false, Won: false, Died: died, PromotedTo: null, Odds: odds);
        }

        int experience = now.Experience + 2 + foes.Count;
        AdventurerRank? promoted = null;
        if (now.Rank < AdventurerRank.S && experience >= Threshold(now.Rank))
        {
            promoted = now.Rank + 1;
            experience = 0;
        }

        _all[index] = now with { Experience = experience, Rank = promoted ?? now.Rank };
        return new Engagement(Declined: false, Won: true, Died: false, PromotedTo: promoted, Odds: odds);
    }
}
