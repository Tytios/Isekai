using System;
using System.Collections.Generic;
using Godot;
using Isekai.Core;
using Isekai.Presentation.World;

namespace Isekai.Presentation.Town;

/// <summary>
/// Le barde : c'est lui, et lui seul, qui fait la musique de la salle. Le son part de son luth, plus
/// fort près de l'estrade que dans le coin opposé. Entre deux airs il salue, accorde, et la salle applaudit.
/// </summary>
/// <remarks>Son répertoire vient de la scène de la salle : chaque taverne a donc ses propres airs.</remarks>
public partial class HallBard : Node3D
{
    /// <summary>Plus loin que cela de l'estrade, il n'y est pas : silence.</summary>
    private const float OnStage = 1.4f;

    private readonly AudioStreamPlayer3D _lute = new()
    {
        Name = "Lute",
        Bus = AudioService.MusicBus,
        // Pleine puissance à 6 m ; à l'autre bout de la salle (18 m), on l'entend encore, en fond.
        UnitSize = 6f,
        MaxDb = 3f,
        PanningStrength = 0.8f,
        AttenuationFilterCutoffHz = 20500f,
    };

    private readonly RandomNumberGenerator _random = new();
    private IReadOnlyList<AudioStream> _repertoire = Array.Empty<AudioStream>();
    private TavernView _hall = null!;
    private Vector3 _stage;
    private int _next;
    private double _restUntil;
    private double _poseUntil;
    private double _time;

    /// <summary>Un vers sur les exploits du moment, quand il chante ; <c>null</c> : rien de spécial à raconter.</summary>
    public Func<string?> Verse { get; set; } = () => null;

    /// <summary>Un air vient de finir.</summary>
    public event Action? Finished;

    /// <summary>Celui qui joue (<c>null</c> : la salle n'a pas de barde).</summary>
    public UnitView? View { get; private set; }

    public bool IsPlaying => _lute.Playing;

    /// <summary>D'où vient la musique.</summary>
    public Vector3 SoundAt => _lute.GlobalPosition;

    public void SetUp(TavernView hall, UnitView? view)
    {
        _hall = hall;
        View = view;
        _repertoire = hall.Repertoire;
        _next = _repertoire.Count > 0 ? _random.RandiRange(0, _repertoire.Count - 1) : 0;
        foreach (AudioStream piece in _repertoire)
        {
            if (piece is AudioStreamOggVorbis ogg)
            {
                ogg.Loop = false;
            }
        }

        AddChild(_lute);
        _lute.Finished += OnPieceOver;
    }

    /// <summary>On entre : il est au milieu d'un air, il n'attendait pas le héros pour commencer.</summary>
    public void Enter()
    {
        if (View is null || _repertoire.Count == 0)
        {
            return;
        }

        _stage = _hall.PlacePosition("stage");
        Play(_random.RandfRange(0.05f, 0.6f));
    }

    public void Leave() => _lute.Stop();

    /// <param name="delta">Temps écoulé, en secondes.</param>
    /// <param name="hour">Heure du monde : la nuit, il joue plus bas.</param>
    public void Tick(double delta, double hour)
    {
        if (View is null || _repertoire.Count == 0)
        {
            return;
        }

        _time += delta;
        bool here = View.GlobalPosition.DistanceTo(_stage) < OnStage;
        _lute.GlobalPosition = View.GlobalPosition + (Vector3.Up * 1.0f);
        // Quand on lui parle, il baisse le ton sans s'arrêter.
        float wanted = (hour is < 6 or >= 22 ? -4f : 0f) + (View.Frozen ? -7f : 0f);
        _lute.VolumeDb = Mathf.MoveToward(_lute.VolumeDb, here ? wanted : -60f, (float)delta * 24f);
        if (!here)
        {
            if (_lute.Playing && _lute.VolumeDb <= -55f)
            {
                _lute.Stop();
                View.Posture = null;
            }

            return;
        }

        if (!_lute.Playing)
        {
            if (_time >= _restUntil)
            {
                Play(0f);
            }

            return;
        }

        if (_time >= _poseUntil)
        {
            // Un couplet, puis on laisse parler le luth.
            _poseUntil = _time + _random.RandfRange(8f, 15f);
            View.Posture = View.Posture == "Lute_Play" ? "Lute_Sing" : "Lute_Play";
            if (View.Posture == "Lute_Sing" && Verse() is { } verse)
            {
                View.Say(verse);
            }
        }
    }

    private void Play(float from)
    {
        AudioStream piece = _repertoire[_next];
        _next = (_next + 1) % _repertoire.Count;
        _lute.Stream = piece;
        _lute.VolumeDb = from > 0f ? -24f : -6f;
        _lute.Play(from * (float)piece.GetLength());
        View!.Posture = "Lute_Play";
        _poseUntil = _time + _random.RandfRange(8f, 15f);
    }

    /// <summary>Dernière note : il salue, la salle applaudit, et il souffle un peu.</summary>
    private void OnPieceOver()
    {
        if (View is null)
        {
            return;
        }

        _restUntil = _time + _random.RandfRange(11f, 18f);
        View.Posture = "Lute_Rest";
        _ = View.PlayAction("Lute_Bow");
        Finished?.Invoke();
    }

    /// <summary>Coupe court à l'air en cours, comme s'il venait de finir (captures et sondes).</summary>
    public void EndPiece()
    {
        _lute.Stop();
        OnPieceOver();
    }
}
