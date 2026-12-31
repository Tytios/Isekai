using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Isekai.Data;
using Isekai.Simulation.Cards;

namespace Isekai.Presentation.World;

/// <summary>
/// Le studio photo (demande de l'auteur, 31/12/2026 : les vrais personnages du jeu, pas des images générées). Il photographie
/// chaque monstre tel qu'il est en jeu, avec ses armes et ses gestes ; <c>Tools/blender/illustrer_photos.py</c> pose ensuite le
/// trait d'encre et le fond. Deux images par sujet : la photo, et la profondeur, qui sert à tracer les contours.
/// </summary>
public partial class PhotoStudio : Node
{
    private const float Lens = 32f;
    private static readonly string[] Heads = { "head", "skull", "tete" };
    // Ces cartes-là montrent déjà leur arme, ou une pièce de collection.
    private static readonly string[] Shot = { "sword_", "axe_", "dagger_", "bow_", "lance_", "staff_", "shield_", "trophy_", "fist_" };

    private SubViewport _photo = null!;
    private SubViewport _depth = null!;
    private Camera3D _camera = null!;
    private Camera3D _depthCamera = null!;
    private ShaderMaterial _distance = null!;
    private bool _insect;

    /// <param name="catalog">Pour celle qui mène la formation.</param>
    /// <param name="folder">Où poser les images brutes.</param>
    /// <param name="only">Noms voulus (vide : tout). « nom@0.4 » fige le geste à cet instant, « nom@0.4@60 » tourne le sujet.</param>
    public async Task Run(CatalogResource catalog, string folder, IReadOnlyList<string> only)
    {
        DirAccess.MakeDirRecursiveAbsolute(folder);
        Build();
        var monsters = new List<MonsterResource>();
        foreach (string place in new[] { "res://Data/Monsters", "res://Data/Monsters/Anciens", "res://Data/Monsters/Regions" })
        {
            monsters.AddRange(DirAccess.GetFilesAt(place).Where(f => f.EndsWith(".tres", StringComparison.Ordinal)).Select(f => GD.Load<Resource>($"{place}/{f}")).OfType<MonsterResource>());
        }

        await Shoot(folder, only, "instructor", catalog.Instructor!, null, 0.3f, true);
        foreach (MonsterResource monster in monsters.Where(m => m.Visual is not null && m.Portrait is not null))
        {
            string name = System.IO.Path.GetFileNameWithoutExtension(monster.Portrait!.ResourcePath);
            await Shoot(folder, only, monster.Portrait.ResourcePath.Contains("/anciens/") ? "anciens_" + name : name, monster.Visual!, null, 0.3f, true);
        }

        var done = new HashSet<string>();
        foreach (MonsterResource monster in monsters.Where(m => m.Visual is not null))
        {
            foreach (CardResource card in monster.Deck.Where(c => c.Illustration is not null && !Shot.Any(s => c.Id.StartsWith(s, StringComparison.Ordinal)) && done.Add(c.Id)))
            {
                await Shoot(folder, only, "carte_" + card.Id, monster.Visual!, card.AnimationName, 0.45f, false);
            }
        }

        GD.Print("studio : fini");
    }

