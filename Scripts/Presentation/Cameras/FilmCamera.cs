using System.Globalization;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Presentation.World;

namespace Isekai.Presentation.Cameras;

/// <summary>
/// Caméra de tournage, pour les vidéos de présentation (<c>--film=lacet,lacet,recul,recul,plongée,plongée,hauteur</c>).
/// </summary>
/// <remarks>
/// Elle tourne autour du héros, d'une valeur à l'autre, entre <c>--film-from</c> et <c>--film-from + --film-for</c>
/// secondes, sans interface. <c>--film=hud</c> garde la caméra et l'interface du jeu. Dans les deux cas la musique du
/// jeu se tait (le montage pose la sienne) et les bruitages restent. À filmer avec « --write-movie » de Godot.
/// </remarks>
public partial class FilmCamera : Camera3D
{
    private readonly Node3D _subject;
    private readonly float[] _path;
    private readonly double _from;
    private readonly double _for;
    private readonly bool _empty = OS.GetCmdlineUserArgs().Contains("--film-empty");
    private readonly bool _behind = OS.GetCmdlineUserArgs().Contains("--film-behind");
    private readonly bool _duel = OS.GetCmdlineUserArgs().Contains("--film-duel");
    private static readonly bool Words = OS.GetCmdlineUserArgs().Contains("--film-words");
    private Vector3? _heart;
    private float _lead;
    private double _time;

    private FilmCamera(Node3D subject, float[] path, double from, double duration)
    {
        (_subject, _path, _from, _for) = (subject, path, from, duration);
        ProcessMode = ProcessModeEnum.Always;
        // Après tout le monde : ce que le jeu vient de rallumer est aussitôt caché.
        ProcessPriority = 1000;
        Fov = 42f;
        Far = 600f;
    }

    /// <summary>On tourne sans interface : pas de contour lumineux autour de ce qu'on peut toucher.</summary>
    public static bool HidesInterface { get; } = Read(OS.GetCmdlineUserArgs(), "--film=") is { } film && film != "hud"
        && !OS.GetCmdlineUserArgs().Contains("--film-hud");

    /// <summary>Les adversaires du combat en cours : « --film-duel » cadre le héros et le plus proche d'entre eux.</summary>
    public static System.Collections.Generic.List<UnitView> Foes { get; set; } = new();

    /// <summary>Installe la caméra si le jeu est lancé pour un tournage.</summary>
    public static void Install(Node world, Node3D subject)
    {
        string[] args = OS.GetCmdlineUserArgs();
        if (Read(args, "--film=") is { } film)
        {
            float[] path = film is "hud" or "still" ? System.Array.Empty<float>() : film.Split(',').Select(v => float.Parse(v, CultureInfo.InvariantCulture)).ToArray();
            world.AddChild(new FilmCamera(subject, path, Number(args, "--film-from=", 4), Number(args, "--film-for=", 4)));
        }
    }

    private static string? Read(string[] args, string option) =>
        args.FirstOrDefault(a => a.StartsWith(option, System.StringComparison.Ordinal))?[option.Length..];

    private static double Number(string[] args, string option, double otherwise) =>
        Read(args, option) is { } text ? double.Parse(text, CultureInfo.InvariantCulture) : otherwise;

    public override void _Process(double delta)
    {
        AudioServer.SetBusMute(AudioServer.GetBusIndex(AudioService.MusicBus), true);
        if (_time == 0)
        {
            // Au montage, tout ce qui précède est l'écran de chargement.
            GD.Print($"[Film] Moteur à l'image {Engine.GetFramesDrawn()}.");
        }

        _time += delta;
        if (OS.HasFeature("movie") && _time > _from + _for + 0.5)
        {
            GetTree().Quit();
        }

        if (!IsInstanceValid(_subject) || (!HidesInterface && _path.Length < 7))
        {
            return;
        }

        if (HidesInterface)
        {
            HideWords(GetTree().Root);
        }

        if (_empty)
        {
            _subject.Visible = false;
        }

        if (_path.Length < 7)
        {
            return; // « still » : le cadrage du jeu, sans son interface
        }

        float t = Mathf.SmoothStep(0f, 1f, (float)Mathf.Clamp((_time - _from) / _for, 0, 1));
        // « --film-behind » : le lacet part de la caméra du jeu, qui regarde déjà ce qu'il faut voir.
        if (_behind && GetViewport().GetCamera3D() is { } game && game != this)
        {
            Vector3 back3 = game.GlobalBasis.Z;
            _lead = Mathf.RadToDeg(Mathf.Atan2(back3.X, back3.Z));
        }

        Vector3 heart = _subject.GlobalPosition;
        // « --film-duel » : au milieu des deux, de profil ; tout glisse, pour ne pas sauter à chaque pas.
        if (_duel && Foes.Where(f => IsInstanceValid(f) && f.Visible).OrderBy(f => f.GlobalPosition.DistanceSquaredTo(heart)).FirstOrDefault() is { } foe)
        {
            Vector3 across = foe.GlobalPosition - heart;
            float side = Mathf.RadToDeg(Mathf.Atan2(across.X, across.Z)) - 90f;
            float follow = _heart is null ? 1f : 1f - Mathf.Exp(-3f * (float)delta);
            _lead = _heart is null ? side : Mathf.RadToDeg(Mathf.LerpAngle(Mathf.DegToRad(_lead), Mathf.DegToRad(side), follow));
            _heart = (_heart ?? (heart + (across * 0.5f))).Lerp(heart + (across.LimitLength(6f) * 0.5f), follow);
            heart = _heart.Value;
        }

        float yaw = Mathf.DegToRad(_lead + Mathf.Lerp(_path[0], _path[1], t));
        float back = Mathf.Lerp(_path[2], _path[3], t);
        float pitch = Mathf.DegToRad(Mathf.Lerp(_path[4], _path[5], t));
        Vector3 at = heart + (Vector3.Up * _path[6]);
        GlobalPosition = at + (new Vector3(Mathf.Sin(yaw) * Mathf.Cos(pitch), Mathf.Sin(pitch), Mathf.Cos(yaw) * Mathf.Cos(pitch)) * back);
        LookAt(at);
        MakeCurrent();
    }

    /// <summary>Cache l'interface et les noms au-dessus des têtes ; garde les couleurs de l'ambiance (couches négatives).</summary>
    private static void HideWords(Node node)
    {
        foreach (Node child in node.GetChildren())
        {
            switch (child)
            {
                case CanvasLayer { Layer: >= 0 } layer:
                    layer.Visible = false;
                    break;
                case Label3D label when !Words:
                    label.Visible = false;
                    break;
                default:
                    HideWords(child);
                    break;
            }
        }
    }
}
