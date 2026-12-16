using System;

namespace Isekai.Simulation.Feel;

/// <summary>Sons de combat synthétisés (en attendant de vrais enregistrements).</summary>
public enum CombatSound
{
    /// <summary>Arme qui fend l'air.</summary>
    Swing,

    /// <summary>Coup qui porte sur de la chair ou du cuir.</summary>
    Hit,

    /// <summary>Coup lourd (coup préparé, coup fatal) : plus grave, plus long.</summary>
    HeavyHit,

    /// <summary>Coup sur une gelée (slime).</summary>
    Squish,

    /// <summary>Coup paré : choc métallique.</summary>
    Block,

    /// <summary>Corps qui tombe.</summary>
    Fall,
}

/// <summary>
/// Fabrique des sons courts à partir de bruit et d'oscillateurs, sans fichier audio.
/// </summary>
/// <remarks>
/// Pourquoi : le projet n'a encore que des sons d'interface. Ces sons de substitution donnent
/// déjà un retour sonore aux coups ; ils seront remplacés par des enregistrements libres ou ceux
/// de l'auteur. Chaque son mélange un « corps » (oscillateur grave qui descend) et une
/// « attaque » (bruit filtré très bref), avec une enveloppe exponentielle. Résultat : des
/// échantillons entre -1 et 1, normalisés.
/// </remarks>
public static class SoundSynth
{
    public const int SampleRate = 22050;

    public static float[] Make(CombatSound sound, int seed = 1)
    {
        var random = new Random(seed);
        float[] samples = sound switch
        {
            CombatSound.Swing => Swing(random),
            CombatSound.Hit => Thump(random, 0.16, 130, 55, 0.55f, 900),
            CombatSound.HeavyHit => Thump(random, 0.32, 95, 38, 0.65f, 600),
            CombatSound.Squish => Squish(random),
            CombatSound.Block => Clang(random),
            CombatSound.Fall => Thump(random, 0.38, 70, 30, 0.35f, 300),
            _ => Array.Empty<float>(),
        };
        Normalize(samples, 0.9f);
        return samples;
    }

    /// <summary>Choc : sinus grave qui chute en fréquence + bouffée de bruit filtré.</summary>
    private static float[] Thump(Random random, double seconds, double startHz, double endHz, float noiseMix, double noiseCutoffHz)
    {
        var data = new float[(int)(seconds * SampleRate)];
        double phase = 0;
        float low = 0;
        float alpha = LowPassAlpha(noiseCutoffHz);
        for (int i = 0; i < data.Length; i++)
        {
            double t = i / (double)SampleRate;
            double progress = t / seconds;
            double freq = endHz + (startHz - endHz) * Math.Exp(-progress * 6);
            phase += 2 * Math.PI * freq / SampleRate;
            float body = (float)(Math.Sin(phase) * Math.Exp(-progress * 5));
            low += alpha * (Noise(random) - low);
            float crack = low * (float)Math.Exp(-t * 60);
            data[i] = body * (1 - noiseMix) + crack * noiseMix * 3f;
        }

        return data;
    }

    /// <summary>Souffle : bruit dont le filtre s'ouvre puis se referme.</summary>
    private static float[] Swing(Random random)
    {
        var data = new float[(int)(0.22 * SampleRate)];
        float low = 0;
        for (int i = 0; i < data.Length; i++)
        {
            double progress = i / (double)data.Length;
            double bell = Math.Sin(Math.PI * progress);
            low += LowPassAlpha(400 + 2400 * bell) * (Noise(random) - low);
            data[i] = low * (float)(bell * bell);
        }

        return data;
    }

    /// <summary>Gelée : sinus qui monte puis descend (« bloup »), un peu de bruit humide.</summary>
    private static float[] Squish(Random random)
    {
        var data = new float[(int)(0.2 * SampleRate)];
        double phase = 0;
        float low = 0;
        for (int i = 0; i < data.Length; i++)
        {
            double progress = i / (double)data.Length;
            double freq = 180 + 260 * Math.Sin(Math.PI * progress);
            phase += 2 * Math.PI * freq / SampleRate;
            low += LowPassAlpha(1500) * (Noise(random) - low);
            float env = (float)Math.Exp(-progress * 4);
            data[i] = ((float)Math.Sin(phase) * 0.7f + low * 0.9f) * env;
        }

        return data;
    }

    /// <summary>Métal : partiels inharmoniques qui sonnent un peu, après un claquement bref.</summary>
    private static float[] Clang(Random random)
    {
        double[] partials = { 520, 1310, 2150, 3370 };
        var data = new float[(int)(0.35 * SampleRate)];
        for (int i = 0; i < data.Length; i++)
        {
            double t = i / (double)SampleRate;
            double ring = 0;
            for (int p = 0; p < partials.Length; p++)
            {
                ring += Math.Sin(2 * Math.PI * partials[p] * t) * Math.Exp(-t * (9 + p * 5)) / (p + 1);
            }

            data[i] = (float)ring + Noise(random) * (float)Math.Exp(-t * 120) * 0.8f;
        }

        return data;
    }

    private static float Noise(Random random) => (float)(random.NextDouble() * 2 - 1);

    /// <summary>Coefficient d'un filtre passe-bas à un pôle pour une fréquence de coupure.</summary>
    private static float LowPassAlpha(double cutoffHz)
    {
        double rc = 1 / (2 * Math.PI * cutoffHz);
        double dt = 1.0 / SampleRate;
        return (float)(dt / (rc + dt));
    }

    private static void Normalize(float[] data, float peak)
    {
        float max = 0;
        foreach (float sample in data)
        {
            max = Math.Max(max, Math.Abs(sample));
        }

        if (max <= 0)
        {
            return;
        }

        for (int i = 0; i < data.Length; i++)
        {
            data[i] *= peak / max;
        }
    }
}
