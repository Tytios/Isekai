using System;
using System.Collections.Generic;
using System.Linq;

namespace Isekai.Simulation.World;

/// <summary>Ce qu'un repaire a retenu de ses victoires : niveaux gagnés, victimes, titre, évolution.</summary>
/// <param name="Levels">Niveaux gagnés en plus de ceux de l'espèce.</param>
/// <param name="Victories">Combats gagnés contre le héros ou des aventuriers.</param>
/// <param name="LastVictim">Nom de la dernière victime (pour le titre et les rumeurs).</param>
/// <param name="EvolvedInto">Espèce vers laquelle il a évolué, ou <c>null</c>.</param>
/// <param name="Rival">Sa dernière victime était un monstre d'une espèce plus forte que la sienne.</param>
/// <param name="Spoil">L'arme qu'il a gardée d'aventuriers vaincus.</param>
public sealed record VeteranRecord(int Levels, int Victories, string LastVictim, string? EvolvedInto = null, bool Rival = false, Spoil? Spoil = null);

/// <summary>Ce qu'un alpha a gardé d'un groupe qu'il a vaincu : on la lui voit, et il la lâche en mourant.</summary>
/// <param name="WeaponId">L'arme.</param>
/// <param name="Party">À qui elle était.</param>
public sealed record Spoil(string WeaponId, string Party);

/// <summary>
/// Monstres vétérans (demande de l'auteur du 14/12/2026) : un monstre qui tue le héros ou un
/// groupe d'aventuriers gagne des niveaux, un titre, et finit par évoluer.
/// </summary>
/// <remarks>
/// <para>
/// Volontairement simple, pour rester loin du « Nemesis system » breveté par Warner Bros
/// (brevet américain, en vigueur jusqu'en 2036) : pas de hiérarchie de capitaines, pas de luttes
/// de pouvoir entre monstres, pas de souvenirs dialogués des rencontres. Ici, chaque <b>repaire</b>
/// garde un compteur de victoires, comme une statistique d'expérience.
/// </para>
/// <para>
/// Les données sont rangées par repaire (clé texte, en pratique « q,r »), pas par individu : le
/// monstre qui revient après sa mort reprend le compteur… sauf s'il a été tué par le héros ou des
/// aventuriers (<see cref="Slain"/>) : la lignée s'éteint.
/// </para>
/// </remarks>
public sealed class Veterans
{
    /// <summary>Niveaux gagnés par victoire sur le héros (plus prestigieuse).</summary>
    public const int LevelsPerHeroKill = 2;

    /// <summary>Niveaux gagnés par victoire sur un groupe d'aventuriers.</summary>
    public const int LevelsPerPartyKill = 1;

    /// <summary>Niveaux gagnés à partir desquels l'espèce évolue (si elle a une évolution).</summary>
    public const int LevelsToEvolve = 3;

    /// <summary>Plafond des niveaux gagnés : un vétéran reste battable.</summary>
    public const int MaxLevels = 8;

    private readonly Dictionary<string, VeteranRecord> _records;

    public Veterans(IReadOnlyDictionary<string, VeteranRecord>? records = null)
        => _records = records?.ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.Ordinal) ?? new Dictionary<string, VeteranRecord>(StringComparer.Ordinal);

    public IReadOnlyDictionary<string, VeteranRecord> Records => _records;

    public VeteranRecord? Of(string lair) => _records.GetValueOrDefault(lair);

    /// <summary>Niveaux gagnés par le repaire (0 s'il n'a jamais gagné).</summary>
    public int LevelsOf(string lair) => _records.GetValueOrDefault(lair)?.Levels ?? 0;

    /// <summary>
    /// Le monstre de ce repaire vient de gagner un combat.
    /// </summary>
    /// <param name="lair">Clé du repaire.</param>
    /// <param name="victim">Nom de la victime.</param>
    /// <param name="victimIsHero">Vrai si c'est le héros (gain plus fort).</param>
    /// <param name="evolution">Espèce d'évolution de l'espèce actuelle, ou <c>null</c>.</param>
    /// <param name="rival">La victime est un monstre d'une espèce plus forte.</param>
    /// <param name="spoil">Une arme prise aux vaincus ; la première reste, on n'en porte pas deux.</param>
    /// <returns>Le nouvel état, et vrai si le monstre vient d'évoluer.</returns>
    public (VeteranRecord Record, bool Evolved) RecordVictory(string lair, string victim, bool victimIsHero, string? evolution, bool rival = false, Spoil? spoil = null)
    {
        VeteranRecord old = _records.GetValueOrDefault(lair) ?? new VeteranRecord(0, 0, victim);
        int levels = Math.Min(MaxLevels, old.Levels + (victimIsHero ? LevelsPerHeroKill : LevelsPerPartyKill));
        bool evolves = old.EvolvedInto is null && evolution is not null && levels >= LevelsToEvolve;

        // En évoluant, il repart de 0 niveau gagné : l'espèce supérieure est déjà plus forte.
        var record = evolves
            ? new VeteranRecord(0, old.Victories + 1, victim, evolution, rival, old.Spoil ?? spoil)
            : old with { Levels = levels, Victories = old.Victories + 1, LastVictim = victim, Rival = rival, Spoil = old.Spoil ?? spoil };
        _records[lair] = record;
        return (record, evolves);
    }

    /// <summary>Le monstre du repaire a été abattu : il ne transmet rien au suivant.</summary>
    /// <returns>Ce qu'il était (pour l'annoncer), ou <c>null</c> s'il n'avait rien de particulier.</returns>
    public VeteranRecord? Slain(string lair) => _records.Remove(lair, out VeteranRecord? record) ? record : null;

    /// <summary>Titre affiché après le nom : vide pour un monstre ordinaire. Tout vainqueur d'un plus fort que lui est un alpha.</summary>
    public static string Title(VeteranRecord? record) => record switch
    {
        null => "",
        { Victories: >= 4 } => "le Fléau",
        { Victories: >= 2 } => "le Redouté",
        { Rival: true } => "alpha",
        _ => $"alpha, tueur {OfName(record.LastVictim)}",
    };

    /// <summary>« de » contracté devant un nom : « des Lames grises », « du Gué », « de Brann ».</summary>
    private static string OfName(string name) => name switch
    {
        _ when name.StartsWith("Les ", StringComparison.Ordinal) => "des " + name[4..],
        _ when name.StartsWith("Le ", StringComparison.Ordinal) => "du " + name[3..],
        _ when name.Length > 0 && "AEIOUYÉÈaeiouyéèh".Contains(name[0]) => "d'" + name,
        _ => "de " + name,
    };

    /// <summary>Points de vie d'un monstre selon ses niveaux gagnés : +15 % par niveau.</summary>
    public static int ScaledHp(int baseHp, int bonusLevels) => (int)Math.Round(baseHp * (1 + 0.15 * Math.Max(0, bonusLevels)), MidpointRounding.AwayFromZero);
}
