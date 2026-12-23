namespace Isekai.Simulation.Progression;

/// <summary>Étapes de la formation des aventuriers, dans l'ordre.</summary>
public enum TutorialStep
{
    /// <summary>Rejoindre l'instructrice et lui parler.</summary>
    Meet,

    /// <summary>Vaincre le mannequin avec l'épée de bois.</summary>
    Spar,

    /// <summary>Revenir la voir : elle parle des voies possibles.</summary>
    Report,

    /// <summary>Cueillir une plante.</summary>
    Gather,

    /// <summary>Porter la tenue de débutant et accrocher un bandage à la ceinture.</summary>
    Dress,

    /// <summary>Recevoir sa première vraie épée.</summary>
    Graduate,

    Done,
}

/// <summary>Ce que le joueur vient de faire.</summary>
public enum TutorialAction
{
    Talked,
    WonFight,
    Gathered,
    Dressed,
}

/// <summary>Déroulé du tutoriel : chaque étape attend une action précise, les autres sont ignorées.</summary>
public sealed class Tutorial
{
    public Tutorial(TutorialStep step = TutorialStep.Meet) => Step = step;

    public TutorialStep Step { get; private set; }

    public bool IsDone => Step == TutorialStep.Done;

    /// <summary>Avance si l'action est celle qu'attend l'étape.</summary>
    public bool Record(TutorialAction action)
    {
        TutorialAction? expected = Step switch
        {
            TutorialStep.Meet or TutorialStep.Report or TutorialStep.Graduate => TutorialAction.Talked,
            TutorialStep.Spar => TutorialAction.WonFight,
            TutorialStep.Gather => TutorialAction.Gathered,
            TutorialStep.Dress => TutorialAction.Dressed,
            _ => null,
        };
        if (expected != action)
        {
            return false;
        }

        Step++;
        return true;
    }

    /// <summary>Le joueur connaît déjà le jeu.</summary>
    public void Skip() => Step = TutorialStep.Done;
}
