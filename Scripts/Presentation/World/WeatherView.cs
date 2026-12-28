using System;
using Godot;
using Isekai.Core;
using Isekai.Simulation.World;

namespace Isekai.Presentation.World;

/// <summary>Ce qu'on voit et entend du temps : gouttes ou flocons autour de la caméra, vent, éclairs et tonnerre.</summary>
public partial class WeatherView : Node3D
{
    private GpuParticles3D _rain = null!;
    private GpuParticles3D _snow = null!;
    private AudioStreamPlayer _rainSound = null!;
    private AudioStreamPlayer _windSound = null!;
    private AudioStreamPlayer _thunder = null!;
    private AudioStream[] _claps = Array.Empty<AudioStream>();
    private double _nextFlashAt = 6;
    private double _clapAt = double.MaxValue;
    private double _time;

    /// <summary>Lueur de l'éclair en cours, de 0 à 1.</summary>
    public float Flash { get; private set; }

    public override void _Ready()
    {
        _rain = Falling("Rain", 1100, 0.9f, new Vector2(0.018f, 0.62f), new Color(0.62f, 0.72f, 0.86f, 0.34f), 15f, 0f);
        _snow = Falling("Snow", 900, 6f, new Vector2(0.075f, 0.075f), new Color(0.92f, 0.95f, 1f, 0.9f), 2.1f, 0.7f);
        _rainSound = Loop("rain_loop");
        _windSound = Loop("snow_wind_loop");
        _thunder = new AudioStreamPlayer { Bus = AudioService.AmbienceBus };
        AddChild(_thunder);
        _claps = new[] { GD.Load<AudioStream>("res://Assets/Sfx/Field/thunder_1.ogg"), GD.Load<AudioStream>("res://Assets/Sfx/Field/thunder_2.ogg") };
    }

    /// <summary>Met le ciel à jour.</summary>
    /// <param name="weather">Le temps qu'il fait.</param>
    /// <param name="camera">Ce qui tombe suit le regard : on n'en calcule que là où l'on regarde.</param>
    /// <param name="outside">Sous un toit, on n'entend plus que l'averse, et l'on ne voit rien tomber.</param>
    /// <param name="underground">Sous terre, plus rien n'arrive.</param>
    /// <param name="delta">Temps écoulé.</param>
    public void Show(Weather weather, Camera3D camera, bool outside, bool underground, float delta)
    {
        _time += delta;
        float rain = weather.Kind is WeatherKind.Rain or WeatherKind.Storm ? weather.Strength * (weather.Kind == WeatherKind.Storm ? 1f : 0.65f) : 0f;
        float snow = weather.Kind == WeatherKind.Snow ? weather.Strength : 0f;
        Vector3 ahead = -camera.GlobalBasis.Z;
        Vector3 center = camera.GlobalPosition + (new Vector3(ahead.X, 0f, ahead.Z).Normalized() * 9f);
        Fall(_rain, rain, center + (Vector3.Up * 3f), outside);
        Fall(_snow, snow, center + (Vector3.Up * 4f), outside);
        float muffle = underground ? -80f : outside ? 0f : -13f;
        Hear(_rainSound, rain, -13f + muffle, delta);
        Hear(_windSound, Mathf.Max(snow * 0.8f, weather.Kind == WeatherKind.Storm ? weather.Strength : 0f), -17f + muffle, delta);
        Thunder(weather is { Kind: WeatherKind.Storm, Strength: > 0.6f } && !underground, outside, delta);
    }

    private void Thunder(bool storm, bool outside, float delta)
    {
        Flash = Mathf.MoveToward(Flash, 0f, delta * 2.4f);
        if (storm && _time >= _nextFlashAt)
        {
            _nextFlashAt = _time + GD.RandRange(9.0, 24.0);
            // Une seule lueur, douce : jamais de clignotement.
            Flash = outside ? 1f : 0f;
            _clapAt = _time + GD.RandRange(0.5, 2.6);
        }

        if (_time >= _clapAt)
        {
            _clapAt = double.MaxValue;
            _thunder.Stream = _claps[(int)(GD.Randi() % _claps.Length)];
            _thunder.VolumeDb = outside ? -7f : -17f;
            _thunder.PitchScale = (float)GD.RandRange(0.85, 1.1);
            _thunder.Play();
        }
    }

