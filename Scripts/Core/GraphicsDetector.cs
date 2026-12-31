using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using Isekai.Simulation.Common;

namespace Isekai.Core;

/// <summary>
/// Trouve la finesse que cet ordinateur tient, en mesurant l'image du monde (demande de l'auteur, 31/12/2026). Une fois, derrière
/// l'écran de chargement du premier départ, ou quand on le demande dans les options.
/// </summary>
/// <remarks>
/// On mesure au lieu de reconnaître la carte par son nom : une liste de noms vieillit, et ne sait rien de l'écran, qui compte
/// autant. La synchronisation est coupée le temps de la mesure : une carte qui attend l'écran ralentit et paraît plus faible.
/// </remarks>
public static class GraphicsDetector
{
    /// <summary>Images laissées passer après un changement : la carte prépare ses matériaux et ses ombres.</summary>
    private const int Settling = 14;

    /// <summary>Images mesurées, et temps au bout duquel on n'attend plus : une carte à la peine se juge vite.</summary>
    private const int Samples = 32;
    private const ulong MostMilliseconds = 900;

    public static bool IsBusy { get; private set; }

    /// <summary>Une mesure n'a de sens que devant une vraie image.</summary>
    public static bool IsPossible => DisplayServer.GetName() != "headless";

    /// <summary>Mesure, choisit et retient. Renvoie le réglage gardé.</summary>
    public static async Task<GraphicsRung> Run(Viewport view)
    {
        SettingsService settings = Game.Instance.Settings;
        IsBusy = true;
        DisplayServer.VSyncMode sync = DisplayServer.WindowGetVsyncMode();
        Rid window = view.GetViewportRid();
        GraphicsRung rung = GraphicsRung.Fine;
        try
        {
            DisplayServer.WindowSetVsyncMode(DisplayServer.VSyncMode.Disabled);
            Engine.MaxFps = 0;
            RenderingServer.ViewportSetMeasureRenderTime(window, true);
            bool climbed = false;
            while (true)
            {
                settings.TryRung(rung);
                double cost = await Measure(view.GetTree(), window);
                Log.Info("Image", $"{rung} : {cost:0.0} ms par image.");
                if (GraphicsLadder.Next(rung, cost, climbed) is not { } next)
                {
                    break;
                }

                climbed |= next < rung;
                rung = next;
            }
        }
        finally
        {
            RenderingServer.ViewportSetMeasureRenderTime(window, false);
            DisplayServer.WindowSetVsyncMode(sync);
            Engine.MaxFps = settings.FrameLimit;
            IsBusy = false;
        }

        settings.KeepGraphics();
        Log.Info("Image", $"Réglage retenu : {rung} ({RenderingServer.GetVideoAdapterName()}).");
        return rung;
    }

    /// <summary>Le coût d'une image, en millisecondes : le plus lent de la carte graphique et du processeur.</summary>
    private static async Task<double> Measure(SceneTree tree, Rid window)
    {
        for (int i = 0; i < Settling; i++)
        {
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
        }

        var costs = new List<double>();
        ulong start = Time.GetTicksMsec(), last = Time.GetTicksUsec();
        while (costs.Count < Samples && Time.GetTicksMsec() - start < MostMilliseconds)
        {
            await tree.ToSignal(tree, SceneTree.SignalName.ProcessFrame);
            ulong now = Time.GetTicksUsec();
            double card = RenderingServer.ViewportGetMeasuredRenderTimeGpu(window);
            double processor = RenderingServer.ViewportGetMeasuredRenderTimeCpu(window) + RenderingServer.GetFrameSetupTimeCpu();
            // Certains pilotes ne disent rien : reste le temps entre deux images.
            costs.Add(card > 0 ? Math.Max(card, processor) : (now - last) / 1000.0);
            last = now;
        }

        // Le milieu : une image isolée qui traîne ne décide pas pour toutes.
        costs.Sort();
        return costs[costs.Count / 2];
    }
}
