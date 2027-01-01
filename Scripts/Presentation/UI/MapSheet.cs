using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Simulation.Hex;

namespace Isekai.Presentation.UI;

/// <summary>Un lieu connu, marqué sur la carte.</summary>
/// <param name="At">Position au sol (x, z).</param>
/// <param name="Name">Nom écrit dessous (vide : le signe seul).</param>
/// <param name="Kind">Signe à dessiner.</param>
public sealed record MapPlace(Vector2 At, string Name, MapSign Kind);

/// <summary>Signes de la carte.</summary>
public enum MapSign
{
    Village,

    /// <summary>La capitale.</summary>
    City,

    /// <summary>Un mauvais coin, sur la route.</summary>
    Peril,
    Camp,

    /// <summary>Un lit pour la nuit.</summary>
    Bed,
    Ruin,
    SearchedRuin,

    /// <summary>Lieu de culte d'Élumine.</summary>
    Spire,

    /// <summary>Petit autel d'un dieu sans religion.</summary>
    Altar,
    Friend,

    /// <summary>Une bête dont on parle.</summary>
    Beast,

    /// <summary>Des blessés qui auraient besoin d'aide.</summary>
    Wounded,

    /// <summary>Un repaire de bandits.</summary>
    Bandits,

    /// <summary>L'entrée d'un donjon.</summary>
    Dungeon,

    /// <summary>Un gisement.</summary>
    Seam,

    /// <summary>Un verger sauvage.</summary>
    Grove,

    /// <summary>Un passage vers ailleurs.</summary>
    Passage,
}

/// <summary>Ce que le héros a mis sur sa carte.</summary>
/// <param name="Cells">Cases déjà vues : centre au sol et contenu.</param>
/// <param name="Places">Lieux.</param>
/// <param name="Roads">Chemins.</param>
/// <param name="Hero">Position du héros au sol.</param>
/// <param name="Facing">Direction de son regard (x, z).</param>
/// <param name="CellSize">Largeur d'une case, en mètres.</param>
public sealed record MapFacts(IReadOnlyList<(Vector2 At, HexCell Cell)> Cells, IReadOnlyList<MapPlace> Places, IReadOnlyList<(Vector2 From, Vector2 To)> Roads, Vector2 Hero, Vector2 Facing, float CellSize);

/// <summary>
/// La carte du héros, dessinée à la plume : le terrain qu'il a vu, et de la brume partout ailleurs.
/// </summary>
/// <remarks>
/// La feuille se dessine dans une texture, que <c>MapInHands</c> pose sur le parchemin tenu en main.
/// Elle ne se redessine que si l'on bouge la carte ; seule la brume est animée, par son shader.
/// Repère : x vers l'est, z vers le sud ; <see cref="_zoom"/> est en pixels par mètre.
/// </remarks>
public partial class MapSheet : Control
{
    public static readonly Vector2 Sheet = new(1500f, 1000f);

    private const float Margin = 62f;
    private static readonly Color Paper = new(0.80f, 0.69f, 0.49f);
    private static readonly Color PaperDark = new(0.60f, 0.47f, 0.29f);
    private static readonly Color Ink = new(0.20f, 0.13f, 0.09f);
    private static readonly Color Red = new(0.62f, 0.13f, 0.10f);
    private static readonly Color Water = new(0.36f, 0.50f, 0.58f);
    private static readonly Color Meadow = new(0.66f, 0.64f, 0.38f);

    private readonly Font _font;
    private readonly ShaderMaterial _fog;
    private readonly Control _window;
    private readonly Control _land;
    private readonly Control _frame;
    private readonly Texture2D _blob;
    private MapFacts? _facts;
    private Vector2 _center;
    private float _zoom = 9f;