    private void Build()
    {
        _photo = new SubViewport { OwnWorld3D = true, TransparentBg = true, Msaa3D = Viewport.Msaa.Msaa8X, RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
        AddChild(_photo);
        _photo.AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color,
                BackgroundColor = Colors.Black,
                AmbientLightSource = Godot.Environment.AmbientSource.Color,
                AmbientLightColor = new Color(0.62f, 0.67f, 0.85f),
                AmbientLightEnergy = 0.75f,
            },
        });
        // Une clé chaude, un liseré bleu d'un côté, un contre-jour violet de l'autre : la lumière des miniatures.
        _photo.AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-38f, -34f, 0f), LightEnergy = 1.7f, LightColor = new Color(1f, 0.93f, 0.82f), ShadowEnabled = true });
        _photo.AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-12f, 158f, 0f), LightEnergy = 1.5f, LightColor = new Color(0.18f, 0.62f, 1f) });
        _photo.AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-14f, -140f, 0f), LightEnergy = 1.4f, LightColor = new Color(0.45f, 0.42f, 1f) });
        _camera = new Camera3D { Fov = Lens, Near = 0.02f, Far = 200f };
        _photo.AddChild(_camera);
        _depth = new SubViewport { World3D = _photo.World3D ?? _photo.FindWorld3D(), TransparentBg = true, UseHdr2D = true, RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
        AddChild(_depth);
        _depthCamera = new Camera3D { Fov = Lens, Near = 0.02f, Far = 200f, Environment = new Godot.Environment { BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = Colors.Black } };
        _depth.AddChild(_depthCamera);
        _distance = new ShaderMaterial
        {
            Shader = GD.Load<Shader>("res://Assets/Shaders/studio_distance.gdshader"),
        };
    }

    private async Task Shoot(string folder, IReadOnlyList<string> only, string name, UnitVisualResource visual, string? clip, float share, bool face)
    {
        string? wish = only.FirstOrDefault(o => o.Split('@')[0] == name);
        if (only.Count > 0 && wish is null)
        {
            return;
        }

        string[] how = wish?.Split('@') ?? Array.Empty<string>();
        float Asked(int at, float otherwise) => how.Length > at ? float.Parse(how[at], CultureInfo.InvariantCulture) : otherwise;
        UnitView view = UnitView.Create(visual, "Subject");
        _photo.AddChild(view);
        view.SetLabel(string.Empty);
        view.GlobalPosition = Vector3.Zero;
        view.FaceNow(Vector3.Back);
        await Frames(2);
        view.FreezeAt(clip is not null && view.CanPlay(clip) ? clip : visual.IdleAnimation, Asked(1, share));
        await Frames(2);

        // Un premier cliché de loin donne la place exacte du sujet, armes et ailes comprises.
        float turn = Mathf.DegToRad(Asked(2, face ? 26f : 42f)), lift = Mathf.DegToRad(Asked(3, 6f));
        var look = new Vector3(Mathf.Sin(turn) * Mathf.Cos(lift), Mathf.Sin(lift), Mathf.Cos(turn) * Mathf.Cos(lift));
        Vector3 middle = new(0f, 1.2f, 0f);
        float size = 14f;
        Vector2I frame = face ? new Vector2I(1024, 1024) : new Vector2I(1400, 980);
        Vector3? head = face && !name.Contains("slime") ? HeadOf(view) : null;
        float tall = 0f;
        for (int pass = 0; pass < 3; pass++)
        {
            Aim(middle, size, look, new Vector2I(700, 700));
            await Frames(3);
            Image rough = _photo.GetTexture().GetImage();
            Rect2I used = rough.GetUsedRect();
            if (used.Size == Vector2I.Zero)
            {
                GD.PushWarning($"studio : {name} ne se voit pas");
                view.QueueFree();
                return;
            }

            Vector2 center = (used.Position + (Vector2)used.Size / 2f - new Vector2(350f, 350f)) / 700f * size;
            middle += (_camera.GlobalBasis.X * center.X) - (_camera.GlobalBasis.Y * center.Y);
            Vector2 body = (Vector2)used.Size / 700f * size;
            tall = body.Y;
            size = Mathf.Max(body.X * (frame.Y / (float)frame.X), body.Y) * (pass == 2 ? 1f : 1.15f);
        }

        if (head is { } skull)
        {
            // Un visage : la tête et les épaules. Sans tête (un limon), le corps entier.
            // Une bête a le museau loin devant l'os de sa tête : on vise entre les deux. Un insecte est plus large que haut.
            bool upright = visual.AnimationSources.Count > 0, insect = _insect;
            size = tall * Asked(4, upright ? 0.40f : insect ? 0.95f : 0.50f);
            middle = skull + (Vector3.Up * size * Asked(5, upright ? 0.10f : insect ? 0.06f : -0.04f)) + (Vector3.Back * size * (upright ? 0f : 0.10f));
        }
        else
        {
            size *= Asked(4, face ? 1.16f : 1.12f);
            if (!face && visual.AnimationSources.Count > 0 && how.Length < 5)
            {
                // Un bipède en pied serait tout petit dans une image large : on le cadre aux genoux.
                size *= 0.74f;
                middle += Vector3.Up * size * 0.14f;
            }
        }

        Aim(middle, size, look, frame);
        await Frames(4);
        _photo.GetTexture().GetImage().SavePng($"{folder}/{name}.png");
        float away = _camera.GlobalPosition.DistanceTo(middle);
        _distance.SetShaderParameter("middle", away);
        _distance.SetShaderParameter("size", size);
        foreach (GeometryInstance3D part in view.FindChildren("*", nameof(GeometryInstance3D), true, false).OfType<GeometryInstance3D>())
        {
            part.MaterialOverride = _distance;
        }

        await Frames(3);
        Image depth = _depth.GetTexture().GetImage();
        depth.Convert(Image.Format.Rgbaf);
        depth.SaveExr($"{folder}/{name}_position.exr");
        view.QueueFree();
        await Frames(1);
        GD.Print($"studio : {name}");
    }

    private void Aim(Vector3 middle, float size, Vector3 look, Vector2I frame)
    {
        _photo.Size = _depth.Size = frame;
        // La taille est celle du petit côté de l'image : le champ de vision de Godot est vertical.
        float away = size / 2f / Mathf.Tan(Mathf.DegToRad(Lens / 2f));
        _camera.LookAtFromPosition(middle + (look * away), middle);
        _depthCamera.GlobalTransform = _camera.GlobalTransform;
    }

    private Vector3? HeadOf(UnitView view)
    {
        foreach (Skeleton3D rig in view.FindChildren("*", nameof(Skeleton3D), true, false).OfType<Skeleton3D>())
        {
            foreach (string wanted in Heads)
            {
                for (int bone = 0; bone < rig.GetBoneCount(); bone++)
                {
                    if (rig.GetBoneName(bone).Equals(wanted, StringComparison.OrdinalIgnoreCase))
                    {
                        _insect = wanted == "skull";
                        return rig.GlobalTransform * rig.GetBoneGlobalPose(bone).Origin;
                    }
                }
            }
        }

        return null;
    }

    private async Task Frames(int count)
    {
        for (int i = 0; i < count; i++)
        {
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
        }
    }
}
