using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Data;

namespace Isekai.Presentation.World;

/// <summary>Une carriole, son cheval et celui qui la mène. Elle se laisse poser le long d'une route.</summary>
public partial class CartView : Node3D
{
    private const string Model = "res://Assets/Models/Generated/village/";
    private const float WheelRadius = 0.42f;

    /// <summary>Les poses assises supposent un banc de 45 cm ; celui du cocher est plus haut.</summary>
    private const float SeatLift = 0.68f;

    /// <summary>Entre les brancards.</summary>
    private const float HorseAhead = 3f;

    private readonly List<Node3D> _wheels = new();
    private float _rolled;

    public UnitView Driver { get; private set; } = null!;

    public UnitView Horse { get; private set; } = null!;

    /// <summary>La place à côté du cocher.</summary>
    public Vector3 Seat => ToGlobal(new Vector3(0.36f, 0f, -1.2f));

    /// <summary>Vers où elle va.</summary>
    public Vector3 Forward => -GlobalTransform.Basis.Z;

    public static CartView Create(UnitVisualResource driver, UnitVisualResource horse, string name)
    {
        var cart = new CartView { Name = "Cart" };
        cart.AddChild(GD.Load<PackedScene>(Model + "cart.glb").Instantiate<Node3D>());
        var wheel = GD.Load<PackedScene>(Model + "cart_wheel.glb");
        foreach (Vector3 at in new[] { new Vector3(0.8f, WheelRadius, 1.05f), new Vector3(-0.8f, WheelRadius, 1.05f), new Vector3(0.8f, WheelRadius, -0.95f), new Vector3(-0.8f, WheelRadius, -0.95f) })
        {
            var node = wheel.Instantiate<Node3D>();
            node.Position = at;
            cart.AddChild(node);
            cart._wheels.Add(node);
        }

        // Ils ont leurs propres mouvements : on les pose à chaque image au lieu de les fixer à la caisse.
        cart.Horse = UnitView.Create(horse, "CartHorse");
        cart.Driver = UnitView.Create(driver, "Driver");
        foreach (UnitView unit in new[] { cart.Horse, cart.Driver })
        {
            unit.TopLevel = true;
            cart.AddChild(unit);
        }

        cart.Driver.SetLabel(name);
        return cart;
    }

    public override void _Ready() => Driver.Ride(SeatLift, "Sit_Idle");

    /// <summary>Avance jusqu'à ce point.</summary>
    /// <param name="at">Où se trouve la caisse.</param>
    /// <param name="ahead">Un point de la route, un peu plus loin.</param>
    /// <param name="moved">Chemin parcouru depuis la dernière image.</param>
    /// <param name="ground">Pose un point sur le sol.</param>
    public void Drive(Vector3 at, Vector3 ahead, float moved, System.Func<Vector3, Vector3> ground)
    {
        Vector3 way = ahead - at;
        way.Y = 0f;
        if (way.LengthSquared() > 1e-4f)
        {
            way = way.Normalized();
            // La caisse suit la pente : deux points de sol, sous les essieux.
            Vector3 front = ground(at + way), back = ground(at - way);
            Position = (front + back) * 0.5f;
            LookAt(GlobalPosition + (front - back), Vector3.Up);
            Vector3 horse = ground(at + (way * HorseAhead));
            Horse.GlobalPosition = horse;
            Horse.FaceTowards(horse + way);
            Driver.GlobalPosition = ToGlobal(new Vector3(-0.36f, 0f, -1.2f));
            Driver.FaceTowards(Driver.GlobalPosition + way);
        }

        _rolled += moved / WheelRadius;
        foreach (Node3D wheel in _wheels)
        {
            wheel.Rotation = new Vector3(-_rolled, 0f, 0f);
        }
    }

    /// <summary>Installe un passager à côté du cocher.</summary>
    public void Seated(UnitView passenger)
    {
        passenger.GlobalPosition = Seat;
        passenger.FaceTowards(Seat + Forward);
    }

    public static void SitDown(UnitView passenger) => passenger.Ride(SeatLift, "Sit_Idle");

    /// <summary>Montre ou cache tout l'attelage.</summary>
    public void Show(bool shown)
    {
        Visible = shown;
        Horse.Visible = shown;
        Driver.Visible = shown;
    }
}
