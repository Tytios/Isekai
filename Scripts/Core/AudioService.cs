using System.Collections.Generic;
using Godot;
using Isekai.Simulation.Feel;

namespace Isekai.Core;

/// <summary>
/// Service audio : joue les sons d'interface (pack Kenney Interface Sounds, CC0).
/// Accès : <c>Game.Instance.Audio.PlayUi(UiSound.Click)</c>.
/// </summary>
/// <remarks>
/// Quelques lecteurs sont créés une fois pour toutes et réutilisés : plusieurs sons peuvent
/// se chevaucher (survol puis clic) sans créer de nœud à chaque son. La musique et les sons
/// 3D viendront ici plus tard.
/// </remarks>
public sealed class AudioService : IGameService
{
    private const string LogCategory = "Audio";
    private const string SoundFolder = "res://Assets/Sfx/Kenney_InterfaceSounds/";
    private const int PlayerCount = 6;

    // Choix des sons : des tonalités sèches et « numériques », dans l'esprit des fenêtres système.
    private static readonly Dictionary<UiSound, (string File, float VolumeDb)> Sounds = new()
    {
        [UiSound.Hover] = ("tick_002.ogg", -14f),
        [UiSound.Click] = ("click_002.ogg", -6f),
        [UiSound.Select] = ("select_002.ogg", -6f),
        [UiSound.Cancel] = ("back_002.ogg", -8f),
        [UiSound.Confirm] = ("confirmation_002.ogg", -6f),
        [UiSound.Error] = ("error_004.ogg", -8f),
        [UiSound.Notice] = ("glitch_002.ogg", -6f),
        [UiSound.Victory] = ("maximize_006.ogg", -4f),
        [UiSound.Defeat] = ("minimize_006.ogg", -4f),
    };

    private readonly Node _host;
    private readonly List<AudioStreamPlayer> _players = new();
    private readonly Dictionary<UiSound, (AudioStream Stream, float VolumeDb)> _streams = new();
    private int _next;

    // Sons de combat synthétisés (§4.1) : quelques variantes par son, jouées avec une hauteur
    // légèrement aléatoire pour qu'un même coup ne sonne jamais deux fois pareil.
    private const int CombatVariants = 3;
    private const int CombatPlayerCount = 8;
    private readonly Dictionary<CombatSound, List<AudioStreamWav>> _combatStreams = new();
    private readonly List<AudioStreamPlayer> _combatPlayers = new();
    private readonly RandomNumberGenerator _random = new();
    private int _nextCombat;

    /// <param name="host">Nœud sous lequel placer les lecteurs (le <see cref="Game"/>).</param>
    public AudioService(Node host) => _host = host;

    public void Initialize()
    {
        foreach ((UiSound sound, (string file, float volume)) in Sounds)
        {
            if (GD.Load<AudioStream>(SoundFolder + file) is { } stream)
            {
                _streams[sound] = (stream, volume);
            }
            else
            {
                Log.Warning(LogCategory, $"Son introuvable : {file}");
            }
        }

        foreach (CombatSound sound in System.Enum.GetValues<CombatSound>())
        {
            var variants = new List<AudioStreamWav>();
            for (int seed = 1; seed <= CombatVariants; seed++)
            {
                variants.Add(ToStream(SoundSynth.Make(sound, seed)));
            }

            _combatStreams[sound] = variants;
        }

        for (int i = 0; i < CombatPlayerCount; i++)
        {
            var player = new AudioStreamPlayer { Name = $"CombatSound{i}" };
            _host.AddChild(player);
            _combatPlayers.Add(player);
        }

        for (int i = 0; i < PlayerCount; i++)
        {
            var player = new AudioStreamPlayer { Name = $"UiSound{i}" };
            _host.AddChild(player);
            _players.Add(player);
        }
    }

    /// <summary>Joue un son d'interface.</summary>
    public void PlayUi(UiSound sound)
    {
        if (!_streams.TryGetValue(sound, out (AudioStream Stream, float VolumeDb) entry) || _players.Count == 0)
        {
            return;
        }

        // Tourniquet : on prend le lecteur suivant, même s'il joue encore (le plus ancien son est coupé).
        AudioStreamPlayer player = _players[_next];
        _next = (_next + 1) % _players.Count;
        player.Stream = entry.Stream;
        player.VolumeDb = entry.VolumeDb;
        player.Play();
    }

    /// <summary>Joue un son de combat : variante et hauteur tirées au hasard.</summary>
    /// <param name="sound">Son à jouer.</param>
    /// <param name="volumeDb">Volume (plus fort pour les gros coups).</param>
    /// <param name="pitch">Hauteur de base (plus grave pour les grosses créatures).</param>
    public void PlayCombat(CombatSound sound, float volumeDb = -6f, float pitch = 1f)
    {
        if (!_combatStreams.TryGetValue(sound, out List<AudioStreamWav>? variants) || _combatPlayers.Count == 0)
        {
            return;
        }

        AudioStreamPlayer player = _combatPlayers[_nextCombat];
        _nextCombat = (_nextCombat + 1) % _combatPlayers.Count;
        player.Stream = variants[_random.RandiRange(0, variants.Count - 1)];
        player.VolumeDb = volumeDb;
        player.PitchScale = pitch * _random.RandfRange(0.92f, 1.08f);
        player.Play();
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

    public void Update(double delta)
    {
    }

    public void Shutdown()
    {
        _players.Clear();
        _combatPlayers.Clear();
        _combatStreams.Clear();
        _streams.Clear();
    }
}
