using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Living;
using Isekai.Simulation.Saves;
using Isekai.Simulation.Town;

namespace Isekai.Simulation.World;

/// <summary>
/// Le temps qui passe pendant l'absence du joueur (§12, validé par l'auteur le 24/12/2026) : le monde a vécu
/// quelques jours, le héros non. Rien de ce qui est à lui ne s'use ni ne se perd entre-temps.
/// </summary>
public static class WorldCatchUp
{
    /// <summary>
    /// Heures réelles pour un jour du monde. Assez lent pour qu'une pause ne change rien, et pour que quitter le
    /// jeu ne soit pas un moyen de regarnir les étals : dormir à l'auberge va bien plus vite.
    /// </summary>
    public const double RealHoursPerDay = 8;

    /// <summary>Au-delà, le joueur ne reconnaîtrait plus le pays qu'il a quitté.</summary>
    public const int MaxDays = 3;

    /// <summary>
    /// Jours du monde passés entre la sauvegarde et maintenant (0 si l'horloge recule ou si la sauvegarde n'a
    /// pas de date). Des jours entiers : on revient à l'heure où l'on est parti, jamais en pleine nuit par surprise.
    /// </summary>
    public static int Days(DateTime savedAtUtc, DateTime nowUtc)
        => savedAtUtc == default || nowUtc <= savedAtUtc ? 0 : (int)Math.Min(MaxDays, Math.Floor((nowUtc - savedAtUtc).TotalHours / RealHoursPerDay));

    /// <summary>La sauvegarde, ces jours plus tard : l'horloge avance, et ce qui attend le héros avance avec elle.</summary>
    public static SaveGame Skip(SaveGame save, int days)
    {
        if (days <= 0)
        {
            return save;
        }

        double shift = days * DayClock.DayLengthSeconds;
        HashSet<string> held = save.Guild.Active.Select(q => q.Id).ToHashSet();
        return save with
        {
            Hero = save.Hero with
            {
                Meal = save.Hero.Meal is { } meal ? meal with { Until = meal.Until + shift } : null,
                Hands = save.Hero.Hands is { } hands ? hands with { SootAt = hands.SootAt + shift, BandageUntil = hands.BandageUntil + shift } : null,
            },
            World = save.World with
            {
                PlaySeconds = save.World.PlaySeconds + shift,
                Carcasses = save.World.Carcasses.Select(c => c with { At = c.At + shift }).ToList(),
                Living = save.World.Living is { } living ? living with { Journeys = living.Journeys.Select(j => held.Contains(j.EscortId) ? Later(j, shift) : j).ToList() } : null,
            },
        };
    }

    /// <summary>Le marchand à qui le héros a promis une escorte l'attend.</summary>
    private static Journey Later(Journey trip, double shift) => trip with { DepartsAt = trip.DepartsAt + shift, ArrivesAt = trip.ArrivesAt + shift };
}
