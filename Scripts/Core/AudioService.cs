using System.Collections.Generic;
using Godot;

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

    public void Update(double delta)
    {
    }

    public void Shutdown()
    {
        _players.Clear();
        _streams.Clear();
    }
}