    /// <param name="font">Écriture du héros.</param>
    /// <param name="fog">Brume des terres inconnues.</param>
    public MapSheet(Font font, Shader fog)
    {
        _font = font;
        Size = Sheet;
        _fog = new ShaderMaterial { Shader = fog };
        _blob = new GradientTexture2D
        {
            Width = 64,
            Height = 64,
            Fill = GradientTexture2D.FillEnum.Radial,
            FillFrom = new Vector2(0.5f, 0.5f),
            FillTo = new Vector2(1f, 0.5f),
            Gradient = new Gradient { Offsets = new[] { 0f, 0.5f, 1f }, Colors = new[] { Colors.White, new Color(1f, 1f, 1f, 0.85f), new Color(1f, 1f, 1f, 0f) } },
        };
        // La feuille aux bords mangés découpe tout ce qu'on dessine dessus.
        var paper = new Polygon2D { Polygon = Torn(), Color = Paper, ClipChildren = ClipChildrenMode.AndDraw };
        AddChild(paper);
        _window = new Control { Position = Vector2.One * Margin, Size = Sheet - (Vector2.One * Margin * 2f), ClipContents = true };
        paper.AddChild(_window);
        var mist = new ColorRect { Size = _window.Size, Material = _fog };
        _window.AddChild(mist);
        _land = new Control { Size = _window.Size };
        _land.Draw += DrawLand;
        _window.AddChild(_land);
        _frame = new Control { Size = Sheet };
        _frame.Draw += DrawFrame;
        paper.AddChild(_frame);
    }

    /// <summary>Nouvelle carte, centrée sur le héros.</summary>
    public void Show(MapFacts facts)
    {
        _facts = facts;
        _center = facts.Hero;
        _zoom = 9f;
        Redraw();
    }

    /// <summary>Déplace la carte (en pixels de la feuille).</summary>
    public void Pan(Vector2 pixels) => Place(_center - (pixels / _zoom), _zoom);

    /// <summary>Rapproche ou éloigne.</summary>
    public void Zoom(float factor) => Place(_center, _zoom * factor);

    /// <summary>Part de la carte qui n'est plus sous la brume, pour les vérifications.</summary>
    public int Known => _facts?.Cells.Count ?? 0;

    private void Place(Vector2 center, float zoom)
    {
        if (_facts is null || _facts.Cells.Count == 0)
        {
            return;
        }

        _zoom = Mathf.Clamp(zoom, 3f, 34f);
        // On ne s'éloigne pas du pays connu : au-delà, il n'y a que de la brume.
        Vector2 min = _facts.Cells.Aggregate(_facts.Hero, (a, c) => a.Min(c.At));
        Vector2 max = _facts.Cells.Aggregate(_facts.Hero, (a, c) => a.Max(c.At));
        _center = center.Clamp(min, max);
        Redraw();
    }

    private void Redraw()
    {
        _fog.SetShaderParameter("offset", -_center);
        _fog.SetShaderParameter("zoom", _zoom);
        _fog.SetShaderParameter("size", _window.Size);
        _land.QueueRedraw();
    }

    private Vector2 Spot(Vector2 ground) => ((ground - _center) * _zoom) + (_window.Size * 0.5f);

    /// <summary>Hasard attaché à un lieu : les arbres ne sautent pas quand on déplace la carte.</summary>
    private static float Chance(Vector2 at, int salt) => Mathf.PosMod(Mathf.Sin((at.X * 12.9898f) + (at.Y * 78.233f) + (salt * 37.7f)) * 43758.547f, 1f);

