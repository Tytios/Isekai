using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.UI;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Town;

namespace Isekai.Presentation.World;

/// <summary>
/// Les épreuves de rang (notes de conception §10.10) : les points ouvrent la porte, mais il faut montrer qu'on
/// mérite de la passer. Un duel, une chasse sans aide, ou un donjon descendu seul.
/// </summary>
public partial class WorldController
{
    /// <summary>Distance de la bête au village, en dalles : une vraie sortie, sans être un voyage.</summary>
    private const int ExamDistance = 9;

    private RankExamResource? _duel;
    private double _nextExamCheckAt;

    private RankExamResource? ExamFor(AdventurerRank? rank) => Catalog.RankExams.FirstOrDefault(e => e.Rank == rank);

    /// <summary>Ce que le comptoir propose : passer l'épreuve, la faire valider, ou rien.</summary>
    private IEnumerable<MenuChoice> ExamChoices(Villager clerk)
    {
        if (_guild.Exam is { Passed: true } passed)
        {
            yield return new MenuChoice($"TAMPONNER  ·  RANG {passed.Rank}", () =>
            {
                Stamp(clerk);
                return Promote();
            });
        }
        else if (_guild.Exam is null && ExamFor(_guild.OpenExam) is { } exam)
        {
            string? refusal = IsGuest ? "Ton dossier est dans ta guilde à toi : passe l'épreuve dans ton monde."
                : exam.Kind == ExamKind.Depths && SiteOf(exam.TargetId) is { } site && _living?.Depths.StateOf(site.Data.Id).EmptyAt is not null ? "On vient de vider ce donjon : il n'y a plus rien à y prouver. Repasse dans quelques jours."
                : null;
            yield return new MenuChoice($"L'ÉPREUVE  ·  RANG {exam.Rank}", () =>
            {
                AskExam(clerk, exam);
                return null;
            }, refusal is null, refusal ?? exam.Title);
        }
    }

    private void AskExam(Villager clerk, RankExamResource exam)
        => _choiceMenu.Open($"{exam.Title} · rang {exam.Rank}", exam.Brief, () => new List<MenuChoice>
        {
            new("ON Y VA", () => BeginExam(exam), true, exam.Kind == ExamKind.Duel ? "Le duel commence tout de suite. Personne n'y meurt." : "Sans aide : si quelqu'un se bat avec toi, l'épreuve ne compte pas."),
            new("PAS MAINTENANT", () =>
            {
                OpenCounter(clerk);
                return null;
            }),
        }, "banner_training", aside: true);

    private string? BeginExam(RankExamResource exam)
    {
        if (exam.Kind == ExamKind.Duel)
        {
            _choiceMenu.Close();
            _ = ThroughTheDoor(() => BeginDuel(exam));
            return null;
        }

        HexCoord spot = exam.Kind == ExamKind.LoneHunt ? HuntSpot((int)(exam.Title.Hash() % 360), ExamDistance) : HexCoord.Zero;
        _guild.BeginExam(spot);
        Log.Info(LogCategory, $"Épreuve du rang {exam.Rank} commencée : {exam.Kind} {exam.TargetId}.");
        AfterCounter();
        return $"« {ExamText()}. Sans aide, n'est-ce pas ? On le saurait. »";
    }

    /// <summary>Où en est l'épreuve en cours, pour l'écran d'exploration.</summary>
    private string ExamText()
    {
        if (_guild.Exam is not { } state || ExamFor(state.Rank) is not { } exam)
        {
            return string.Empty;
        }

        return state.Passed ? "réussie, fais tamponner ta carte au comptoir"
            : ExamPlace is not { } place ? exam.Title
            : exam.Kind == ExamKind.LoneHunt ? $"{MonsterDisplayName(exam.TargetId)}, {WayTo(place)}, seul"
            : $"{SiteOf(exam.TargetId)?.Data.Name}, {WayTo(place)}, sans aide, jusqu'au fond";
    }

    /// <summary>Où se passe l'épreuve en cours.</summary>
    private HexCoord? ExamPlace => _guild.Exam is not { Passed: false } state || ExamFor(state.Rank) is not { } exam ? null
        : exam.Kind == ExamKind.LoneHunt ? new HexCoord(state.Q, state.R) : SiteOf(exam.TargetId)?.Cell;

    private string Promote()
    {
        if (_guild.Promote() is not { } rank)
        {
            return string.Empty;
        }

        Game.Instance.Audio.Play(Sfx.LevelUp);
        Log.Info(LogCategory, $"Rang d'aventurier {rank}.");
        RememberDeed(DeedKind.QuestDone, $"l'épreuve du rang {rank}");
        AfterCounter();
        RefreshBoard();
        return $"{ExamFor(rank)?.Won}\n[ SYSTÈME ]  Rang d'aventurier {rank} atteint ! De nouvelles quêtes sont ouvertes.";
    }

    // ───────────────────────────── Le duel ─────────────────────────────

