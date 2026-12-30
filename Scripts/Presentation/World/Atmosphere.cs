using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Simulation.World;

namespace Isekai.Presentation.World;

/// <summary>
/// L'air du monde : heure du jour, soleil et lune, brume, lampadaires et fenêtres qui s'allument
/// le soir, lucioles, et étalonnage de l'image. Les ambiances sont des données
/// (<see cref="AtmosphereResource"/>).
/// </summary>
public partial class Atmosphere : Node3D
{
    private readonly List<LampView> _lamps = new();
    private readonly Dictionary<BaseMaterial3D, float> _windows = new();
    private AtmosphereResource _data = null!;
    private Environment _environment = null!;
    private ShaderMaterial _sky = null!;
    private Color _skyTop, _skyHorizon;
    private float _cover;
    private double _drift;
    private DirectionalLight3D _sun = null!;
    private ShaderMaterial _grade = null!;
    private GpuParticles3D _fireflies = null!;
    private OmniLight3D _heroLight = null!;
    private DirectionalLight3D _rim = null!;
    private PlaceLookResource _look = new();
    private float _combat;

    /// <summary>En combat, la nuit reste lisible : lumière d'ambiance relevée.</summary>
    public bool InCombat { get; set; }

    /// <summary>Le héros est dans un bâtiment : ni lucioles, ni lanterne.</summary>
    public bool Indoors { get; set; }

    /// <summary>Lucioles et lanterne suivent ce point (le héros).</summary>
    public Node3D? Focus { get; set; }

    /// <summary>Ambiance du moment.</summary>
    public SkyMoodResource Mood { get; private set; } = new();

    /// <summary>Obscurité, de 0 (plein jour) à 1 (nuit noire) : les lampes en sont la mesure.</summary>
    public float Darkness => Mood.Lamps;

    public static Atmosphere Create(AtmosphereResource data, WorldEnvironment environment, DirectionalLight3D sun)
    {
        var atmosphere = new Atmosphere { Name = "Atmosphere", _data = data, _sun = sun, _environment = environment.Environment };
        atmosphere.SetUpEnvironment();
        return atmosphere;
    }

    public void AddLamp(LampView lamp)
    {
        lamp.Setup(_data);
        _lamps.Add(lamp);
        lamp.TreeExiting += () => _lamps.Remove(lamp);
    }

    /// <summary>Retient les vitres et lanternes (matière « lueur ») de ces modèles : elles brillent la nuit.</summary>
    public void AdoptWindows(Node root)
    {
        foreach (MeshInstance3D mesh in root.FindChildren("*", nameof(MeshInstance3D), true, false).OfType<MeshInstance3D>())
        {
            for (int i = 0; i < (mesh.Mesh?.GetSurfaceCount() ?? 0); i++)
            {
                if (mesh.Mesh!.SurfaceGetMaterial(i) is BaseMaterial3D { ResourceName: "lueur" } glass)
                {
                    _windows.TryAdd(glass, glass.EmissionEnergyMultiplier);
                }
            }
        }
    }

    private Weather _weather;
    private float _flash;

    /// <summary>Le temps qu'il fait dehors, et la lueur d'un éclair.</summary>
    public void SetWeather(Weather weather, float flash) => (_weather, _flash) = (weather, flash);

    /// <summary>Couleur de la brume, éclaircie par le temps gris.</summary>
    public Color Mist { get; private set; }

