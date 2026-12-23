using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Common;

namespace Isekai.Simulation.Progression;

/// <summary>Réglages de la magie du héros (données : <c>Data/magic_rules.tres</c>).</summary>
public sealed record MagicRules
{
    /// <summary>Mana du noyau quand il s'éveille.</summary>
    public int StartingMana { get; init; } = 1;

    /// <summary>Mana que nul n'a jamais dépassé.</summary>
    public int MostMana { get; init; } = 30;

    /// <summary>Méditations utiles par jour : au-delà, l'esprit sature.</summary>
    public int SessionsPerDay { get; init; } = 3;

    /// <summary>Points de mana maximum gagnés par jour.</summary>
    public int ManaPerDay { get; init; } = 1;

    /// <summary>Progrès d'une méditation parfaite (une moins bonne en donne une part).</summary>
    public int SessionProgress { get; init; } = 100;

    /// <summary>Progrès pour passer de 1 à 2 points de mana.</summary>
    public int FirstManaStep { get; init; } = 120;

    /// <summary>Progrès ajouté à chaque point suivant : le noyau s'élargit de plus en plus lentement.</summary>
    public int ManaStepGrowth { get; init; } = 45;

    /// <summary>XP de magie pour un sort lancé en combat.</summary>
    public int XpPerCast { get; init; } = 10;

    /// <summary>XP de magie d'une méditation parfaite.</summary>
    public int XpPerSession { get; init; } = 8;

    /// <summary>XP totale demandée pour les niveaux 2, 3, 4…</summary>
    public IReadOnlyList<int> LevelThresholds { get; init; } = new[] { 40, 110, 230, 420, 700, 1100, 1700, 2500, 3600 };

    /// <summary>Chance, au premier monstre tué, qu'il lâche un fragment de sort (en dix-millièmes).</summary>
    public int FragmentChance { get; init; } = 50;

    /// <summary>Chance ajoutée à chaque monstre tué sans rien trouver : la malchance ne dure pas toujours.</summary>
    public int FragmentPatience { get; init; } = 5;

    /// <summary>Dégâts des sorts ajoutés par niveau de magie du héros.</summary>
    public int PowerPerLevel { get; init; } = 1;

    /// <summary>Niveau de magie à partir duquel un maître accepte de recevoir le héros.</summary>
    public int MasterLevel { get; init; } = 3;
}

/// <summary>Sauvegarde de la magie du héros (absente : il n'a rien éveillé).</summary>
public sealed record MagicSave(int MaxMana, int Mana, int Progress, int Xp, int Day, int Sessions, int Gained, int Searched = 0);

/// <summary>Ce qu'a donné une méditation.</summary>
/// <param name="Progress">Progrès du noyau.</param>
/// <param name="ManaGained">Points de mana gagnés pour de bon.</param>
/// <param name="Xp">XP de magie.</param>
/// <param name="LevelsGained">Niveaux de magie gagnés.</param>
public sealed record MeditationResult(int Progress, int ManaGained, int Xp, int LevelsGained);

/// <summary>
/// La voie du noyau. Tout le monde croit la magie innée ; le héros, né sans don, trouve une autre route :
/// un premier fragment de sort réveille en lui un noyau d'<b>un seul</b> point de mana, qu'il élargit à force
/// de souffle et de concentration, un peu chaque jour.
/// </summary>
/// <remarks>
/// L'XP de magie est à part de celle du personnage : elle vient des sorts lancés et des méditations, et c'est
/// elle qui décide si un maître accepte de le recevoir.
/// </remarks>
public sealed class MagicPath
{
    private int _day = -1;
    private int _sessions;
    private int _gained;

    public MagicPath(MagicRules rules, MagicSave? save = null)
    {
        Rules = rules;
        if (save is not null)
        {
            MaxMana = Math.Clamp(save.MaxMana, 0, rules.MostMana);
            Mana = Math.Clamp(save.Mana, 0, MaxMana);
            Progress = Math.Max(0, save.Progress);
            Xp = Math.Max(0, save.Xp);
            (_day, _sessions, _gained) = (save.Day, save.Sessions, save.Gained);
            Searched = Math.Max(0, save.Searched);
        }
    }