    private void BeginDuel(RankExamResource exam)
    {
        if (exam.Examiner is not { Visual: { } visual } examiner)
        {
            return;
        }

        if (IsOtherHilda && examiner.Id == "examiner_hilda" && Catalog.InstructorOther is { } other)
        {
            visual = OtherSelf(visual, other);
            examiner = (MonsterResource)examiner.Duplicate();
            examiner.Visual = visual;
        }

        LeaveRoom();
        // On quitte la marche du village : le combat a sa propre carte et ses propres touches.
        InHamlet = false;
        Hamlet?.Walker.Leave();
        Hud.ShowExploration();
        HideVillagers();
        UnitView view = UnitView.Create(visual, "Examiner");
        AddChild(view);
        var rival = new WorldMonster
        {
            Data = examiner, View = view, Home = _heroCell, Cell = _heroCell.Neighbor(HexDirection.West), NetId = _nextNetId++, DisplayName = examiner.Name,
            LevelBonus = System.Math.Max(exam.ExaminerLevel, _progress.Level) - examiner.Level, Mastery = exam.ExaminerMastery,
        };
        rival.Hp = rival.MaxHp;
        _duel = exam;
        if (!TryEngage(heroHasInitiative: true, rival, training: true))
        {
            _duel = null;
            view.QueueFree();
        }
    }

    /// <summary>Le duel est fini : gagné, on monte de rang sur-le-champ ; perdu, on revient demain.</summary>
    private void EndDuel(CombatSession session, RankExamResource exam)
    {
        _duel = null;
        BringHeroBack(Hall is { } hall && Hamlet is not null ? DoorOf(hall) : Grid.CellToWorld(_heroCell));
        ReturnToWorld();
        if (session.Outcome == CombatOutcome.Victory)
        {
            _guild.BeginExam(HexCoord.Zero);
            _guild.PassExam();
            Hud.Flash($"RANG {exam.Rank}", Promote(), 6.0);
        }
        else
        {
            // Des bleus, rien de cassé.
            _heroHp = System.Math.Max(1, _heroHp / 2);
            Hud.Flash("ÉPREUVE MANQUÉE", exam.Lost, 5.0);
        }

        RefreshExplorationHud();
        SaveNow();
    }

    // ───────────────────────────── Seul dehors ─────────────────────────────

    /// <summary>La bête désignée attend à sa place, même si le monde autour s'est endormi puis rechargé.</summary>
    private void KeepExamAlive()
    {
        if (IsGuest || _combat is not null || _time < _nextExamCheckAt)
        {
            return;
        }

        _nextExamCheckAt = _time + 1.0;
        if (_guild.Exam is not { Passed: false } state || ExamFor(state.Rank) is not { Kind: ExamKind.LoneHunt } exam)
        {
            return;
        }

        var spot = new HexCoord(state.Q, state.R);
        if (_map.Contains(spot) && _monsters.All(m => !m.IsExamBeast) && spot != _heroCell && Species.FirstOrDefault(m => m.Id == exam.TargetId) is { } species)
        {
            SpawnMonster(species, spot);
            _monsters[^1].IsExamBeast = true;
            _monsters[^1].DisplayName = $"{species.Name} désigné";
        }
    }

    /// <summary>Comment une bête se bat. Celle d'une épreuve va jusqu'au bout : sa fuite ferait tout recommencer pour rien.</summary>
    private static AiProfile FightingSpirit(WorldMonster monster)
        => monster.IsExamBeast ? monster.Data.ToAiProfile() with { FleeHealthRatio = 0f } : monster.Data.ToAiProfile();

    /// <summary>Un combat vient de finir : l'épreuve en dépendait peut-être.</summary>
    private void SettleExam(CombatSession session, IReadOnlyDictionary<Combatant, WorldMonster> foes)
    {
        if (_guild.Exam is not { Passed: false } state || ExamFor(state.Rank) is not { } exam || session.Outcome == CombatOutcome.Defeat)
        {
            return;
        }

        bool done = exam.Kind switch
        {
            ExamKind.LoneHunt => foes.Any(f => f.Value.IsExamBeast && !f.Key.IsAlive),
            // Le fond du donjon vient d'être vidé, à l'instant.
            ExamKind.Depths => _dungeon is { } site && site.Data.Id == exam.TargetId && _denCleared && foes.Any(f => !f.Key.IsAlive),
            _ => false,
        };
        if (!done)
        {
            return;
        }

        if (session.Combatants.Count(c => c.Team == Team.Players) > 1)
        {
            Hud.Flash("ÉPREUVE NON VALABLE", "Vous étiez plusieurs. La guilde ne dit pas que c'est mal, elle dit que ça ne compte pas."
                + (exam.Kind == ExamKind.LoneHunt ? " Une autre bête prendra la place." : string.Empty), 4.0);
            return;
        }

        PassExam();
    }

    private void PassExam()
    {
        _guild.PassExam();
        Hud.Flash("ÉPREUVE RÉUSSIE", "Sans aide, et toujours debout. Il ne reste qu'à faire tamponner ta carte au comptoir de la guilde.", 4.0);
        RefreshExplorationHud();
        SaveNow();
    }
}