    private void DrawLand()
    {
        if (_facts is null)
        {
            return;
        }

        float cell = _facts.CellSize * _zoom;
        Rect2 view = new Rect2(Vector2.Zero, _window.Size).Grow(cell * 2f);
        var seen = _facts.Cells.Select(c => (At: Spot(c.At), c.At, c.Cell)).Where(c => view.HasPoint(c.Item1)).ToList();
        void Blob(Vector2 at, float radius, Color color) => _land.DrawTextureRect(_blob, new Rect2(at - (Vector2.One * radius), Vector2.One * radius * 2f), false, color);

        // La brume recule, le papier revient ; puis les lavis, puis la plume.
        foreach (var (at, _, _) in seen)
        {
            Blob(at, cell * 1.75f, PaperDark with { A = 0.85f });
        }

        foreach (var (at, _, _) in seen)
        {
            Blob(at, cell * 1.35f, Paper);
        }

        foreach (var (at, ground, content) in seen)
        {
            bool water = content.Terrain == HexTerrain.Water;
            Blob(at, cell * (water ? 0.95f : 1.1f), water ? Water with { A = 0.85f } : Meadow with { A = 0.16f + (0.22f * Chance(ground, 1)) });
        }

        foreach ((Vector2 from, Vector2 to) in _facts.Roads)
        {
            DrawRoad(from, to);
        }

        float pen = Mathf.Clamp(_zoom * 0.14f, 1.1f, 3f);
        foreach (var (at, ground, content) in seen.OrderBy(c => c.Item1.Y))
        {
            if (content.Terrain == HexTerrain.Water)
            {
                if (Chance(ground, 2) < 0.45f)
                {
                    _land.DrawArc(at + new Vector2(-cell * 0.16f, 0f), cell * 0.16f, Mathf.Pi, Mathf.Tau, 8, Ink with { A = 0.5f }, pen);
                    _land.DrawArc(at + new Vector2(cell * 0.16f, 0f), cell * 0.16f, Mathf.Pi, Mathf.Tau, 8, Ink with { A = 0.5f }, pen);
                }

                continue;
            }

            switch (content.Feature)
            {
                case HexFeature.Trees:
                    for (int i = 0; i < 2; i++)
                    {
                        Tree(at + (new Vector2(Chance(ground, 3 + i) - 0.5f, Chance(ground, 5 + i) - 0.4f) * cell * 0.75f), cell * 0.30f, pen, Chance(ground, 9 + i) < 0.5f);
                    }

                    break;
                case HexFeature.Hill:
                    Vector2 top = at + new Vector2(0f, -cell * 0.42f);
                    _land.DrawPolyline(new[] { at + new Vector2(-cell * 0.5f, cell * 0.2f), at + new Vector2(-cell * 0.22f, -cell * 0.18f), top, at + new Vector2(cell * 0.2f, -cell * 0.14f), at + new Vector2(cell * 0.5f, cell * 0.2f) }, Ink with { A = 0.85f }, pen * 1.2f, true);
                    for (int i = 0; i < 3; i++)
                    {
                        _land.DrawLine(top + (new Vector2(0.10f + (i * 0.10f), 0.16f + (i * 0.14f)) * cell), top + (new Vector2(0.04f + (i * 0.12f), 0.36f + (i * 0.11f)) * cell), Ink with { A = 0.45f }, pen * 0.8f, true);
                    }

                    break;
                case HexFeature.Rock:
                    _land.DrawPolyline(new[] { at + (new Vector2(-0.18f, 0.10f) * cell), at + (new Vector2(-0.08f, -0.12f) * cell), at + (new Vector2(0.10f, -0.08f) * cell), at + (new Vector2(0.18f, 0.10f) * cell), at + (new Vector2(-0.18f, 0.10f) * cell) }, Ink with { A = 0.7f }, pen, true);
                    break;
                default:
                    if (Chance(ground, 4) < 0.16f)
                    {
                        for (int i = -1; i <= 1; i++)
                        {
                            _land.DrawLine(at + new Vector2(i * cell * 0.05f, cell * 0.06f), at + new Vector2(i * cell * 0.10f, -cell * 0.08f), Ink with { A = 0.35f }, pen * 0.7f, true);
                        }
                    }

                    break;
            }
        }

        foreach (MapPlace place in _facts.Places)
        {
            DrawPlace(place);
        }

        DrawHero();
    }

