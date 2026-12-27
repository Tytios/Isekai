using Godot;

namespace Isekai.Presentation.UI;

/// <summary>
/// La prise, au bout du fil : l'anneau des coups dynamiques en petit, et dessous la barre à remplir. Un gros poisson a
/// une longue barre ; les trois brins du fil lâchent un par un.
/// </summary>
public partial class FishingGauge : Control
{
    private const float NotchWidth = 24f;
    private const float BarTop = 126f;

    private float _shown;

    /// <summary>Crans de la barre.</summary>
    public int Length { get; set; } = 4;

    /// <summary>Ce qui est ramené, de 0 à 1.</summary>
    public float Progress { get; set; }

    /// <summary>Brins du fil encore entiers, sur <see cref="Strands"/>.</summary>
    public int StrandsLeft { get; set; } = 3;

    public int Strands { get; set; } = 3;

    /// <summary>Plus petit qu'en combat : on pêche pour se reposer.</summary>
    public ReactionRing Ring { get; } = new() { Name = "Ring" };

    public override void _Ready()
    {
        MouseFilter = MouseFilterEnum.Ignore;
        Visible = false;
        var holder = new Control { Name = "Holder", MouseFilter = MouseFilterEnum.Ignore, Scale = Vector2.One * 0.6f };
        AddChild(holder);
        holder.AddChild(Ring);
    }

    public override void _Process(double delta)
    {
        if (Visible)
        {
            _shown = Mathf.Lerp(_shown, Progress, 1f - Mathf.Exp(-10f * (float)delta));
            QueueRedraw();
        }
        else
        {
            _shown = 0f;
        }
    }

    public override void _Draw()
    {
        float width = Length * NotchWidth;
        var bar = new Rect2(-width / 2f, BarTop, width, 11f);
        DrawRect(bar.Grow(4f), new Color(0.015f, 0.025f, 0.06f, 0.72f));
        DrawRect(bar.Grow(4f), new Color(Inks.Gold, 0.55f), false, 1.5f, true);
        DrawRect(bar with { Size = new Vector2(width * _shown, bar.Size.Y) }, Inks.Awakening);
        for (int i = 1; i < Length; i++)
        {
            float x = bar.Position.X + (i * NotchWidth);
            DrawLine(new Vector2(x, bar.Position.Y), new Vector2(x, bar.End.Y), new Color(0.015f, 0.025f, 0.06f, 0.55f), 1.5f);
        }

        // Le fil et ses brins : un brin rompu s'effiloche.
        for (int i = 0; i < Strands; i++)
        {
            float x = ((i - ((Strands - 1) / 2f)) * 26f), y = bar.End.Y + 15f;
            if (i < StrandsLeft)
            {
                DrawLine(new Vector2(x - 9f, y), new Vector2(x + 9f, y), Inks.Halo, 3f, true);
            }
            else
            {
                DrawLine(new Vector2(x - 9f, y), new Vector2(x - 3f, y + 3f), Inks.Ember, 2f, true);
                DrawLine(new Vector2(x + 9f, y), new Vector2(x + 3f, y - 3f), Inks.Ember, 2f, true);
            }
        }
    }
}
