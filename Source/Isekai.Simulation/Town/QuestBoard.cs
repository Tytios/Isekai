using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Common;
using Isekai.Simulation.Progression;

namespace Isekai.Simulation.Town;

/// <summary>
/// Le tableau de quêtes du hall (notes de conception §10.5) : des papiers épinglés, regarnis chaque
/// jour, que le héros et les autres aventuriers arrachent.
/// </summary>
/// <remarks>
/// Chaque papier garde son emplacement : quand on en arrache un, les autres ne bougent pas. Le
/// tableau ne sait pas ce que devient une quête : c'est la <see cref="Guild"/> qui la suit.
/// </remarks>
public sealed class QuestBoard
{
    /// <summary>Emplacements du tableau.</summary>
    public const int Capacity = 20;

    /// <summary>Papiers de chaque rang proche du héros, tant qu'il en existe.</summary>
    public const int PerNearRank = 4;

    private readonly string?[] _slots = new string?[Capacity];

    /// <summary>D'où vient chaque papier que le héros a sur lui : on le lui rend, il retourne à sa punaise.</summary>
    private readonly Dictionary<string, int> _tornFrom = new(StringComparer.Ordinal);

    public QuestBoard(QuestBoardSave? save = null)
    {
        if (save is null)
        {
            return;
        }

        Day = save.Day;
        for (int i = 0; i < Math.Min(Capacity, save.Papers.Count); i++)
        {
            _slots[i] = save.Papers[i];
        }

        foreach ((string id, int slot) in save.TornFrom.Where(t => t.Value is >= 0 and < Capacity))
        {
            _tornFrom[id] = slot;
        }
    }

    /// <summary>Jour du monde où le tableau a été garni (−1 : jamais).</summary>
    public int Day { get; private set; } = -1;

    /// <summary>Quête épinglée à chaque emplacement (<c>null</c> : vide).</summary>
    public IReadOnlyList<string?> Papers => _slots;

    /// <summary>Une quête est à la portée d'un aventurier à un rang d'écart au plus, dans les deux sens.</summary>
    public static bool IsNear(AdventurerRank hero, AdventurerRank quest) => Math.Abs((int)hero - (int)quest) <= 1;

    /// <summary>Un nouveau jour se lève : le tableau est regarni.</summary>
    /// <remarks>Les quêtes d'un groupe parti sont absentes ; les papiers marqués par un échec passent devant.</remarks>
    /// <returns>Vrai si le tableau a changé.</returns>
    public bool Refresh(Guild guild, Inventory inventory, int day, double now, IRandom random, QuestFates? fates = null, Func<QuestDefinition, bool>? belongs = null)
    {
        if (day == Day)
        {
            return false;
        }

        Day = day;
        List<QuestDefinition> pool = guild.Quests
            .Where(q => belongs?.Invoke(q) != false)
            .Where(q => guild.StatusOf(q, inventory, now) is QuestStatus.Available or QuestStatus.Locked && fates?.IsAway(q.Id) != true)
            .ToList();
        random.Shuffle(pool);
        // Les rangs proches d'abord, puis un peu de tout : on voit aussi ce qui nous attend plus tard.
        List<QuestDefinition> near = pool
            .Where(q => IsNear(guild.Rank, q.MinRank))
            .GroupBy(q => q.MinRank)
            .SelectMany(rank => rank.OrderBy(q => !q.Once).ThenBy(q => fates?.MarkOf(q.Id) is null).Take(PerNearRank))
            .ToList();
        // Ce dont le pays a besoin ces jours-ci passe avant les annonces de toujours.
        List<QuestDefinition> pressing = pool.Where(q => guild.IsPosted(q.Id)).ToList();
        near = pressing.Concat(near.Except(pressing)).ToList();
        List<QuestDefinition> papers = near.Concat(pool.Except(near).OrderBy(q => fates?.MarkOf(q.Id) is null)).Take(Capacity).ToList();
        while (papers.Count < Capacity)
        {
            papers.Add(null!);
        }

        // Mélangés de nouveau : les rangs ne sont pas rangés par colonnes.
        random.Shuffle(papers);
        for (int i = 0; i < Capacity; i++)
        {
            _slots[i] = papers[i]?.Id;
        }

        return true;
    }

