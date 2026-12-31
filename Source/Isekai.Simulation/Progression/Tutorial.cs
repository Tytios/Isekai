using System;

namespace Isekai.Simulation.Progression;

/// <summary>Étapes de la formation des aventuriers ; leur ordre est dans <see cref="Tutorial"/>.</summary>
/// <remarks>
/// Le nombre est écrit dans les sauvegardes : ne jamais le changer. Une étape nouvelle prend le
/// numéro suivant, même si elle se joue plus tôt.
/// </remarks>
public enum TutorialStep
{
    /// <summary>Rejoindre l'instructrice et lui parler.</summary>
    Meet = 0,

    /// <summary>Vaincre le mannequin avec l'épée de bois.</summary>
    Spar = 1,

    /// <summary>Revenir la voir : elle parle des voies possibles.</summary>
    Report = 2,

    /// <summary>Cueillir une plante (anciennes parties).</summary>
    Gather = 3,

    /// <summary>Porter la tenue de débutant et accrocher un bandage à la ceinture.</summary>
    Dress = 4,

    /// <summary>Recevoir sa première vraie épée.</summary>
    Graduate = 5,

    Done = 6,

    /// <summary>Essayer une autre arme du râtelier (anciennes parties).</summary>
    TryWeapon = 7,

    /// <summary>Fabriquer un cataplasme (anciennes parties).</summary>
    Craft = 8,
}

/// <summary>Ce que le joueur vient de faire.</summary>
public enum TutorialAction
{
    Talked,
    WonFight,
    Dressed,
}

/// <summary>Déroulé du tutoriel : chaque étape attend une action précise, les autres sont ignorées.</summary>
public sealed class Tutorial
{
    private static readonly TutorialStep[] Order =
    {
        TutorialStep.Meet, TutorialStep.Spar, TutorialStep.Report, TutorialStep.Dress, TutorialStep.Graduate, TutorialStep.Done,
    };

    /// <summary>
    /// À augmenter quand la formation change vraiment. Qui a fini celle-ci peut la passer ensuite ; la copie de l'auteur la
    /// lui remontre quand ce nombre monte.
    /// </summary>
    public const int Version = 2;

    /// <remarks>Cueillir, fabriquer et essayer une arme s'apprennent désormais à l'usage : une partie arrêtée là reprend à la tenue.</remarks>
    public Tutorial(TutorialStep step = TutorialStep.Meet)
        => Step = step is TutorialStep.Gather or TutorialStep.TryWeapon or TutorialStep.Craft ? TutorialStep.Dress : step;

    public TutorialStep Step { get; private set; }

    public bool IsDone => Step == TutorialStep.Done;

    /// <summary>Cette étape est-elle derrière le joueur ?</summary>
    public bool HasPassed(TutorialStep step) => Array.IndexOf(Order, Step) > Array.IndexOf(Order, step);

    /// <summary>Avance si l'action est celle qu'attend l'étape.</summary>
    public bool Record(TutorialAction action)
    {
        TutorialAction? expected = Step switch
        {
            TutorialStep.Meet or TutorialStep.Report or TutorialStep.Graduate => TutorialAction.Talked,
            TutorialStep.Spar => TutorialAction.WonFight,
            TutorialStep.Dress => TutorialAction.Dressed,
            _ => null,
        };
        if (expected != action)
        {
            return false;
        }

        Step = Order[Array.IndexOf(Order, Step) + 1];
        return true;
    }

    /// <summary>
    /// Il a vaincu une vraie bête sans attendre la fin des leçons : elles n'ont plus rien à lui apprendre, il ne lui reste qu'à
    /// revenir chercher ce qu'on lui doit.
    /// </summary>
    public bool Prove()
    {
        if (Step == TutorialStep.Meet || HasPassed(TutorialStep.Dress))
        {
            return false;
        }

        Step = TutorialStep.Graduate;
        return true;
    }

    /// <summary>Le joueur connaît déjà le jeu.</summary>
    public void Skip() => Step = TutorialStep.Done;
}
