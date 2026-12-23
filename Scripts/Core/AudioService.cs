using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Simulation.Feel;

namespace Isekai.Core;

/// <summary>
/// Service audio : musique (Kevin MacLeod), bruitages (<see cref="Sfx"/>) et sons d'interface
/// (Kenney). Accès : <c>Game.Instance.Audio.PlayUi(UiSound.Click)</c>.
/// </summary>
/// <remarks>
/// Trois bus séparés, réglables dans les options. Les lecteurs sont créés une fois et réutilisés à
/// tour de rôle : plusieurs sons se chevauchent sans créer de nœud à chaque fois. La musique passe
/// d'un morceau à l'autre en fondu ; un morceau d'exploration reprend là où le combat l'a coupé.
/// </remarks>
public sealed class AudioService : IGameService
{
    public const string MusicBus = "Music";
    public const string EffectsBus = "Effects";
    public const string InterfaceBus = "Interface";

    private const string LogCategory = "Audio";
    private const string InterfaceFolder = "res://Assets/Sfx/Kenney_InterfaceSounds/";
    private const string FieldFolder = "res://Assets/Sfx/Field/";
    private const string MusicFolder = "res://Assets/Music/";
    private const float SilentDb = -60f;
    private const float OpenCutoff = 20000f;
    private const float MuffledCutoff = 700f;

    // Sons d'interface : secs et discrets. Ils accompagnent le geste, ils ne le couvrent pas.
    private static readonly Dictionary<UiSound, (string File, float VolumeDb)> Sounds = new()
    {
        [UiSound.Hover] = ("tick_002.ogg", -30f),
        [UiSound.Click] = ("click_002.ogg", -20f),
        [UiSound.Select] = ("select_002.ogg", -20f),
        [UiSound.Cancel] = ("back_002.ogg", -21f),
        [UiSound.Confirm] = ("confirmation_002.ogg", -19f),
        [UiSound.Error] = ("error_004.ogg", -21f),
        [UiSound.Notice] = ("glitch_002.ogg", -20f),
        [UiSound.Victory] = ("maximize_006.ogg", -14f),
        [UiSound.Defeat] = ("minimize_006.ogg", -14f),
    };

    /// <summary>Fichiers « nom_1.ogg », « nom_2.ogg »… et volume de base de chaque bruitage.</summary>
    private static readonly Dictionary<Sfx, (string File, float VolumeDb)> Field = new()
    {
        [Sfx.StepGrass] = ("step_grass", -21f),
        [Sfx.StepStone] = ("step_stone", -22f),
        [Sfx.StepWood] = ("step_wood", -20f),
        [Sfx.Swing] = ("swing", -13f),
        [Sfx.Hit] = ("hit", -9f),
        [Sfx.Heavy] = ("heavy", -6f),
        [Sfx.Block] = ("block", -12f),
        [Sfx.Hurt] = ("hurt", -10f),
        [Sfx.Death] = ("death", -10f),
        [Sfx.Fall] = ("fall", -10f),
        [Sfx.Chop] = ("chop", -9f),
        [Sfx.Mine] = ("mine", -13f),
        [Sfx.Pluck] = ("pluck", -11f),
        [Sfx.Coins] = ("coins", -14f),
        [Sfx.Equip] = ("equip", -11f),
        [Sfx.Drink] = ("drink", -14f),
        [Sfx.Page] = ("page", -14f),
        [Sfx.Glass] = ("glass", -10f),
        [Sfx.Craft] = ("craft", -11f),
        [Sfx.LevelUp] = ("levelup", -14f),
        [Sfx.Gong] = ("gong", -13f),
    };

    private static readonly Dictionary<MusicMood, string> Tracks = new()
    {
        [MusicMood.Menu] = "menu",
        [MusicMood.Day] = "explore_day",
        [MusicMood.Dusk] = "explore_dusk",
        [MusicMood.Night] = "explore_night",
        [MusicMood.Village] = "village",
        [MusicMood.Combat] = "combat",
        [MusicMood.GrimCombat] = "combat_grim",
        [MusicMood.Boss] = "boss",
    };

    private readonly Node _host;
    private readonly List<AudioStreamPlayer> _uiPlayers = new();
    private readonly List<AudioStreamPlayer> _fieldPlayers = new();
    private readonly Dictionary<UiSound, (AudioStream Stream, float VolumeDb)> _uiStreams = new();
    private readonly Dictionary<Sfx, List<AudioStream>> _fieldStreams = new();
    private readonly Dictionary<Sfx, int> _lastVariant = new();
    private readonly List<AudioStreamWav> _squish = new();
    private readonly AudioStreamPlayer[] _music = new AudioStreamPlayer[2];
    private readonly Dictionary<MusicMood, float> _resumeAt = new();
    private readonly RandomNumberGenerator _random = new();
    private readonly AudioEffectLowPassFilter _filter = new() { CutoffHz = OpenCutoff };
    private int _nextUi;
    private int _nextField;
    private int _active;
    private MusicMood _mood = MusicMood.None;

