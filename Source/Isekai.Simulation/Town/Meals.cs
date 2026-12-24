using Isekai.Simulation.Progression;

namespace Isekai.Simulation.Town;

/// <summary>Un plat chaud servi à la taverne.</summary>
/// <param name="Id">Identifiant stable (sauvegarde).</param>
/// <param name="Stats">Ce qu'il donne tant qu'il tient au corps.</param>
/// <param name="Fatigue">Facteur de la fatigue (0,8 : on se fatigue de 20 % moins).</param>
public sealed record Meal(string Id, GearStats Stats, float Fatigue = 1f);

/// <summary>Le dernier plat avalé, et jusqu'à quand il tient au corps.</summary>
public sealed record MealSave(string Id, double Until)
{
    /// <summary>Un repas tient jusqu'au lendemain à la même heure.</summary>
    public static MealSave Eat(string id, double now) => new(id, now + DayClock.DayLengthSeconds);

    public bool Lasts(double now) => now < Until;
}
