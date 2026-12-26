namespace Isekai.Simulation.Combat;

/// <summary>Ce qu'un combat demande de plus que de vaincre (notes de conception §8.3).</summary>
public enum FightGoalKind
{
    /// <summary>D'autres ennemis arrivent quand les premiers sont tombés.</summary>
    Waves,

    /// <summary>L'un d'eux a une bourse et cherche à filer avec.</summary>
    Thief,

    /// <summary>Trop nombreux pour être vaincus : il faut tenir quelques tours.</summary>
    Hold,

    /// <summary>Quelqu'un qui ne sait pas se battre est au milieu.</summary>
    Protect,

    /// <summary>L'un d'eux appelle quelque chose ; le blesser le retarde.</summary>
    Ritual,
}

public enum FightGoalState
{
    Open,
    Reached,
    Missed,
}

/// <summary>But d'un combat.</summary>
/// <param name="Kind">Ce qu'il faut faire.</param>
/// <param name="Who">Le voleur, le protégé ou l'officiant (−1 : personne).</param>
/// <param name="Rounds">Tours à tenir, tour où le voleur détale, ou temps du rituel. Vagues : arrivée au plus tard après tant de tours (0 : quand la place est nette).</param>
public sealed record FightGoal(FightGoalKind Kind, int Who = -1, int Rounds = 0);

/// <summary>Le but est atteint, ou manqué. Le combat, lui, peut continuer.</summary>
public sealed record GoalSettledEvent(FightGoal Goal, FightGoalState State);

/// <summary>Des ennemis entrent sur le terrain.</summary>
/// <param name="Newcomers">Ceux qui arrivent, déjà à leur place.</param>
/// <param name="Number">Rang de la vague (la première troupe est la vague 1).</param>
/// <param name="Total">Nombre de vagues.</param>
public sealed record WaveArrivedEvent(System.Collections.Generic.IReadOnlyList<Combatant> Newcomers, int Number, int Total);

/// <summary>Le rituel avance d'un cran, ou un coup l'a interrompu.</summary>
public sealed record RitualEvent(Combatant Caster, int Step, int Steps, bool Interrupted);

/// <summary>Il aurait dû tomber, et il est debout.</summary>
public sealed record SurvivedEvent(Combatant Combatant);

/// <summary>Une carte de statut n'a pas pris sur lui.</summary>
public sealed record StatusWardedEvent(Combatant Combatant);