    /// <summary>Le ciel se couvre : moins de soleil, un gris uni, un air plus épais.</summary>
    private void Overcast()
    {
        float amount = _weather.Strength;
        (float shade, float gray, float air) = _weather.Kind switch
        {
            WeatherKind.Rain => (0.55f, 0.6f, 1.6f),
            WeatherKind.Storm => (0.75f, 0.8f, 2.0f),
            WeatherKind.Snow => (0.45f, 0.75f, 2.2f),
            WeatherKind.Fog => (0.6f, 1f, 5.5f),
            _ => (0f, 0f, 1f),
        };
        _sun.LightEnergy *= 1f - (shade * amount);
        _sun.LightEnergy += _flash * 1.6f;
        _environment.AmbientLightEnergy *= 1f + (_flash * 0.8f);
        float light = Mood.SkyHorizon.Luminance;
        var cloud = new Color(light * 0.92f, light * 0.97f, light * 1.05f);
        _skyTop = _skyTop.Lerp(cloud * 0.8f, gray * amount);
        _skyHorizon = _skyHorizon.Lerp(cloud, gray * amount);
        _cover = Mathf.Lerp(FairCover, 1f, gray * amount);
        // De jour, la lumière vient de partout : pas d'ombres franches, mais jamais la nuit en plein midi.
        float day = 1f - Mood.Lamps;
        _environment.AmbientLightEnergy *= 1f + (0.75f * gray * amount * day);
        var haze = new Color(0.44f, 0.48f, 0.54f) * (_weather.Kind == WeatherKind.Fog ? 1f : 0.55f);
        Mist = Mood.MistColor.Lerp(haze * Mathf.Lerp(0.16f, 1f, day), gray * amount);
        _environment.FogLightColor = Mist;
        _environment.VolumetricFogAlbedo = Mist.Lerp(Colors.White, 0.25f);
        // En combat, on doit voir les cases du bout.
        float thick = Mathf.Lerp(1f, Mathf.Lerp(1f + ((air - 1f) * 0.45f), air, day), amount * (1f - (0.7f * _combat)));
        _environment.FogDensity *= thick;
        _environment.VolumetricFogDensity *= Mathf.Lerp(1f, thick, 0.6f);
    }

    /// <summary>Met le monde à l'heure (0 à 24).</summary>
    public void SetHour(double hour, float delta)
    {
        if (_data.Moods.Count == 0)
        {
            return;
        }

        (int from, int to, float blend) = DayCycle.Locate(_data.Moods.Select(m => m.Hour).ToList(), hour);
        Mood = _data.Moods[from].Blend(_data.Moods[to], blend);
        _combat = Mathf.MoveToward(_combat, InCombat ? 1f : 0f, delta * 2f);

        (float course, bool isSun) = DayCycle.Course(hour);
        // L'astre passe d'est en ouest ; près de l'horizon il faiblit, ce qui cache le relais soleil-lune.
        float height = Mathf.Sin(course * Mathf.Pi);
        _sun.Rotation = new Vector3(-Mathf.DegToRad(Mathf.Lerp(24f, 58f, height)), Mathf.DegToRad(Mathf.Lerp(-75f, 75f, course) + (isSun ? 35f : 80f)), 0f);
        _sun.LightColor = Mood.LightColor;
        _sun.LightEnergy = Mood.LightEnergy * Mathf.SmoothStep(0f, 0.14f, height);

        _environment.AmbientLightColor = Mood.AmbientColor.Lerp(new Color(0.42f, 0.47f, 0.60f), _combat * Mood.Lamps * 0.75f);
        // Le bleu du ciel, seul, ferait des ombres d'encre en plein midi.
        _environment.AmbientLightSkyContribution = Mathf.Lerp(0.25f, 0.6f, Mood.Lamps);
        _environment.AmbientLightEnergy = Mathf.Lerp(Mood.AmbientEnergy, Mathf.Max(Mood.AmbientEnergy, _data.CombatAmbientFloor), _combat);
        // La lumière globale remplace l'ambiance : de jour, il lui en faut plus pour la même douceur.
        _environment.SdfgiEnergy = Mathf.Lerp(2.7f, 1.6f, Mood.Lamps);
        _environment.TonemapExposure = Mood.Exposure * Mathf.Lerp(1f, 1.3f, _combat * Mood.Lamps);
        _environment.FogLightColor = Mood.MistColor;
        // La lune ne blanchit pas la brume comme le soleil : les arbres du fond devenaient gris clair en pleine nuit.
        _environment.FogSunScatter = Mathf.Lerp(0.12f, 0.02f, Mood.Lamps);
        _environment.FogDensity = Mood.MistDensity * Mathf.Lerp(1f, 0.35f, _combat);
        _environment.VolumetricFogAlbedo = Mood.MistColor.Lerp(Colors.White, 0.25f);
        _environment.VolumetricFogDensity = Mood.MistDensity * Mathf.Lerp(0.75f, 0.3f, _combat);
        _skyTop = Mood.SkyTop;
        _skyHorizon = Mood.SkyHorizon;
        // Le sol renvoie un peu de ce qu'il reçoit, en plus chaud : c'est ce qui sépare le dessous des choses de leur dessus.
        Color ground = new Color(0.62f, 0.47f, 0.33f) * Mathf.Lerp(1.15f, 0.42f, Mood.Lamps);
        Overcast();
        PaintSky(ground.Lerp(Mood.SkyHorizon, 0.25f), isSun, delta);
        Grade(delta);

        foreach (LampView lamp in _lamps)
        {
            lamp.SetLit(Mood.Lamps);
        }

        foreach ((BaseMaterial3D glass, float energy) in _windows)
        {
            glass.EmissionEnergyMultiplier = energy * Mathf.Lerp(0.12f, 2.6f, Mood.Lamps);
        }

        bool outside = !InCombat && !Indoors && Focus is not null;
        _fireflies.Emitting = outside && !_weather.IsFelt && _weather.Season != Season.Winter && Mood.Fireflies > 0.1f;
        _fireflies.AmountRatio = Mathf.Clamp(Mood.Fireflies, 0.05f, 1f);
        _heroLight.Visible = outside && Mood.Lamps > 0.02f;
        _heroLight.LightEnergy = 1.7f * Mood.Lamps;
        if (Focus is not null && IsInstanceValid(Focus))
        {
            _fireflies.GlobalPosition = Focus.GlobalPosition + Vector3.Up * 1.4f;
            _heroLight.GlobalPosition = Focus.GlobalPosition + new Vector3(0.5f, 1.9f, 0.5f);
        }
    }