    private void Tree(Vector2 at, float size, float pen, bool pine)
    {
        Color leaf = new(0.36f, 0.42f, 0.24f, 0.55f);
        _land.DrawLine(at, at + new Vector2(0f, size * 0.5f), Ink with { A = 0.8f }, pen, true);
        if (pine)
        {
            Vector2[] shape = { at + new Vector2(-size * 0.42f, 0.1f * size), at + new Vector2(0f, -size * 1.1f), at + new Vector2(size * 0.42f, 0.1f * size) };
            _land.DrawColoredPolygon(shape, leaf);
            _land.DrawPolyline(shape.Append(shape[0]).ToArray(), Ink with { A = 0.8f }, pen, true);
        }
        else
        {
            _land.DrawCircle(at + new Vector2(0f, -size * 0.35f), size * 0.5f, leaf);
            _land.DrawArc(at + new Vector2(0f, -size * 0.35f), size * 0.5f, 0f, Mathf.Tau, 12, Ink with { A = 0.8f }, pen, true);
        }
    }

    /// <summary>Un chemin en pointillés, seulement là où l'on est passé.</summary>
    private void DrawRoad(Vector2 from, Vector2 to)
    {
        float length = from.DistanceTo(to);
        var known = _facts!.Cells.Select(c => (Vector2I)(c.At / _facts.CellSize).Round()).ToHashSet();
        Vector2 way = (to - from) / Mathf.Max(length, 0.01f);
        for (float d = 0f; d < length; d += 1.6f)
        {
            // Le tracé ondule un peu : personne ne marche tout droit.
            Vector2 At(float t) => from + (way * t) + (way.Orthogonal() * Mathf.Sin(t * 0.35f) * 0.7f);
            Vector2 here = At(d);
            if (known.Contains((Vector2I)(here / _facts.CellSize).Round()))
            {
                _land.DrawLine(Spot(here), Spot(At(d + 0.9f)), new Color(0.42f, 0.25f, 0.13f, 0.8f), Mathf.Clamp(_zoom * 0.3f, 2f, 7f), true);
            }
        }
    }