    private static void Fall(GpuParticles3D drops, float amount, Vector3 at, bool outside)
    {
        drops.Visible = outside && amount > 0.02f;
        drops.Emitting = drops.Visible;
        if (drops.Visible)
        {
            drops.AmountRatio = Mathf.Clamp(amount, 0.03f, 1f);
            drops.GlobalPosition = at;
        }
    }

    private static void Hear(AudioStreamPlayer sound, float amount, float volume, float delta)
    {
        float target = amount > 0.02f && volume > -60f ? volume + Mathf.LinearToDb(amount) : -60f;
        sound.VolumeDb = Mathf.MoveToward(sound.VolumeDb, target, delta * 30f);
        if (sound.VolumeDb > -55f != sound.Playing)
        {
            sound.Playing = !sound.Playing;
        }
    }

    private AudioStreamPlayer Loop(string file)
    {
        var stream = GD.Load<AudioStreamOggVorbis>($"res://Assets/Sfx/Field/{file}.ogg");
        stream.Loop = true;
        var player = new AudioStreamPlayer { Stream = stream, VolumeDb = -60f, Bus = AudioService.AmbienceBus };
        AddChild(player);
        return player;
    }

    private GpuParticles3D Falling(string name, int amount, float life, Vector2 size, Color color, float speed, float drift)
    {
        var motion = new ParticleProcessMaterial
        {
            EmissionShape = ParticleProcessMaterial.EmissionShapeEnum.Box,
            EmissionBoxExtents = new Vector3(17f, 4f, 17f),
            Direction = new Vector3(0.10f, -1f, 0.04f),
            Spread = drift > 0f ? 12f : 1f,
            Gravity = Vector3.Zero,
            InitialVelocityMin = speed * 0.85f,
            InitialVelocityMax = speed * 1.15f,
            TurbulenceEnabled = drift > 0f,
            TurbulenceNoiseStrength = drift,
            TurbulenceNoiseScale = 3f,
            ScaleMin = 0.6f,
            ScaleMax = 1.3f,
        };
        var paint = new StandardMaterial3D
        {
            ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
            Transparency = BaseMaterial3D.TransparencyEnum.Alpha,
            BillboardMode = drift > 0f ? BaseMaterial3D.BillboardModeEnum.Particles : BaseMaterial3D.BillboardModeEnum.FixedY,
            AlbedoColor = color,
            AlbedoTexture = new GradientTexture2D
            {
                Gradient = new Gradient { Colors = new[] { Colors.White, new Color(1f, 1f, 1f, 0f) }, Offsets = new[] { 0.35f, 1f } },
                Fill = GradientTexture2D.FillEnum.Radial, FillFrom = new Vector2(0.5f, 0.5f), FillTo = new Vector2(0.5f, 0f), Width = 32, Height = 32,
            },
            DisableReceiveShadows = true,
            // Un flocon qui frôle l'objectif ferait une grosse boule blanche : tout près, il s'efface.
            DistanceFadeMode = BaseMaterial3D.DistanceFadeModeEnum.PixelAlpha,
            DistanceFadeMinDistance = 1.6f,
            DistanceFadeMaxDistance = 4.5f,
        };
        var drops = new GpuParticles3D
        {
            Name = name, Amount = amount, Lifetime = life, Preprocess = life, LocalCoords = false, ProcessMaterial = motion, Visible = false,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            VisibilityAabb = new Aabb(new Vector3(-24f, -22f, -24f), new Vector3(48f, 32f, 48f)),
            DrawPass1 = new QuadMesh { Size = size, Material = paint },
        };
        AddChild(drops);
        return drops;
    }
}