    /// <summary>La musique s'étouffe (menu ouvert, héros à terre).</summary>
    public bool Muffled { get; set; }

    /// <param name="host">Nœud sous lequel placer les lecteurs (le <see cref="Game"/>).</param>
    public AudioService(Node host) => _host = host;

    public void Initialize()
    {
        foreach (string bus in new[] { MusicBus, EffectsBus, InterfaceBus })
        {
            AudioServer.AddBus();
            AudioServer.SetBusName(AudioServer.BusCount - 1, bus);
        }

        AudioServer.AddBusEffect(AudioServer.GetBusIndex(MusicBus), _filter);

        foreach ((UiSound sound, (string file, float volume)) in Sounds)
        {
            if (Load(InterfaceFolder + file) is { } stream)
            {
                _uiStreams[sound] = (stream, volume);
            }
        }

        foreach ((Sfx sound, (string file, _)) in Field)
        {
            var variants = new List<AudioStream>();
            for (int i = 1; ResourceLoader.Exists($"{FieldFolder}{file}_{i}.ogg"); i++)
            {
                variants.Add(GD.Load<AudioStream>($"{FieldFolder}{file}_{i}.ogg"));
            }

            if (variants.Count == 0)
            {
                Log.Warning(LogCategory, $"Bruitage introuvable : {file}");
            }

            _fieldStreams[sound] = variants;
        }

        // Le « splotch » des gelées reste synthétisé : aucun enregistrement ne sonnait aussi gluant.
        for (int seed = 1; seed <= 3; seed++)
        {
            _squish.Add(ToStream(SoundSynth.Make(CombatSound.Squish, seed)));
        }

        AddPlayers(_fieldPlayers, 14, EffectsBus);
        AddPlayers(_uiPlayers, 6, InterfaceBus);
        for (int i = 0; i < _music.Length; i++)
        {
            _music[i] = new AudioStreamPlayer { Name = $"Music{i}", Bus = MusicBus, VolumeDb = SilentDb };
            _host.AddChild(_music[i]);
        }
    }

    /// <summary>Joue un son d'interface.</summary>
    public void PlayUi(UiSound sound)
    {
        if (!_uiStreams.TryGetValue(sound, out (AudioStream Stream, float VolumeDb) entry) || _uiPlayers.Count == 0)
        {
            return;
        }

        AudioStreamPlayer player = _uiPlayers[_nextUi];
        _nextUi = (_nextUi + 1) % _uiPlayers.Count;
        player.Stream = entry.Stream;
        player.VolumeDb = entry.VolumeDb;
        player.Play();
    }

    /// <summary>Joue un bruitage : variante différente de la précédente, hauteur légèrement aléatoire.</summary>
    /// <param name="sound">Bruitage.</param>
    /// <param name="gainDb">Ajouté au volume de base (0 : normal).</param>
    /// <param name="pitch">Hauteur (plus grave pour les grosses créatures).</param>
    public void Play(Sfx sound, float gainDb = 0f, float pitch = 1f)
    {
        if (!_fieldStreams.TryGetValue(sound, out List<AudioStream>? variants) || variants.Count == 0)
        {
            return;
        }

        int pick = _random.RandiRange(0, variants.Count - 1);
        if (variants.Count > 1 && _lastVariant.TryGetValue(sound, out int last) && last == pick)
        {
            pick = (pick + 1) % variants.Count;
        }

        _lastVariant[sound] = pick;
        PlayField(variants[pick], Field[sound].VolumeDb + gainDb, pitch);
    }

    /// <summary>Joue un son de combat.</summary>
    /// <param name="sound">Son à jouer.</param>
    /// <param name="gainDb">Ajouté au volume de base (plus fort pour les gros coups).</param>
    /// <param name="pitch">Hauteur de base (plus grave pour les grosses créatures).</param>
    public void PlayCombat(CombatSound sound, float gainDb = 0f, float pitch = 1f)
    {
        if (sound == CombatSound.Squish)
        {
            PlayField(_squish[_random.RandiRange(0, _squish.Count - 1)], -10f + gainDb, pitch);
            return;
        }

        Play(sound switch
        {
            CombatSound.Swing => Sfx.Swing,
            CombatSound.HeavyHit => Sfx.Heavy,
            CombatSound.Block => Sfx.Block,
            CombatSound.Fall => Sfx.Fall,
            _ => Sfx.Hit,
        }, gainDb, pitch);
    }

