using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;

namespace Isekai.Presentation.UI;

/// <summary>
/// Raconte une histoire en planches dessinées : les cases d'une page apparaissent l'une après l'autre, chacune
/// avec sa phrase, puis la page laisse la place à la suivante.
/// </summary>
/// <remarks>
/// L'histoire avance seule, au rythme de la lecture. Clic, Espace ou Entrée : la case suivante tout de suite.
/// Échap gardée appuyée : passer l'histoire. L'appui long évite de la perdre sur un geste malheureux.
/// </remarks>
public partial class StoryPlayer : Control
{
    /// <summary>
    /// Outil de développement : enchaîne l'introduction et la création sans attendre, pour contrôler tout le début
    /// d'une partie (<c>--start=Prologue --rush</c>).
    /// </summary>
    public const string RushArgument = "--rush";

    private const float RevealTime = 1.5f;
    private const float PageFade = 0.7f;
    private const float SkipTime = 0.9f;

    /// <summary>Temps laissé à chaque case : une base, plus la lecture du texte.</summary>
    private const float BaseHold = 2.6f;
    private const float HoldPerCharacter = 0.05f;

    private static readonly Rect2 PageArea = new(0.04f, 0.045f, 0.92f, 0.755f);

    private readonly List<Panel> _panels = new();
    private Control _page = null!;
    private Label _text = null!;
    private Label _hint = null!;
    private int _pageIndex = -1;
    private int _current = -1;
    private float _time;
    private float _leaving = -1f;
    private float _skip;
    private bool _finished;
    private bool _posed;
    private bool _rush;

    [Export]
    public StoryResource Story { get; set; } = null!;

    /// <summary>Ce qui suit l'histoire.</summary>
    [Export]
    public GameStateId Next { get; set; } = GameStateId.HeroCreation;

    /// <summary>Temps qu'une case reste à l'écran.</summary>
    private static float HoldFor(string text) => BaseHold + (HoldPerCharacter * text.Length);

    /// <summary>Durée d'une histoire qu'on laisse avancer seule, en secondes.</summary>
    public static float DurationOf(StoryResource story)
        => story.Pages.Sum(p => p.Panels.Sum(c => HoldFor(c.Text))) + ((story.Pages.Count - 1) * (PageFade + 0.15f));

    public override void _Ready()
    {
        _rush = OS.GetCmdlineUserArgs().Contains(RushArgument);
        AddChild(_page = new Control { Name = "Page", MouseFilter = MouseFilterEnum.Ignore });
        _page.SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        _text = new Label
        {
            Name = "Text",
            ThemeTypeVariation = "NoticeLabel",
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Center,
            AutowrapMode = TextServer.AutowrapMode.WordSmart,
            MouseFilter = MouseFilterEnum.Ignore,
            AnchorLeft = 0.1f,
            AnchorRight = 0.9f,
            AnchorTop = 0.81f,
            AnchorBottom = 0.945f,
        };
        _text.AddThemeFontSizeOverride("font_size", 34);
        AddChild(_text);
        _hint = new Label
        {
            Name = "Hint",
            ThemeTypeVariation = "MutedLabel",
            HorizontalAlignment = HorizontalAlignment.Right,
            Text = "Clic ou Espace : la suite   ·   Garder Échap : passer",
            MouseFilter = MouseFilterEnum.Ignore,
            AnchorLeft = 0.5f,
            AnchorRight = 0.96f,
            AnchorTop = 0.95f,
            AnchorBottom = 0.99f,
            Modulate = Colors.White with { A = 0.75f },
            Visible = !OS.HasFeature("movie"), // inutile dans une vidéo tirée du jeu (--write-movie)
        };
        AddChild(_hint);

        // Outil de développement : « --story-page=2 » montre directement cette planche, toutes cases posées.
        const string prefix = "--story-page=";
        string? asked = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith(prefix, StringComparison.Ordinal));
        if (asked is not null && int.TryParse(asked[prefix.Length..], out int page) && page >= 1 && page <= Story.Pages.Count)
        {
            OpenPage(page - 1);
            while (_current < _panels.Count - 1)
            {
                NextPanel();
            }

            _panels.ForEach(p => p.Shown = RevealTime);
            _posed = true;
            return;
        }

