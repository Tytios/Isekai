using System.Collections.Generic;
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
    private static readonly Color PortraitNight = new(0.03f, 0.08f, 0.20f);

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
        var blank = Image.CreateEmpty(PortraitSize, PortraitSize, false, Image.Format.Rgba8);
        blank.Fill(PortraitNight);
        Hero.Portrait = _portrait = ImageTexture.CreateFromImage(blank);
        if (_look.Name.Length > 0)
        {
            Hero.Name = _look.Name;
        }
    }

    /// <summary>Le rang d'aventurier se voit : tenue, port, sillage des coups (et l'ami qui joue avec nous le voit aussi).</summary>
    private void ShowStanding()
    {
        // Essais : « --rank=6 » habille le héros comme au rang S.
        int standing = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--rank=", System.StringComparison.Ordinal)) is { } asked ? asked["--rank=".Length..].ToInt() : (int)_guild.Rank;
        if (_look.Standing != standing)
        {
            _look = _look with { Standing = standing };
            Hero.Visual = Looks.Compose(_plainVisual, _look);
            _heroView?.Restyle(Hero.Visual);
            if (_heroView is not null)
            {
                _ = TakePortrait();
            }
        }
    }

    /// <summary>Apparence d'un autre joueur (absente : héros par défaut).</summary>
    private UnitVisualResource VisualOf(HeroLook? look) => Looks.Compose(_plainVisual, look ?? Looks.Options.Default);

    // Ce que porte le héros sur sa dernière photo, et le numéro de celle-ci.
    private string? _portraitGear;
    private int _portraitTake;

    // Une seule texture, redessinée à chaque photo : le cadre, le combat et la carte d'aventurier changent ensemble.
    private ImageTexture _portrait = null!;

    /// <summary>
    /// Photographie le héros de face, tel qu'il est : son visage et ce qu'il porte. Refaite quand son équipement change
    /// (demande de l'auteur du 26/12/2026 : jamais d'image dessinée à la place du vrai personnage).
    /// </summary>
    private async Task TakePortrait()
    {
        List<HeldItemResource> worn = WornItems().ToList();
        string gear = _look.Standing + string.Join('|', worn.Concat(StowedItems()).Select(i => i.ResourcePath));
        if (gear == _portraitGear || DisplayServer.GetName() == "headless")
        {
            return;
        }

        _portraitGear = gear;
        int take = ++_portraitTake;

        var viewport = new SubViewport { OwnWorld3D = true, Size = new Vector2I(PortraitSize, PortraitSize), Msaa3D = Viewport.Msaa.Msaa4X, RenderTargetUpdateMode = SubViewport.UpdateMode.Always };
        viewport.AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color,
                BackgroundColor = PortraitNight,
                AmbientLightSource = Godot.Environment.AmbientSource.Color,
                AmbientLightColor = new Color(0.45f, 0.55f, 0.8f),
                AmbientLightEnergy = 0.8f,
                TonemapMode = Godot.Environment.ToneMapper.Agx,
            },
        });
        viewport.AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-30f, 40f, 0f), LightEnergy = 2.2f, LightColor = new Color(1f, 0.9f, 0.78f) });
        viewport.AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-15f, -150f, 0f), LightEnergy = 4f, LightColor = new Color(0.25f, 0.66f, 1f) });
        float eyes = 2.185f * Hero.Visual!.Scale;
        viewport.AddChild(new Camera3D { Position = new Vector3(0f, eyes - 0.06f, 1.4f), Fov = 24f });
        UnitView view = UnitView.Create(Hero.Visual, "Portrait");
        view.SetLabel(string.Empty);
        viewport.AddChild(view);
        AddChild(viewport);
        view.SetHeldItems(worn, StowedItems());
        view.FaceNow(view.GlobalPosition + Vector3.Back);
        await Frames(4);
        if (take != _portraitTake)
        {
            // Il s'est changé entre-temps : la photo suivante est la bonne.
            viewport.QueueFree();
            return;
        }

        _portrait.SetImage(viewport.GetTexture().GetImage());
        viewport.QueueFree();
    }

    // ───────────────────────────── Sonde ─────────────────────────────

    /// <summary>Essai (« --swing ») : le héros frappe dans le vide, encore et encore, le temps d'une capture.</summary>
    private async void SwingForever()
    {
        while (IsInstanceValid(_heroView))
        {
            _heroView.Armed = true;
            await _heroView.PlayAction("Melee_1H_Attack_Slice_Horizontal");
        }
    }

    /// <summary>À chaque rang : sa tenue existe et se montre seule, le port se redresse, et la lame laisse un sillage dès le rang E.</summary>
    private async Task ProbeStanding()
    {
        HeroLook before = _look;
        bool armed = _heroView.Armed;
        _heroView.Armed = true;
        float poise = float.MinValue;
        for (int standing = 0; standing <= HeroLook.MaxStanding; standing++)
        {
            UnitVisualResource visual = Looks.Compose(_plainVisual, before with { Standing = standing });
            _heroView.Restyle(visual);
            List<string> shown = _heroView.FindChildren("*", nameof(MeshInstance3D), true, false).Cast<MeshInstance3D>().Where(m => m.Visible && Looks.RankParts.Contains(m.Name.ToString())).Select(m => m.Name.ToString()).ToList();
            Probe(shown.Count == (standing == 0 ? 0 : 1) && shown.All(n => n == Looks.RankParts[standing]), $"allure {standing} : tenues montrées « {string.Join(", ", shown)} »");
            Probe(visual.Poise > poise, $"allure {standing} : le port ne se redresse pas");
            poise = visual.Poise;
            int drawn = _heroView.Trail?.Drawn ?? 0;
            await _heroView.PlayAction("Melee_1H_Attack_Slice_Horizontal");
            Probe(((_heroView.Trail?.Drawn ?? 0) > drawn) == (standing > 0), $"allure {standing} : sillage de l'arme");
        }

        _heroView.Armed = armed;
        _heroView.Restyle(Hero.Visual!);
        Probe(_look.Standing == (int)_guild.Rank, "l'allure ne suit pas le rang");
    }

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
