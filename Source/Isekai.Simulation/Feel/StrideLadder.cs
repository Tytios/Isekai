using System;
using System.Collections.Generic;

namespace Isekai.Simulation.Feel;

/// <summary>Une allure enregistrée, et la vitesse à laquelle on la montre telle quelle.</summary>
/// <param name="Clip">Nom de l'animation.</param>
/// <param name="Speed">Vitesse où elle est pure, en m/s.</param>
/// <param name="Length">Chemin parcouru en une foulée, en mètres.</param>
/// <param name="Seconds">Durée d'une foulée telle qu'enregistrée.</param>
public readonly record struct Stride(string Clip, float Speed, float Length, float Seconds);

/// <summary>Le dosage à une vitesse donnée.</summary>
/// <param name="Lower">Allure du dessous.</param>
/// <param name="Upper">Allure du dessus (la même que <paramref name="Lower"/> aux deux bouts).</param>
/// <param name="Share">Part de l'allure du dessus, de 0 à 1.</param>
/// <param name="Still">Part de la pose de repos : à très petite vitesse, les pas raccourcissent.</param>
/// <param name="Length">Longueur de la foulée obtenue, en mètres.</param>
/// <param name="Seconds">Durée naturelle de cette foulée.</param>
public readonly record struct StrideMix(string Lower, string Upper, float Share, float Still, float Length, float Seconds)
{
    /// <summary>Foulées par seconde pour que les pieds ne glissent pas à cette vitesse.</summary>
    public float Cadence(float speed) => Math.Clamp(speed / Length * Seconds, 0.55f, 1.7f) / Seconds;
}

/// <summary>
/// Les allures d'un corps, de la plus lente à la plus rapide. Entre deux, il ne saute pas de l'une à l'autre : il
/// passe par tous les dosages intermédiaires, posture et longueur du pas comprises.
/// </summary>
public sealed class StrideLadder
{
    /// <summary>Sous cette part de la vitesse de marche, la foulée raccourcit au lieu de ralentir encore.</summary>
    private const float FullStepFrom = 0.6f;
    private const float ShortestStep = 0.15f;
    private const float RungsPerSecond = 4.5f;

    private readonly IReadOnlyList<Stride> _strides;
    private readonly bool _brief;

    /// <param name="strides">Allures par vitesse croissante ; une même allure peut y tenir un palier (deux fois de suite).</param>
    /// <param name="brief">
    /// Passage resserré : à quatre pattes, le pas, le trot et le galop posent les pattes dans un ordre différent. Un
    /// mélange tenu longtemps y ferait une démarche qui n'existe pas ; on ne fait donc que le traverser.
    /// </param>
    public StrideLadder(IReadOnlyList<Stride> strides, bool brief = false)
    {
        if (strides.Count == 0)
        {
            throw new ArgumentException("Il faut au moins une allure.", nameof(strides));
        }

        _strides = strides;
        _brief = brief;
    }

    /// <summary>
    /// Barreau visé à cette vitesse : 0 pour la première allure, 1 pour la suivante, 0,5 à mi-chemin ; sous zéro, les
    /// pas raccourcissent.
    /// </summary>
    public float RungAt(float speed)
    {
        int above = 0;
        while (above < _strides.Count && _strides[above].Speed < speed)
        {
            above++;
        }

        if (above == 0)
        {
            return Math.Clamp(speed / (_strides[0].Speed * FullStepFrom), ShortestStep, 1f) - 1f;
        }

        if (above == _strides.Count)
        {
            return above - 1;
        }

        float share = (speed - _strides[above - 1].Speed) / (_strides[above].Speed - _strides[above - 1].Speed);
        return above - 1 + (_brief ? Math.Clamp(((share - 0.5f) * 3f) + 0.5f, 0f, 1f) : share);
    }

    /// <summary>
    /// Rapproche un barreau de celui que demande la vitesse. En douceur et jamais trop vite : sur un arrêt net, le corps
    /// traverserait sinon plusieurs allures en une image.
    /// </summary>
    public float Climb(float rung, float speed, float seconds)
    {
        float gap = (RungAt(speed) - rung) * (1f - MathF.Exp(-9f * seconds));
        float most = RungsPerSecond * seconds;
        return rung + Math.Clamp(gap, -most, most);
    }

    /// <summary>Le dosage à un barreau donné.</summary>
    public StrideMix MixAt(float rung)
    {
        if (rung < 0f)
        {
            Stride slowest = _strides[0];
            float step = Math.Max(ShortestStep, 1f + rung);
            return new StrideMix(slowest.Clip, slowest.Clip, 0f, 1f - step, slowest.Length * step, slowest.Seconds);
        }

        int below = Math.Min((int)rung, _strides.Count - 1);
        Stride lower = _strides[below], upper = _strides[Math.Min(below + 1, _strides.Count - 1)];
        float share = Math.Min(rung - below, 1f);
        return new StrideMix(lower.Clip, upper.Clip, share, 0f, Between(lower.Length, upper.Length, share), Between(lower.Seconds, upper.Seconds, share));
    }

    /// <summary>Le dosage d'un corps lancé depuis longtemps à cette vitesse.</summary>
    public StrideMix At(float speed) => MixAt(RungAt(speed));

    private static float Between(float from, float to, float share) => from + ((to - from) * share);
}