    /// <summary>Beau temps : quelques nuages, jamais un ciel vide.</summary>
    private const float FairCover = 0.35f;

    /// <summary>Donne au ciel ses couleurs du moment. Les nuages prennent la lumière de l'astre, et l'ombre du haut du ciel.</summary>
    private void PaintSky(Color ground, bool isSun, float delta)
    {
        // Un tour du ciel en une cinquantaine de minutes ; plus vite quand le temps se gâte.
        _drift = Mathf.PosMod(_drift + (delta * 0.00033 * (1.0 + (2.0 * (_cover - FairCover)))), 1.0);
        float day = 1f - Mood.Lamps;
        Color white = Mood.LightColor.Lerp(Colors.White, 0.35f);
        Color bright = _skyHorizon.Lerp(white, Mathf.Lerp(0.05f, 0.75f, day) * (1f - (1.35f * (_cover - FairCover))));
        _sky.SetShaderParameter("top_color", _skyTop);
        _sky.SetShaderParameter("horizon_color", _skyHorizon);
        _sky.SetShaderParameter("ground_color", ground);
        _sky.SetShaderParameter("cloud_light", bright);
        _sky.SetShaderParameter("cloud_shade", _skyHorizon.Lerp(_skyTop, 0.45f));
        _sky.SetShaderParameter("cover", _cover);
        _sky.SetShaderParameter("star_light", Mathf.Clamp((Mood.Lamps - 0.55f) * 2f, 0f, 1f) * (1f - _weather.Strength));
        _sky.SetShaderParameter("moon", isSun ? 0f : 1f);
        _sky.SetShaderParameter("neutral", Mathf.Lerp(0.62f, 0f, Mood.Lamps));
        _sky.SetShaderParameter("drift", _drift);
    }

    /// <summary>Le lieu où l'on est (nom d'ambiance de sa fiche) ; inconnu ou vide : la nature.</summary>
    public string Place { get; set; } = string.Empty;

