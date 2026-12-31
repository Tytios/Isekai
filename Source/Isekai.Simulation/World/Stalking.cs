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

    /// <summary>Accroupi, il avance à pas comptés.</summary>
    Crouching,

    /// <summary>Accroupi, sans bouger.</summary>
    Hiding,
}

/// <summary>Sens d'une espèce (distances en mètres, angle en degrés).</summary>
/// <param name="SightRange">Portée de la vue.</param>
/// <param name="SightHalfAngle">Demi-angle de vision : au-delà, c'est l'angle mort.</param>
/// <param name="HearingRange">Distance à laquelle elle entend un marcheur, même dans son dos.</param>
/// <param name="SmellRange">Distance à laquelle elle sent le héros, où qu'il soit et si discret soit-il ; 0 : elle n'a pas de flair.</param>
public readonly record struct Senses(float SightRange, float SightHalfAngle, float HearingRange, float SmellRange = 0f)
{
    /// <summary>Les mêmes sens, plus aiguisés (l'alpha d'une meute) ; l'angle mort reste le même.</summary>
    public Senses Sharpened(float factor) => this with { SightRange = SightRange * factor, HearingRange = HearingRange * factor, SmellRange = SmellRange * factor };

    /// <summary>Endormie : elle ne voit rien, entend mal, et son flair ne la réveille pas.</summary>
    public Senses Asleep() => new(0f, 0f, HearingRange * 0.6f);
}

/// <summary>Ce qu'une créature perçoit à un instant.</summary>
/// <param name="Rate">Voir <see cref="Stalking.NoticeRate"/>.</param>
/// <param name="Seen">Elle le voit, ou le sent.</param>
/// <param name="Loudness">Force du bruit à son oreille : 0, rien ; 1, tout contre elle.</param>
public readonly record struct Perception(float Rate, bool Seen, float Loudness)
{
    /// <summary>
    /// Jusqu'où monte sa vigilance. Un bruit seul l'intrigue et la fait venir, il ne lui dit pas qui c'est ; à moins qu'on
    /// ne lui coure dans les jambes.
    /// </summary>
    public float Ceiling => Seen || Loudness >= Stalking.TooClose ? 1f : 0.95f;
}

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

    /// <summary>Accroupi, on ne le voit que d'aussi près (part de la portée de la vue)…</summary>
    public const float CrouchSight = 0.65f;

    /// <summary>… et ses pas ne portent presque plus (part de la portée de l'ouïe).</summary>
    public const float CrouchNoise = 0.3f;

    /// <summary>Les sens d'un alpha, par rapport aux siens.</summary>
    public const float AlphaSenses = 1.15f;

    /// <summary>Allure du héros accroupi, par rapport à la marche.</summary>
    public const float CrouchSpeed = 0.5f;

    /// <summary>À partir de cette force, plus de doute : le bruit est juste derrière elle.</summary>
    public const float TooClose = 0.6f;

    /// <summary>Elle vérifie d'où venait le bruit, puis attend un peu avant de repartir (secondes).</summary>
    public const float InquirySeconds = 9f;

    /// <summary>
    /// Jusqu'où une créature poursuit, en mètres depuis l'endroit où elle s'est lancée. Les plus tenaces, qui oublient
    /// lentement, vont plus loin ; aucune ne suit le héros à l'infini.
    /// </summary>
    public static float ChaseRange(float memory, bool alpha) => (30f + (4f * memory)) * (alpha ? 1.3f : 1f);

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
        => Perceive(senses, distance, angle, pace, clearSight, darkness).Rate;

    /// <inheritdoc cref="NoticeRate"/>
    public static Perception Perceive(Senses senses, float distance, float angle, HeroPace pace, bool clearSight, float darkness = 0f)
    {
        float rate = 0f, loudness = 0f;
        bool seen = false;
        bool low = pace is HeroPace.Crouching or HeroPace.Hiding;
        float sight = senses.SightRange * (1f - ((1f - NightSight) * Math.Clamp(darkness, 0f, 1f))) * (low ? CrouchSight : 1f);
        if (clearSight && distance <= sight && angle <= senses.SightHalfAngle)
        {
            seen = true;
            float nearness = 1f - (distance / sight);
            float glaring = pace switch { HeroPace.Still => 0.6f, HeroPace.Sprinting => 1.6f, HeroPace.Crouching => 0.55f, HeroPace.Hiding => 0.3f, _ => 1f };
            rate = (0.45f + (2.1f * nearness)) * glaring;
        }

        float hearing = senses.HearingRange * NoiseOf(pace);
        if (hearing > 0f && distance <= hearing)
        {
            // Une course s'entend tout de suite ; un pas, seulement si on y prête attention.
            loudness = 1f - (distance / hearing);
            rate = Math.Max(rate, pace == HeroPace.Sprinting ? 1.6f + (2f * loudness) : 0.7f + (1.2f * loudness));
        }

        if (distance <= senses.SmellRange)
        {
            // Le flair n'a ni angle mort ni nuit, et s'accroupir n'y change rien : contre une bête, il faut
            // faire vite. Il s'ajoute au reste, sans quoi un loup n'entendrait pas mieux qu'un bandit.
            seen = true;
            rate += 0.22f + (0.55f * (1f - (distance / senses.SmellRange)));
        }

        return new Perception(rate, seen, loudness);
    }

    /// <summary>Jusqu'où porte cette allure, par rapport à un pas ordinaire.</summary>
    public static float NoiseOf(HeroPace pace) => pace switch { HeroPace.Still or HeroPace.Hiding => 0f, HeroPace.Sprinting => SprintNoise, HeroPace.Crouching => CrouchNoise, _ => 1f };

    /// <summary>
    /// Chez elle, une créature devine l'intrus même dans son dos : aussi vite que si elle le voyait, mais sans être sûre.
    /// Elle va vérifier.
    /// </summary>
    /// <param name="felt">Ce qu'elle perçoit vraiment.</param>
    /// <param name="facing">Ce qu'elle percevrait en le regardant.</param>
    public static Perception Hunch(Perception felt, Perception facing)
        => facing.Seen ? new Perception(Math.Max(felt.Rate, facing.Rate), false, Math.Max(felt.Loudness, 0.1f)) : felt;

    /// <summary>
    /// Attiré loin de sa salle, un garde se bat seul ; près des siens, ou s'il a vu venir le coup, tous s'en mêlent.
    /// </summary>
    /// <param name="fromRoom">Distance entre lui et le centre de sa salle.</param>
    /// <param name="radius">Rayon de cette salle.</param>
    /// <param name="alerted">Il a repéré le héros.</param>
    public static bool IsAlone(float fromRoom, float radius, bool alerted) => !alerted && fromRoom > radius + 1.5f;

    /// <summary>Qui joue en premier quand ils se rejoignent ? Le premier des deux qui s'est lancé sur l'autre.</summary>
    /// <param name="hunted">La créature a repéré le héros et le charge.</param>
    /// <param name="heroChargedFirst">Il avait choisi de l'attaquer avant qu'elle ne le repère.</param>
    public static bool HeroStrikesFirst(bool hunted, bool heroChargedFirst) => !hunted || heroChargedFirst;

    /// <summary>Le coup part-il de l'ombre ? Il faut être accroupi, et n'avoir donné l'alerte à personne.</summary>
    public static bool IsSneakAttack(HeroPace pace, bool alerted) => !alerted && pace is (HeroPace.Crouching or HeroPace.Hiding);
}

