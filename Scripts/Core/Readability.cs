using Godot;

namespace Isekai.Core;

/// <summary>Couleurs à renforcer, selon celles que le joueur distingue mal.</summary>
public enum ColorAid
{
    None,

    /// <summary>Rouge peu visible (protanopie).</summary>
    Red,

    /// <summary>Vert peu visible (deutéranopie), le cas le plus courant.</summary>
    Green,

    /// <summary>Bleu et jaune confondus (tritanopie).</summary>
    Blue,
}

/// <summary>Confort de lecture : taille de l'interface et couleurs, appliquées à tout l'écran d'un seul endroit.</summary>
public static class Readability
{
    /// <summary>Tailles proposées, en pour cent. Au-delà, les fenêtres ne tiendraient plus dans l'écran.</summary>
    public static readonly int[] TextSizes = { 100, 110, 120, 130 };

    private static ColorRect? _filter;

    public static void ApplyTextSize(Window window, int percent) => window.ContentScaleFactor = percent / 100f;

    /// <summary>Pose le filtre par-dessus tout le reste, ou l'enlève : sans aide choisie, il ne coûte rien.</summary>
    public static void ApplyColors(Node owner, ColorAid aid, bool hdr)
    {
        if (aid == ColorAid.None)
        {
            _filter?.GetParent().QueueFree();
            _filter = null;
            return;
        }

        if (_filter is null)
        {
            var layer = new CanvasLayer { Name = "ColorAid", Layer = 128 };
            _filter = new ColorRect { MouseFilter = Control.MouseFilterEnum.Ignore, Material = new ShaderMaterial { Shader = GD.Load<Shader>("res://Assets/Shaders/color_aid.gdshader") } };
            layer.AddChild(_filter);
            _filter.SetAnchorsPreset(Control.LayoutPreset.FullRect);
            owner.CallDeferred(Node.MethodName.AddChild, layer);
        }

        ((ShaderMaterial)_filter.Material).SetShaderParameter("aid", (int)aid);
        ((ShaderMaterial)_filter.Material).SetShaderParameter("hdr", hdr);
    }
}