    private void DrawPlace(MapPlace place)
    {
        Vector2 at = Spot(place.At);
        float size = Mathf.Clamp(_zoom * 2.2f, 15f, 40f);
        const float pen = 2.6f;
        _land.DrawTextureRect(_blob, new Rect2(at - (Vector2.One * size * 1.7f), Vector2.One * size * 3.4f), false, Paper with { A = 0.9f });
        switch (place.Kind)
        {
            case MapSign.Village:
                foreach ((float x, float y, float s) in new[] { (-0.75f, 0.05f, 0.62f), (0.75f, 0.10f, 0.62f), (0f, -0.15f, 0.9f) })
                {
                    House(at + (new Vector2(x, y) * size), size * s, pen);
                }

                break;
            case MapSign.City:
                // Une muraille crénelée, et trois flèches bleu nuit derrière.
                var slate = new Color(0.13f, 0.20f, 0.38f);
                foreach ((float x, float top) in new[] { (-0.55f, -0.75f), (0.55f, -0.75f), (0f, -1.25f) })
                {
                    var tower = new Rect2(at + (new Vector2(x - 0.17f, top + 0.45f) * size), new Vector2(0.34f, 0.25f - top) * size);
                    _land.DrawRect(tower, Paper);
                    _land.DrawRect(tower, Ink, false, pen);
                    Vector2[] roof = { at + (new Vector2(x - 0.26f, top + 0.45f) * size), at + (new Vector2(x, top - 0.15f) * size), at + (new Vector2(x + 0.26f, top + 0.45f) * size) };
                    _land.DrawColoredPolygon(roof, slate);
                    _land.DrawPolyline(roof.Append(roof[0]).ToArray(), Ink, pen, true);
                }

                Vector2[] wall = { new(-1.05f, 0.75f), new(-1.05f, 0.05f), new(-0.75f, 0.05f), new(-0.75f, 0.20f), new(-0.45f, 0.20f), new(-0.45f, 0.05f), new(-0.15f, 0.05f), new(-0.15f, 0.20f), new(0.15f, 0.20f), new(0.15f, 0.05f), new(0.45f, 0.05f), new(0.45f, 0.20f), new(0.75f, 0.20f), new(0.75f, 0.05f), new(1.05f, 0.05f), new(1.05f, 0.75f) };
                wall = wall.Select(p => at + (p * size)).ToArray();
                _land.DrawColoredPolygon(wall, Paper);
                _land.DrawPolyline(wall.Append(wall[0]).ToArray(), Ink, pen, true);
                _land.DrawRect(new Rect2(at + (new Vector2(-0.16f, 0.36f) * size), new Vector2(0.32f, 0.39f) * size), Ink);
                break;
            case MapSign.Peril:
                // Un crâne de bête à cornes, comme sur l'écriteau.
                Vector2[] skull = { new(-0.30f, -0.20f), new(0.30f, -0.20f), new(0.24f, 0.20f), new(0.12f, 0.52f), new(-0.12f, 0.52f), new(-0.24f, 0.20f) };
                skull = skull.Select(p => at + (p * size)).ToArray();
                _land.DrawColoredPolygon(skull, Paper);
                _land.DrawPolyline(skull.Append(skull[0]).ToArray(), Ink, pen, true);
                foreach (float side in new[] { -1f, 1f })
                {
                    _land.DrawPolyline(new[] { at + (new Vector2(0.28f * side, -0.14f) * size), at + (new Vector2(0.62f * side, -0.24f) * size), at + (new Vector2(0.70f * side, -0.62f) * size) }, Ink, pen * 1.5f, true);
                    _land.DrawCircle(at + (new Vector2(0.13f * side, 0.04f) * size), size * 0.08f, Red);
                }

                break;
            case MapSign.Camp:
                Vector2[] tent = { at + (new Vector2(-0.7f, 0.5f) * size), at + (new Vector2(0f, -0.6f) * size), at + (new Vector2(0.7f, 0.5f) * size) };
                _land.DrawColoredPolygon(tent, new Color(0.70f, 0.42f, 0.22f));
                _land.DrawPolyline(tent.Append(tent[0]).ToArray(), Ink, pen, true);
                _land.DrawPolyline(new[] { at + (new Vector2(-0.16f, 0.5f) * size), at + (new Vector2(0f, -0.1f) * size), at + (new Vector2(0.16f, 0.5f) * size) }, Ink, pen, true);
                break;
            case MapSign.Dungeon:
                // Un porche noir, et des marches devant.
                Vector2[] porch = Enumerable.Range(0, 9).Select(i => at + (new Vector2(Mathf.Cos(Mathf.Pi + (i * Mathf.Pi / 8f)) * 0.48f, -0.1f + (Mathf.Sin(Mathf.Pi + (i * Mathf.Pi / 8f)) * 0.55f)) * size))
                    .Prepend(at + (new Vector2(-0.48f, 0.42f) * size)).Append(at + (new Vector2(0.48f, 0.42f) * size)).ToArray();
                _land.DrawColoredPolygon(porch, Ink with { A = 0.92f });
                _land.DrawPolyline(porch.Select(p => at + ((p - at) * 1.32f)).ToArray(), Ink, pen, true);
                for (int i = 0; i < 3; i++)
                {
                    float w = 0.52f + (i * 0.14f);
                    _land.DrawLine(at + (new Vector2(-w, 0.56f + (i * 0.15f)) * size), at + (new Vector2(w, 0.56f + (i * 0.15f)) * size), Ink, pen * 0.8f, true);
                }

                break;
            case MapSign.Spire:
                // Une spirale qui s'ouvre, comme les lames vues du ciel.
                Vector2[] curl = Enumerable.Range(0, 28).Select(i => at + (Vector2.Right.Rotated(-i * 0.36f) * size * (0.10f + (i * 0.019f)))).ToArray();
                _land.DrawPolyline(curl, Ink, pen * 2.6f, true);
                _land.DrawPolyline(curl, new Color(0.86f, 0.62f, 0.20f), pen * 1.4f, true);
                break;
            case MapSign.Altar:
                // Une petite coupe.
                Vector2[] cup = new Vector2[] { new(-0.30f, -0.10f), new(0.30f, -0.10f), new(0.14f, 0.16f), new(0.08f, 0.34f), new(-0.08f, 0.34f), new(-0.14f, 0.16f) }.Select(p => at + (p * size)).ToArray();
                _land.DrawColoredPolygon(cup, new Color(0.62f, 0.50f, 0.34f));
                _land.DrawPolyline(cup.Append(cup[0]).ToArray(), Ink, pen * 0.8f, true);
                break;
            case MapSign.Seam:
                // Trois dents de roche, rouillées.
                foreach ((float x, float tall) in new[] { (-0.30f, 0.45f), (0.32f, 0.60f), (0f, 1.0f) })
                {
                    Vector2[] tooth = new Vector2[] { new(x - 0.20f, 0.40f), new(x - 0.04f, 0.40f - tall), new(x + 0.20f, 0.40f) }.Select(p => at + (p * size)).ToArray();
                    _land.DrawColoredPolygon(tooth, new Color(0.60f, 0.26f, 0.16f));
                    _land.DrawPolyline(tooth.Append(tooth[0]).ToArray(), Ink, pen * 0.8f, true);
                }

                break;
            case MapSign.Grove:
                // Un éventail de palmes.
                _land.DrawLine(at + (new Vector2(0f, 0.5f) * size), at, Ink, pen * 1.6f, true);
                for (int i = 0; i < 7; i++)
                {
                    Vector2 palm = at + (Vector2.Left.Rotated((0.10f + (i * 0.133f)) * Mathf.Pi) * size * 0.62f);
                    _land.DrawLine(at, palm, Ink, pen * 2.4f, true);
                    _land.DrawLine(at, palm, new Color(0.34f, 0.46f, 0.16f), pen * 1.3f, true);
                }

                break;
            case MapSign.Passage:
                // Deux dalles qui s'épaulent, un trou noir entre elles.
                _land.DrawColoredPolygon(new Vector2[] { new(-0.24f, 0.42f), new(0f, -0.10f), new(0.24f, 0.42f) }.Select(p => at + (p * size)).ToArray(), Ink with { A = 0.92f });
                foreach (float side in new[] { -1f, 1f })
                {
                    _land.DrawLine(at + (new Vector2(0.44f * side, 0.44f) * size), at + (new Vector2(0.03f * side, -0.62f) * size), Ink, pen * 2.4f, true);
                }

                break;
            case MapSign.Friend:
                _land.DrawCircle(at, size * 0.3f, new Color(0.16f, 0.36f, 0.56f));
                _land.DrawArc(at, size * 0.3f, 0f, Mathf.Tau, 16, Ink, pen, true);
                break;
            case MapSign.Beast:
                // Trois coups de griffe.
                for (int i = -1; i <= 1; i++)
                {
                    _land.DrawPolyline(new[] { at + (new Vector2(0.20f + (i * 0.30f), -0.55f) * size), at + (new Vector2(0.04f + (i * 0.30f), 0f) * size), at + (new Vector2(-0.24f + (i * 0.30f), 0.5f) * size) }, Red, pen * 1.9f, true);
                }

                break;
            case MapSign.Bandits:
                // Deux lames croisées.
                foreach (float side in new[] { -1f, 1f })
                {
                    _land.DrawLine(at + (new Vector2(-0.55f * side, 0.55f) * size), at + (new Vector2(0.5f * side, -0.6f) * size), Red, pen * 2.2f, true);
                    _land.DrawLine(at + (new Vector2(-0.52f * side, 0.16f) * size), at + (new Vector2(-0.14f * side, 0.50f) * size), Ink, pen * 1.4f, true);
                }

                break;
            case MapSign.Wounded:
                // Un rouleau de bandage, taché.
                _land.DrawCircle(at, size * 0.42f, new Color(0.90f, 0.85f, 0.74f));
                _land.DrawArc(at, size * 0.42f, 0f, Mathf.Tau, 20, Ink, pen, true);
                _land.DrawArc(at, size * 0.22f, 0.6f, Mathf.Tau, 16, Ink with { A = 0.6f }, pen * 0.8f, true);
                _land.DrawPolyline(new[] { at + (new Vector2(0.40f, 0.12f) * size), at + (new Vector2(0.78f, 0.34f) * size), at + (new Vector2(0.62f, 0.52f) * size) }, Ink, pen, true);
                _land.DrawCircle(at + (new Vector2(-0.12f, 0.10f) * size), size * 0.13f, Red);
                break;
            default:
                // Deux colonnes brisées ; barrées d'une croix une fois fouillées.
                foreach ((float x, float h) in new[] { (-0.38f, 0.95f), (0.02f, 0.55f), (0.42f, 0.80f) })
                {
                    var column = new Rect2(at + (new Vector2(x - 0.11f, 0.45f - h) * size), new Vector2(0.22f, h) * size);
                    _land.DrawRect(column, new Color(0.70f, 0.66f, 0.58f));
                    _land.DrawRect(column, Ink, false, pen * 0.8f);
                }

                _land.DrawLine(at + (new Vector2(-0.7f, 0.48f) * size), at + (new Vector2(0.75f, 0.48f) * size), Ink, pen, true);
                if (place.Kind == MapSign.SearchedRuin)
                {
                    _land.DrawLine(at + (new Vector2(-0.6f, -0.6f) * size), at + (new Vector2(0.6f, 0.6f) * size), Red, pen * 1.4f, true);
                    _land.DrawLine(at + (new Vector2(0.6f, -0.6f) * size), at + (new Vector2(-0.6f, 0.6f) * size), Red, pen * 1.4f, true);
                }

                break;
        }

        if (place.Name.Length > 0)
        {
            const int letters = 34;
            string name = GameTranslation.Say(place.Name);
            float width = _font.GetStringSize(name, HorizontalAlignment.Left, -1, letters).X;
            Vector2 start = at + new Vector2(-width * 0.5f, (size * 0.7f) + letters);
            _land.DrawStringOutline(_font, start, name, HorizontalAlignment.Left, -1, letters, 9, Paper);
            _land.DrawString(_font, start, name, HorizontalAlignment.Left, -1, letters, Ink);
        }
    }

