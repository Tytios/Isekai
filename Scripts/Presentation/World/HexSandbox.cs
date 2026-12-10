using Godot;
using Issekai.Core;
using Issekai.Simulation.Hex;

namespace Issekai.Presentation.World;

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

    private HexCoord? _hovered;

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
