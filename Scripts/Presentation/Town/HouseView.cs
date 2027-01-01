using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

namespace Isekai.Presentation.Town;

/// <summary>
/// L'intérieur d'une maison de hameau (notes de conception §11.1) : une seule pièce, meublée selon celui qui y vit.
/// Trop petite pour y promener une caméra : on la regarde comme une maison de poupée, sans plafond, et les murs qui
/// sont entre la caméra et le héros s'effacent avec ce qu'ils portent.
/// </summary>
/// <remarks>
/// La coque (<c>Shell</c>) a un nœud par mur (<c>North</c>, <c>South</c>, <c>East</c>, <c>West</c>), qui porte aussi ses
/// cadres, ses étagères ou sa cheminée. Lieux des habitants : <c>home_1</c>, <c>home_2</c>… (debout, tourné selon la
/// métadonnée <c>yaw</c>) et <c>bed_1</c>, <c>bed_2</c>… (au pied du lit, la tête vers le −Z du marqueur).
/// Une nouvelle maison est une scène de plus dans la ressource du village, sans nouveau code.
/// </remarks>
public partial class HouseView : RoomView
{
    private readonly List<(Node3D Wall, Func<Vector3, bool> Hides)> _walls = new();

    private Node3D _hearth = null!;

    /// <summary>Sa porte : le lieu du village (nœud de <c>Places</c>) devant elle. C'est aussi la <c>Home</c> de ses habitants.</summary>
    [Export]
    public string Place { get; set; } = string.Empty;

    /// <summary>« La maison d'Odric ».</summary>
    [Export]
    public string Title { get; set; } = string.Empty;

    /// <summary>Ce qui se passe quand on frappe pendant qu'on y dort.</summary>
    [Export(PropertyHint.MultilineText)]
    public string Asleep { get; set; } = string.Empty;

    /// <summary>Réservée aux membres d'un ordre : ce qu'on répond aux autres (vide : ouverte à tous).</summary>
    [Export(PropertyHint.MultilineText)]
    public string OrderOnly { get; set; } = string.Empty;

    public override void _Ready()
    {
        base._Ready();
        _hearth = GetNode<Node3D>("Hearth");
        const float margin = 0.1f;
        foreach ((string name, Func<Vector3, bool> hides) in new (string, Func<Vector3, bool>)[]
        {
            ("North", at => at.Z < -HalfSize.Y - margin), ("South", at => at.Z > HalfSize.Y - margin),
            ("West", at => at.X < -HalfSize.X - margin), ("East", at => at.X > HalfSize.X + margin),
        })
        {
            _walls.Add((GetNode<Node3D>($"Shell/{name}"), hides));
        }
    }

    public override void _Process(double delta)
    {
        base._Process(delta);
        if (GetViewport().GetCamera3D() is { } camera)
        {
            Vector3 eye = ToLocal(camera.GlobalPosition);
            foreach ((Node3D wall, Func<Vector3, bool> hides) in _walls)
            {
                wall.Visible = !hides(eye);
            }

            // Sans sa cheminée, le feu brûlerait au milieu de rien. Sa lumière, elle, reste.
            _hearth.Visible = GetNode<Node3D>("Shell/East").Visible;
        }
    }

    /// <summary>Murs effacés en ce moment.</summary>
    public int HiddenWalls => _walls.Count(w => !w.Wall.Visible);

    /// <summary>Rien n'arrête la caméra : ce sont les murs qui s'effacent.</summary>
    public override bool IsWall(Vector3 world) => false;

    public override Vector3 Confine(Vector3 world) => world;

    /// <summary>Où se tient un habitant de la maison.</summary>
    /// <param name="asleep">Il dort : au pied de son lit.</param>
    /// <param name="rank">Son rang parmi ceux qui vivent ici.</param>
    public Vector3 SpotOf(bool asleep, int rank) => Marker(asleep, rank).GlobalPosition;

    /// <summary>De quel côté il regarde une fois en place (dormeur : ses pieds).</summary>
    public Vector3 FacingOf(bool asleep, int rank)
    {
        Node3D marker = Marker(asleep, rank);
        return marker.GlobalBasis * Vector3.Back.Rotated(Vector3.Up, Mathf.DegToRad(marker.GetMeta("yaw", 0f).AsSingle()));
    }

    private Node3D Marker(bool asleep, int rank)
        => GetNodeOrNull<Node3D>($"Places/{(asleep ? "bed" : "home")}_{rank + 1}") ?? GetNode<Node3D>("Places/home_1");

    /// <summary>Ce qu'on voit en regardant cet objet de près.</summary>
    public string Describe(string interactionId) => GetNodeOrNull($"Interactions/{interactionId}")?.GetMeta("text", string.Empty).AsString() ?? string.Empty;
}
