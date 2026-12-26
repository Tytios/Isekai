using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Cards;

namespace Isekai.Simulation.Progression;

/// <summary>Les façons de se battre que la guilde sait nommer.</summary>
public enum AdventurerRole
{
    Warrior,
    Guardian,
    Healer,
    Mage,
    Archer,
    Rogue,
}

/// <summary>
/// La carrière du héros. Personne ne choisit sa classe : la guilde regarde les cartes qu'il joue en combat et
/// lui donne le nom qui va avec. La mémoire est glissante : changer de style change peu à peu la carte.
/// </summary>
public sealed class Career
{
    /// <summary>Points retenus : au-delà, les plus anciens s'effacent.</summary>
    public const float Memory = 160f;

    /// <summary>Cartes jouées avant que la guilde ose un avis.</summary>
    public const float FirstOpinion = 12f;

    /// <summary>Part à partir de laquelle on « tend vers » une classe : assez pour répondre à une annonce.</summary>
    public const float LeaningShare = 0.28f;

    /// <summary>Part à partir de laquelle une classe domine.</summary>
    public const float DominantShare = 0.34f;

    private readonly float[] _points = new float[Roles.Count];

    public Career(IReadOnlyDictionary<string, float>? save = null)
    {
        foreach (AdventurerRole role in Roles)
        {
            _points[(int)role] = Math.Max(0f, save?.GetValueOrDefault(role.ToString()) ?? 0f);
        }
    }

    public static IReadOnlyList<AdventurerRole> Roles { get; } = Enum.GetValues<AdventurerRole>();

    public float Total => _points.Sum();

    /// <summary>La guilde a-t-elle assez vu le héros se battre ?</summary>
    public bool IsKnown => Total >= FirstOpinion;

    /// <summary>Classe portée sur la carte d'aventurier ; <c>null</c> : inconnu, ou touche-à-tout.</summary>
    public AdventurerRole? Dominant
    {
        get
        {
            if (!IsKnown)
            {
                return null;
            }

            List<AdventurerRole> ranking = Roles.OrderByDescending(Share).ToList();
            return Share(ranking[0]) >= DominantShare && Share(ranking[0]) - Share(ranking[1]) > 0.04f ? ranking[0] : null;
        }
    }

    /// <summary>Titre inscrit sur la carte.</summary>
    public string Title => !IsKnown ? "Non classé" : Dominant is { } role ? Name(role) : "Polyvalent";

    /// <summary>Part de cette façon de se battre, de 0 à 1.</summary>
    public float Share(AdventurerRole role) => Total <= 0f ? 0f : _points[(int)role] / Total;

    /// <summary>Le héros peut-il se présenter comme tel à un groupe ?</summary>
    public bool LeansTo(AdventurerRole role) => IsKnown && Share(role) >= LeaningShare;

    /// <summary>Une carte vient d'être jouée en combat.</summary>
    public void Record(string family, CardDefinition card)
    {
        foreach ((AdventurerRole role, float weight) in WeightsOf(family, card))
        {
            _points[(int)role] += weight;
        }

        float excess = Total / Memory;
        if (excess > 1f)
        {
            for (int i = 0; i < _points.Length; i++)
            {
                _points[i] /= excess;
            }
        }
    }

    /// <summary>Ce que jouer cette carte dit de celui qui la joue.</summary>
    public static IReadOnlyList<(AdventurerRole Role, float Weight)> WeightsOf(string family, CardDefinition card)
    {
        if (card.Effects.OfType<HealEffect>().Any())
        {
            return new[] { (AdventurerRole.Healer, 1f) };
        }

        bool guards = card.Kind == CardKind.Skill;
        var weights = new List<(AdventurerRole, float)>();
        string[] families = family.Split('+', StringSplitOptions.RemoveEmptyEntries);
        foreach (string one in families)
        {
            float part = 1f / families.Length;
            switch (one)
            {
                case "shield":
                    weights.Add((AdventurerRole.Guardian, part));
                    break;
                case "bow":
                    weights.Add((AdventurerRole.Archer, part));
                    break;
                case "dagger":
                    weights.Add((AdventurerRole.Rogue, part));
                    break;
                case "magic" when guards:
                    weights.Add((AdventurerRole.Mage, part * 0.7f));
                    weights.Add((AdventurerRole.Guardian, part * 0.3f));
                    break;
                case "magic":
                    weights.Add((AdventurerRole.Mage, part));
                    break;
                case "sword" or "axe" or "staff" or "lance" when guards:
                    weights.Add((AdventurerRole.Guardian, part * 0.6f));
                    weights.Add((AdventurerRole.Warrior, part * 0.4f));
                    break;
                case "sword" or "axe" or "staff" or "lance":
                    weights.Add((AdventurerRole.Warrior, part));
                    break;
            }
        }

        return weights;
    }

    public static string Name(AdventurerRole role) => role switch
    {
        AdventurerRole.Warrior => "Guerrier",
        AdventurerRole.Guardian => "Gardien",
        AdventurerRole.Healer => "Soigneur",
        AdventurerRole.Mage => "Mage",
        AdventurerRole.Archer => "Archer",
        _ => "Rôdeur",
    };

    public Dictionary<string, float> Capture() => Roles.Where(r => _points[(int)r] > 0f).ToDictionary(r => r.ToString(), r => MathF.Round(_points[(int)r], 2));
}
