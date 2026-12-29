using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.UI;
using Isekai.Simulation.Heroes;
using Isekai.Simulation.Progression;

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

    /// <summary>Ce qu'il porte se voit, pièce par pièce, et sa lame aussi (l'ami qui joue avec nous le voit pareil).</summary>
    private void ShowOutfit()
    {
        HeroLook dressed = _look.Wearing(DevWear() ?? _outfit.Worn);
        float edge = Mathf.Clamp(0.4f + (0.5f * (_loadout?.MainHand is { } main && _weaponsById.TryGetValue(main.Id, out WeaponResource? weapon) ? weapon.Power : -1)), 0f, 1f);
        if (_look == dressed && Mathf.IsEqualApprox(edge, Hero.Visual!.Trail))
        {
            return;
        }

        bool changed = _look != dressed;
        _look = dressed;
        Hero.Visual = Looks.Compose(_plainVisual, _look, edge);
        _heroView?.Restyle(Hero.Visual);
        if (_heroView is not null)
        {
            _ = TakePortrait();
        }

        if (changed)
        {
            TellOutfit();
        }
    }

    /// <summary>Essais : « --wear=leather_vest,leather_cap » habille le héros sans toucher à son sac.</summary>
    private Dictionary<WornSlot, string>? DevWear()
    {
        const string prefix = "--wear=";
        if (OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith(prefix, System.StringComparison.Ordinal)) is not { } asked)
        {
            return null;
        }

        var worn = new Dictionary<WornSlot, string>();
        foreach (ItemResource item in asked[prefix.Length..].Split(',').Where(_itemsById.ContainsKey).Select(id => _itemsById[id]))
        {
            foreach (WornSlot slot in Outfit.SlotsFor(item.Gear).Where(s => !worn.ContainsKey(s)).Take(1))
            {
                worn[slot] = item.Id;
            }
        }

        return worn;
    }

    /// <summary>Apparence d'un autre joueur (absente : héros par défaut). Une pièce que ce jeu ne connaît pas ne laisse pas de trou.</summary>
    private UnitVisualResource VisualOf(HeroLook? look)
    {
        look ??= Looks.Options.Default;
        return Looks.Compose(_plainVisual, look.Wearing(look.Clothes().Where(c => _itemsById.TryGetValue(c.Value, out ItemResource? item) && Outfit.SlotsFor(item.Gear).Contains(c.Key))), OtherEdge);
    }

    /// <summary>Sillage de l'arme des autres joueurs : on ne sait pas ce que vaut la leur.</summary>
    private const float OtherEdge = 0.4f;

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
        string gear = _look.Worn + string.Join('|', worn.Concat(StowedItems()).Select(i => i.ResourcePath));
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

        Image? photo = await UI.ViewPhoto.Take(viewport);
        viewport.QueueFree();
        if (photo is not null && take == _portraitTake && IsInstanceValid(this))
        {
            _portrait.SetImage(photo);
        }
    }

    // ───────────────────────────── Sonde ─────────────────────────────

    /// <summary>Essai (« --work=dead_wood[,part,part…] ») : la même récolte, figée à plusieurs moments, côte à côte.</summary>
    private void FilmWork(string[] how)
    {
        GatherNodeResource node = Catalog.Gathering.First(n => n.Id == how[0]);
        WorkGesture work = WorkGestures[node.Gesture];
        float[] shares = how.Length > 1 ? how.Skip(1).Select(h => float.Parse(h, System.Globalization.CultureInfo.InvariantCulture)).ToArray() : new[] { 0f, work.Blows[0] - 0.1f, work.Blows[0], work.Stow };
        Vector3 origin = _heroView.GlobalPosition;
        for (int i = 0; i < shares.Length; i++)
        {
            Vector3 at = Grid.OnGround(origin + new Vector3((i - ((shares.Length - 1) / 2f)) * 2.6f, 0f, -1f));
            UnitView copy = UnitView.Create(_heroView.Visual, $"Work{i}");
            copy.SetLabel(string.Empty);
            AddChild(copy);
            copy.GlobalPosition = at;
            Node3D thing = node.Model!.Instantiate<Node3D>();
            thing.Scale = Vector3.One * node.Scale;
            AddChild(thing);
            thing.GlobalPosition = Grid.OnGround(at + new Vector3(work.Reach * (node.Tool is null ? 1f : Mathf.Sqrt(node.Scale)), 0f, 0.35f));
            copy.FaceNow(thing.GlobalPosition);
            copy.PoseAt(node.Gesture, shares[i], node.Tool);
        }

        _heroView.Visible = false;
    }

    /// <summary>
    /// Les gestes de métier : ils existent dans les deux corps, l'outil avance tranchant devant, et il touche ce qu'il doit toucher.
    /// </summary>
    private async Task ProbeWork()
    {
        foreach (GatherNodeResource node in Catalog.Gathering)
        {
            Probe(WorkGestures.ContainsKey(node.Gesture) && _heroView.ActionLength(node.Gesture) > 0f, $"{node.Id} : geste inconnu ({node.Gesture})");
        }

        Probe(Catalog.Gestures?.Knife is not null && _heroView.ActionLength("Work_Skin") > 0f, "pas de couteau pour dépecer");
        UnitView worker = UnitView.Create(_heroView.Visual, "Worker");
        AddChild(worker);
        worker.GlobalPosition = _heroView.GlobalPosition;
        worker.FaceNow(worker.GlobalPosition + Vector3.Back);
        Data.WeaponResource axe = Catalog.Weapons.First(w => w.Id == "battle_axe");
        PackedScene combatAxe = GD.Load<HeldItemResource>("res://Data/Held/axe.tres").Model!;
        var swings = Catalog.Gathering.Where(n => n.Tool is not null).Select(n => (n.Id, n.Gesture, n.Tool, WorkGestures[n.Gesture].Blows, Reach: WorkGestures[n.Gesture].Reach * Mathf.Sqrt(n.Scale)))
            .Append((axe.Id, "Melee_2H_Attack_Chop", combatAxe, new[] { 0.5f }, 0f)).Append((axe.Id, "Melee_2H_Attack_Slice", combatAxe, new[] { 0.5f }, 0f)).Append((axe.Id, "Melee_2H_Attack_Spin", combatAxe, new[] { 0.5f }, 0f));
        foreach ((string id, string gesture, PackedScene? tool, float[] blows, float reach) in swings)
        {
            foreach (float blow in blows)
            {
                worker.PoseAt(gesture, blow - 0.03f, tool);
                await Frames(2);
                Transform3D before = worker.ToolPose()!.Value;
                worker.PoseAt(gesture, blow, tool);
                await Frames(2);
                Transform3D after = worker.ToolPose()!.Value;
                Vector3 head = new(0f, 0.72f, 0f);
                float edge = ((after * head) - (before * head)).Normalized().Dot(-after.Basis.X.Normalized());
                Log.Info("Sonde", $"{id}, {gesture} : tranchant {edge:0.00}, touche à {Flat2(worker.ToolTip()!.Value - worker.GlobalPosition).Length():0.00} m, {worker.ToolTip()!.Value.Y - worker.GlobalPosition.Y:0.00} m du sol.");
                Probe(edge > 0.6f, $"{id} : l'outil frappe à l'envers ({gesture}, {edge:0.00})");
                Probe(reach == 0f || Mathf.Abs(Flat2(worker.ToolTip()!.Value - worker.GlobalPosition).Length() - reach) < 0.62f, $"{id} : l'outil frappe à côté");
            }
        }

        worker.QueueFree();
    }

    /// <summary>Essai (« --swing ») : le héros frappe dans le vide, encore et encore, le temps d'une capture.</summary>
    private async void SwingForever()
    {
        while (IsInstanceValid(_heroView))
        {
            _heroView.Armed = true;
            await _heroView.PlayAction("Melee_1H_Attack_Slice_Horizontal");
        }
    }

    /// <summary>Chaque pièce du jeu a son modèle dans les deux corps, se montre quand on la porte et remplace ce qu'elle couvre.</summary>
    private async Task ProbeOutfit()
    {
        var bodies = Looks.Bodies.Select(b => b.Instantiate()).ToList();
        List<HashSet<string>> known = bodies.Select(b => b.FindChildren("*", nameof(MeshInstance3D), true, false).Select(m => m.Name.ToString()).ToHashSet()).ToList();
        bodies.ForEach(b => b.Free());
        foreach (ItemResource item in Catalog.Items.Where(i => i.Gear != GearKind.None))
        {
            foreach (WornSlot slot in Outfit.SlotsFor(item.Gear))
            {
                UnitVisualResource visual = Looks.Compose(_plainVisual, _look.Wearing(new Dictionary<WornSlot, string> { [slot] = item.Id }));
                Probe(known.All(k => visual.Parts.All(k.Contains)), $"{item.Id} : pièce sans modèle ({string.Join(", ", visual.Parts.Where(p => known.Any(k => !k.Contains(p))))})");
                Probe(visual.Parts.Count(p => p.StartsWith("Nu_", System.StringComparison.Ordinal)) == (item.Gear is GearKind.Chest or GearKind.Gloves or GearKind.Pants or GearKind.Boots ? 3 : 4), $"{item.Id} : ce qu'elle couvre se voit encore");
            }
        }

        // Pour de vrai, par le sac : mettre, puis retirer.
        List<string> Shown() => _heroView.FindChildren("*", nameof(MeshInstance3D), true, false).Cast<MeshInstance3D>().Where(m => m.Visible).Select(m => m.Name.ToString()).ToList();
        string[] pieces = { "leather_vest", "stalker_hat", "leech_earring" };
        Dictionary<WornSlot, string> before = _outfit.Worn.ToDictionary(w => w.Key, w => w.Value);
        foreach (WornSlot slot in before.Keys)
        {
            _outfit.Unequip(slot, _inventory);
        }

        Probe(Shown().Contains("Nu_torse") && Shown().Contains("Nu_pieds"), "déshabillé, le héros n'a pas sa chemise");
        foreach (string id in pieces)
        {
            _inventory.Add(id, 1);
            _outfit.Equip(id, _inventory);
        }

        List<string> shown = Shown();
        Probe(shown.Contains("Porte_leather_vest") && shown.Contains("Porte_stalker_hat") && shown.Contains("Porte_leech_earring_g") && !shown.Contains("Nu_torse"), $"la tenue portée ne se voit pas ({string.Join(", ", shown)})");
        foreach (WornSlot slot in _outfit.Worn.Keys.ToList())
        {
            _outfit.Unequip(slot, _inventory);
        }

        foreach (string id in pieces)
        {
            _inventory.TryRemove(id, 1);
        }

        foreach (string id in before.Values)
        {
            _outfit.Equip(id, _inventory);
        }

        Probe(_outfit.Worn.Count == before.Count, "l'essai n'a pas rendu sa tenue au héros");

        // Le sillage : la lame de départ n'en laisse pas, une bonne lame si.
        bool armed = _heroView.Armed;
        _heroView.Armed = true;
        foreach (float edge in new[] { 0f, 0.9f })
        {
            _heroView.Restyle(Looks.Compose(_plainVisual, _look, edge));
            int drawn = _heroView.Trail?.Drawn ?? 0;
            await _heroView.PlayAction("Melee_1H_Attack_Slice_Horizontal");
            Probe(((_heroView.Trail?.Drawn ?? 0) > drawn) == (edge > 0f), $"sillage de l'arme (qualité {edge})");
        }

        _heroView.Armed = armed;
        _heroView.Restyle(Hero.Visual!);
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
                Probe(meshes.ContainsKey(option.Part) && (!Looks.Hairs.Contains(option) || meshes.ContainsKey(option.Part + "_couvert")), $"{file} : pièce « {option.Part} » absente");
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
