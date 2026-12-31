using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using Isekai.Core;
using Isekai.Data;

namespace Isekai.Presentation.UI;

/// <summary>
/// La fin d'un chapitre : ses planches, puis ce que le héros a fait jusque-là, en quatre images et quatre nombres. Après
/// quoi la partie reprend : rien ne se ferme derrière lui.
/// </summary>
public partial class ChapterScreen : CanvasLayer
{
    private bool _left;

    public override void _Ready() => Layer = 45;

    /// <summary>Raconte, puis attend qu'on tourne la page.</summary>
    /// <param name="pages">Les planches.</param>
    /// <param name="deeds">Une image (nom de glyphe), un nombre et un mot par exploit.</param>
    public async Task Play(StoryResource pages, IReadOnlyList<(string Glyph, string Count, string Word)> deeds)
    {
        var night = new ColorRect { Color = new Color(0.012f, 0.02f, 0.045f), MouseFilter = Control.MouseFilterEnum.Stop };
        night.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(night);

        bool told = false;
        var player = new StoryPlayer { Name = "Story", Story = pages, Told = () => told = true };
        AddChild(player);
        player.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        while (!told && !_left)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }

        player.QueueFree();
        VBoxContainer card = Card(deeds);
        night.AddChild(card);
        card.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        card.Modulate = Colors.Transparent;
        CreateTween().TweenProperty(card, "modulate", Colors.White, 0.8);
        Game.Instance.Audio.PlayUi(UiSound.Victory);
        while (!_left)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
    }

    private void Leave() => _left = true;

    /// <summary>Tourne toutes les pages d'un coup (sondes).</summary>
    public void Hurry() => _left = true;

    private VBoxContainer Card(IReadOnlyList<(string Glyph, string Count, string Word)> deeds)
    {
        var card = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        card.AddThemeConstantOverride("separation", 34);
        card.AddChild(Line("FIN DU PREMIER CHAPITRE", 46, Inks.Halo));
        var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        row.AddThemeConstantOverride("separation", 70);
        foreach ((string glyph, string count, string word) in deeds)
        {
            var one = new VBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
            one.AddChild(new TextureRect
            {
                Texture = Glyphs.Get(glyph),
                Modulate = Inks.Gold,
                CustomMinimumSize = new Vector2(56, 56),
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.KeepAspectCentered,
            });
            one.AddChild(Line(count, 34, Inks.Text));
            one.AddChild(Line(word, 18, Inks.Faded));
            row.AddChild(one);
        }

        card.AddChild(row);
        card.AddChild(Line("La suite s'écrit. Le monde, lui, reste ouvert.", 24, Inks.Faded));
        var middle = new CenterContainer();
        var go = new Button { Name = "Go", Text = "CONTINUER", CustomMinimumSize = new Vector2(260, 52) };
        go.Pressed += Leave;
        middle.AddChild(go);
        card.AddChild(middle);
        go.CallDeferred(Control.MethodName.GrabFocus);
        return card;
    }

    private static Label Line(string text, int size, Color color)
    {
        var label = new Label { Text = text, HorizontalAlignment = HorizontalAlignment.Center, ThemeTypeVariation = "NoticeLabel" };
        label.AddThemeFontSizeOverride("font_size", size);
        label.AddThemeColorOverride("font_color", color);
        return label;
    }
}
