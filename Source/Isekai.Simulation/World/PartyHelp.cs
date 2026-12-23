using System;
using System.Collections.Generic;
using System.Linq;

namespace Isekai.Simulation.World;

/// <summary>Caractère d'un groupe d'aventuriers : ce qui le décide à prêter main-forte.</summary>
public enum PartyTemper
{
    /// <summary>Vient quand l'autre est en danger, sans rien demander.</summary>
    Generous,

    /// <summary>Vient quand la victoire lui paraît sûre, et garde une part du butin.</summary>
    Opportunist,

    /// <summary>Reste à l'écart, sauf pour quelqu'un qu'il apprécie.</summary>
    Reserved,
}

/// <summary>Ce qu'un groupe voit du combat qui se prépare.</summary>
/// <param name="Risk">Danger pour le héros : 1 = forces égales, 2 = ennemis deux fois plus forts.</param>
/// <param name="Mood">Humeur du groupe envers le héros, de -100 à 100.</param>
/// <param name="Health">Santé du groupe, de 0 à 1.</param>
/// <param name="Strength">Force du groupe, dans la même mesure que <paramref name="Risk"/>.</param>
public readonly record struct HelpSituation(float Risk, int Mood, float Health, float Strength);

/// <summary>
/// Aide des groupes voisins (§10) : pendant la préparation d'un combat, un groupe proche peut
/// proposer de se joindre au héros. Cela dépend du danger, de son caractère et de son humeur.
/// </summary>
public static class PartyHelp
{
    /// <summary>En dessous, le combat est sans danger : personne ne se dérange.</summary>
    public const float RiskyFrom = 0.8f;

    /// <summary>Un groupe plus blessé que cela ne se bat pas pour les autres.</summary>
    public const float MinHealth = 0.5f;

    public const int MoodLimit = 100;

    /// <summary>Avoir gagné un combat ensemble.</summary>
    public const int WonTogether = 20;

    /// <summary>Le héros est venu dans LEUR combat.</summary>
    public const int HeroCameToHelp = 30;

    /// <summary>L'un des leurs est tombé à ses côtés.</summary>
    public const int LostSomeone = -25;

    /// <summary>Force d'un combattant : ses PV et son niveau.</summary>
    public static float Power(int level, int hp) => Math.Max(0, hp) * (1f + (0.15f * Math.Max(0, level - 1)));

    /// <summary>Danger d'un combat pour le héros et ceux qui sont déjà avec lui.</summary>
    public static float Risk(IEnumerable<(int Level, int Hp)> side, IEnumerable<(int Level, int Hp)> foes)
        => foes.Sum(f => Power(f.Level, f.Hp)) / Math.Max(1f, side.Sum(s => Power(s.Level, s.Hp)));

    /// <summary>Chance, sur 100, que le groupe propose son aide.</summary>
    public static int Chance(PartyTemper temper, HelpSituation at)
    {
        if (at.Health < MinHealth || at.Risk < RiskyFrom)
        {
            return 0;
        }

        // Au-delà du risque minimal, l'urgence compte : 0 à 40 points quand l'ennemi est deux fois plus fort.
        float urgency = Math.Clamp((at.Risk - RiskyFrom) / 1.2f, 0f, 1f) * 40f;
        float chance = temper switch
        {
            PartyTemper.Generous => 55f + urgency + (at.Mood * 0.3f),
            // L'opportuniste compte les forces : il ne vient pas mourir pour un inconnu.
            PartyTemper.Opportunist => at.Risk > 0.9f + at.Strength ? 5f + (at.Mood * 0.2f) : 60f + (at.Mood * 0.2f),
            _ => at.Mood < 20 ? 5f + (at.Mood * 0.1f) : 20f + urgency + (at.Mood * 0.4f),
        };
        return (int)Math.Clamp(chance, 0f, 95f);
    }

    /// <summary>Nouvelle humeur après un événement, dans les bornes.</summary>
    public static int Shift(int mood, int change) => Math.Clamp(mood + change, -MoodLimit, MoodLimit);

    /// <summary>Un jour passe : l'humeur revient peu à peu vers la neutralité.</summary>
    public static int Settle(int mood, int days) => mood - (Math.Sign(mood) * Math.Min(Math.Abs(mood), Math.Max(0, days) * 4));

    /// <summary>Part du butin que garde un opportuniste : la moitié, arrondie en faveur du héros.</summary>
    public static int LootShare(int count) => Math.Max(0, count) / 2;

    public static string Describe(PartyTemper temper) => temper switch
    {
        PartyTemper.Generous => "serviables",
        PartyTemper.Opportunist => "opportunistes",
        _ => "réservés",
    };

    public static string DescribeMood(int mood) => mood switch
    {
        >= 50 => "ils te tiennent en haute estime",
        >= 15 => "ils t'apprécient",
        > -15 => "ils ne savent pas encore quoi penser de toi",
        > -50 => "ils se méfient de toi",
        _ => "ils t'en veulent",
    };
}
