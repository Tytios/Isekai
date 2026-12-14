using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Combat;

namespace Isekai.Simulation.AI;

/// <summary>
/// Mémoire des monstres (notes de conception §9 : « un monstre qui a déjà vu un sort apprend à
/// s'en méfier »). Elle est tenue par espèce : chaque fois qu'un coup préparé du joueur touche
/// un monstre, son espèce retient la leçon ; au bout de <see cref="LessonsToLearn"/> leçons,
/// tous ses membres esquivent les coups préparés (<see cref="AiProfile.WaryOfPreparedStrikes"/>).
/// </summary>
public sealed class MonsterMemory
{
    /// <summary>Coups préparés reçus avant que l'espèce n'apprenne à s'en méfier.</summary>
    public const int LessonsToLearn = 2;

    private readonly Dictionary<string, int> _lessons;

    public MonsterMemory(IReadOnlyDictionary<string, int>? lessons = null)
        => _lessons = lessons?.ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.Ordinal) ?? new Dictionary<string, int>(StringComparer.Ordinal);

    /// <summary>Leçons retenues, par espèce (sauvegarde).</summary>
    public IReadOnlyDictionary<string, int> Lessons => _lessons;

    public bool IsWary(string speciesId) => _lessons.GetValueOrDefault(speciesId) >= LessonsToLearn;

    /// <summary>L'espèce vient d'encaisser un coup préparé.</summary>
    /// <returns>Vrai si c'est la leçon qui la rend méfiante.</returns>
    public bool Learn(string speciesId)
    {
        int lessons = _lessons.GetValueOrDefault(speciesId) + 1;
        _lessons[speciesId] = lessons;
        return lessons == LessonsToLearn;
    }

    /// <summary>Suit un combat : chaque coup préparé du joueur qui touche un monstre est une leçon.</summary>
    /// <param name="combat">Le combat à suivre.</param>
    /// <param name="learned">Appelé quand une espèce devient méfiante (message au joueur).</param>
    public IDisposable Watch(CombatSession combat, Action<string>? learned = null)
        => combat.Events.Subscribe<PreparedStrikeResolvedEvent>(e =>
        {
            if (e.Hit && e.Source.Team == Team.Players && e.Target.Team != Team.Players && Learn(e.Target.DefinitionId))
            {
                learned?.Invoke(e.Target.DefinitionId);
            }
        });

    /// <summary>Profil d'IA de l'espèce, mémoire comprise.</summary>
    public AiProfile Apply(string speciesId, AiProfile profile) => IsWary(speciesId) ? profile with { WaryOfPreparedStrikes = true } : profile;
}
