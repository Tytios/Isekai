using Godot;
using Isekai.Core;
using Isekai.Simulation.Hex;

namespace Isekai.Presentation.World;

/// <summary>
/// Contrôleur de la scène de test hexagonale : vise la case sous la souris, l'affiche,
/// et revient au menu avec Échap.
/// </summary>
/// <remarks>
/// Visée : on projette un rayon depuis la caméra à travers le pointeur, on calcule son
/// intersection avec le plan du dessus des tuiles, puis <see cref="HexLayout.WorldToHex"/>
/// donne la case. Pas de physique ni de collisions : c'est exact et très peu coûteux.
/// </remarks>
public partial class HexSandbox : Node3D
{
    [Export]
    public HexGridView Grid { get; set; } = null!;

    [Export]
    public Camera3D Camera { get; set; } = null!;

    [Export]
    public Label InfoLabel { get; set; } = null!;

    // Provisoire : héros d'aperçu. Pour la vertical slice, le personnage et ses animations
    // seront décrits par des données (.tres) et pilotés par la simulation.
    private const string HeroModel = "res://Assets/Models/KayKit_Adventurers/Knight.glb";
    private const string HeroAnimations = "res://Assets/Models/KayKit_Animations/Rig_Medium_General.glb";
    private const string HeroIdleAnimation = "Idle_A";

    private HexCoord? _hovered;

    public override void _Ready() => SpawnHeroPreview();

    /// <summary>
    /// Place le héros au centre de la grille et joue son animation de repos.
    /// </summary>
    /// <remarks>
    /// Les personnages KayKit et les packs d'animations partagent le même squelette
    /// (« Rig_Medium ») et la même hiérarchie de nœuds : une bibliothèque d'animations importée
    /// d'un autre fichier s'applique donc telle quelle. On l'ajoute à un AnimationPlayer créé
    /// sous la racine du personnage, pour que les chemins des pistes
    /// (« Rig_Medium/Skeleton3D:os ») correspondent.
    /// </remarks>
    private void SpawnHeroPreview()
    {
        if (GD.Load<PackedScene>(HeroModel)?.Instantiate<Node3D>() is not { } hero)
        {
            Log.Error("World", $"Héros introuvable : {HeroModel}");
            return;
        }

        hero.Name = "Hero";
        hero.Position = Grid.CellToWorld(HexCoord.Zero);
        AddChild(hero);

        Node? source = GD.Load<PackedScene>(HeroAnimations)?.Instantiate();
        AnimationPlayer? sourcePlayer = source?.FindChild("AnimationPlayer", recursive: true, owned: false) as AnimationPlayer;
        if (sourcePlayer is null || !sourcePlayer.HasAnimationLibrary(""))
        {
            Log.Error("World", $"Animations introuvables : {HeroAnimations}");
            source?.Free();
            return;
        }

        AnimationLibrary library = sourcePlayer.GetAnimationLibrary("");
        source!.Free();

        if (library.GetAnimation(HeroIdleAnimation) is { } idle)
        {
            idle.LoopMode = Animation.LoopModeEnum.Linear;
        }

        var player = new AnimationPlayer { Name = "AnimationPlayer" };
        hero.AddChild(player);
        player.AddAnimationLibrary("", library);
        player.Play(HeroIdleAnimation);
    }

    public override void _Process(double delta)
    {
        HexCoord? hex = PickHexUnderMouse();
        if (hex == _hovered)
        {
            return;
        }

        _hovered = hex;
        Grid.SetHighlight(hex);
        InfoLabel.Text = hex is { } cell && Grid.Contains(cell)
            ? $"Case {cell}  —  distance au centre : {cell.DistanceTo(HexCoord.Zero)}"
            : "Survolez une case";
    }

    public override void _UnhandledInput(InputEvent inputEvent)
    {
        if (inputEvent.IsActionPressed(InputActions.Cancel))
        {
            Game.Instance.Flow.ChangeState(GameStateId.MainMenu);
        }
    }

    private HexCoord? PickHexUnderMouse()
    {
        Vector2 mouse = GetViewport().GetMousePosition();
        Vector3 origin = Camera.ProjectRayOrigin(mouse);
        Vector3 direction = Camera.ProjectRayNormal(mouse);

        var topPlane = new Plane(Vector3.Up, Grid.TopY);
        if (topPlane.IntersectsRay(origin, direction) is not { } hit)
        {
            return null;
        }

        // Passage des coordonnées Godot (X, Z) au plan 2D de la simulation (X, Y).
        Vector3 local = Grid.ToLocal(hit);
        return Grid.Layout.WorldToHex(new System.Numerics.Vector2(local.X, local.Z));
    }
}
