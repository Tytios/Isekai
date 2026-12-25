using System.Linq;
using System.Threading.Tasks;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.UI;
using Isekai.Simulation.Heroes;

namespace Isekai.Presentation.World;

/// <summary>Le héros tel que le joueur l'a créé : apparence, nom et portrait.</summary>
/// <remarks>
/// On remplace <see cref="Hero"/> par une copie habillée, avant tout le reste : le monde, le sac, la carte
/// d'aventurier et le combat continuent de lire la fiche du héros, sans savoir qu'il a été personnalisé.
/// </remarks>
public partial class WorldController
{
    private const int PortraitSize = 256;

    private HeroLook _look = new();
    private HeroLook? _hostLook;
    private UnitVisualResource _plainVisual = null!;

    /// <summary>Ce que l'écran de création propose.</summary>
    [Export]
    public HeroLooksResource Looks { get; set; } = null!;

    /// <summary>À appeler en premier : le reste de la mise en place lit déjà la fiche du héros.</summary>
    private void SetUpLook()
    {
        SaveService saves = Game.Instance.Saves;
        HeroLook? chosen = saves.PendingLoad is { } save ? save.Hero.Look : saves.PendingLook ?? Looks.DevLook();
        saves.PendingLook = null;
        _look = chosen is null ? Looks.Options.Default : Looks.Options.Clean(chosen);
        _plainVisual = Hero.Visual!;
        Hero = (HeroResource)Hero.Duplicate();
        Hero.Visual = Looks.Compose(_plainVisual, _look);
        if (_look.Name.Length > 0)
        {
            Hero.Name = _look.Name;
        }

        // Le portrait peint d'origine reste celui du héros par défaut ; un héros créé a le sien.
        if (chosen is not null)
        {
            _ = TakePortrait();
        }
    }

    /// <summary>Apparence d'un autre joueur (absente : héros par défaut).</summary>
    private UnitVisualResource VisualOf(HeroLook? look) => Looks.Compose(_plainVisual, look ?? Looks.Options.Default);

    /// <summary>Photographie le visage du héros dans une petite scène à part, puis la range.</summary>
    private async Task TakePortrait()
    {
        if (DisplayServer.GetName() == "headless")
        {
            return;
        }

        var viewport = new SubViewport { OwnWorld3D = true, Size = new Vector2I(PortraitSize, PortraitSize), Msaa3D = Viewport.Msaa.Msaa4X, RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
        viewport.AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color,
                BackgroundColor = new Color(0.03f, 0.08f, 0.20f),
                AmbientLightSource = Godot.Environment.AmbientSource.Color,
                AmbientLightColor = new Color(0.45f, 0.55f, 0.8f),
                AmbientLightEnergy = 0.8f,
                TonemapMode = Godot.Environment.ToneMapper.Agx,
            },
        });
        viewport.AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-30f, 40f, 0f), LightEnergy = 2.2f, LightColor = new Color(1f, 0.9f, 0.78f) });
        viewport.AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-15f, -150f, 0f), LightEnergy = 4f, LightColor = new Color(0.25f, 0.66f, 1f) });
        float eyes = 2.185f * Hero.Visual!.Scale;
        viewport.AddChild(new Camera3D { Position = new Vector3(0f, eyes + 0.01f, 1.15f), Fov = 24f });
        UnitView view = UnitView.Create(Hero.Visual, "Portrait");
        view.SetLabel(string.Empty);
        viewport.AddChild(view);
        AddChild(viewport);
        view.FaceNow(view.GlobalPosition + new Vector3(0.32f, 0f, 1f));
        await Frames(4);
        Hero.Portrait = ImageTexture.CreateFromImage(viewport.GetTexture().GetImage());
        viewport.QueueFree();
        if (_combat is null)
        {
            RefreshExplorationHud();
        }
    }

    // ───────────────────────────── Sonde ─────────────────────────────

    /// <summary>Introduction et création : chaque option existe dans les deux corps, chaque texte et bouton tient à l'écran.</summary>
    private async Task ProbeCreation()
    {
        foreach (PackedScene body in Looks.Bodies)
        {
            Node model = body.Instantiate();
            var meshes = model.FindChildren("*", nameof(MeshInstance3D), true, false).Cast<MeshInstance3D>().ToDictionary(m => m.Name.ToString());
            string file = body.ResourcePath.GetFile();
            foreach (HeroOptionResource option in Looks.Hairs.Concat(Looks.Beards).Concat(Looks.Scars).Where(o => o.Id.Length > 0))
            {
                Probe(meshes.ContainsKey(option.Part), $"{file} : pièce « {option.Part} » absente");
            }

            Probe(meshes.ContainsKey(Looks.BodyPart), $"{file} : corps absent");
            if (meshes.TryGetValue(Looks.BodyPart, out MeshInstance3D? skin))
            {
                foreach (string shape in Looks.FaceShapes.Where(f => f.Length > 0).Append(Looks.SlimShape).Append(Looks.StoutShape).Append(Looks.MuscleShape))
                {
                    Probe(skin.FindBlendShapeByName(shape) >= 0, $"{file} : forme « {shape} » absente");
                }

                var materials = Enumerable.Range(0, skin.Mesh.GetSurfaceCount()).Select(i => skin.Mesh.SurfaceGetMaterial(i)?.ResourceName).ToList();
                foreach (string material in new[] { Looks.SkinMaterial, Looks.EyeMaterial, Looks.HairMaterial })
                {
                    Probe(materials.Contains(material), $"{file} : matière « {material} » absente");
                }
            }

            model.Free();
        }

        var story = GD.Load<StoryResource>("res://Data/Story/prologue.tres");
        Probe(story.Pages.Count > 0, "introduction vide");
        foreach (StoryPanelResource panel in story.Pages.SelectMany(p => p.Panels))
        {
            Probe(panel.Text.Length > 0, "un moment de l'introduction sans texte");
            Probe(new Rect2(-0.001f, -0.001f, 1.002f, 1.002f).Encloses(panel.Frame), $"case hors de la page : « {panel.Text} »");
        }

        Window window = GetWindow();
        foreach (string path in new[] { ScenePaths.Prologue, ScenePaths.HeroCreation })
        {
            var layer = new CanvasLayer { Layer = 90 };
            AddChild(layer);
            Node screenRoot = GD.Load<PackedScene>(path).Instantiate();
            foreach (StoryPlayer player in screenRoot.FindChildren("*", owned: false).Prepend(screenRoot).OfType<StoryPlayer>())
            {
                player.Holds = true;
            }

            layer.AddChild(screenRoot);
            foreach ((string screen, Vector2I size) in ProbeScreens)
            {
                window.Size = size;
                await Frames(4);
                Rect2 view = GetViewport().GetVisibleRect();
                foreach (Control control in Shown(layer).Where(c => c is Button or HSlider or LineEdit or Label { Text.Length: > 0 }))
                {
                    Rect2 rect = control.GetGlobalRect();
                    Probe(view.Grow(1f).Encloses(rect), $"{path.GetFile()} en {screen} : {control.GetType().Name} « {(control as Button)?.Text ?? (control as Label)?.Text} » sort de l'écran ({rect} dans {view})");
                }
            }

            layer.QueueFree();
            await Frames(2);
        }
    }
}