    public MagicRules Rules { get; }

    /// <summary>Le noyau est-il éveillé ? Sinon, aucune magie n'est possible.</summary>
    public bool Awakened => MaxMana > 0;

    public int MaxMana { get; private set; }

    public int Mana { get; private set; }

    /// <summary>Progrès vers le prochain point de mana.</summary>
    public int Progress { get; private set; }

    /// <summary>Progrès demandé pour le prochain point (0 : noyau à son apogée).</summary>
    public int NextStep => MaxMana >= Rules.MostMana ? 0 : Rules.FirstManaStep + (Rules.ManaStepGrowth * Math.Max(0, MaxMana - 1));

    public int Xp { get; private set; }

    public int Level => 1 + Rules.LevelThresholds.Count(t => Xp >= t);

    /// <summary>XP totale du prochain niveau, ou <c>null</c> au sommet.</summary>
    public int? NextLevelXp => Level <= Rules.LevelThresholds.Count ? Rules.LevelThresholds[Level - 1] : null;

    /// <summary>Un maître accepterait-il de le recevoir ?</summary>
    public bool WorthyOfMaster => Awakened && Level >= Rules.MasterLevel;

    /// <summary>Monstres tués avant l'éveil, sans trouver de fragment.</summary>
    public int Searched { get; private set; }

    /// <summary>Ce que la magie du héros ajoute à ses sorts.</summary>
    public int Power => Awakened ? Level * Rules.PowerPerLevel : 0;

    /// <summary>
    /// Un monstre faible vient de mourir : portait-il un fragment de sort ? Très rare, mais un peu moins à
    /// chaque échec. Toujours faux une fois le noyau éveillé.
    /// </summary>
    public bool SearchFragment(IRandom random)
    {
        if (Awakened)
        {
            return false;
        }

        int chance = Rules.FragmentChance + (Rules.FragmentPatience * Searched++);
        return random.Next(0, 10_000) < chance;
    }

    /// <summary>Le premier fragment de magie ouvre le noyau. Vrai la première fois.</summary>
    public bool Awaken()
    {
        if (Awakened)
        {
            return false;
        }

        MaxMana = Math.Max(1, Rules.StartingMana);
        Mana = MaxMana;
        return true;
    }

    /// <summary>Méditations encore utiles ce jour-là.</summary>
    public int SessionsLeft(int day) => !Awakened ? 0 : day == _day ? Math.Max(0, Rules.SessionsPerDay - _sessions) : Rules.SessionsPerDay;

    /// <summary>Le noyau peut-il encore s'élargir ce jour-là ? (Sinon le progrès s'accumule, sans déborder.)</summary>
    public bool CanGrow(int day) => MaxMana < Rules.MostMana && (day != _day || _gained < Rules.ManaPerDay);

    /// <summary>
    /// Une méditation : elle remplit le noyau et l'élargit selon la qualité de la concentration (0 à 1).
    /// <c>null</c> si l'esprit sature déjà pour aujourd'hui.
    /// </summary>
    public MeditationResult? Meditate(int day, float quality)
    {
        if (SessionsLeft(day) == 0)
        {
            return null;
        }

        if (day != _day)
        {
            (_day, _sessions, _gained) = (day, 0, 0);
        }

        _sessions++;
        quality = Math.Clamp(quality, 0f, 1f);
        int progress = (int)MathF.Round(Rules.SessionProgress * quality);
        Progress += progress;
        int gained = 0;
        while (NextStep > 0 && Progress >= NextStep && _gained < Rules.ManaPerDay)
        {
            Progress -= NextStep;
            MaxMana++;
            _gained++;
            gained++;
        }

        // Le jour est plein : le progrès attend demain au bord du seuil, il ne s'empile pas.
        Progress = Math.Min(Progress, NextStep);
        // Une séance ratée ne vide rien, mais ne remplit qu'en partie.
        Mana = Math.Min(MaxMana, Mana + (int)MathF.Ceiling(MaxMana * quality));
        int xp = (int)MathF.Round(Rules.XpPerSession * quality);
        return new MeditationResult(progress, gained, xp, Earn(xp));
    }

