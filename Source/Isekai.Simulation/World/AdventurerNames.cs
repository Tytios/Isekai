using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Common;

namespace Isekai.Simulation.World;

/// <summary>Noms des groupes et des aventuriers formés en cours de partie.</summary>
public static class AdventurerNames
{
    private static readonly string[] Companies = { "Compagnie", "Lames", "Gardiens", "Veilleurs", "Frères d'armes", "Chasseurs" };
    private static readonly string[] Places = { "du Gué", "de l'Aube", "d'Argent", "du Vieux Chêne", "de la Croisée", "des Falaises", "du Loup Gris", "de Pierrefeu" };
    private static readonly string[] FirstNames = { "Aldric", "Maëlle", "Joran", "Sélène", "Bastien", "Isolde", "Gauvin", "Nora", "Tibalt", "Ysé", "Corentin", "Léane", "Hugues", "Mira", "Edwin", "Anouk" };

    /// <summary>Nom d'une nouvelle compagnie, différent des noms déjà pris si possible.</summary>
    public static string Company(IRandom random, IReadOnlyCollection<string> taken)
    {
        for (int attempt = 0; attempt < 20; attempt++)
        {
            string name = $"{Companies[random.Next(0, Companies.Length)]} {Places[random.Next(0, Places.Length)]}";
            if (!taken.Contains(name))
            {
                return name;
            }
        }

        return $"Compagnie n° {taken.Count + 1}";
    }

    /// <summary>Prénom d'une nouvelle recrue, suivi de son métier (« Gauvin le Rôdeur »).</summary>
    public static string Recruit(IRandom random, string trade, IReadOnlyCollection<string> taken)
    {
        for (int attempt = 0; attempt < 20; attempt++)
        {
            string name = $"{FirstNames[random.Next(0, FirstNames.Length)]} {trade}";
            if (!taken.Contains(name))
            {
                return name;
            }
        }

        return $"{FirstNames[random.Next(0, FirstNames.Length)]} {trade} {taken.Count + 1}";
    }
}
