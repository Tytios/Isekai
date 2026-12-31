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
/// Quatre bus séparés, réglables dans les options. Les lecteurs sont créés une fois et réutilisés à
/// tour de rôle : plusieurs sons se chevauchent sans créer de nœud à chaque fois. La musique passe
/// d'un morceau à l'autre en fondu ; un morceau d'exploration reprend là où le combat l'a coupé.
/// </remarks>
public sealed class AudioService : IGameService
{
    public const string MusicBus = "Music";
    public const string EffectsBus = "Effects";
    public const string InterfaceBus = "Interface";

    /// <summary>La nature, la météo et la rumeur des lieux.</summary>
    public const string AmbienceBus = "Ambience";

    private const string LogCategory = "Audio";
    private const string InterfaceFolder = "res://Assets/Sfx/Kenney_InterfaceSounds/";
    private const string FieldFolder = "res://Assets/Sfx/Field/";
    private const string VoiceFolder = "res://Assets/Sfx/Voices/";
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
        [Sfx.Swing] = ("swing", -14f),
        [Sfx.SwingLight] = ("swing_light", -15f),
        [Sfx.SwingHeavy] = ("swing_heavy", -11f),
        [Sfx.BowShot] = ("bow_shot", -10f),
        [Sfx.CastFire] = ("cast_fire", -13f),
        [Sfx.CastFrost] = ("cast_frost", -14f),
        [Sfx.CastArcane] = ("cast_arcane", -14f),
        [Sfx.Hit] = ("hit", -9f),
        [Sfx.Heavy] = ("heavy", -6f),
        [Sfx.Crit] = ("crit", -6f),
        [Sfx.HitBlade] = ("hit_blade", -8f),
        [Sfx.HitDagger] = ("hit_dagger", -9f),
        [Sfx.HitAxe] = ("hit_axe", -6f),
        [Sfx.HitStaff] = ("hit_staff", -9f),
        [Sfx.HitArrow] = ("hit_arrow", -9f),
        [Sfx.HitBite] = ("hit_bite", -8f),
        [Sfx.HitFire] = ("hit_fire", -8f),
        [Sfx.HitFrost] = ("hit_frost", -9f),
        [Sfx.HitArcane] = ("hit_arcane", -9f),
        [Sfx.HitVenom] = ("hit_venom", -10f),
        [Sfx.BodySlime] = ("body_slime", -11f),
        [Sfx.BodyBone] = ("body_bone", -13f),
        [Sfx.BodyStone] = ("body_stone", -11f),
        [Sfx.BodyGhost] = ("body_ghost", -14f),
        [Sfx.Block] = ("block", -11f),
        [Sfx.Hurt] = ("hurt", -10f),
        [Sfx.Death] = ("death", -10f),
        [Sfx.Fall] = ("fall", -10f),
        [Sfx.Chop] = ("chop", -9f),
        [Sfx.Mine] = ("mine", -13f),
        [Sfx.Pluck] = ("pluck", -8f),
        [Sfx.Coins] = ("coins", -14f),
        [Sfx.Equip] = ("equip", -11f),
        [Sfx.Drink] = ("drink", -9f),
        [Sfx.Eat] = ("eat", -8f),
        [Sfx.Bandage] = ("bandage", -8f),
        [Sfx.Page] = ("page", -14f),
        [Sfx.Glass] = ("glass", -10f),
        [Sfx.Craft] = ("craft", -11f),
        [Sfx.LevelUp] = ("levelup", -14f),
        [Sfx.Gong] = ("gong", -13f),
        [Sfx.PaperRip] = ("paper_rip", -1f),
        [Sfx.PaperTouch] = ("paper_touch", -15f),
        [Sfx.Rustle] = ("rustle", -10f),
        [Sfx.Stow] = ("stow", -13f),
        [Sfx.MugDown] = ("mug_down", -17f),
        [Sfx.Laugh] = ("laugh", -12f),
        [Sfx.Applause] = ("applause", -8f),
        [Sfx.DiceShake] = ("dice_shake", -8f),
        [Sfx.DiceThrow] = ("dice_throw", -6f),
        [Sfx.Splash] = ("splash", -10f),
        [Sfx.Plop] = ("plop", -12f),
        [Sfx.FishPull] = ("fish_pull", -12f),
        [Sfx.Reel] = ("reel", -20f),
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
        [MusicMood.Snow] = "snow",
        [MusicMood.Capital] = "capital",
        [MusicMood.Dungeon] = "dungeon",
        [MusicMood.Deep] = "deep",
    };

    private readonly Node _host;
    private readonly List<AudioStreamPlayer> _uiPlayers = new();
    private readonly List<AudioStreamPlayer> _fieldPlayers = new();
    private readonly List<AudioStreamPlayer3D> _placedPlayers = new();
    private readonly Dictionary<UiSound, (AudioStream Stream, float VolumeDb)> _uiStreams = new();
    private readonly Dictionary<Sfx, List<AudioStream>> _fieldStreams = new();
    private readonly Dictionary<Sfx, int> _lastVariant = new();
    private readonly Dictionary<(string Voice, VoiceCue Cue), List<AudioStream>> _voices = new();
    private readonly Dictionary<(string Voice, VoiceCue Cue), int> _lastVoice = new();
    private readonly AudioStreamPlayer[] _music = new AudioStreamPlayer[2];
    private readonly Dictionary<MusicMood, float> _resumeAt = new();
    private readonly RandomNumberGenerator _random = new();
    private readonly AudioEffectLowPassFilter _filter = new() { CutoffHz = OpenCutoff };
    private readonly AudioEffectReverb _echo = new() { RoomSize = 0.72f, Damping = 0.55f, Spread = 0.8f, Hipass = 0.12f, Dry = 1f, Wet = 0f };
    private readonly Queue<string> _toRead = new();
    private readonly List<AudioStream> _ready = new();
    private string? _reading;
    private int _nextUi;
    private int _nextField;
    private int _nextPlaced;
    private int _active;
    private MusicMood _mood = MusicMood.None;

    /// <summary>La musique s'étouffe (menu ouvert, héros à terre).</summary>
    public bool Muffled { get; set; }

    /// <summary>Force de l'écho, de 0 (dehors) à 1 (grande salle de pierre).</summary>
    public float Echo { get; set; }

    /// <param name="host">Nœud sous lequel placer les lecteurs (le <see cref="Game"/>).</param>
    public AudioService(Node host) => _host = host;

    public void Initialize()
    {
        foreach (string bus in new[] { MusicBus, EffectsBus, InterfaceBus, AmbienceBus })
        {
            AudioServer.AddBus();
            AudioServer.SetBusName(AudioServer.BusCount - 1, bus);
        }

        AudioServer.AddBusEffect(AudioServer.GetBusIndex(MusicBus), _filter);
        AudioServer.AddBusEffect(AudioServer.GetBusIndex(EffectsBus), _echo);

        foreach ((UiSound sound, (string file, float volume)) in Sounds)
        {
            if (Load(InterfaceFolder + file) is { } stream)
            {
                _uiStreams[sound] = (stream, volume);
            }
        }

        foreach ((Sfx sound, (string file, _)) in Field)
        {
            List<AudioStream> variants = Variants(FieldFolder + file);
            if (variants.Count == 0)
            {
                Log.Warning(LogCategory, $"Bruitage introuvable : {file}");
            }

            _fieldStreams[sound] = variants;
        }

        ResourceLoader.ListDirectory(VoiceFolder).Where(f => f.EndsWith(".ogg", StringComparison.Ordinal)).Select(f => VoiceFolder + f)
            .Concat(Tracks.Values.Distinct().Select(f => $"{MusicFolder}{f}.ogg")).ToList().ForEach(_toRead.Enqueue);

        AddPlayers(_fieldPlayers, 20, EffectsBus);
        AddPlayers(_uiPlayers, 6, InterfaceBus);
        for (int i = 0; i < 16; i++)
        {
            var placed = new AudioStreamPlayer3D { Name = $"Placed{i}", Bus = EffectsBus, UnitSize = 5f, MaxDb = 3f, PanningStrength = 0.7f };
            _host.AddChild(placed);
            _placedPlayers.Add(placed);
        }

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

        PlayField(Pick(variants, _lastVariant, sound), Field[sound].VolumeDb + gainDb, pitch);
    }

    /// <summary>Joue un bruitage à un endroit du monde : plus fort de près, et du bon côté.</summary>
    /// <param name="sound">Bruitage.</param>
    /// <param name="at">D'où il vient.</param>
    /// <param name="gainDb">Ajouté au volume de base (0 : normal à 5 m).</param>
    /// <param name="pitch">Hauteur.</param>
    public void PlayAt(Sfx sound, Vector3 at, float gainDb = 0f, float pitch = 1f)
    {
        if (_placedPlayers.Count == 0 || !_fieldStreams.TryGetValue(sound, out List<AudioStream>? variants) || variants.Count == 0)
        {
            return;
        }

        AudioStreamPlayer3D player = _placedPlayers[_nextPlaced];
        _nextPlaced = (_nextPlaced + 1) % _placedPlayers.Count;
        player.GlobalPosition = at;
        player.Stream = Pick(variants, _lastVariant, sound);
        player.VolumeDb = Field[sound].VolumeDb + gainDb;
        player.PitchScale = pitch * _random.RandfRange(0.92f, 1.08f);
        player.Play();
    }

    /// <summary>Un coup part : l'arme fend l'air, l'arc claque, le sort gronde.</summary>
    public void PlaySwing(StrikeSound strike, float gainDb = 0f, float pitch = 1f) => Play(strike switch
    {
        StrikeSound.Dagger => Sfx.SwingLight,
        StrikeSound.Axe => Sfx.SwingHeavy,
        StrikeSound.Arrow => Sfx.BowShot,
        StrikeSound.Fire => Sfx.CastFire,
        StrikeSound.Frost => Sfx.CastFrost,
        StrikeSound.Arcane => Sfx.CastArcane,
        StrikeSound.Bite or StrikeSound.Venom or StrikeSound.Fist => Sfx.SwingLight,
        _ => Sfx.Swing,
    }, gainDb, pitch);

    /// <summary>
    /// Un coup porte. Plusieurs couches jouent ensemble (l'arme, le corps touché, le poids du coup),
    /// chacune tirée parmi plusieurs prises : on n'entend presque jamais deux fois le même impact.
    /// </summary>
    /// <param name="strike">Ce qui frappe.</param>
    /// <param name="body">Ce qui est frappé.</param>
    /// <param name="severity">Gravité du coup, de 0 à 1.</param>
    /// <param name="heavy">Coup lourd (préparé, fatal).</param>
    /// <param name="critical">Coup critique.</param>
    /// <param name="pitch">Hauteur (plus grave pour les grosses créatures).</param>
    public void PlayImpact(StrikeSound strike, BodySound body, float severity, bool heavy, bool critical, float pitch = 1f)
    {
        float gain = -4f + (6f * severity);
        Play(strike switch
        {
            StrikeSound.Blade => Sfx.HitBlade,
            StrikeSound.Dagger => Sfx.HitDagger,
            StrikeSound.Axe => Sfx.HitAxe,
            StrikeSound.Staff => Sfx.HitStaff,
            StrikeSound.Arrow => Sfx.HitArrow,
            StrikeSound.Bite => Sfx.HitBite,
            StrikeSound.Fire => Sfx.HitFire,
            StrikeSound.Frost => Sfx.HitFrost,
            StrikeSound.Arcane => Sfx.HitArcane,
            StrikeSound.Venom => Sfx.HitVenom,
            _ => Sfx.Hit,
        }, gain, pitch);
        if (body != BodySound.Flesh)
        {
            Play(body switch
            {
                BodySound.Slime => Sfx.BodySlime,
                BodySound.Bone => Sfx.BodyBone,
                BodySound.Stone => Sfx.BodyStone,
                _ => Sfx.BodyGhost,
            }, gain, pitch);
        }

        if (critical)
        {
            Play(Sfx.Crit, gain);
        }
        else if (heavy)
        {
            Play(Sfx.Heavy, gain - 3f, pitch);
        }
    }

    /// <summary>Une créature donne de la voix (sans effet si l'espèce n'en a pas).</summary>
    public void PlayVoice(string voice, VoiceCue cue, float gainDb = 0f, float pitch = 1f)
    {
        if (voice.Length == 0)
        {
            return;
        }

        if (!_voices.TryGetValue((voice, cue), out List<AudioStream>? takes))
        {
            takes = _voices[(voice, cue)] = Variants($"{VoiceFolder}{voice}_{cue.ToString().ToLowerInvariant()}");
        }

        if (takes.Count > 0)
        {
            PlayField(Pick(takes, _lastVoice, (voice, cue)), -11f + gainDb, pitch);
        }
    }

    /// <summary>Une prise au hasard, jamais deux fois de suite la même.</summary>
    private AudioStream Pick<TKey>(List<AudioStream> takes, Dictionary<TKey, int> last, TKey key)
        where TKey : notnull
    {
        int pick = _random.RandiRange(0, takes.Count - 1);
        if (takes.Count > 1 && last.TryGetValue(key, out int previous) && previous == pick)
        {
            pick = (pick + 1) % takes.Count;
        }

        last[key] = pick;
        return takes[pick];
    }

    /// <summary>Les prises d'un bruitage : « chemin_1.ogg », « chemin_2.ogg »…</summary>
    private static List<AudioStream> Variants(string path)
    {
        var takes = new List<AudioStream>();
        for (int i = 1; ResourceLoader.Exists($"{path}_{i}.ogg"); i++)
        {
            takes.Add(GD.Load<AudioStream>($"{path}_{i}.ogg"));
        }

        return takes;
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

        _echo.Wet = Mathf.MoveToward(_echo.Wet, Echo * 0.3f, dt * 0.4f);
        ReadAhead();
        _filter.CutoffHz = Mathf.Lerp(_filter.CutoffHz, Muffled ? MuffledCutoff : OpenCutoff, 1f - Mathf.Exp(-(Muffled ? 7f : 3f) * dt));
    }

    /// <summary>
    /// Lit d'avance, à côté du jeu, les voix et les musiques : la première morsure ou le premier changement d'air arrêtait
    /// l'image le temps de lire le disque. C'est le moteur qui lit, un fichier après l'autre ; garder la référence suffit,
    /// il les retrouve ensuite aussitôt.
    /// </summary>
    private void ReadAhead()
    {
        if (_reading is not null)
        {
            if (ResourceLoader.LoadThreadedGetStatus(_reading) == ResourceLoader.ThreadLoadStatus.InProgress)
            {
                return;
            }

            CloseReading();
        }

        while (_reading is null && _toRead.TryDequeue(out string? next))
        {
            _reading = ResourceLoader.Exists(next) && ResourceLoader.LoadThreadedRequest(next) == Error.Ok ? next : null;
        }
    }

    private void CloseReading()
    {
        if (_reading is not null && ResourceLoader.LoadThreadedGet(_reading) is AudioStream stream)
        {
            _ready.Add(stream);
        }

        _reading = null;
    }

    public void Shutdown()
    {
        _toRead.Clear();
        CloseReading();
        _ready.Clear();
        foreach (AudioStreamPlayer? player in _music)
        {
            player?.Stop();
        }

        _uiPlayers.Clear();
        _fieldPlayers.Clear();
        _placedPlayers.Clear();
        _fieldStreams.Clear();
        _voices.Clear();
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
}
