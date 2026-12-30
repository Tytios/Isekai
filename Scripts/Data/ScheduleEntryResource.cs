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

    /// <summary>« tavern », « guild » (le hall de la guilde), « market », « well », « square », « gate » (la porte du village), « family » et « bench » (devant la maison du héros), « belfry » ou « home » (chez lui : invisible).</summary>
    [Export(PropertyHint.Enum, "square,tavern,guild,market,well,gate,family,bench,belfry,temple_a,temple_b,home")]
    public string Place { get; set; } = "square";

    public ScheduleEntry ToEntry() => new(FromHour, Activity, Place);
}