    private void House(Vector2 at, float size, float pen)
    {
        var walls = new Rect2(at + (new Vector2(-0.4f, -0.05f) * size), new Vector2(0.8f, 0.55f) * size);
        _land.DrawRect(walls, new Color(0.86f, 0.78f, 0.60f));
        _land.DrawRect(walls, Ink, false, pen * 0.8f);
        Vector2[] roof = { at + (new Vector2(-0.55f, -0.05f) * size), at + (new Vector2(0f, -0.62f) * size), at + (new Vector2(0.55f, -0.05f) * size) };
        _land.DrawColoredPolygon(roof, Red);
        _land.DrawPolyline(roof.Append(roof[0]).ToArray(), Ink, pen, true);
    }

    /// <summary>« Je suis ici » : une pointe bleue, dans le sens du regard.</summary>
    private void DrawHero()
    {
        Vector2 at = Spot(_facts!.Hero);
        Vector2 ahead = _facts.Facing.LengthSquared() > 0.001f ? _facts.Facing.Normalized() : Vector2.Up;
        Vector2 side = ahead.Orthogonal();
        Vector2[] arrow = { at + (ahead * 26f), at - (ahead * 16f) + (side * 15f), at - (ahead * 8f), at - (ahead * 16f) - (side * 15f) };
        _land.DrawTextureRect(_blob, new Rect2(at - (Vector2.One * 52f), Vector2.One * 104f), false, Inks.Halo with { A = 0.55f });
        _land.DrawPolyline(arrow.Append(arrow[0]).ToArray(), Paper, 9f, true);
        _land.DrawColoredPolygon(arrow, new Color(0.10f, 0.36f, 0.78f));
        _land.DrawPolyline(arrow.Append(arrow[0]).ToArray(), Ink, 2.5f, true);
    }

