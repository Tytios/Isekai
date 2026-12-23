using System;

namespace Isekai.Simulation.World;

/// <summary>Ce que fait une créature quand elle repère le héros.</summary>
public enum Temperament
{
    /// <summary>Elle charge et le poursuit.</summary>
    Aggressive,

    /// <summary>Elle détale : il faut l'approcher par derrière.</summary>
    Timid,

    /// <summary>Elle l'ignore tant qu'il ne l'attaque pas.</summary>
    Placid,
}

/// <summary>Allure du héros : plus il va vite, plus il s'entend et se remarque.</summary>
public enum HeroPace
{
    Still,
    Walking,
    Sprinting,
}

/// <summary>Sens d'une espèce (distances en mètres, angle en degrés).</summary>
/// <param name="SightRange">Portée de la vue.</param>
/// <param name="SightHalfAngle">Demi-angle de vision : au-delà, c'est l'angle mort.</param>
/// <param name="HearingRange">Distance à laquelle elle entend un marcheur, même dans son dos.</param>
public readonly record struct Senses(float SightRange, float SightHalfAngle, float HearingRange);

/// <summary>
/// Détection en temps réel pendant l'exploration (notes de conception §9.1) : la vue a un angle mort,
/// l'ouïe n'en a pas. Sans moteur, donc testable et réutilisable par un serveur.
/// </summary>
public static class Stalking
{
    /// <summary>Le bruit d'une course porte bien plus loin que celui d'un pas.</summary>
    public const float SprintNoise = 2.5f;

    /// <summary>De nuit, la vue porte moins loin (à minuit : cette part de la portée).</summary>
    public const float NightSight = 0.65f;

    /// <summary>
    /// Vitesse à laquelle la créature se rend compte de la présence du héros, par seconde (1 : une
    /// seconde suffit). 0 : elle ne perçoit rien.
    /// </summary>
    /// <param name="senses">Ses sens.</param>
    /// <param name="distance">Distance du héros, en mètres.</param>
    /// <param name="angle">Angle entre son regard et le héros, en degrés (0 : pile en face).</param>
    /// <param name="pace">Allure du héros.</param>
    /// <param name="clearSight">Rien ne cache le héros (bosquet, colline).</param>
    /// <param name="darkness">Obscurité, de 0 (plein jour) à 1 (nuit noire).</param>
    public static float NoticeRate(Senses senses, float distance, float angle, HeroPace pace, bool clearSight, float darkness = 0f)
    {
        float rate = 0f;
        float sight = senses.SightRange * (1f - ((1f - NightSight) * Math.Clamp(darkness, 0f, 1f)));
        if (clearSight && distance <= sight && angle <= senses.SightHalfAngle)
        {
            float nearness = 1f - (distance / sight);
            float glaring = pace switch { HeroPace.Still => 0.6f, HeroPace.Sprinting => 1.6f, _ => 1f };
            rate = (0.45f + (2.1f * nearness)) * glaring;
        }

        float hearing = pace switch { HeroPace.Still => 0f, HeroPace.Sprinting => senses.HearingRange * SprintNoise, _ => senses.HearingRange };
        if (hearing > 0f && distance <= hearing)
        {
            rate = Math.Max(rate, 0.7f + (1.2f * (1f - (distance / hearing))));
        }

        return rate;
    }

    /// <summary>
    /// Qui joue en premier quand ils se rejoignent ? Le héros, sauf s'il se fait rattraper : une
    /// créature qui le chasse l'emporte s'il lui tourne le dos ou reste planté là.
    /// </summary>
    /// <param name="hunted">La créature l'a repéré et le chasse.</param>
    /// <param name="heroPace">Allure du héros.</param>
    /// <param name="heroAngle">Angle entre la marche du héros et la créature, en degrés.</param>
    public static bool HeroStrikesFirst(bool hunted, HeroPace heroPace, float heroAngle)
        => !hunted || (heroPace != HeroPace.Still && heroAngle <= 60f);
}

/// <summary>
/// Vigilance d'une créature : monte tant qu'elle perçoit le héros, retombe ensuite. Pleine, elle passe
/// en alerte, et n'en sort qu'après l'avoir perdu un moment.
/// </summary>
public sealed class Awareness
{
    /// <summary>À partir d'ici, elle se doute de quelque chose et cherche des yeux.</summary>
    public const float SuspiciousFrom = 0.35f;

    private const float Forgetting = 0.35f;
    private float _lostFor;

    /// <summary>De 0 (tranquille) à 1 (elle l'a repéré).</summary>
    public float Level { get; private set; }

    public bool Alerted { get; private set; }

    public bool Suspicious => !Alerted && Level >= SuspiciousFrom;

    /// <summary>Fait avancer le temps.</summary>
    /// <param name="rate">Voir <see cref="Stalking.NoticeRate"/>.</param>
    /// <param name="seconds">Temps écoulé.</param>
    /// <param name="memory">Secondes pendant lesquelles elle reste en alerte sans plus rien percevoir.</param>
    /// <returns>Vrai à l'instant où elle repère le héros.</returns>
    public bool Tick(float rate, float seconds, float memory)
    {
        if (Alerted)
        {
            _lostFor = rate > 0f ? 0f : _lostFor + seconds;
            if (_lostFor >= memory)
            {
                Alerted = false;
                // Elle se calme, mais reste sur ses gardes un instant.
                Level = 0.6f;
            }

            return false;
        }

        Level = rate > 0f ? Math.Min(1f, Level + (rate * seconds)) : Math.Max(0f, Level - (Forgetting * seconds));
        return Level >= 1f && Alert();
    }

    /// <summary>Alerte immédiate (un congénère a donné l'alarme, le héros vient de fuir).</summary>
    /// <returns>Vrai si elle ne l'était pas déjà.</returns>
    public bool Alert()
    {
        _lostFor = 0f;
        if (Alerted)
        {
            return false;
        }

        Alerted = true;
        Level = 1f;
        return true;
    }

    public void Reset()
    {
        Alerted = false;
        Level = 0f;
        _lostFor = 0f;
    }
}