/// <summary>
/// Vigilance d'une créature : monte tant qu'elle perçoit le héros, retombe ensuite. Pleine, elle passe
/// en alerte, et n'en sort qu'après l'avoir perdu un moment.
/// </summary>
public sealed class Awareness
{
    /// <summary>À partir d'ici, elle se doute de quelque chose et cherche des yeux.</summary>
    public const float SuspiciousFrom = 0.35f;

    /// <summary>
    /// À partir d'ici, elle se retourne pour voir. Entre les deux, elle s'arrête et tend l'oreille : c'est le
    /// moment de se figer, pas encore celui d'être pris.
    /// </summary>
    public const float TurnsFrom = 0.75f;

    private const float Forgetting = 0.35f;
    private float _lostFor;

    /// <summary>De 0 (tranquille) à 1 (elle l'a repéré).</summary>
    public float Level { get; private set; }

    public bool Alerted { get; private set; }

    public bool Suspicious => !Alerted && Level >= SuspiciousFrom;

    /// <summary>Elle se retourne vers ce qu'elle a cru percevoir.</summary>
    public bool Searching => !Alerted && Level >= TurnsFrom;

    /// <summary>Fait avancer le temps.</summary>
    /// <param name="rate">Voir <see cref="Stalking.NoticeRate"/>.</param>
    /// <param name="seconds">Temps écoulé.</param>
    /// <param name="memory">Secondes pendant lesquelles elle reste en alerte sans plus rien percevoir.</param>
    /// <param name="ceiling">Voir <see cref="Perception.Ceiling"/>.</param>
    /// <returns>Vrai à l'instant où elle repère le héros.</returns>
    public bool Tick(float rate, float seconds, float memory, float ceiling = 1f)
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

        Level = rate > 0f ? Math.Max(Level, Math.Min(ceiling, Level + (rate * seconds))) : Math.Max(0f, Level - (Forgetting * seconds));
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

    /// <summary>Recopie la vigilance décidée ailleurs : sous terre, c'est l'hôte qui sait ce que voient les gardes.</summary>
    public void Mirror(float level, bool alerted)
    {
        Level = Math.Clamp(level, 0f, 1f);
        Alerted = alerted;
        _lostFor = 0f;
    }

    public void Reset()
    {
        Alerted = false;
        Level = 0f;
        _lostFor = 0f;
    }
}
