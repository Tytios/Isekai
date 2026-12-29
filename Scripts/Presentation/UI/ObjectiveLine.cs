using System.Text.RegularExpressions;
using Godot;
using Isekai.Core;

namespace Isekai.Presentation.UI;

/// <summary>
/// Ce qu'on attend du débutant, sous le cadre du héros : un fil bleu, quelques mots, et la touche dessinée quand il en
/// faut une. Une touche s'écrit entre crochets dans le texte : « Frappe un mannequin [E] ».
/// </summary>
public partial class ObjectiveLine : Control
{
    /// <summary>Hauteur d'une ligne ; les quêtes suivies viennent dessous.</summary>
    public const float Tall = 34f;

    private const int TextSize = 20;

    private string _text = string.Empty;

    public string Text
    {
        get => _text;
        set
        {
            if (_text != value)
            {
                _text = value;
                QueueRedraw();
            }
        }
    }

    public override void _Ready() => MouseFilter = MouseFilterEnum.Ignore;

    public override void _Draw()
    {
        DrawThread(this, 0f, Tall, 1f);
        float x = 14f;
        foreach (string piece in Regex.Split(GameTranslation.Say(_text), @"(\[[^\]]+\])"))
        {
            if (piece.Length > 2 && piece[0] == '[' && piece[^1] == ']')
            {
                string key = piece[1..^1];
                // On mesure d'abord : la touche se dessine par son centre.
                float half = Mathf.Max(13f, (GetThemeDefaultFont().GetStringSize(key, HorizontalAlignment.Left, -1f, key.Length > 2 ? 13 : 18).X / 2f) + 6f);
                KeyBadge.DrawKey(this, new Vector2(x + half, Tall / 2f), 15f, key, Inks.Halo with { A = 0.6f }, 18);
                x += (half * 2f) + 6f;
            }
            else if (piece.Trim().Length > 0)
            {
                x += KeyBadge.Write(this, piece.Trim(), new Vector2(x, (Tall / 2f) + 6f), TextSize, Inks.Text) + 8f;
            }
        }
    }

    /// <summary>Le fil bleu à gauche d'une consigne ou d'une quête.</summary>
    public static void DrawThread(Control on, float y, float tall, float alpha)
        => on.DrawRect(new Rect2(0f, y + 5f, 2f, tall - 10f), Inks.Awakening with { A = alpha });
}