        OpenPage(0);
    }

    public override void _Process(double delta)
    {
        if (_finished)
        {
            return;
        }

        float dt = (float)Math.Min(delta, 0.1);
        FollowSkip(dt);
        _time += dt;
        for (int i = 0; i < _panels.Count; i++)
        {
            _panels[i].Advance(dt, visible: i <= _current, current: i == _current, _page.Size);
        }

        if (_leaving >= 0f)
        {
            _leaving += dt;
            _page.Modulate = Colors.White with { A = Mathf.Clamp(1f - (_leaving / PageFade), 0f, 1f) };
            _text.Modulate = _page.Modulate;
            if (_leaving >= PageFade + 0.15f)
            {
                OpenPage(_pageIndex + 1);
            }

            return;
        }

        _text.Modulate = Colors.White with { A = Mathf.Clamp((_time - 0.35f) / 0.7f, 0f, 1f) };
        if (!_posed && _time > (_rush ? 0.1f : HoldFor(_text.Text)))
        {
            Forward();
        }
    }

    public override void _UnhandledInput(InputEvent inputEvent)
    {
        bool click = inputEvent is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left };
        if (_finished || !(click || (inputEvent.IsActionPressed("ui_accept") && !inputEvent.IsEcho())))
        {
            return;
        }

        GetViewport().SetInputAsHandled();
        if (_leaving >= 0f)
        {
            _leaving = PageFade + 0.15f;
        }
        else if (_time < RevealTime * 0.6f && _current >= 0 && _panels[_current].Shown < RevealTime)
        {
            // Premier appui pendant que la case se dessine : elle s'achève, sans sauter sa phrase.
            _panels[_current].Shown = RevealTime;
            _time = RevealTime;
        }
        else
        {
            Forward();
        }
    }

    public override void _Draw()
    {
        if (_skip > 0f)
        {
            var at = new Vector2(Size.X * 0.972f, Size.Y * 0.968f);
            DrawArc(at, 12f, 0f, Mathf.Tau, 32, Inks.Hollow, 4f, true);
            DrawArc(at, 12f, -Mathf.Pi / 2f, (-Mathf.Pi / 2f) + (Mathf.Tau * Mathf.Min(1f, _skip / SkipTime)), 32, Inks.Halo, 4f, true);
        }
    }

    private void FollowSkip(float dt)
    {
        float before = _skip;
        _skip = Input.IsActionPressed(InputActions.Cancel) ? _skip + dt : Mathf.Max(0f, _skip - (dt * 3f));
        if (_skip != before)
        {
            QueueRedraw();
        }

        if (_skip >= SkipTime)
        {
            Finish();
        }
    }

    private void Forward()
    {
        if (_current < _panels.Count - 1)
        {
            NextPanel();
        }
        else if (_pageIndex < Story.Pages.Count - 1)
        {
            _leaving = 0f;
        }
        else
        {
            Finish();
        }
    }

    private void NextPanel()
    {
        _current++;
        _time = 0f;
        _text.Text = _panels[_current].Data.Text;
        _text.Modulate = Colors.Transparent;
        Game.Instance.Audio.Play(Sfx.PaperTouch);
    }

    private void OpenPage(int index)
    {
        _pageIndex = index;
        _current = -1;
        _leaving = -1f;
        _page.Modulate = Colors.White;
        foreach (Panel panel in _panels)
        {
            panel.View.QueueFree();
        }

        _panels.Clear();
        foreach (StoryPanelResource data in Story.Pages[index].Panels)
        {
            var panel = new Panel(data, (index * 5) + _panels.Count + 1);
            _page.AddChild(panel.View);
            _panels.Add(panel);
        }

        if (index > 0)
        {
            Game.Instance.Audio.Play(Sfx.Page);
        }

        NextPanel();
    }

    private void Finish()
    {
        _finished = true;
        Game.Instance.Audio.PlayUi(UiSound.Confirm);
        Tween tween = CreateTween();
        tween.TweenProperty(this, "modulate", Colors.Black, 0.5);
        tween.TweenCallback(Callable.From(() => Game.Instance.Flow.ChangeState(Next)));
    }

    /// <summary>Une case à l'écran et son mouvement.</summary>
    private sealed class Panel
    {
        private readonly ShaderMaterial _material;
        private float _light;

        public Panel(StoryPanelResource data, int seed)
        {
            Data = data;
            _material = new ShaderMaterial { Shader = GD.Load<Shader>("res://Assets/Shaders/comic_panel.gdshader") };
            _material.SetShaderParameter("image_px", data.Image?.GetSize() ?? Vector2.One);
            _material.SetShaderParameter("focus", data.Focus);
            _material.SetShaderParameter("accent", data.Accent);
            _material.SetShaderParameter("seed", (float)seed);
            _material.SetShaderParameter("reveal", 0f);
            View = new TextureRect
            {
                Texture = data.Image,
                Material = _material,
                ExpandMode = TextureRect.ExpandModeEnum.IgnoreSize,
                StretchMode = TextureRect.StretchModeEnum.Scale,
                MouseFilter = MouseFilterEnum.Ignore,
            };
        }

        public StoryPanelResource Data { get; }

        public TextureRect View { get; }

        /// <summary>Temps depuis que la case a commencé à se dessiner.</summary>
        public float Shown { get; set; }

        public void Advance(float dt, bool visible, bool current, Vector2 page)
        {
            View.Position = page * (PageArea.Position + (PageArea.Size * Data.Frame.Position));
            View.Size = page * PageArea.Size * Data.Frame.Size;
            if (!visible)
            {
                return;
            }

            Shown += dt;
            _light = Mathf.MoveToward(_light, current ? 1f : 0f, dt * 1.4f);
            float drift = 1f - Mathf.Exp(-Shown / 9f);
            _material.SetShaderParameter("size_px", View.Size);
            _material.SetShaderParameter("reveal", Mathf.SmoothStep(0f, 1f, Mathf.Min(1f, Shown / RevealTime)));
            _material.SetShaderParameter("light", _light);
            _material.SetShaderParameter("zoom", Mathf.Lerp(Data.Zoom.X, Data.Zoom.Y, drift));
        }
    }
}
