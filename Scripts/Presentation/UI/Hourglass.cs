using Godot;

namespace Isekai.Presentation.UI;

/// <summary>
/// Le sablier des combats (demande de l'auteur, 31/12/2026) : le sable coule, puis il se retourne. L'anneau autour dit ce
/// qu'il reste en tout. Il s'arrête quand le temps s'arrête, et rougit quand il presse.
/// </summary>
public partial class Hourglass : Control
{
    /// <summary>Secondes pour vider une ampoule, retournement compris.</summary>
    private const double Cycle = 4.0;

    /// <summary>Durée du retournement.</summary>
    private const double Flip = 0.55;

    /// <summary>En dessous, il faut se presser.</summary>
    public const double Hurry = 10;

    private double _total = 1;
    private double _left;
    private double _run;

    public Hourglass()
    {
        CustomMinimumSize = new Vector2(68f, 68f);
        MouseFilter = MouseFilterEnum.Ignore;
    }

    /// <summary>Repart d'un temps plein.</summary>
    public void Restart(double seconds) => (_total, _left, _run) = (System.Math.Max(1, seconds), seconds, 0);

    public void Set(double left)
    {
        if (left > _left + 0.5)
        {
            Restart(left);
        }

        // Il avance avec le temps compté, pas avec l'horloge : pendant les animations, le sable attend.
        _run += System.Math.Clamp(_left - left, 0, 1);
        _left = left;
        QueueRedraw();
    }

    public override void _Draw()
    {
        bool hurry = _left <= Hurry;
        float beat = hurry ? 0.5f + (0.5f * Mathf.Sin((float)_left * Mathf.Tau * 1.5f)) : 0f;
        Color ink = hurry ? Inks.Ember.Lerp(Inks.Text, beat * 0.35f) : Inks.Gold;
        Vector2 middle = Size / 2f;
        float ring = (Mathf.Min(Size.X, Size.Y) / 2f) - 3f;
        DrawCircle(middle, ring, new Color(0.03f, 0.06f, 0.13f, 0.88f));
        DrawArc(middle, ring, 0f, Mathf.Tau, 48, ink with { A = 0.22f }, 5f, true);
        float share = Mathf.Clamp((float)(_left / _total), 0f, 1f);
        if (share > 0.002f)
        {
            DrawArc(middle, ring, -Mathf.Pi / 2f, (-Mathf.Pi / 2f) + (Mathf.Tau * share), 48, ink, 5f, true);
        }

        double phase = _run % Cycle;
        float poured = Mathf.Clamp((float)(phase / (Cycle - Flip)), 0f, 1f);
        float turn = phase > Cycle - Flip ? Mathf.SmoothStep(0f, 1f, (float)((phase - (Cycle - Flip)) / Flip)) * Mathf.Pi : 0f;
        DrawSetTransform(middle, turn, Vector2.One * (ring / 31f) * (1f + (beat * 0.08f)));
        Sand(ink, poured);
        Glass(hurry ? ink : Inks.Text);
        DrawSetTransform(Vector2.Zero);
    }

    // Demi-largeur du verre à cette hauteur : large aux bouts, étroit au col.
    private static float Wide(float y) => 1.2f + (9.3f * Mathf.Pow(Mathf.Clamp(Mathf.Abs(y) / 15f, 0f, 1f), 0.75f));

    private void Sand(Color ink, float poured)
    {
        // En haut, le niveau descend vers le col ; en bas, il monte depuis le fond.
        Fill(-13f * (1f - poured), 0f, ink);
        Fill(15f - (12f * poured), 15f, ink);
        if (poured is > 0.01f and < 0.99f)
        {
            DrawLine(new Vector2(0f, 0f), new Vector2(0f, 14f), ink, 1.8f);
        }
    }

    private void Fill(float from, float to, Color ink)
    {
        const float slice = 1f;
        for (float y = from; y < to - 0.01f; y += slice)
        {
            float half = Wide(y + (slice / 2f)) - 1f;
            DrawRect(new Rect2(-half, y, half * 2f, Mathf.Min(slice, to - y) + 0.15f), ink);
        }
    }

    private void Glass(Color ink)
    {
        foreach (float side in new[] { -1f, 1f })
        {
            var edge = new Vector2[13];
            for (int i = 0; i < edge.Length; i++)
            {
                float y = -15f + (30f * i / (edge.Length - 1));
                edge[i] = new Vector2(side * (Wide(y) + 0.6f), y);
            }

            DrawPolyline(edge, ink, 1.8f, true);
            DrawRect(new Rect2(-13f, side > 0f ? 15f : -18.5f, 26f, 3.5f), ink);
        }
    }
}