    // ───────────────────────────── Bord de la feuille ─────────────────────────────

    private void DrawFrame()
    {
        // Papier bruni vers les bords, plis de la carte qu'on range dans une poche.
        var window = new Rect2(Vector2.One * Margin, Sheet - (Vector2.One * Margin * 2f));
        for (int i = 0; i < 12; i++)
        {
            _frame.DrawRect(new Rect2(Vector2.One * i * 5f, Sheet - (Vector2.One * i * 10f)), PaperDark with { A = 0.16f * (1f - (i / 12f)) }, false, 6f);
        }

        foreach (float share in new[] { 1f / 3f, 2f / 3f })
        {
            _frame.DrawLine(new Vector2(Sheet.X * share, 0f), new Vector2(Sheet.X * share, Sheet.Y), Ink with { A = 0.13f }, 5f);
            _frame.DrawLine(new Vector2((Sheet.X * share) + 4f, 0f), new Vector2((Sheet.X * share) + 4f, Sheet.Y), new Color(1f, 0.95f, 0.8f, 0.16f), 4f);
        }

        _frame.DrawLine(new Vector2(0f, Sheet.Y * 0.5f), new Vector2(Sheet.X, Sheet.Y * 0.5f), Ink with { A = 0.13f }, 5f);
        _frame.DrawRect(window, Ink, false, 3.5f);
        _frame.DrawRect(window.Grow(9f), Ink with { A = 0.8f }, false, 1.6f);
        for (float x = window.Position.X; x < window.End.X; x += 60f)
        {
            foreach (float y in new[] { window.Position.Y - 9f, window.End.Y })
            {
                _frame.DrawRect(new Rect2(x, y, 30f, 9f), Ink with { A = 0.75f });
            }
        }

        DrawCompass(new Vector2(window.End.X - 92f, window.Position.Y + 100f), 58f);
    }

