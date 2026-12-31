using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Hex;

namespace Isekai.Simulation.Combat;

/// <summary>Le geste avec lequel on sort une arme de son dos : chaque type a le sien (§7.18).</summary>
public enum Flourish
{
    None,

    /// <summary>Épée : la lame passe devant soi.</summary>
    Guard,

    /// <summary>Hache : le grand geste écarte le plus proche.</summary>
    Shove,

    /// <summary>Arc : un bond en arrière, le temps d'encocher.</summary>
    LeapBack,

    /// <summary>Lance : la pointe tient le plus proche en respect.</summary>
    Halt,

    /// <summary>Dague : on se glisse.</summary>
    Slip,

    /// <summary>Bâton : l'esprit clair, le prochain statut glisse.</summary>
    Focus,
}

/// <summary>Ce que valent ces gestes.</summary>
public static class Flourishes
{
    public const int GuardBlock = 3;
    public const int SlipSteps = 2;
    public const int HaltPoints = 1;
    public const int HaltReach = 2;

    public static Flourish Of(string family) => family switch
    {
        "sword" => Flourish.Guard,
        "axe" => Flourish.Shove,
        "bow" => Flourish.LeapBack,
        "lance" => Flourish.Halt,
        "dagger" => Flourish.Slip,
        "staff" => Flourish.Focus,
        _ => Flourish.None,
    };
}

/// <summary>Un combattant vient de sortir une arme avec panache.</summary>
public readonly record struct FlourishedEvent(Combatant Combatant, Flourish Flourish);

/// <summary>Sortir une arme fait quelque chose, une fois par combat.</summary>
/// <remarks>Volontairement modeste, et jamais de dégâts : ce n'est pas une attaque gratuite.</remarks>
public sealed partial class CombatSession
{
    /// <summary>Ce geste servirait-il à quelque chose, d'ici et maintenant ?</summary>
    public bool CanFlourish(Combatant combatant, Flourish flourish) => !combatant.HasFlourished && flourish switch
    {
        Flourish.None => false,
        Flourish.Shove => Nearest(combatant, 1) is { IsHeavy: false } near && ForecastPush(combatant.Position, near, 1) is { Path.Count: > 0 },
        Flourish.LeapBack => LeapBackCell(combatant) is not null,
        Flourish.Halt => Nearest(combatant, Flourishes.HaltReach) is not null,
        _ => true,
    };

    /// <summary>Le geste de l'arme qu'on vient de sortir. S'il ne sert à rien ici, il reste disponible.</summary>
    private void Flaunt(Combatant combatant)
    {
        Flourish flourish = combatant.HeldFlourish;
        if (!CanFlourish(combatant, flourish))
        {
            return;
        }

        combatant.HasFlourished = true;
        Events.Publish(new FlourishedEvent(combatant, flourish));
        switch (flourish)
        {
            case Flourish.Guard:
                combatant.Block += Flourishes.GuardBlock;
                Events.Publish(new BlockGainedEvent(combatant, Flourishes.GuardBlock));
                break;
            case Flourish.Shove:
                Push(combatant, Nearest(combatant, 1)!, 1);
                break;
            case Flourish.LeapBack:
                HexCoord back = LeapBackCell(combatant)!.Value;
                Settle(combatant, back);
                Events.Publish(new CombatantPushedEvent(combatant, combatant, new[] { back }, PushEnd.Free, null));
                break;
            case Flourish.Halt:
                Rob(Nearest(combatant, Flourishes.HaltReach)!, Flourishes.HaltPoints);
                break;
            case Flourish.Slip:
                Quicken(combatant, Flourishes.SlipSteps);
                break;
            case Flourish.Focus:
                combatant.StatusWards++;
                break;
        }
    }

    private Combatant? Nearest(Combatant combatant, int within)
        => EnemiesOf(combatant).Where(e => e.Position.DistanceTo(combatant.Position) <= within).OrderBy(e => e.Position.DistanceTo(combatant.Position)).ThenBy(e => combatant.Position.ClockTo(e.Position)).FirstOrDefault();

    /// <summary>La case, juste derrière, qui éloigne de l'ennemi collé à soi ; aucune s'il n'y a personne ou pas la place.</summary>
    private HexCoord? LeapBackCell(Combatant combatant)
    {
        if (Nearest(combatant, 1) is not { } near)
        {
            return null;
        }

        IEnumerable<HexCoord> cells = combatant.Position.Neighbors()
            .Where(c => CanStand(c) && !IsOccupied(c) && !Burns(combatant, c) && HeightDifference(c, combatant.Position) <= 0 && c.DistanceTo(near.Position) > 1)
            .OrderByDescending(c => EnemiesOf(combatant).Min(e => e.Position.DistanceTo(c))).ThenBy(c => c.Q).ThenBy(c => c.R);
        return cells.Cast<HexCoord?>().FirstOrDefault();
    }
}
