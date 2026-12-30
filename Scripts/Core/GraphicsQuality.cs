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

/// <summary>Définition de l'image calculée : entière, plus petite puis agrandie, ou plus grande puis réduite.</summary>
public enum Upscaling
{
    Native,
    Fsr2Quality,
    Fsr2Performance,

    /// <summary>Un quart de plus que l'écran de chaque côté, puis réduite : les bords les plus nets, pour une carte solide.</summary>
    Super,
}

/// <summary>Ce qui pousse au sol, du plus léger au plus fourni.</summary>
public enum Foliage
{
    /// <summary>Rien que le sol, les arbres et les rochers.</summary>
    None,

    /// <summary>Quelques touffes d'herbes hautes.</summary>
    Sparse,

    /// <summary>Herbe serrée, fleurs, feuilles mortes et cailloux autour du héros.</summary>
    Full,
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

    /// <summary>L'herbe que chaque finesse propose au premier lancement.</summary>
    public static Foliage FoliageOf(GraphicsQuality quality) => quality switch
    {
        GraphicsQuality.Light => Foliage.None,
        GraphicsQuality.Balanced => Foliage.Sparse,
        _ => Foliage.Full,
    };

    /// <summary>Lissage des bords que chaque finesse propose.</summary>
    public static Smoothing SmoothingOf(GraphicsQuality quality) => quality switch
    {
        GraphicsQuality.Light => Smoothing.Fxaa,
        GraphicsQuality.Balanced => Smoothing.Smaa,
        _ => Smoothing.Msaa,
    };

    /// <summary>Réglages de la fenêtre : taille de l'image calculée, bords lissés, grain des ombres.</summary>
    /// <remarks>
    /// FSR 2 reconstruit l'image à partir des précédentes et lisse déjà les bords : un second lissage ne
    /// ferait que la rendre floue. Godot ne propose ni DLSS, ni FSR 3 ou 4, ni génération d'images.
    /// </remarks>
    public static void Apply(Viewport window, GraphicsQuality quality, Smoothing smoothing, Upscaling upscaling)
    {
        bool rebuilt = IsTemporal(upscaling);
        window.Scaling3DMode = rebuilt ? Viewport.Scaling3DModeEnum.Fsr2 : Viewport.Scaling3DModeEnum.Bilinear;
        window.Scaling3DScale = upscaling switch
        {
            Upscaling.Fsr2Quality => 0.67f,
            Upscaling.Fsr2Performance => 0.5f,
            Upscaling.Super => 1.25f,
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
        // La lumière qui rebondit est douce par nature : à demi-finesse, on ne voit pas la différence, et la carte souffle.
        RenderingServer.GISetUseHalfResolution(true);
        RenderingServer.DirectionalShadowAtlasSetSize(quality switch { GraphicsQuality.Light => 2048, GraphicsQuality.Balanced => 4096, _ => 8192 }, false);
        RenderingServer.DirectionalSoftShadowFilterSetQuality(quality switch
        {
            GraphicsQuality.Light => RenderingServer.ShadowQuality.SoftVeryLow,
            GraphicsQuality.Balanced => RenderingServer.ShadowQuality.SoftLow,
            _ => RenderingServer.ShadowQuality.SoftMedium,
        });
    }

    /// <summary>FSR 2 travaille sur plusieurs images de suite, et lisse les bords lui-même.</summary>
    public static bool IsTemporal(Upscaling upscaling) => upscaling is Upscaling.Fsr2Quality or Upscaling.Fsr2Performance;

    /// <summary>Réglages d'un lieu. Ce que le lieu n'allume pas (rebonds, brume) reste éteint. « open » : à ciel ouvert.</summary>
    public static void Apply(Environment air, GraphicsQuality quality, bool bounce, bool mist, bool open = false)
    {
        air.SsaoEnabled = quality != GraphicsQuality.Light;
        air.SsilEnabled = bounce && quality == GraphicsQuality.Fine;
        air.VolumetricFogEnabled = mist && quality != GraphicsQuality.Light;
        // Sous un toit ou sous terre, elle remplace la lumière ambiante par presque rien : les visages disparaissent. Dehors seulement.
        air.SdfgiEnabled = open && Game.Instance.Settings.GlobalLight;
        if (air.SdfgiEnabled)
        {
            // Lumière globale : fine de près (une facette compte), sur la distance où l'on regarde vraiment.
            air.SdfgiCascades = 4;
            air.SdfgiMinCellSize = 0.2f;
            air.SdfgiUseOcclusion = true;
            air.SdfgiBounceFeedback = 0.5f;
            air.SdfgiReadSkyLight = true;
            air.SdfgiEnergy = 1.6f;
        }
    }

    /// <summary>
    /// Une lumière ambiante qui a un haut et un bas : froide d'en haut, chaude du sol. Chaque facette prend alors son propre
    /// ton, même à l'ombre. Pour les lieux sans ciel ; dehors, c'est le vrai ciel qui éclaire.
    /// </summary>
    /// <param name="air">L'air du lieu.</param>
    /// <param name="above">Ce qui tombe d'en haut.</param>
    /// <param name="below">Ce que le sol renvoie.</param>
    /// <param name="share">Part de l'ambiance qui vient de là (le reste garde sa couleur unie).</param>
    public static void Hemisphere(Environment air, Color above, Color below, float share)
    {
        Color middle = above.Lerp(below, 0.5f);
        air.Sky = new Sky
        {
            RadianceSize = Sky.RadianceSizeEnum.Size64,
            ProcessMode = Sky.ProcessModeEnum.Incremental,
            SkyMaterial = new ProceduralSkyMaterial { SkyTopColor = above, SkyHorizonColor = middle, GroundHorizonColor = middle, GroundBottomColor = below, SkyCurve = 0.6f, GroundCurve = 0.6f, SunAngleMax = 0f },
        };
        air.AmbientLightSource = Environment.AmbientSource.Sky;
        air.AmbientLightSkyContribution = share;
    }
}
