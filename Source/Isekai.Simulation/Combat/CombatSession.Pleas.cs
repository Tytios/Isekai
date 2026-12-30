using System.Linq;
using Isekai.Simulation.Common;

namespace Isekai.Simulation.Combat;

/// <summary>Ce que propose un ennemi qui se rend.</summary>
public enum PleaKind
{
    /// <summary>Sa bourse, tout de suite.</summary>
    Purse,

    /// <summary>L'endroit où il cache ses affaires.</summary>
    Stash,
}

/// <summary>Une proposition.</summary>
/// <param name="Kind">Ce qu'il promet.</param>
/// <param name="Lie">Il ment ; sa phrase le laisse voir à qui la lit bien.</param>
public readonly record struct Plea(PleaKind Kind, bool Lie)
{
    /// <summary>Un sur trois ment : assez pour y réfléchir, trop peu pour toujours refuser.</summary>
    public const int LieChance = 33;

    /// <summary>Il ne se rend pas toujours : certains préfèrent mourir que de vider leurs poches.</summary>
    public const int Chance = 60;

    /// <summary>Tire s'il se rend, ce qu'il offre, et s'il ment.</summary>
    public static Plea? Draw(IRandom random)
    {
        int roll = random.Next(0, 100), kind = random.Next(0, 2), lie = random.Next(0, 100);
        return roll < Chance ? new Plea((PleaKind)kind, lie < LieChance) : null;
    }
}

/// <summary>Le dernier debout peut se rendre (demande de l'auteur du 30/12/2026).</summary>
public sealed partial class CombatSession
{
    /// <summary>Part des PV sous laquelle le dernier ennemi pense à se rendre.</summary>
    public const float PleaHp = 0.4f;

    /// <summary>Il est seul, mal en point, et c'est à lui : le moment de discuter.</summary>
    public bool CanPlead(Combatant foe) => IsTurnOf(foe) && foe.Team != Team.Players && foe.Ai is not null && !MoreToCome && Goal is null
        && foe.Hp <= foe.MaxHp * PleaHp && !_combatants.Any(c => c != foe && c.IsActive && c.Team != Team.Players);

    /// <summary>On le laisse filer : il quitte le terrain sans avoir été vaincu.</summary>
    public bool TrySpare(Combatant foe) => Act(new SpareStep(foe.Id), () =>
    {
        if (!CanPlead(foe))
        {
            return false;
        }

        foe.HasFled = true;
        foe.Prepared = null;
        Events.Publish(new CombatantFledEvent(foe));
        UpdateOutcome();
        return true;
    });
}
