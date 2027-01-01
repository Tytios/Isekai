using System.Collections.Generic;
using Godot;
using Isekai.Core;
using Isekai.Presentation.Combat;
using Isekai.Presentation.UI;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Town;

namespace Isekai.Presentation.World;

/// <summary>
/// Apprendre en faisant (demande de l'auteur, 31/12/2026). Au début, Hilda mène : elle parle dès qu'on approche, et le combat
/// guidé suit. Le reste (métiers, pêche, quêtes) s'explique en une phrase, la première fois qu'on s'en sert.
/// </summary>
public partial class WorldController
{
    /// <summary>Hilda engage la conversation à cette distance (m).</summary>
    private const float HildaCalls = 3.4f;

    /// <summary>Et l'on ne s'éloigne pas plus que cela (m) avant la fin de la formation.</summary>
    private const float HildaPatience = 20f;

    private Texture2D HildaFace => GD.Load<Texture2D>(IsOtherHilda ? "res://Assets/Textures/Portraits/instructor_other.png" : "res://Assets/Textures/Portraits/instructor.png");

    private readonly LessonGuide _voice = new() { Name = "Voice", Low = true };
    private LessonBook _lessons = new();

    /// <summary>Hilda mène la formation (faux : les contrôles automatiques la jouent pas à pas).</summary>
    private bool _led;

    /// <summary>Le prochain combat contre un mannequin est la leçon.</summary>
    private bool _guidedSpar;

    /// <summary>On ne la passe pas la toute première fois ; ensuite, libre à chacun.</summary>
    private static bool CanSkipTraining => Game.Instance.Settings.TrainingSeen >= Tutorial.Version;

    private void LeadTraining()
    {
        if (!_led || _tutorial.IsDone || _instructor is null || InHamlet || InDen)
        {
            return;
        }

        // « --tutorial --lesson=Strike » : le combat guidé, joué tout seul jusqu'à ce geste (captures).
        if (_tutorial.Step == TutorialStep.Meet && CombatController.LessonStop is not null)
        {
            LendTrainingSword();
            _tutorial = new Tutorial(TutorialStep.Spar);
        }

        float away = Flat2(_instructor.GlobalPosition - _heroView.GlobalPosition).Length();
        if (away > HildaPatience)
        {
            StandByHilda();
            Hud.Flash("PAS SI VITE", $"{InstructorName} te ramène par le col. « La formation d'abord. »", 2.4);
            return;
        }

        switch (_tutorial.Step)
        {
            case TutorialStep.Spar:
                // La fenêtre fermée, quelle que soit la façon : en garde.
                BeginGuidedSpar();
                break;
            case TutorialStep.Report:
                StandByHilda();
                TalkToInstructor();
                break;
            case TutorialStep.Meet or TutorialStep.Graduate when away <= HildaCalls:
                TalkToInstructor();
                break;
        }
    }

    private void StandByHilda()
    {
        StopWalking();
        _heroView.SnapTo(Grid.OnGround(Grid.CellToWorld(HexCoord.Zero) + InstructorOffset + new Vector3(-0.6f, 0f, 2.1f)));
        _heroView.FaceNow(_instructor!.GlobalPosition);
    }

    private void BeginGuidedSpar()
    {
        _guidedSpar = true;
        SparWithDummy();
        _guidedSpar = _combat is not null;
    }

    /// <summary>La formation est revue : sa partie l'attend, telle qu'il l'a laissée.</summary>
    private void EndReview()
    {
        _led = false;
        _choiceMenu.Open($"{InstructorName} · maîtresse d'armes", "« Voilà, tu es à jour. Ta vraie vie t'attend, exactement où tu l'as laissée. »", () => new List<MenuChoice>
        {
            new("MA PARTIE", () =>
            {
                Game.Instance.Flow.ChangeState(GameStateId.MainMenu);
                return null;
            }) { Glyph = "play" },
        }, "banner_training", mustChoose: true);
    }

    // ───────────────────────────── À l'usage ─────────────────────────────

    private void TeachTrade(Profession profession) => Teach($"trade_{profession}");

    /// <summary>Hilda l'explique, une seule fois pour ce personnage.</summary>
    private void Teach(string lesson)
    {
        if (!_tutorial.IsDone || LessonText(lesson) is not { } text || !_lessons.Open(lesson))
        {
            return;
        }

        Log.Info(LogCategory, $"Leçon à l'usage : {lesson}.");
        _voice.Mention(text);
    }

    private static string? LessonText(string lesson)
    {
        string trades = InputActions.KeyOf(InputActions.Trades);
        return lesson switch
        {
            LessonBook.Quest => $"Ta quête est sous ton cadre, sa direction sur la boussole. Toutes les autres dorment dans ton carnet [{InputActions.KeyOf(InputActions.Journal)}].",
            LessonBook.QuestReady => "C'est fait ! Va la rendre : tant que personne n'a signé, personne ne paie.",
            LessonBook.Fishing => "Attends que ça morde. Le silence aide. Les jurons, moins.",
            "trade_Woodcutter" => $"Coupe, et tu deviens bûcheron : de meilleurs arbres se montreront. Tes métiers sont là [{trades}].",
            "trade_Miner" => $"Pioche, et tu deviens mineur. Le minerai fait des lames, la pierre fait mal au dos [{trades}].",
            "trade_Herbalist" => $"Cueille, et tu deviens herboriste. Deux ou trois plantes font déjà un remède [{trades}]. Goûter n'est pas une méthode.",
            "trade_Blacksmith" => "Plus tes coups tombent juste, meilleure est la pièce. Garde tes doigts, ils servent après.",
            "trade_Alchemist" => "Broie au bon moment : bien faite, une préparation en donne parfois une de plus. Mal faite, elle fume.",
            "trade_Sculptor" => "Le bois devient bâton, arc ou manche. Les échardes sont offertes.",
            "trade_Cook" => "Un plat chaud t'aide pour la suite de la journée. Mange avant de partir, pas pendant.",
            "trade_Tanner" => "Le cuir fait des tenues. L'odeur finit par partir, en principe.",
            "trade_Butcher" => "Découper s'apprend : moins de gâchis à chaque bête. Les quartiers pèsent lourd, pense au retour.",
            _ => null,
        };
    }
}
