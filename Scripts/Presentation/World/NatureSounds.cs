using System;
using System.Collections.Generic;
using Godot;
using Isekai.Core;
using Isekai.Simulation.Feel;

namespace Isekai.Presentation.World;

/// <summary>
/// La nature qu'on entend : des fonds en boucle dont la force vient de <see cref="Soundscape"/>, et des voix isolées
/// (un oiseau, une chouette, une goutte, l'enclume, la cloche) posées quelque part autour du héros.
/// </summary>
public partial class NatureSounds : Node3D
{
    private const string Folder = "res://Assets/Sfx/Nature/";
    private const float SilentDb = -60f;

    private readonly List<(AudioStreamPlayer Player, float BaseDb, Func<Ambience, float> Part)> _beds = new();
    private readonly Dictionary<string, AudioStream[]> _calls = new();
    private readonly AudioStreamPlayer3D[] _voices = new AudioStreamPlayer3D[4];
    private readonly RandomNumberGenerator _random = new();
    private int _nextVoice;
    private double _nextCallAt = 3;
    private double _nextHammerAt;
    private double _time;
    private int _tollsLeft;
    private double _nextTollAt;
    private int _lastHour = -1;

    /// <summary>Ce qu'on entend en ce moment (contrôles).</summary>
    public Ambience Heard { get; private set; }

    /// <summary>Combien de voix isolées ont été entendues (contrôles).</summary>
    public int Calls { get; private set; }

    public override void _Ready()
    {
        Bed("birds_loop", -7f, a => a.Birds);
        Bed("crickets_loop", -9f, a => a.Crickets);
        Bed("cicadas_loop", -14f, a => a.Cicadas);
        Bed("leaves_loop", -9f, a => a.Leaves);
        // Un lac clapote : tout bas, tout près du bord, et par moments seulement.
        Bed("river_loop", -21f, a => a.Water * Soundscape.Lapping(_time));
        Bed("cave_loop", -5f, a => a.Cave);
        foreach ((string name, int count) in new[] { ("bird", 5), ("owl", 2), ("drip", 3), ("anvil", 2), ("bell", 1) })
        {
            var takes = new AudioStream[count];
            for (int i = 0; i < count; i++)
            {
                takes[i] = GD.Load<AudioStream>($"{Folder}{name}_{i + 1}.ogg");
            }

            _calls[name] = takes;
        }

        for (int i = 0; i < _voices.Length; i++)
        {
            _voices[i] = new AudioStreamPlayer3D { Bus = AudioService.AmbienceBus, UnitSize = 9f, MaxDb = 0f, PanningStrength = 0.8f };
            AddChild(_voices[i]);
        }
    }

    /// <summary>Met les sons à jour.</summary>
    /// <param name="around">Ce qui entoure le héros.</param>
    /// <param name="hero">D'où il écoute.</param>
    /// <param name="forge">L'enclume qui travaille, s'il y en a une à portée d'oreille.</param>
    /// <param name="belfry">Le clocher communal, s'il y en a un.</param>
    /// <param name="delta">Temps écoulé.</param>
    public void Listen(Surroundings around, Vector3 hero, Vector3? forge, Vector3? belfry, float delta)
    {
        _time += delta;
        Heard = Soundscape.Of(around);
        foreach ((AudioStreamPlayer player, float baseDb, Func<Ambience, float> part) in _beds)
        {
            float force = part(Heard);
            float target = force > 0.02f ? baseDb + Mathf.LinearToDb(force) : SilentDb;
            // Le silence tombe vite, le chant revient doucement : c'est lui qui prévient d'un danger.
            player.VolumeDb = Mathf.MoveToward(player.VolumeDb, target, delta * (target < player.VolumeDb ? 26f : 11f));
            if (player.VolumeDb > SilentDb + 5f != player.Playing)
            {
                player.Playing = !player.Playing;
            }
        }

        CallOut(hero);
        Hammer(around, hero, forge);
        Toll(around, belfry);
    }

    /// <summary>De temps en temps, une voix toute seule, plus proche que les autres.</summary>
    private void CallOut(Vector3 hero)
    {
        if (_time < _nextCallAt)
        {
            return;
        }

        _nextCallAt = _time + _random.RandfRange(5f, 16f);
        (string name, float force) = Heard.Cave > 0f ? ("drip", Heard.Cave) : Heard.Birds > 0.12f ? ("bird", Heard.Birds) : Heard.Crickets > 0.15f && Heard.Leaves > 0.35f ? ("owl", 0.6f) : (string.Empty, 0f);
        if (name.Length == 0 || _random.Randf() > 0.35f + force)
        {
            return;
        }

        float distance = name == "drip" ? _random.RandfRange(4f, 11f) : _random.RandfRange(14f, 34f);
        Voice(name, hero + new Vector3(0f, name == "drip" ? 0f : 5f, distance).Rotated(Vector3.Up, _random.RandfRange(0f, Mathf.Tau)), name == "drip" ? -14f : -9f, _random.RandfRange(0.9f, 1.12f));
    }

    private void Hammer(Surroundings around, Vector3 hero, Vector3? forge)
    {
        if (forge is not { } anvil || around.Underground || around.Fighting || _time < _nextHammerAt)
        {
            return;
        }

        // Quelques coups réguliers, puis il remet le fer au feu.
        _nextHammerAt = _time + (_random.Randf() < 0.22f ? _random.RandfRange(5f, 12f) : _random.RandfRange(0.72f, 0.86f));
        if (hero.DistanceTo(anvil) < 60f)
        {
            Voice("anvil", anvil + Vector3.Up, around.Indoors ? -26f : -13f, _random.RandfRange(0.97f, 1.04f));
        }
    }

    /// <summary>La cloche sonne deux coups à sept heures, à midi et à dix-neuf heures ; trois, ce serait un danger (Gerda le dit).</summary>
    private void Toll(Surroundings around, Vector3? belfry)
    {
        int hour = (int)around.Hour;
        if (hour != _lastHour)
        {
            _tollsLeft = _lastHour >= 0 && hour is 7 or 12 or 19 ? 2 : 0;
            _nextTollAt = _time;
            _lastHour = hour;
        }

        if (_tollsLeft > 0 && _time >= _nextTollAt)
        {
            _tollsLeft--;
            _nextTollAt = _time + 2.6;
            if (belfry is { } tower && !around.Underground && !around.Fighting)
            {
                Voice("bell", tower + (Vector3.Up * 8f), around.Indoors ? -20f : -8f, 1f, reach: 26f);
            }
        }
    }

    private void Voice(string name, Vector3 at, float volume, float pitch, float reach = 9f)
    {
        AudioStream[] takes = _calls[name];
        AudioStreamPlayer3D voice = _voices[_nextVoice];
        _nextVoice = (_nextVoice + 1) % _voices.Length;
        voice.GlobalPosition = at;
        voice.UnitSize = reach;
        voice.Stream = takes[_random.RandiRange(0, takes.Length - 1)];
        voice.VolumeDb = volume;
        voice.PitchScale = pitch;
        voice.Play();
        Calls++;
    }

    private void Bed(string file, float volume, Func<Ambience, float> part)
    {
        var stream = GD.Load<AudioStreamOggVorbis>($"{Folder}{file}.ogg");
        stream.Loop = true;
        var player = new AudioStreamPlayer { Stream = stream, VolumeDb = SilentDb, Bus = AudioService.AmbienceBus };
        AddChild(player);
        _beds.Add((player, volume, part));
    }
}