    /// <summary>Épingle une quête au premier emplacement libre (annonce fraîche, quête abandonnée).</summary>
    public bool Pin(string questId)
    {
        int free = Array.IndexOf(_slots, null);
        if (free < 0 || _slots.Contains(questId))
        {
            return false;
        }

        _slots[free] = questId;
        return true;
    }

    /// <summary>Retire un papier (annonce périmée).</summary>
    public bool Remove(string questId)
    {
        int slot = Array.IndexOf(_slots, questId);
        if (slot < 0)
        {
            return false;
        }

        _slots[slot] = null;
        return true;
    }

    /// <summary>
    /// Le héros arrache un papier, s'il en a le droit et la place. La quête reste à valider au comptoir.
    /// </summary>
    public bool Tear(string questId, Guild guild, Inventory inventory, double now)
    {
        int slot = Array.IndexOf(_slots, questId);
        if (slot < 0 || !guild.Accept(questId, inventory, now, signed: false))
        {
            return false;
        }

        _slots[slot] = null;
        _tornFrom[questId] = slot;
        return true;
    }

    /// <summary>
    /// Le héros se désiste : son papier retourne à sa place, ou à la première libre. Si le tableau a
    /// été regarni entre-temps, il recouvre l'annonce la plus éloignée du rang du héros : une quête
    /// rendue ne disparaît jamais.
    /// </summary>
    /// <returns>L'emplacement du papier.</returns>
    public int Return(string questId, Guild guild)
    {
        int slot = Array.IndexOf(_slots, questId);
        if (slot < 0)
        {
            slot = _tornFrom.TryGetValue(questId, out int home) && _slots[home] is null ? home : Array.IndexOf(_slots, null);
            if (slot < 0)
            {
                var ranks = guild.Quests.ToDictionary(q => q.Id, q => Math.Abs((int)q.MinRank - (int)guild.Rank));
                slot = Enumerable.Range(0, Capacity).MaxBy(i => ranks.GetValueOrDefault(_slots[i]!, int.MaxValue));
            }

            _slots[slot] = questId;
        }

        _tornFrom.Remove(questId);
        return slot;
    }

    /// <summary>La quête est rendue ou perdue : son ancienne place n'importe plus.</summary>
    public void Forget(string questId) => _tornFrom.Remove(questId);

    /// <summary>
    /// Un autre aventurier se sert. Il reste toujours au moins un papier de chaque rang à la portée
    /// du héros : on ne lui prend jamais le dernier.
    /// </summary>
    /// <returns>L'emplacement et la quête emportée, ou <c>null</c> s'il n'y a rien à prendre.</returns>
    public (int Slot, QuestDefinition Quest)? TakenByOther(Guild guild, IRandom random)
    {
        var papers = _slots
            .Select((id, slot) => (Slot: slot, Quest: guild.Quests.FirstOrDefault(q => q.Id == id)))
            .Where(p => p.Quest is not null)
            .Select(p => (p.Slot, Quest: p.Quest!))
            .ToList();
        var free = papers
            .Where(p => !p.Quest.Once)
            .Where(p => !IsNear(guild.Rank, p.Quest.MinRank) || papers.Count(o => o.Quest.MinRank == p.Quest.MinRank) > 1)
            .ToList();
        if (free.Count == 0)
        {
            return null;
        }

        var taken = free[random.Next(0, free.Count)];
        _slots[taken.Slot] = null;
        return taken;
    }

    public QuestBoardSave Capture() => new() { Day = Day, Papers = _slots.ToList(), TornFrom = new Dictionary<string, int>(_tornFrom) };
}

/// <summary>Le tableau dans une sauvegarde.</summary>
public sealed record QuestBoardSave
{
    public int Day { get; init; } = -1;

    public List<string?> Papers { get; init; } = new();

    /// <summary>Place d'origine des papiers que le héros a sur lui.</summary>
    public Dictionary<string, int> TornFrom { get; init; } = new();
}
