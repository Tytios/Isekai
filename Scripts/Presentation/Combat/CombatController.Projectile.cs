using System.Threading.Tasks;
using Godot;
using Isekai.Core;
using Isekai.Presentation.World;
using Isekai.Simulation.Cards;
using Isekai.Simulation.Hex;

namespace Isekai.Presentation.Combat;

/// <summary>Ce qui vole d'un combattant à l'autre : flèche, sort, crachat. Le coup tombe à l'arrivée.</summary>
public partial class CombatController
{
    private const float ProjectileSpeed = 22f;

    private bool Adjacent(UnitView a, UnitView b)
        => a.GlobalPosition.DistanceTo(b.GlobalPosition) < 1.2f * _grid.CellToWorld(HexCoord.Zero).DistanceTo(_grid.CellToWorld(new HexCoord(1, 0)));

    private async Task Shoot(CardDefinition card, UnitView from, UnitView to)
    {
        await from.PlayAction(AnimationOf(card, delayed: false), 0.5f);
        if (!IsInstanceValid(from) || !IsInstanceValid(to))
        {
            return;
        }

        StrikeSound strike = StrikeOf(card);
        // Une charge arrive elle-même au contact ; les coups d'arme allongés n'envoient rien.
        if (System.Linq.Enumerable.Any(card.Effects, e => e is ChargeEffect))
        {
            return;
        }

        (Color color, float energy) = strike switch
        {
            StrikeSound.Fire => (new Color(1f, 0.42f, 0.08f), 3f),
            StrikeSound.Frost => (new Color(0.62f, 0.90f, 1f), 2.4f),
            StrikeSound.Arcane => (new Color(0.25f, 0.66f, 1f), 3f),
            StrikeSound.Venom => (new Color(0.54f, 0.36f, 1f), 2.2f),
            _ => (new Color(0.80f, 0.84f, 0.92f), 0.4f),
        };
        bool blade = strike is StrikeSound.Arrow or StrikeSound.Dagger;
        StandardMaterial3D material = UnitView.Kept("projectile", new() { AlbedoColor = color, EmissionEnabled = true, Emission = color, EmissionEnergyMultiplier = energy });
        Mesh shape = blade
            ? new BoxMesh { Size = new Vector3(0.05f, 0.05f, 0.7f), Material = material }
            : new SphereMesh { Radius = 0.14f, Height = 0.28f, RadialSegments = 6, Rings = 3, Material = material };
        var bolt = new MeshInstance3D { Mesh = shape, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off };
        AddChild(bolt);
        if (energy > 1f)
        {
            bolt.AddChild(new OmniLight3D { LightColor = color, LightEnergy = 1.6f, OmniRange = 3.5f });
        }

        Vector3 start = from.GlobalPosition + (Vector3.Up * from.Visual.LabelHeight * 0.55f);
        Vector3 end = to.GlobalPosition + (Vector3.Up * to.Visual.LabelHeight * 0.5f);
        bolt.GlobalPosition = start;
        if (!start.IsEqualApprox(end))
        {
            bolt.LookAt(end);
        }

        // Un peu de cloche : une ligne droite parfaite paraît flotter.
        float height = blade ? 0.35f : 0.15f;
        Tween tween = bolt.CreateTween();
        tween.TweenMethod(Callable.From<float>(t => bolt.GlobalPosition = start.Lerp(end, t) + (Vector3.Up * height * 4f * t * (1f - t))), 0f, 1f, start.DistanceTo(end) / ProjectileSpeed);
        await ToSignal(tween, Tween.SignalName.Finished);
        bolt.QueueFree();
    }
}