    /// <summary>Couleurs de l'image, selon l'heure et le lieu, et contre-jour des personnages.</summary>
    private void Grade(float delta)
    {
        if (_data.Looks.Count > 0)
        {
            PlaceLookResource next = _data.Looks.FirstOrDefault(l => l.Id == Place) ?? _data.Looks[0];
            _look = _look.Toward(next, _look.Id.Length == 0 ? 1f : 1f - Mathf.Exp(-1.6f * delta));
        }

        static Vector3 Sum(Color hour, Color place) => new(hour.R + place.R - 0.5f, hour.G + place.G - 0.5f, hour.B + place.B - 0.5f);
        _grade.SetShaderParameter("shadow_tint", Sum(Mood.ShadowTint, _look.ShadowTint));
        _grade.SetShaderParameter("highlight_tint", Sum(Mood.HighlightTint, _look.HighlightTint));
        _grade.SetShaderParameter("saturation", (Indoors ? 0.92f : Mathf.Lerp(Mood.Saturation, 0.92f, _weather.Strength * 0.8f)) * _look.Saturation);
        _grade.SetShaderParameter("contrast", (Indoors ? 0.32f : Mathf.Lerp(0.24f, 0.32f, Mood.Lamps)) * _look.Contrast);
        _grade.SetShaderParameter("vignette", (Indoors ? 0.42f : Mathf.Lerp(0.30f, 0.42f, Mood.Lamps)) * _look.Vignette);

        if (GetViewport()?.GetCamera3D() is { } eye)
        {
            Vector3 back = eye.GlobalBasis.Z with { Y = 0f };
            Vector3 ray = (back.Normalized() * 0.8f) + (eye.GlobalBasis.X * -0.75f) + (Vector3.Down * 0.6f);
            _rim.LookAtFromPosition(Vector3.Zero, ray, Vector3.Up);
        }

        // En plein soleil on ne le remarque pas ; la nuit et sous terre, c'est lui qui dessine la silhouette.
        _rim.LightColor = _look.RimColor;
        _rim.LightEnergy = _look.RimEnergy * (Indoors ? 1.7f : Mathf.Lerp(1.9f, 1.7f, Mood.Lamps));
    }

    private void SetUpEnvironment()
    {
        _sky = new ShaderMaterial { Shader = GD.Load<Shader>("res://Assets/Shaders/world_sky.gdshader") };
        _environment.Sky.SkyMaterial = _sky;
        // Le ciel éclaire d'en haut, le sol par en dessous ; une part de couleur unie garde les ombres lisibles.
        _environment.AmbientLightSource = Environment.AmbientSource.Sky;
        _environment.AmbientLightSkyContribution = 0.6f;
        _environment.ReflectedLightSource = Environment.ReflectionSource.Sky;
        // AgX garde des couleurs crédibles dans les fortes lumières (torches, magie) au lieu de les délaver.
        _environment.TonemapMode = Environment.ToneMapper.Agx;
        _environment.TonemapWhite = 6f;
        _environment.SsaoRadius = 1.6f;
        _environment.SsaoIntensity = 2.6f;
        _environment.SsaoLightAffect = 0.15f;
        _environment.SsilIntensity = 0.7f;
        _environment.GlowEnabled = true;
        _environment.GlowIntensity = 0.55f;
        _environment.GlowStrength = 1.0f;
        _environment.GlowBloom = 0.02f;
        _environment.GlowHdrThreshold = 1.0f;
        _environment.GlowBlendMode = Environment.GlowBlendModeEnum.Screen;
        _environment.FogEnabled = true;
        // La brume couvre la terre, pas le ciel ; au loin, elle prend sa couleur.
        _environment.FogSkyAffect = 0.25f;
        _environment.FogAerialPerspective = 0.45f;
        _environment.VolumetricFogSkyAffect = 0.2f;
        _environment.VolumetricFogLength = 70f;
        _environment.VolumetricFogAnisotropy = 0.45f;
        _environment.VolumetricFogAmbientInject = 0.25f;
        _environment.AdjustmentEnabled = false;
        ApplyQuality();
        Game.Instance.Settings.QualityChanged += ApplyQuality;

        _sun.ShadowEnabled = true;
        _sun.ShadowBlur = 1.3f;
        // Pénombre fixe : l'ombre à taille variable (angle du soleil) crénelait sous les avant-toits.
        _sun.LightAngularDistance = 0f;
        _sun.ShadowNormalBias = 1.2f;
        _sun.DirectionalShadowBlendSplits = true;

        // Le contre-jour : il suit la caméra et n'éclaire que les personnages, par-derrière.
        _rim = new DirectionalLight3D
        {
            Name = "Rim",
            LightCullMask = UnitView.RimLayer,
            SkyMode = DirectionalLight3D.SkyModeEnum.LightOnly,
            LightVolumetricFogEnergy = 0f,
            LightIndirectEnergy = 0f,
            LightSpecular = 0.2f,
            ShadowEnabled = false,
        };
        AddChild(_rim);

        // Étalonnage : une couche entre la 3D et l'interface, qui reste nette et fidèle à la charte.
        var layer = new CanvasLayer { Name = "Grade", Layer = -1 };
        AddChild(layer);
        _grade = new ShaderMaterial { Shader = GD.Load<Shader>("res://Assets/Shaders/post_grade.gdshader") };
        var screen = new ColorRect { Material = _grade, MouseFilter = Control.MouseFilterEnum.Ignore };
        screen.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        layer.AddChild(screen);
        ApplyBrightness();
        Game.Instance.Settings.BrightnessChanged += ApplyBrightness;
        Game.Instance.Settings.QualityChanged += ApplyBrightness;

        _heroLight = new OmniLight3D { Name = "HeroLantern", LightColor = _data.LampColor, OmniRange = 9f, OmniAttenuation = 1.4f, ShadowEnabled = false, LightVolumetricFogEnergy = 0.4f };
        AddChild(_heroLight);
        BuildFireflies();
    }

