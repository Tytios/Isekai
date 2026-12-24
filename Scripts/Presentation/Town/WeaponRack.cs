using System;
using System.Linq;
using Godot;

namespace Isekai.Presentation.Town;

/// <summary>
/// Les râteliers d'une salle : on y dépose son arme avant de boire. Huit places chacun ; les derniers
/// arrivés la glissent sous leur table.
/// </summary>
public sealed class WeaponRack
{
    private const int PerRack = 8;

    /// <summary>Fond de l'auge où reposent les pointes (repère du râtelier).</summary>
    private static readonly Vector3 Trough = new(0f, 0.14f, 0.27f);

    private readonly Node3D[] _racks;
    private readonly Node3D?[] _weapons;
    private readonly bool[] _taken;

    public WeaponRack(params Node3D[] racks)
    {
        _racks = racks;
        _weapons = new Node3D?[racks.Length * PerRack];
        _taken = new bool[racks.Length * PerRack];
    }

    /// <summary>Armes posées (sondes).</summary>
    public int Count => _weapons.Count(w => w is not null);

    /// <summary>Retient une place.</summary>
    /// <returns>Son numéro, ou −1 si tout est pris.</returns>
    public int Reserve()
    {
        int slot = Array.IndexOf(_taken, false);
        if (slot >= 0)
        {
            _taken[slot] = true;
        }

        return slot;
    }

    /// <summary>D'où l'on atteint cette place.</summary>
    public Vector3 Front(int slot) => _racks[slot / PerRack].ToGlobal(new Vector3(SlotX(slot) * 0.8f, 0f, 0.95f));

    public Vector3 At(int slot) => _racks[slot / PerRack].ToGlobal(new Vector3(SlotX(slot), 0f, 0.2f));

    /// <summary>Pose l'arme : pointe dans l'auge, appuyée contre la traverse.</summary>
    public void Put(int slot, PackedScene model, float scale)
    {
        var weapon = model.Instantiate<Node3D>();
        _racks[slot / PerRack].AddChild(weapon);
        (Basis upright, float low, float middle, _) = Upright(weapon);
        var lean = new Basis(Vector3.Right, Mathf.DegToRad(-10f));
        Vector3 foot = Trough + new Vector3(SlotX(slot), 0f, 0f);
        weapon.Transform = new Transform3D(lean * upright.Scaled(Vector3.One * scale), foot + (lean * new Vector3(-middle, -low, 0f) * scale));
        _weapons[slot] = weapon;
    }

    /// <summary>Libère la place, arme comprise.</summary>
    public void Take(int slot)
    {
        if (slot < 0)
        {
            return;
        }

        _weapons[slot]?.QueueFree();
        _weapons[slot] = null;
        _taken[slot] = false;
    }

    public void Clear()
    {
        for (int i = 0; i < _taken.Length; i++)
        {
            Take(i);
        }
    }

    /// <summary>Une arme couchée au sol, sous la table de son maître, centrée sur ce point.</summary>
    public static Node3D Lay(Node parent, PackedScene model, float scale, Vector3 at, Vector3 along)
    {
        var weapon = model.Instantiate<Node3D>();
        parent.AddChild(weapon);
        (Basis upright, _, float middle, float centre) = Upright(weapon);
        // Debout, puis basculée vers l'avant : le plat de la lame contre le plancher.
        Basis flat = Basis.LookingAt(along with { Y = 0f }) * new Basis(Vector3.Right, Mathf.Pi / 2f) * upright;
        weapon.GlobalTransform = new Transform3D(flat.Scaled(Vector3.One * scale), at + (Vector3.Up * 0.04f) - (flat * upright.Transposed() * new Vector3(middle, centre, 0f) * scale));
        return weapon;
    }

    private static float SlotX(int slot) => -0.84f + (slot % PerRack * 0.24f);

    /// <summary>
    /// Les modèles d'armes ont la poignée à l'origine, chacun dans son sens. On cherche leur plus grand axe,
    /// et on tourne le long côté (la lame) vers le bas, le plat face à la salle.
    /// </summary>
    /// <returns>L'orientation, le point le plus bas, le milieu en largeur et en hauteur, dans cette orientation.</returns>
    private static (Basis Basis, float Low, float Middle, float Centre) Upright(Node3D weapon)
    {
        Aabb? total = null;
        Transform3D toLocal = weapon.GlobalTransform.AffineInverse();
        foreach (VisualInstance3D visual in weapon.FindChildren("*", nameof(VisualInstance3D), true, false).OfType<VisualInstance3D>())
        {
            Aabb part = toLocal * visual.GlobalTransform * visual.GetAabb();
            total = total is { } t ? t.Merge(part) : part;
        }

        Aabb box = total ?? new Aabb(Vector3.Zero, Vector3.One);
        int[] axes = Enumerable.Range(0, 3).OrderByDescending(a => box.Size[a]).ToArray();
        Vector3 Axis(int a) => a switch { 0 => Vector3.Right, 1 => Vector3.Up, _ => Vector3.Back };
        float down = Mathf.Abs(box.Position[axes[0]]) > Mathf.Abs(box.End[axes[0]]) ? 1f : -1f;
        // Lignes : où vont X (largeur), Y (hauteur) et Z (épaisseur) de l'arme redressée.
        Vector3 up = Axis(axes[0]) * down;
        Vector3 side = Axis(axes[1]);
        Vector3 depth = side.Cross(up);
        var basis = new Basis(side, up, depth).Transposed();
        Aabb upright = new Transform3D(basis, Vector3.Zero) * box;
        return (basis, upright.Position.Y, upright.GetCenter().X, upright.GetCenter().Y);
    }
}
