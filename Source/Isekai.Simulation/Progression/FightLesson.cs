namespace Isekai.Simulation.Progression;

/// <summary>Les gestes du combat, dans l'ordre où Hilda les fait faire.</summary>
public enum LessonStep
{
    /// <summary>Choisir sa case de départ.</summary>
    Place,

    /// <summary>Dire qu'on est prêt.</summary>
    Ready,

    /// <summary>Aller au contact.</summary>
    Walk,

    /// <summary>Jouer une carte sur le mannequin.</summary>
    Strike,

    /// <summary>Se mettre en garde, avec ce qui reste de PD.</summary>
    Guard,

    /// <summary>Valider son tour.</summary>
    Validate,

    /// <summary>Regarder l'adversaire jouer.</summary>
    Watch,

    /// <summary>Parer son coup.</summary>
    Parry,

    /// <summary>Appuyer son propre coup.</summary>
    Press,

    /// <summary>Tout est appris : finir seul.</summary>
    Finish,
}

/// <summary>Ce que le combat montre en ce moment, vu de la leçon.</summary>
/// <param name="Preparing">On choisit encore sa case de départ.</param>
/// <param name="Placed">Elle est choisie.</param>
/// <param name="PlayerTurn">Le joueur a la main.</param>
/// <param name="InReach">Au bout de ce qu'il a prévu, il est au contact.</param>
/// <param name="CanApproach">Il lui reste de quoi s'approcher.</param>
/// <param name="StrikeQueued">Un coup est prévu.</param>
/// <param name="CanStrike">Il a une attaque jouable en main.</param>
/// <param name="Defending">Un coup arrive sur lui.</param>
/// <param name="Pressing">Son propre coup part, et peut être appuyé.</param>
/// <param name="CanGuard">Il lui reste de quoi se mettre en garde, et il ne l'est pas.</param>
public readonly record struct LessonView(bool Preparing, bool Placed, bool PlayerTurn, bool InReach, bool CanApproach, bool StrikeQueued, bool CanStrike, bool Defending, bool Pressing = false, bool CanGuard = false);

/// <summary>
/// Le premier combat, guidé (demande de l'auteur, 31/12/2026) : un geste à la fois, sans sablier, et le tour ne se valide
/// qu'une fois le geste fait. La leçon se lit dans l'état du combat : si le joueur défait ce qu'il a prévu, elle revient en arrière.
/// </summary>
public sealed class FightLesson
{
    /// <summary>Au-delà, on ne retient plus un joueur que la parade fuit : il a vu comment elle marche.</summary>
    public const int MostTries = 3;

    /// <summary>L'anneau est plus lent, et la marge plus large, que dans un vrai combat.</summary>
    public const double Slowness = 2.2;
    public const double Ease = 2;

    /// <summary>PV du mannequin de la leçon : assez pour rendre un coup avant de tomber.</summary>
    public const int DummyHp = 14;

    public LessonStep Step { get; private set; }

    /// <summary>Coups reçus depuis le début.</summary>
    public int Tries { get; private set; }

    /// <summary>La dernière parade était bonne.</summary>
    public bool Parried { get; private set; }

    /// <summary>Tous les gestes ont été faits.</summary>
    public bool IsTaught => Parried || Tries >= MostTries;

    /// <summary>Le bouton « prêt » ou « valider » répond-il ?</summary>
    public bool CanGoOn => Step is LessonStep.Ready or LessonStep.Validate or LessonStep.Finish;

    public LessonStep Observe(LessonView view) => Step = view switch
    {
        { Preparing: true } => view.Placed ? LessonStep.Ready : LessonStep.Place,
        { Defending: true } => LessonStep.Parry,
        { Pressing: true } => LessonStep.Press,
        { PlayerTurn: false } => LessonStep.Watch,
        _ when IsTaught => LessonStep.Finish,
        { InReach: false, CanApproach: true } => LessonStep.Walk,
        { InReach: true, StrikeQueued: false, CanStrike: true } => LessonStep.Strike,
        { StrikeQueued: true, CanGuard: true } => LessonStep.Guard,
        _ => LessonStep.Validate,
    };

    /// <summary>Un coup vient d'être paré, ou non.</summary>
    public void Judge(bool parried)
    {
        Tries++;
        Parried |= parried;
    }
}
