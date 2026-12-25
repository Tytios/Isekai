using Godot;

namespace Isekai.Core;

/// <summary>Finesse de l'image, choisie dans les options.</summary>
public enum GraphicsQuality
{
    /// <summary>Ordinateur modeste ou puce graphique intégrée.</summary>
    Light,

    Balanced,

    /// <summary>L'image voulue par le jeu.</summary>
    Fine,
}

/// <summary>Lissage des bords (anticrénelage), du plus léger au plus propre.</summary>
public enum Smoothing
{
    None,
    Fxaa,
    Smaa,
    Msaa,
    Taa,
}

/// <summary>Définition de l'image calculée : entière, ou plus petite puis agrandie.</summary>
public enum Upscaling
{
    Native,
    Fsr1,
    Fsr2Quality,
    Fsr2Balanced,
    Fsr2Performance,
}

/// <summary>
/// Ce que chaque finesse coûte et garde. On retire d'abord ce qui se voit le moins : rebonds de
/// lumière, finesse des ombres, puis la brume en volume ; les couleurs et la lumière du lieu restent.
/// </summary>
public static class GraphicsProfile
{
    /// <summary>Premier lancement : une puce intégrée au processeur ne tient pas l'image la plus fine.</summary>
    public static GraphicsQuality Suggested => RenderingServer.GetVideoAdapterType() switch
    {
        RenderingDevice.DeviceType.IntegratedGpu or RenderingDevice.DeviceType.VirtualGpu or RenderingDevice.DeviceType.Cpu => GraphicsQuality.Light,
        _ => GraphicsQuality.Fine,
    };

    /// <summary>Lissage des bords que chaque finesse propose.</summary>
    public static Smoothing SmoothingOf(GraphicsQuality quality) => quality switch
    {
        GraphicsQuality.Light => Smoothing.Fxaa,
        GraphicsQuality.Balanced => Smoothing.Smaa,
        _ => Smoothing.Msaa,
    };

    /// <summary>Définition que chaque finesse propose.</summary>
    public static Upscaling UpscalingOf(GraphicsQuality quality) => quality switch
    {
        GraphicsQuality.Light => Upscaling.Fsr1,
        _ => Upscaling.Native,
    };

    /// <summary>Réglages de la fenêtre : taille de l'image calculée, bords lissés, grain des ombres.</summary>
    /// <remarks>
    /// FSR 2 reconstruit l'image à partir des précédentes et lisse déjà les bords : un second lissage ne
    /// ferait que la rendre floue. Godot ne propose ni DLSS, ni FSR 3 ou 4, ni génération d'images.
    /// </remarks>
    public static void Apply(Viewport window, GraphicsQuality quality, Smoothing smoothing, Upscaling upscaling)
    {
        bool rebuilt = IsTemporal(upscaling);
        window.Scaling3DMode = rebuilt ? Viewport.Scaling3DModeEnum.Fsr2 : upscaling == Upscaling.Fsr1 ? Viewport.Scaling3DModeEnum.Fsr : Viewport.Scaling3DModeEnum.Bilinear;
        window.Scaling3DScale = upscaling switch
        {
            Upscaling.Fsr1 or Upscaling.Fsr2Quality => 0.67f,
            Upscaling.Fsr2Balanced => 0.59f,
            Upscaling.Fsr2Performance => 0.5f,
            _ => 1f,
        };
        window.UseTaa = !rebuilt && smoothing == Smoothing.Taa;
        window.Msaa3D = !rebuilt && smoothing == Smoothing.Msaa ? Viewport.Msaa.Msaa4X : Viewport.Msaa.Disabled;
        window.ScreenSpaceAA = rebuilt ? Viewport.ScreenSpaceAAEnum.Disabled : smoothing switch
        {
            Smoothing.Fxaa => Viewport.ScreenSpaceAAEnum.Fxaa,
            Smoothing.Smaa => Viewport.ScreenSpaceAAEnum.Smaa,
            _ => Viewport.ScreenSpaceAAEnum.Disabled,
        };
        RenderingServer.DirectionalShadowAtlasSetSize(quality switch { GraphicsQuality.Light => 2048, GraphicsQuality.Balanced => 4096, _ => 8192 }, false);
        RenderingServer.DirectionalSoftShadowFilterSetQuality(quality switch
        {
            GraphicsQuality.Light => RenderingServer.ShadowQuality.SoftVeryLow,
            GraphicsQuality.Balanced => RenderingServer.ShadowQuality.SoftLow,
            _ => RenderingServer.ShadowQuality.SoftMedium,
        });
    }

    /// <summary>FSR 2 travaille sur plusieurs images de suite, et lisse les bords lui-même.</summary>
    public static bool IsTemporal(Upscaling upscaling) => upscaling >= Upscaling.Fsr2Quality;

    /// <summary>Réglages d'un lieu. Ce que le lieu n'allume pas (rebonds, brume) reste éteint.</summary>
    public static void Apply(Environment air, GraphicsQuality quality, bool bounce, bool mist)
    {
        air.SsaoEnabled = quality != GraphicsQuality.Light;
        air.SsilEnabled = bounce && quality == GraphicsQuality.Fine;
        air.VolumetricFogEnabled = mist && quality != GraphicsQuality.Light;
    }
}
