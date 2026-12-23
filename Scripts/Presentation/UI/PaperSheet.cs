using System.Threading.Tasks;
using Godot;
using Isekai.Presentation.Town;

namespace Isekai.Presentation.UI;

/// <summary>Un papier du hall montré dans une fenêtre : même usure et même encre qu'au mur, un peu de travers.</summary>
public partial class PaperSheet : Control
{
    private const float Bleed = 14f;

    public PaperSheet(PaperText text, PaperPress? press, Vector2 size)
    {
        CustomMinimumSize = size;
        MouseFilter = MouseFilterEnum.Ignore;
        var material = new ShaderMaterial { Shader = GD.Load<Shader>("res://Assets/Shaders/notebook.gdshader") };
        material.SetShaderParameter("look", 2);
        // Écrit par des gens : ce papier-là n'a rien de magique.
        material.SetShaderParameter("awake", false);
        material.SetShaderParameter("bleed", Bleed);
        material.SetShaderParameter("size_px", size);
        material.SetShaderParameter("sheet_scale", size.X / text.Size.X);
        material.SetShaderParameter("seed", (float)(text.Seed % 97));
        material.SetShaderParameter("sheet_wear", BoardPaper.WearOf(text));
        material.SetShaderParameter("dirt", text.Dirt);
        material.SetShaderParameter("blood", text.Blood * 0.45f);
        var sheet = new ColorRect
        {
            Material = material,
            Position = new Vector2(-Bleed, -Bleed),
            Size = size + (Vector2.One * Bleed * 2f),
            Rotation = Mathf.DegToRad((text.Seed % 5) - 2f) * 0.8f,
            MouseFilter = MouseFilterEnum.Ignore,
        };
        sheet.PivotOffset = sheet.Size * 0.5f;
        AddChild(sheet);
        _ = Print(material, text, press);
    }

    public PaperSheet()
    {
    }

    private static async Task Print(ShaderMaterial material, PaperText text, PaperPress? press)
    {
        if (press is not null && await press.Print(text) is { } ink && IsInstanceValid(material))
        {
            material.SetShaderParameter("ink", ink);
            material.SetShaderParameter("has_ink", true);
        }
    }
}
