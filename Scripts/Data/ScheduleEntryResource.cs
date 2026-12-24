using Godot;
using Isekai.Simulation.Town;

namespace Isekai.Data;

/// <summary>Étape d'emploi du temps : à partir de <see cref="FromHour"/>, cette activité, à cet endroit.</summary>
[GlobalClass]
public partial class ScheduleEntryResource : Resource
{
    [Export(PropertyHint.Range, "0,23")]
    public int FromHour { get; set; }

    [Export]
    public string Activity { get; set; } = string.Empty;

    /// <summary>« tavern », « guild » (le hall de la guilde), « market », « well », « square » ou « home » (chez lui : invisible).</summary>
    [Export(PropertyHint.Enum, "square,tavern,guild,market,well,home")]
    public string Place { get; set; } = "square";

    public ScheduleEntry ToEntry() => new(FromHour, Activity, Place);
}