    /// <summary>Passe en fondu à la musique demandée (sans effet si elle joue déjà).</summary>
    public void PlayMusic(MusicMood mood)
    {
        if (mood == _mood || _music[0] is null)
        {
            return;
        }

        // On retient où on en était : la balade reprend son fil après un combat.
        if (_mood != MusicMood.None && _music[_active].Playing)
        {
            _resumeAt[_mood] = _music[_active].GetPlaybackPosition();
        }

        _mood = mood;
        _active = 1 - _active;
        AudioStreamPlayer player = _music[_active];
        player.Stop();
        if (Tracks.TryGetValue(mood, out string? file) && Load($"{MusicFolder}{file}.ogg") is { } stream)
        {
            if (stream is AudioStreamOggVorbis ogg)
            {
                ogg.Loop = true;
            }

            bool fight = mood is MusicMood.Combat or MusicMood.GrimCombat or MusicMood.Boss;
            player.Stream = stream;
            player.VolumeDb = fight ? -12f : SilentDb;
            player.Play(fight ? 0f : _resumeAt.GetValueOrDefault(mood));
        }
    }

    public void Update(double delta)
    {
        if (_music[0] is null)
        {
            return;
        }

        float dt = (float)Math.Min(delta / Math.Max(Engine.TimeScale, 0.05), 0.1);
        for (int i = 0; i < _music.Length; i++)
        {
            bool on = i == _active && _mood != MusicMood.None;
            _music[i].VolumeDb = Mathf.MoveToward(_music[i].VolumeDb, on ? 0f : SilentDb, (on ? 26f : 34f) * dt);
            if (!on && _music[i].Playing && _music[i].VolumeDb <= SilentDb + 1f)
            {
                _music[i].Stop();
            }
        }

        _filter.CutoffHz = Mathf.Lerp(_filter.CutoffHz, Muffled ? MuffledCutoff : OpenCutoff, 1f - Mathf.Exp(-(Muffled ? 7f : 3f) * dt));
    }

    public void Shutdown()
    {
        foreach (AudioStreamPlayer? player in _music)
        {
            player?.Stop();
        }

        _uiPlayers.Clear();
        _fieldPlayers.Clear();
        _fieldStreams.Clear();
        _squish.Clear();
        _uiStreams.Clear();
    }

    /// <summary>Volume d'un bus, de 0 (muet) à 1.</summary>
    public static void SetVolume(string bus, float volume)
    {
        int index = AudioServer.GetBusIndex(bus);
        if (index >= 0)
        {
            AudioServer.SetBusVolumeDb(index, volume <= 0.001f ? -80f : Mathf.LinearToDb(volume));
        }
    }

    private void PlayField(AudioStream stream, float volumeDb, float pitch)
    {
        if (_fieldPlayers.Count == 0)
        {
            return;
        }

        AudioStreamPlayer player = _fieldPlayers[_nextField];
        _nextField = (_nextField + 1) % _fieldPlayers.Count;
        player.Stream = stream;
        player.VolumeDb = volumeDb;
        player.PitchScale = pitch * _random.RandfRange(0.92f, 1.08f);
        player.Play();
    }

    private void AddPlayers(List<AudioStreamPlayer> players, int count, string bus)
    {
        foreach (int i in Enumerable.Range(0, count))
        {
            var player = new AudioStreamPlayer { Name = $"{bus}{i}", Bus = bus };
            _host.AddChild(player);
            players.Add(player);
        }
    }

    private static AudioStream? Load(string path)
    {
        if (GD.Load<AudioStream>(path) is { } stream)
        {
            return stream;
        }

        Log.Warning(LogCategory, $"Son introuvable : {path}");
        return null;
    }

    /// <summary>Convertit des échantillons (-1 à 1) en flux audio 16 bits mono.</summary>
    private static AudioStreamWav ToStream(float[] samples)
    {
        var bytes = new byte[samples.Length * 2];
        for (int i = 0; i < samples.Length; i++)
        {
            short value = (short)Mathf.Clamp(samples[i] * short.MaxValue, short.MinValue, short.MaxValue);
            bytes[i * 2] = (byte)(value & 0xFF);
            bytes[i * 2 + 1] = (byte)((value >> 8) & 0xFF);
        }

        return new AudioStreamWav
        {
            Format = AudioStreamWav.FormatEnum.Format16Bits,
            MixRate = SoundSynth.SampleRate,
            Stereo = false,
            Data = bytes,
        };
    }
}