    public override void _ExitTree()
    {
        Game.Instance.Settings.QualityChanged -= ApplyQuality;
        Game.Instance.Settings.BrightnessChanged -= ApplyBrightness;
        Game.Instance.Settings.QualityChanged -= ApplyBrightness;
    }

    private void ApplyBrightness()
    {
        _grade.SetShaderParameter("brightness", Game.Instance.Settings.Brightness);
        _grade.SetShaderParameter("hdr", Game.Instance.Settings.HdrOn);
    }

    private void ApplyQuality()
    {
        GraphicsQuality quality = Game.Instance.Settings.Quality;
        GraphicsProfile.Apply(_environment, quality, bounce: true, mist: true, open: true);
        // Des ombres moins loin restent nettes de près, même dans une image d'ombres plus petite.
        _sky.SetShaderParameter("cloud_layers", quality == GraphicsQuality.Light ? 1 : 2);
        _sun.DirectionalShadowMaxDistance = quality == GraphicsQuality.Light ? 45f : 70f;
    }

    private void BuildFireflies()
    {
        var motion = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
            EmissionBoxExtents = new Vector3(20f, 1.2f, 20f),
            Gravity = Vector3.Zero,
            InitialVelocityMin = 0.1f,
            InitialVelocityMax = 0.35f,
            Spread = 180f,
            TurbulenceEnabled = true,
            TurbulenceNoiseStrength = 0.6f,
            TurbulenceNoiseScale = 2.2f,
            ScaleMin = 0.6f,
            ScaleMax = 1.3f,
        };
        // Clignotement lent : chaque luciole s'allume et s'éteint deux fois dans sa vie.
        var blink = new Curve();
        foreach ((float at, float value) in new[] { (0f, 0f), (0.15f, 1f), (0.35f, 0.15f), (0.55f, 0.9f), (0.8f, 0.4f), (1f, 0f) })
        {
            blink.AddPoint(new Vector2(at, value));
        }

        motion.ScaleCurve = new CurveTexture { Curve = blink };
        _fireflies = new GpuParticles3D
        {
            Name = "Fireflies",
            Amount = 90,
            Lifetime = 7f,
            Preprocess = 5f,
            LocalCoords = false,
            ProcessMaterial = motion,
            VisibilityAabb = new Aabb(new Vector3(-26f, -4f, -26f), new Vector3(52f, 9f, 52f)),
            DrawPass1 = new QuadMesh { Size = new Vector2(0.09f, 0.09f), Material = GlowMaterial(new Color(0.80f, 1f, 0.35f), 5f) },
        };
        AddChild(_fireflies);
    }

    /// <summary>Point lumineux toujours tourné vers la caméra, rond et doux.</summary>
    public static StandardMaterial3D GlowMaterial(Color color, float energy)
    {
        var gradient = new Gradient { Colors = new[] { Colors.White, new Color(1f, 1f, 1f, 0f) }, Offsets = new[] { 0.12f, 1f } };
        return new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BlendMode = BaseMaterial3D.BlendModeEnum.Add,
            BillboardMode = BaseMaterial3D.BillboardModeEnum.Particles,
            BillboardKeepScale = true,
            AlbedoColor = color * energy,
            AlbedoTexture = new GradientTexture2D { Gradient = gradient, Fill = GradientTexture2D.FillEnum.Radial, FillFrom = new Vector2(0.5f, 0.5f), FillTo = new Vector2(0.5f, 0f), Width = 64, Height = 64 },
            DisableReceiveShadows = true,
        };
    }
}
