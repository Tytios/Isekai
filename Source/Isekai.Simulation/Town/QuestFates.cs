using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Common;

namespace Isekai.Simulation.Town;

/// <summary>Pourquoi un papier est revenu au tableau.</summary>
public enum QuestFate
{
    /// <summary>Le groupe est revenu, bredouille et blessé.</summary>
    Wounded,

    /// <summary>Le groupe est revenu, mais il manque quelqu'un.</summary>
    Bereaved,

    /// <summary>Personne n'est revenu ; on a retrouvé le papier.</summary>
    Lost,

    /// <summary>Le héros y a renoncé.</summary>
    GivenUp,

    /// <summary>Le héros y a perdu connaissance.</summary>
    HeroFell,
}

/// <summary>Un groupe parti avec un papier du tableau.</summary>
/// <param name="QuestId">Quête emportée.</param>
/// <param name="Size">Aventuriers au départ.</param>
/// <param name="Survivors">Ceux qui reviendront (décidé au départ, révélé au retour).</param>
/// <param name="Succeeds">La quête sera remplie.</param>
/// <param name="ReturnsAt">Temps de jeu du retour.</param>
/// <param name="Seed">Choisit le nom du groupe et les mots laissés sur le papier.</param>
public sealed record Expedition(string QuestId, int Size, int Survivors, bool Succeeds, double ReturnsAt, int Seed);

/// <summary>Ce que porte un papier qui a déjà servi : des taches, une note, une prime relevée.</summary>
/// <param name="QuestId">Quête.</param>
/// <param name="Fate">Ce qui est arrivé la dernière fois.</param>
/// <param name="Times">Nombre d'échecs.</param>
/// <param name="Size">Aventuriers partis la dernière fois.</param>
/// <param name="Survivors">Aventuriers revenus.</param>
/// <param name="Seed">Choisit les mots et les taches.</param>
public sealed record QuestMark(string QuestId, QuestFate Fate, int Times, int Size, int Survivors, int Seed);

/// <summary>
/// Le monde n'attend pas le héros (notes de conception §10.6) : les autres groupes partent vraiment
/// remplir les quêtes qu'ils arrachent. Ils peuvent revenir blessés, à moins nombreux, ou jamais ;
/// le papier retourne alors au tableau, marqué, et la prime monte.
/// </summary>
public sealed class QuestFates
{
    /// <summary>Part de prime en plus à chaque échec, en pour cent.</summary>
    public const int BonusPerFailure = 25;

    /// <summary>Échecs qui comptent encore dans la prime.</summary>
    public const int MaxCountedFailures = 3;

    private readonly List<Expedition> _away = new();
    private readonly Dictionary<string, QuestMark> _marks = new(StringComparer.Ordinal);

    public QuestFates(QuestFatesSave? save = null)
    {
        if (save is null)
        {
            return;
        }

        _away.AddRange(save.Away);
        foreach (QuestMark mark in save.Marks)
        {
            _marks[mark.QuestId] = mark;
        }
    }

    /// <summary>Groupes partis.</summary>
    public IReadOnlyList<Expedition> Away => _away;

    public bool IsAway(string questId) => _away.Any(e => e.QuestId == questId);

    /// <summary>Traces laissées sur ce papier (<c>null</c> : il est neuf).</summary>
    public QuestMark? MarkOf(string questId) => _marks.GetValueOrDefault(questId);

    /// <summary>Prime d'une quête, relevée à chaque échec : d'une pièce au moins, même pour trois sous.</summary>
    public int GoldFor(QuestDefinition quest)
    {
        int failures = Math.Min(MaxCountedFailures, MarkOf(quest.Id)?.Times ?? 0);
        return quest.RewardGold + Math.Max(failures, quest.RewardGold * BonusPerFailure * failures / 100);
    }

    /// <summary>Chances de réussite d'un groupe, en pour cent : les hauts rangs dévorent les imprudents.</summary>
    public static int SuccessChance(AdventurerRank rank) => 72 - (8 * (int)rank);

    /// <summary>Un groupe part avec ce papier.</summary>
    public Expedition Depart(QuestDefinition quest, int size, double now, IRandom random)
    {
        size = Math.Max(1, size);
        bool succeeds = random.Next(0, 100) < SuccessChance(quest.MinRank);
        int survivors = size;
        if (!succeeds)
        {
            int roll = random.Next(0, 100);
            // Le plus souvent ils s'en tirent ; parfois l'un d'eux reste là-bas ; rarement, tous.
            survivors = roll < 50 ? size : roll < 80 ? size - 1 : 0;
        }

        var expedition = new Expedition(quest.Id, size, survivors, succeeds, now + random.Next(150, 420), random.Next(0, 100000));
        _away.RemoveAll(e => e.QuestId == quest.Id);
        _away.Add(expedition);
        return expedition;
    }

    /// <summary>Groupes dont l'aventure est finie. Un échec marque le papier.</summary>
    public IReadOnlyList<Expedition> Tick(double now)
    {
        List<Expedition> back = _away.Where(e => now >= e.ReturnsAt).ToList();
        foreach (Expedition e in back)
        {
            _away.Remove(e);
            if (e.Succeeds)
            {
                _marks.Remove(e.QuestId);
            }
            else
            {
                Mark(e.QuestId, e.Survivors == 0 ? QuestFate.Lost : e.Survivors < e.Size ? QuestFate.Bereaved : QuestFate.Wounded, e.Seed, e.Size, e.Survivors);
            }
        }

        return back;
    }

    /// <summary>Note un échec sur le papier.</summary>
    public QuestMark Mark(string questId, QuestFate fate, int seed, int size = 1, int survivors = 1)
    {
        var mark = new QuestMark(questId, fate, (MarkOf(questId)?.Times ?? 0) + 1, size, survivors, seed);
        _marks[questId] = mark;
        return mark;
    }

    /// <summary>La quête est remplie : le prochain papier sera neuf.</summary>
    public void Clear(string questId) => _marks.Remove(questId);

    public QuestFatesSave Capture() => new() { Away = _away.ToList(), Marks = _marks.Values.OrderBy(m => m.QuestId, StringComparer.Ordinal).ToList() };
}

/// <summary>Groupes partis et papiers marqués, dans une sauvegarde.</summary>
public sealed record QuestFatesSave
{
    public List<Expedition> Away { get; init; } = new();

    public List<QuestMark> Marks { get; init; } = new();
}
