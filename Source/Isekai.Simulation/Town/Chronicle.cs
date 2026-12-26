using System;
using System.Collections.Generic;
using System.Linq;

namespace Isekai.Simulation.Town;

/// <summary>Ce qu'on retient d'un aventurier.</summary>
/// <remarks>Rangés du plus banal au plus marquant : on parle d'abord de ce qui marque.</remarks>
public enum DeedKind
{
    QuestDone,
    QuestDropped,
    RuinSearched,
    FirstVisit,
    WonBrawl,
    Fell,
    HelpedParty,
    SlewAlpha,
    SlewVeteran,
    SlewBoss,
    ClearedLair,
    SpoilReturned,
    Escorted,
    RobbedWounded,
    TendedWounded,
    WorkDone,
    FairWon,
}

/// <summary>Un fait d'armes, ou une déconvenue.</summary>
/// <param name="Id">Numéro, croissant.</param>
/// <param name="Kind">Nature.</param>
/// <param name="Subject">Qui ou quoi (« Loup alpha », « Des gobelins dans les choux »).</param>
/// <param name="Day">Jour.</param>
public sealed record Deed(int Id, DeedKind Kind, string Subject, int Day);

/// <summary>Sauvegarde de la chronique.</summary>
public sealed record ChronicleSave
{
    public List<Deed> Deeds { get; init; } = new();

    /// <summary>Dernier fait dont chaque habitant a parlé.</summary>
    public Dictionary<string, int> Told { get; init; } = new();
}

/// <summary>
/// Le monde se souvient du héros : ses derniers faits d'armes et ses défaites. Les habitants en parlent,
/// chacun une fois, et le barde en fait des chansons.
/// </summary>
public sealed class Chronicle
{
    /// <summary>Au-delà, on passe à autre chose.</summary>
    public const int FreshDays = 4;

    private const int MaxDeeds = 24;
    private readonly List<Deed> _deeds;
    private readonly Dictionary<string, int> _told;

    public Chronicle(ChronicleSave? save = null)
    {
        _deeds = save?.Deeds.OrderBy(d => d.Id).ToList() ?? new List<Deed>();
        _told = save is null ? new Dictionary<string, int>() : new Dictionary<string, int>(save.Told);
    }

    public IReadOnlyList<Deed> Deeds => _deeds;

    public void Record(DeedKind kind, string subject, int day)
    {
        _deeds.Add(new Deed(_deeds.Count == 0 ? 1 : _deeds[^1].Id + 1, kind, subject, day));
        if (_deeds.Count > MaxDeeds)
        {
            _deeds.RemoveAt(0);
        }
    }

    /// <summary>
    /// Ce que cet habitant a envie de commenter : le plus marquant depuis la dernière fois qu'il en a parlé.
    /// Il n'y reviendra pas.
    /// </summary>
    public Deed? Mention(string villagerId, int day)
    {
        int last = _told.GetValueOrDefault(villagerId);
        Deed? deed = _deeds.Where(d => d.Id > last && day - d.Day <= FreshDays).OrderByDescending(d => d.Kind).ThenByDescending(d => d.Id).FirstOrDefault();
        if (deed is not null)
        {
            _told[villagerId] = _deeds[^1].Id;
        }

        return deed;
    }

    /// <summary>De quoi faire une chanson : la dernière belle victoire (elles se chantent longtemps).</summary>
    public Deed? Ballad => _deeds.LastOrDefault(d => d.Kind is >= DeedKind.SlewAlpha and <= DeedKind.ClearedLair);

    /// <summary>« tout à l'heure », « hier », « il y a 3 jours ».</summary>
    public static string When(Deed deed, int day) => (day - deed.Day) switch
    {
        <= 0 => "aujourd'hui",
        1 => "hier",
        var days => $"il y a {days} jours",
    };

    public ChronicleSave Capture() => new() { Deeds = _deeds.ToList(), Told = new Dictionary<string, int>(_told) };
}
