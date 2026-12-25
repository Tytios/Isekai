using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Common;
using Isekai.Simulation.Town;

namespace Isekai.Simulation.Living;

/// <summary>
/// Un combat simulé des groupes d'aventuriers (demande de l'auteur du 25/12/2026) : ce qui décide si une annonce
/// est réussie n'est plus un dé pondéré par le rang, mais une petite mêlée où comptent le niveau, l'équipement et
/// le nombre. Un groupe ne tente pas tout : il refuse ce qui le tuerait, et prend parfois plus fort, contre une
/// meilleure récompense.
/// </summary>
/// <remarks>
/// <para>
/// Le monde ne suit pas chaque aventurier : chaque groupe est tiré à la demande, de la même graine que le reste
/// (<see cref="Draw"/>), donc identique sur toutes les machines et après une sauvegarde. C'est une simplification
/// assumée : le héros, lui, combat pour de vrai.
/// </para>
/// </remarks>
public static class CrewBattle
{
    /// <summary>Un membre d'un groupe, ou un ennemi.</summary>
    /// <param name="Level">Niveau : fait les dégâts et la vie.</param>
    /// <param name="Gear">Équipement, en points : fait surtout encaisser.</param>
    public readonly record struct Fighter(int Level, int Gear)
    {
        /// <summary>Points de vie.</summary>
        public int Hp => 8 + (4 * Level) + Gear;

        /// <summary>Dégâts d'un coup qui touche.</summary>
        public int Attack => 2 + Level + (Gear / 3);
    }

    /// <summary>Plafond de rounds : au-delà, personne n'a gagné et le groupe est considéré vaincu.</summary>
    public const int MaxRounds = 30;

    /// <summary>Chance qu'un coup porte, sur 100.</summary>
    public const int HitChance = 70;

    /// <summary>Un groupe typique de ce rang : niveau et équipement qui montent avec le rang, avec un peu de hasard.</summary>
    public static IReadOnlyList<Fighter> CrewOf(AdventurerRank rank, int size, IRandom random)
    {
        int r = (int)rank;
        var crew = new List<Fighter>();
        for (int i = 0; i < Math.Max(1, size); i++)
        {
            crew.Add(new Fighter(Level: 1 + (2 * r) + random.Next(0, 3), Gear: (3 * r) + random.Next(0, 4)));
        }

        return crew;
    }

    /// <summary>Les ennemis d'une annonce : plus nombreux et plus forts avec son rang, un peu plus pour les repaires.</summary>
    public static IReadOnlyList<Fighter> FoesOf(AdventurerRank rank, int count, int extraLevel, IRandom random)
    {
        int r = (int)rank;
        var foes = new List<Fighter>();
        for (int i = 0; i < Math.Clamp(count, 1, 6); i++)
        {
            foes.Add(new Fighter(Level: 2 + (2 * r) + extraLevel + random.Next(0, 2), Gear: (2 * r) + random.Next(0, 3)));
        }

        return foes;
    }

    /// <summary>
    /// Une mêlée : à chaque round, chaque survivant frappe un ennemi au hasard. Le groupe gagne s'il ne reste que des
    /// ennemis morts. Retourne aussi le nombre de survivants du groupe, pour savoir s'il en reste un pour revenir.
    /// </summary>
    public static Outcome Fight(IReadOnlyList<Fighter> crew, IReadOnlyList<Fighter> foes, IRandom random)
    {
        int[] crewHp = crew.Select(f => f.Hp).ToArray();
        int[] foeHp = foes.Select(f => f.Hp).ToArray();
        for (int round = 0; round < MaxRounds; round++)
        {
            Strike(crew, crewHp, foes, foeHp, random);
            if (foeHp.All(h => h <= 0))
            {
                return new Outcome(Won: true, Survivors: crewHp.Count(h => h > 0));
            }

            Strike(foes, foeHp, crew, crewHp, random);
            if (crewHp.All(h => h <= 0))
            {
                return new Outcome(Won: false, Survivors: 0);
            }
        }

        return new Outcome(Won: false, Survivors: crewHp.Count(h => h > 0));
    }

    /// <summary>Chance de réussite estimée (sur 100) : c'est ce qu'un groupe regarde avant de prendre une annonce.</summary>
    public static int Odds(IReadOnlyList<Fighter> crew, IReadOnlyList<Fighter> foes, IRandom random, int samples = 24)
    {
        int wins = 0;
        for (int i = 0; i < samples; i++)
        {
            wins += Fight(crew, foes, random).Won ? 1 : 0;
        }

        return wins * 100 / samples;
    }

    /// <summary>
    /// Un groupe prend l'annonce si elle est raisonnable : sûre au-delà de 35 %, parfois tentée de 20 à 35 %, jamais en
    /// dessous. Plus c'est risqué, moins on le tente.
    /// </summary>
    public static bool Accepts(int odds, IRandom random)
    {
        if (odds >= 35)
        {
            return true;
        }

        return odds >= 20 && random.Next(0, 100) < 25;
    }

    /// <summary>
    /// La récompense suit le risque : une annonce sûre paie le prix du tableau, une annonce risquée paie jusqu'à
    /// <c>1 + 0,5</c> fois plus, parce que personne ne la prend pour rien.
    /// </summary>
    /// <param name="odds">Chance de réussite estimée, sur 100.</param>
    public static double Reward(int odds) => 1.0 + (0.5 * (50 - Math.Clamp(odds, 0, 50)) / 50.0);

    /// <summary>Résultat d'une mêlée.</summary>
    /// <param name="Won">Le groupe a tout vaincu.</param>
    /// <param name="Survivors">Membres encore debout à la fin.</param>
    public readonly record struct Outcome(bool Won, int Survivors);

    private static void Strike(IReadOnlyList<Fighter> attackers, int[] attackerHp, IReadOnlyList<Fighter> targets, int[] targetHp, IRandom random)
    {
        for (int i = 0; i < attackers.Count; i++)
        {
            if (attackerHp[i] <= 0)
            {
                continue;
            }

            int[] alive = Enumerable.Range(0, targets.Count).Where(t => targetHp[t] > 0).ToArray();
            if (alive.Length == 0)
            {
                return;
            }

            if (random.Next(0, 100) < HitChance)
            {
                int target = alive[random.Next(0, alive.Length)];
                targetHp[target] -= Math.Max(1, attackers[i].Attack + random.Next(-2, 3));
            }
        }
    }
}
