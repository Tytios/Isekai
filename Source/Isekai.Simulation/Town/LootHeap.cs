using System;
using System.Collections.Generic;
using System.Linq;

namespace Isekai.Simulation.Town;

/// <summary>
/// Un butin posé par terre : le joueur y prend ce qu'il veut, et laisse le reste (demande de l'auteur, 30/12/2026).
/// </summary>
/// <remarks>
/// Sur des bêtes tuées, il est au héros pendant cinq minutes ; les autres aventuriers peuvent ensuite se servir pendant
/// deux, puis il n'y a plus rien. Dans une ruine, il attend que l'endroit se remplisse de nouveau. Tout se compte en temps
/// de jeu : la pause l'arrête, une nuit de sommeil non.
/// </remarks>
public sealed class LootHeap
{
    public const double HeroSeconds = 300;
    public const double OthersSeconds = 120;

    /// <summary>Jours avant qu'une ruine fouillée ait de nouveau quelque chose à donner.</summary>
    public const int RuinDays = 4;

    public string Title { get; init; } = string.Empty;

    /// <summary>Case de la ruine (« q,r ») ; vide pour un butin de combat.</summary>
    public string Ruin { get; init; } = string.Empty;

    /// <summary>Donjon où il est resté ; vide dehors.</summary>
    public string Den { get; init; } = string.Empty;

    public float X { get; init; }

    public float Y { get; init; }

    public float Z { get; init; }

    /// <summary>Moment où il a été trouvé (temps de jeu).</summary>
    public double At { get; init; }

    public int Copper { get; set; }

    public SortedDictionary<string, int> Items { get; init; } = new(StringComparer.Ordinal);

    public List<string> Weapons { get; init; } = new();

    public bool IsEmpty() => Copper <= 0 && Items.Count == 0 && Weapons.Count == 0;

    /// <summary>Ce qu'il y a à ramasser, une case par sorte.</summary>
    public int Kinds() => Items.Count + Weapons.Count + (Copper > 0 ? 1 : 0);

    /// <summary>Combien de temps il n'est encore qu'au héros. Une ruine n'est qu'à lui tant qu'elle ne s'est pas remplie.</summary>
    public double HeroLeft(double now) => Ruin.Length > 0 ? double.PositiveInfinity : Math.Max(0, At + HeroSeconds - now);

    public bool IsOpenToOthers(double now) => Ruin.Length == 0 && HeroLeft(now) <= 0 && !IsGone(now);

    public bool IsGone(double now) => IsEmpty() || (Ruin.Length == 0 && now >= At + HeroSeconds + OthersSeconds);

    public void Add(string itemId, int count)
    {
        if (count > 0)
        {
            Items[itemId] = Items.GetValueOrDefault(itemId) + count;
        }
    }

    /// <summary>Prend un objet du tas ; renvoie combien.</summary>
    public int Take(string itemId, int count = int.MaxValue)
    {
        int taken = Math.Min(count, Items.GetValueOrDefault(itemId));
        if (taken > 0 && (Items[itemId] -= taken) == 0)
        {
            Items.Remove(itemId);
        }

        return Math.Max(0, taken);
    }

    /// <summary>Verse un autre butin dans celui-ci (le gardien est tombé juste devant ce qu'il gardait).</summary>
    public void Pour(LootHeap other)
    {
        foreach ((string id, int count) in other.Items.ToList())
        {
            Add(id, count);
        }

        Weapons.AddRange(other.Weapons);
        Copper += other.Copper;
        other.Items.Clear();
        other.Weapons.Clear();
        other.Copper = 0;
    }
}

/// <summary>Une ruine déjà visitée : combien de fois, et quand pour la dernière.</summary>
public sealed record RuinRecord(int Q, int R, int Times, double At);