    /// <summary>Après un combat : mana restant et sorts lancés. Renvoie les niveaux de magie gagnés.</summary>
    public int AfterCombat(int manaLeft, int casts)
    {
        if (!Awakened)
        {
            return 0;
        }

        Mana = Math.Clamp(manaLeft, 0, MaxMana);
        return Earn(casts * Rules.XpPerCast);
    }

    /// <summary>Une vraie nuit de sommeil remplit le noyau.</summary>
    public void Rest() => Mana = MaxMana;

    /// <summary>Fait gagner de l'XP de magie ; renvoie les niveaux gagnés.</summary>
    public int Earn(int xp)
    {
        int before = Level;
        Xp += Math.Max(0, xp);
        return Level - before;
    }

    public MagicSave? Capture() => Awakened || Searched > 0 ? new MagicSave(MaxMana, Mana, Progress, Xp, _day, _sessions, _gained, Searched) : null;
}

/// <summary>
/// La séance de concentration, sans affichage. Le souffle fait grandir et rétrécir un cercle ; le joueur tient
/// la touche pour inspirer (son propre cercle grandit) et la relâche pour expirer. Plus les deux cercles
/// restent confondus, meilleure est la séance. Des pensées parasites viennent secouer le souffle.
/// </summary>
public sealed class Meditation
{
    /// <summary>Durée d'un souffle complet, en secondes.</summary>
    public const float Breath = 5f;

    private const float Rise = 0.62f;
    private readonly float _tolerance;
    private float _good;
    private float _velocity;
    private float _next;

    /// <param name="maxMana">Taille du noyau : plus il est large, plus il faut être précis.</param>
    /// <param name="breaths">Nombre de souffles de la séance.</param>
    public Meditation(int maxMana, int breaths = 5)
    {
        Duration = breaths * Breath;
        _tolerance = Math.Max(0.1f, 0.2f - (0.004f * maxMana));
        _next = Breath * 1.6f;
    }

    public float Duration { get; }

    public float Time { get; private set; }

    public bool IsOver => Time >= Duration;

    /// <summary>Taille du cercle à suivre (0 : poumons vides, 1 : pleins).</summary>
    public float Target => 0.5f - (0.5f * MathF.Cos(Time / Breath * MathF.Tau));

    /// <summary>Taille du cercle du joueur.</summary>
    public float Lungs { get; private set; }

    /// <summary>Écart toléré.</summary>
    public float Tolerance => _tolerance;

    /// <summary>Le souffle est-il juste en ce moment ?</summary>
    public bool InTune => MathF.Abs(Lungs - Target) <= _tolerance;

    /// <summary>Nombre de pensées parasites passées (l'affichage en montre une à chaque nouvelle).</summary>
    public int Thoughts { get; private set; }

    /// <summary>Qualité de la séance jusqu'ici, de 0 à 1. Le premier demi-souffle, où l'on se cale, ne compte pas.</summary>
    public float Quality => Time <= Breath / 2f ? 0f : Math.Clamp(_good / (Time - (Breath / 2f)) / 0.8f, 0f, 1f);

    /// <summary>Avance la séance. <paramref name="inhaling"/> : le joueur tient la touche.</summary>
    public void Advance(float delta, bool inhaling)
    {
        if (IsOver)
        {
            return;
        }

        delta = Math.Min(delta, Duration - Time);
        Time += delta;
        // Les poumons ont de l'inertie : on ne change pas de sens d'un coup.
        float wanted = inhaling ? Rise : -Rise;
        _velocity += (wanted - _velocity) * Math.Min(1f, delta * 7f);
        Lungs = Math.Clamp(Lungs + (_velocity * delta), 0f, 1f);
        if (Lungs is 0f or 1f)
        {
            _velocity = 0f;
        }

        if (Time >= _next && Duration - Time > 2f)
        {
            // Une pensée parasite coupe le souffle dans un sens, puis dans l'autre.
            Thoughts++;
            _next = Time + (Breath * 1.1f);
            _velocity += Thoughts % 2 == 0 ? 0.75f : -0.75f;
        }

        if (Time > Breath / 2f && InTune)
        {
            _good += delta;
        }
    }
}
