using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Isekai.Core;
using Isekai.Simulation.Hex;

namespace Isekai.Presentation.World;

/// <summary>
/// Le monde vu du ciel, tout découvert (<c>--aerial=dossier</c>) : une caméra à la verticale photographie le vrai
/// décor carreau par carreau ; <c>Tools/assembler_vue_du_ciel.ps1</c> les recolle. Le nord est en haut.
/// </summary>
public partial class WorldController
{
    /// <summary>Côté d'un carreau, en mètres : il tient dans ce qui est chargé autour du héros, ombres comprises.</summary>
    private const int AerialTile = 120;

    /// <summary>Pixels par mètre.</summary>
    private const int AerialDetail = 8;

    /// <summary>Terre montrée autour des lieux les plus éloignés, en mètres.</summary>
    private const int AerialMargin = 90;

    private const float AerialHeight = 150f;

    private async Task PhotographWorld(string folder)
    {
        DirAccess.MakeDirRecursiveAbsolute(folder);
        Vector2 Ground(HexCoord cell)
        {
            System.Numerics.Vector2 at = Grid.Layout.HexToWorld(cell);
            return new Vector2(at.X, at.Y);
        }

        List<(string Kind, string Name, Vector2 At)> places = _settlements.Select(s => (Kind: s.Data.IsRemote ? "city" : s.Data.IsFallen ? "fallen" : "village", s.Data.Name, At: Ground(s.Cell)))
            .Concat(_dungeonSites.Select(d => ("dungeon", d.Data.Name, Ground(d.Cell))))
            .Concat(_landmarks.Select(l => ("landmark", string.Empty, Ground(l.Cell))))
            .Concat(_shrines.Select(s => ("shrine", string.Empty, Ground(s.Cell))))
            .Concat(_ruins.Select(r => ("ruin", string.Empty, Ground(r))))
            .Concat(_bounties.Select(b => (b.Kind, string.Empty, Ground(b.Cell))))
            .Append(("camp", string.Empty, Ground(_camp)))
            .ToList();
        Vector2 low = places.Aggregate(places[0].At, (a, p) => a.Min(p.At)) - new Vector2(AerialMargin, AerialMargin);
        Vector2 high = places.Aggregate(places[0].At, (a, p) => a.Max(p.At)) + new Vector2(AerialMargin, AerialMargin);
        Vector2I count = new(Mathf.CeilToInt((high.X - low.X) / AerialTile), Mathf.CeilToInt((high.Y - low.Y) / AerialTile));

        // Un écran à part : ni interface, ni bords assombris, ni brume.
        var screen = new SubViewport { Size = new Vector2I(AerialTile * AerialDetail, AerialTile * AerialDetail), Msaa3D = Viewport.Msaa.Msaa4X, RenderTargetUpdateMode = SubViewport.UpdateMode.Always, World3D = GetWorld3D() };
        AddChild(screen);
        var air = (Godot.Environment)GetWorld3D().Environment.Duplicate();
        (air.FogEnabled, air.VolumetricFogEnabled, air.SdfgiEnabled, air.SsrEnabled) = (false, false, false, false);
        var eye = new Camera3D { Projection = Camera3D.ProjectionType.Orthogonal, Size = AerialTile, Near = 1f, Far = AerialHeight + 60f, Environment = air };
        screen.AddChild(eye);
        eye.MakeCurrent();

        string[] args = OS.GetCmdlineUserArgs();
        // « --aerial-part=1/3 » : un tiers des carreaux, pour en lancer trois de front.
        int[] part = args.FirstOrDefault(a => a.StartsWith("--aerial-part=", System.StringComparison.Ordinal))?["--aerial-part=".Length..].Split('/').Select(int.Parse).ToArray() ?? new[] { 1, 1 };
        int first = count.Y * (part[0] - 1) / part[1], last = count.Y * part[0] / part[1];
        using (Godot.FileAccess list = Godot.FileAccess.Open($"{folder}/places_{part[0]}.json", Godot.FileAccess.ModeFlags.Write))
        {
            list.StoreString(Json.Stringify(new Godot.Collections.Dictionary
            {
                ["tile"] = AerialTile * AerialDetail, ["detail"] = AerialDetail, ["columns"] = count.X, ["rows"] = count.Y,
                ["places"] = new Godot.Collections.Array(places.Select(p => (Variant)new Godot.Collections.Array { p.Kind, p.Name, (p.At.X - low.X) * AerialDetail, (p.At.Y - low.Y) * AerialDetail })),
            }));
        }

        for (int y = first; y < last; y++)
        {
            for (int x = 0; x < count.X; x++)
            {
                Vector2 middle = low + (new Vector2(x + 0.5f, y + 0.5f) * AerialTile);
                StandOn(Grid.Layout.WorldToHex(new System.Numerics.Vector2(middle.X, middle.Y)));
                _fog.AddAlwaysVisible(_map.Coords);
                RefreshFog(force: true);
                DressForAerial(GetTree().Root);
                eye.LookAtFromPosition(new Vector3(middle.X, AerialHeight, middle.Y), new Vector3(middle.X, 0f, middle.Y), Vector3.Forward);
                await Frames(5);
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                screen.GetTexture().GetImage().SavePng($"{folder}/{y}_{x}.png");
            }
        }

        Log.Info(LogCategory, $"Vue du ciel : rangées {first} à {last - 1} sur {count.Y}, {count.X} colonnes.");
        Game.Instance.Quit(0);
    }

    /// <summary>Plus rien ne s'efface avec la distance, l'herbe de près se tait, et ceux qui bougent sortent du cadre.</summary>
    private static void DressForAerial(Node node)
    {
        switch (node)
        {
            case UnitView or Label3D or GpuParticles3D or CpuParticles3D:
                ((Node3D)node).Visible = false;
                return;
            case DirectionalLight3D sun:
                sun.DirectionalShadowMaxDistance = AerialHeight + 120f;
                sun.LightSpecular = 0f; // le reflet sur l'eau change d'un carreau à l'autre
                break;
            case GeometryInstance3D part when Mathf.IsEqualApprox(part.VisibilityRangeEnd, GroundDetail.Reach + 16f):
                part.Visible = false;
                break;
            case GeometryInstance3D part:
                part.VisibilityRangeEnd = 0f;
                break;
        }

        foreach (Node child in node.GetChildren())
        {
            DressForAerial(child);
        }
    }
}
