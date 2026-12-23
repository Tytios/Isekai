using System.Linq;
using Godot;
using Isekai.Simulation.Progression;

namespace Isekai.Data;

/// <summary>La voie du noyau : comment le héros, né sans don, apprend la magie (<c>Data/magic_rules.tres</c>).</summary>
[GlobalClass]
public partial class MagicRulesResource : Resource
{
    /// <summary>Sorts dont un monstre faible peut lâcher un fragment : le premier trouvé éveille le noyau.</summary>
    [Export]
    public Godot.Collections.Array<CardResource> Fragments { get; set; } = new();

    /// <summary>Niveau maximal des monstres qui en portent.</summary>
    [Export(PropertyHint.Range, "1,40")]
    public int FragmentMonsterLevel { get; set; } = 7;

    /// <summary>Chance au premier monstre, en dix-millièmes.</summary>
    [Export(PropertyHint.Range, "0,10000")]
    public int FragmentChance { get; set; } = 50;

    /// <summary>Chance ajoutée après chaque monstre sans fragment.</summary>
    [Export(PropertyHint.Range, "0,1000")]
    public int FragmentPatience { get; set; } = 5;

    [ExportGroup("Méditation")]
    [Export(PropertyHint.Range, "1,10")]
    public int SessionsPerDay { get; set; } = 3;

    [Export(PropertyHint.Range, "1,10")]
    public int ManaPerDay { get; set; } = 1;

    [Export(PropertyHint.Range, "10,1000")]
    public int FirstManaStep { get; set; } = 120;

    [Export(PropertyHint.Range, "0,500")]
    public int ManaStepGrowth { get; set; } = 45;

    [Export(PropertyHint.Range, "1,200")]
    public int MostMana { get; set; } = 30;

    [ExportGroup("Expérience de magie")]
    [Export]
    public int XpPerCast { get; set; } = 10;

    [Export]
    public int XpPerSession { get; set; } = 8;

    [Export]
    public int[] LevelThresholds { get; set; } = { 40, 110, 230, 420, 700, 1100, 1700, 2500, 3600 };

    [ExportGroup("Maître")]
    [Export]
    public string MasterName { get; set; } = "Maître Corvin";

    /// <summary>Niveau de magie à partir duquel il accepte de recevoir le héros.</summary>
    [Export(PropertyHint.Range, "1,10")]
    public int MasterLevel { get; set; } = 3;

    [Export]
    public Godot.Collections.Array<SpellLessonResource> Lessons { get; set; } = new();

    public MagicRules ToRules() => new()
    {
        FragmentChance = FragmentChance,
        FragmentPatience = FragmentPatience,
        SessionsPerDay = SessionsPerDay,
        ManaPerDay = ManaPerDay,
        FirstManaStep = FirstManaStep,
        ManaStepGrowth = ManaStepGrowth,
        MostMana = MostMana,
        XpPerCast = XpPerCast,
        XpPerSession = XpPerSession,
        LevelThresholds = LevelThresholds.ToList(),
        MasterLevel = MasterLevel,
    };
}