    private void DrawCompass(Vector2 at, float size)
    {
        _frame.DrawTextureRect(_blob, new Rect2(at - (Vector2.One * size * 1.7f), Vector2.One * size * 3.4f), false, Paper with { A = 0.92f });
        _frame.DrawArc(at, size * 0.72f, 0f, Mathf.Tau, 40, Ink, 2.2f, true);
        for (int i = 0; i < 8; i++)
        {
            Vector2 way = Vector2.Up.Rotated(i * Mathf.Pi / 4f);
            Vector2 side = way.Orthogonal();
            float reach = size * (i % 2 == 0 ? 1f : 0.55f);
            Vector2 tip = at + (way * reach);
            _frame.DrawColoredPolygon(new[] { tip, at + (side * size * 0.13f), at }, i == 0 ? Red : Ink);
            _frame.DrawPolyline(new[] { tip, at + (side * size * 0.13f), at, at - (side * size * 0.13f), tip }, Ink, 1.6f, true);
        }

        _frame.DrawString(_font, at + new Vector2(-9f, -size - 6f), "N", HorizontalAlignment.Left, -1, 30, Ink);
    }

    private static Vector2[] Torn()
    {
        var random = new Random(7);
        var edge = new List<Vector2>();
        void Side(Vector2 from, Vector2 to, Vector2 inward)
        {
            const int steps = 44;
            for (int i = 0; i < steps; i++)
            {
                float bite = (float)random.NextDouble() * 9f;
                if (random.Next(0, 17) == 0)
                {
                    bite += 14f;
                }

                edge.Add(from.Lerp(to, i / (float)steps) + (inward * bite));
            }
        }

        Side(Vector2.Zero, new Vector2(Sheet.X, 0f), Vector2.Down);
        Side(new Vector2(Sheet.X, 0f), Sheet, Vector2.Left);
        Side(Sheet, new Vector2(0f, Sheet.Y), Vector2.Up);
        Side(new Vector2(0f, Sheet.Y), Vector2.Zero, Vector2.Right);
        return edge.ToArray();
    }
}
