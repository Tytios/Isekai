using System;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Simulation.Town;

namespace Isekai.Presentation.UI;

/// <summary>
/// Le jeu d'adresse des fêtes : un viseur se balance devant une cible, on lâche au bon moment, cinq fois de suite.
/// </summary>
/// <remarks>Le chemin du viseur et les points viennent de <see cref="FairGame"/> ; ici, on dessine et on appuie.</remarks>
public partial class FairMenu : CanvasLayer
{
    private readonly Target _target = new() { CustomMinimumSize = new Vector2(420, 420), SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter };
    private MenuBanner _title = null!;
    private Label _score = null!;
    private Button _button = null!;
    private FairGame? _game;
    private Func<string> _settled = () => string.Empty;
    private int _beat;
    private string _verb = string.Empty;
    private double _time;

    /// <summary>Le viseur reste où l'on a lâché, le temps de voir.</summary>
    private double _pause;

    public bool IsOpen => Visible;

    public FairGame? Game => _game;

    public override void _Ready()
    {
        Layer = 7;
        Visible = false;
        var frame = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Stop };
        frame.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(frame);
        var window = new PanelContainer { ThemeTypeVariation = "SystemWindow", CustomMinimumSize = new Vector2(620, 0), SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        frame.AddChild(window);
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 10);
        window.AddChild(box);
        _title = new MenuBanner("banner_village", string.Empty, 84f, 0.55f);
        box.AddChild(_title);
        box.AddChild(_target);
        _score = new Label { ThemeTypeVariation = "NoticeLabel", HorizontalAlignment = HorizontalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(0, 64), VerticalAlignment = VerticalAlignment.Center };
        box.AddChild(_score);
        // On lâche en appuyant, pas en relevant le doigt : le geste doit suivre l'œil.
        _button = new Button { CustomMinimumSize = new Vector2(260, 48), SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter, ActionMode = BaseButton.ActionModeEnum.Press };
        _button.Pressed += Press;
        box.AddChild(_button);
        WindowDressing.Dress(window);
        AddChild(new MenuFocus(window));
    }

    /// <param name="game">La partie.</param>
    /// <param name="feast">La fête : titre, couleurs, verbe.</param>
    /// <param name="beat">Score du champion.</param>
    /// <param name="settled">Partie finie : règle les comptes et dit ce qui se passe.</param>
    public void Play(FairGame game, FestivalResource feast, int beat, Func<string> settled)
    {
        (_game, _beat, _settled, _verb, _time, _pause) = (game, beat, settled, feast.GameVerb, 0, 0);
        _title.Title = feast.GameName.ToUpperInvariant();
        _target.Show(game, feast.Season);
        _button.Text = _verb;
        Visible = true;
        Tell();
        _button.GrabFocus();
    }

    /// <summary>Le bouton : lâche, ou se lève quand c'est fini.</summary>
    public void Press()
    {
        if (_game is not { } game)
        {
            return;
        }

        if (game.IsOver)
        {
            Visible = false;
            _game = null;
            return;
        }

        if (_pause > 0)
        {
            return;
        }

        int points = game.Throw(_time);
        _pause = 0.7;
        Core.Game.Instance.Audio.Play(points >= 7 ? Sfx.HitArrow : points > 0 ? Sfx.Hit : Sfx.Swing, -3f);
        if (!game.IsOver)
        {
            Tell(points);
            return;
        }

        _score.Text = $"{game.Total} POINTS\n{_settled()}";
        _score.Tint(game.Total > _beat ? Inks.Good : Inks.Text);
        _button.Text = "SE LEVER";
        Core.Game.Instance.Audio.Play(game.Total > _beat ? Sfx.Applause : Sfx.MugDown);
    }

    /// <summary>Temps du viseur (sondes : pour viser juste).</summary>
    public void Seek(double seconds) => (_time, _pause) = (seconds, 0);

    private void Tell(int? last = null)
    {
        string shot = last switch { null => "Attends que le viseur passe au milieu.", 10 => "Plein centre !", 0 => "À côté.", { } n => $"+{n}" };
        _score.Text = $"COUP {Math.Min(_game!.Hits.Count + 1, FairGame.Throws)} SUR {FairGame.Throws}   ·   {_game.Total} POINTS   ·   À BATTRE : {_beat}\n{shot}";
        _score.Tint(Inks.Text);
    }

    public override void _Process(double delta)
    {
        if (!Visible || _game is not { } game)
        {
            return;
        }

        if (_pause > 0)
        {
            _pause -= delta;
            if (_pause <= 0)
            {
                _time = 0;
            }

            return;
        }

        if (!game.IsOver)
        {
            _time += delta;
            _target.Aim(_time);
        }
    }

    /// <summary>La cible, les coups déjà placés et le viseur.</summary>
    private sealed partial class Target : Control
    {
        private FairGame? _game;
        private Color[] _colors = Array.Empty<Color>();
        private Vector2 _aim;

        public void Show(FairGame game, Simulation.World.Season season)
        {
            _game = game;
            // Du bord au centre : les couleurs de la fête, désaturées comme le reste du jeu.
            _colors = new[] { new Color("8a6a44") }.Concat(season switch
            {
                Simulation.World.Season.Spring => new[] { new Color("5f7a4a"), new Color("d8cfb8"), new Color("8f6fae"), new Color("e2b84e") },
                Simulation.World.Season.Summer => new[] { new Color("35557f"), new Color("d8cfb8"), new Color("c08a34"), new Color("a83a36") },
                Simulation.World.Season.Autumn => new[] { new Color("7a3a2c"), new Color("d2a24a"), new Color("b5602a"), new Color("f0d9a0") },
                _ => new[] { new Color("38527a"), new Color("cfd9e6"), new Color("7d97b8"), new Color("a83a36") },
            }).ToArray();
            Aim(0);
        }

        public void Aim(double time)
        {
            System.Numerics.Vector2 at = _game!.Aim(time);
            _aim = new Vector2(at.X, at.Y);
            QueueRedraw();
        }

        public override void _Draw()
        {
            if (_game is null)
            {
                return;
            }

            Vector2 center = Size / 2f;
            float radius = (Mathf.Min(Size.X, Size.Y) / 2f) - 14f;
            DrawCircle(center, radius, new Color("2a221c"), antialiased: true);
            var rings = FairGame.Rings.Reverse().ToList();
            for (int i = 0; i < rings.Count; i++)
            {
                float r = radius * (float)rings[i].Radius;
                DrawCircle(center, r + 2f, new Color("2a221c"), antialiased: true);
                DrawCircle(center, r, _colors[i], antialiased: true);
            }

            foreach ((System.Numerics.Vector2 at, _) in _game.Hits)
            {
                Vector2 hit = center + (new Vector2(at.X, at.Y) * radius);
                DrawCircle(hit, 9f, new Color("14100c"), antialiased: true);
                DrawCircle(hit, 5f, new Color("f3e6c4"), antialiased: true);
            }

            if (!_game.IsOver)
            {
                Vector2 aim = center + (_aim * radius);
                foreach ((float width, Color ink) in new[] { (7f, new Color("0b1220")), (3f, Inks.Awakening) })
                {
                    DrawArc(aim, 20f, 0f, Mathf.Tau, 40, ink, width, antialiased: true);
                    foreach (Vector2 way in new[] { Vector2.Up, Vector2.Down, Vector2.Left, Vector2.Right })
                    {
                        DrawLine(aim + (way * 13f), aim + (way * 30f), ink, width, antialiased: true);
                    }
                }
            }
        }
    }
}
