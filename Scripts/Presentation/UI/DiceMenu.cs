using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Simulation.Town;
using Isekai.Simulation.World;

namespace Isekai.Presentation.UI;

/// <summary>
/// La fenêtre des dés : ce qui pèse dans le lancer et les chances de réussir, puis de vrais dés qui roulent.
/// Sert aux visites de ruines, aux coups de main risqués et au jeu du Treize.
/// </summary>
/// <remarks>
/// Les dés montrent un résultat décidé par la simulation, jamais l'inverse : pas de physique ici. La même
/// fenêtre pourra donc afficher un lancer fait par l'hôte d'une partie à plusieurs.
/// </remarks>
public partial class DiceMenu : CanvasLayer
{
    private const float RollSeconds = 0.95f;

    /// <summary>Demi-côté d'un dé sur le plateau.</summary>
    private const float DieSize = 0.62f;

    /// <summary>Rotation qui amène chaque valeur au-dessus (voir <c>die()</c> dans generer_mine.py).</summary>
    private static readonly Dictionary<int, Vector3> UpFaces = new()
    {
        [1] = Vector3.Up, [6] = Vector3.Down, [2] = Vector3.Back, [5] = Vector3.Forward, [3] = Vector3.Right, [4] = Vector3.Left,
    };

    private readonly PackedScene _model;
    private readonly List<Die> _dice = new();
    private readonly RandomNumberGenerator _random = new();
    private MenuBanner _title = null!;
    private Label _text = null!;
    private Label _score = null!;
    private HBoxContainer _buttons = null!;
    private Node3D _table = null!;
    private PanelContainer _window = null!;

    /// <summary>Un dé en l'air ou posé.</summary>
    private sealed class Die
    {
        public required Node3D View { get; init; }

        public required int Value { get; init; }

        public required bool Rival { get; init; }

        public required Quaternion Rest { get; init; }

        public required Vector3 Axis { get; init; }

        public Vector3 Spot { get; set; }

        public Vector3 From { get; init; }

        public float Time { get; set; }
    }

    /// <param name="model">Le dé : un cube de deux unités, le un en haut.</param>
    public DiceMenu(PackedScene model) => _model = model;

    public bool IsOpen => Visible;

    /// <summary>Tout est posé : on peut lire.</summary>
    public bool IsSettled => _dice.All(d => d.Time >= RollSeconds);

    public override void _Ready()
    {
        Layer = 7;
        Visible = false;
        var frame = new MarginContainer { MouseFilter = Control.MouseFilterEnum.Stop };
        frame.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        AddChild(frame);
        _window = new PanelContainer { ThemeTypeVariation = "SystemWindow", CustomMinimumSize = new Vector2(760, 0), SizeFlagsHorizontal = Control.SizeFlags.ShrinkCenter, SizeFlagsVertical = Control.SizeFlags.ShrinkCenter };
        frame.AddChild(_window);
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 10);
        _window.AddChild(box);
        _title = new MenuBanner("banner_choice", string.Empty, 84f, 0.55f);
        box.AddChild(_title);
        _text = new Label { ThemeTypeVariation = "NoticeLabel", HorizontalAlignment = HorizontalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.WordSmart };
        box.AddChild(_text);
        box.AddChild(BuildTable());
        _score = new Label { ThemeTypeVariation = "NoticeLabel", HorizontalAlignment = HorizontalAlignment.Center, AutowrapMode = TextServer.AutowrapMode.WordSmart, CustomMinimumSize = new Vector2(0, 64), VerticalAlignment = VerticalAlignment.Center };
        box.AddChild(_score);
        _buttons = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        _buttons.AddThemeConstantOverride("separation", 12);
        box.AddChild(_buttons);
        WindowDressing.Dress(_window);
        AddChild(new MenuFocus(_window));
    }

    private Control BuildTable()
    {
        var holder = new SubViewportContainer { Stretch = true, CustomMinimumSize = new Vector2(0, 230), MouseFilter = Control.MouseFilterEnum.Ignore };
        var viewport = new SubViewport { OwnWorld3D = true, TransparentBg = true, Msaa3D = Viewport.Msaa.Msaa4X, RenderTargetUpdateMode = SubViewport.UpdateMode.WhenVisible };
        holder.AddChild(viewport);
        viewport.AddChild(new WorldEnvironment
        {
            Environment = new Godot.Environment
            {
                BackgroundMode = Godot.Environment.BGMode.Color,
                BackgroundColor = Colors.Transparent,
                AmbientLightSource = Godot.Environment.AmbientSource.Color,
                AmbientLightColor = new Color(0.45f, 0.55f, 0.8f),
                AmbientLightEnergy = 0.7f,
                TonemapMode = Godot.Environment.ToneMapper.Agx,
            },
        });
        viewport.AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-58f, 38f, 0f), LightEnergy = 1.9f, LightColor = new Color(1f, 0.88f, 0.72f), ShadowEnabled = true });
        viewport.AddChild(new DirectionalLight3D { RotationDegrees = new Vector3(-25f, -150f, 0f), LightEnergy = 1.4f, LightColor = new Color(0.25f, 0.66f, 1f) });
        // Un plateau de feutre, bordé de bois.
        void Slab(Vector3 size, Vector3 at, Color color) => viewport.AddChild(new MeshInstance3D { Mesh = new BoxMesh { Size = size }, Position = at, MaterialOverride = new StandardMaterial3D { AlbedoColor = color, Roughness = 0.95f } });
        var wood = new Color(0.20f, 0.12f, 0.07f);
        Slab(new Vector3(11.4f, 0.2f, 4.6f), new Vector3(0f, -0.1f, 0f), new Color(0.03f, 0.07f, 0.15f));
        Slab(new Vector3(11.9f, 0.5f, 0.25f), new Vector3(0f, 0.05f, 2.42f), wood);
        Slab(new Vector3(11.9f, 0.5f, 0.25f), new Vector3(0f, 0.05f, -2.42f), wood);
        Slab(new Vector3(0.25f, 0.5f, 5.09f), new Vector3(-5.82f, 0.05f, 0f), wood);
        Slab(new Vector3(0.25f, 0.5f, 5.09f), new Vector3(5.82f, 0.05f, 0f), wood);
        viewport.AddChild(_table = new Node3D());
        var camera = new Camera3D { Fov = 21f, Position = new Vector3(0f, 11.5f, 6.2f) };
        viewport.AddChild(camera);
        camera.LookAtFromPosition(camera.Position, new Vector3(0f, 0f, 0.15f));
        return holder;
    }

    // ───────────────────────────── Un lancer ─────────────────────────────

    /// <summary>Propose un lancer : le joueur voit ses chances, puis se décide.</summary>
    /// <param name="title">Où, ou quoi.</param>
    /// <param name="story">La situation.</param>
    /// <param name="check">Le score à battre et ce qui pèse.</param>
    /// <param name="roll">Lance vraiment les dés (et enregistre le résultat).</param>
    /// <param name="verdict">Ce qui s'ensuit, en toutes lettres.</param>
    /// <param name="done">Fenêtre fermée, après le lancer.</param>
    /// <param name="art">Illustration du bandeau.</param>
    public void Check(string title, string story, DiceCheck check, Func<DiceRoll> roll, Func<DiceRoll, string> verdict, Action<DiceRoll> done, string art = "banner_choice")
    {
        Show(title, story, art);
        string bonuses = string.Join("   ·   ", check.Bonuses.Select(b => $"{b.Reason} {b.Value:+0;−0}"));
        Say($"DEUX DÉS, {check.Target} OU PLUS   ·   {check.Chance} % DE CHANCES" + (bonuses.Length > 0 ? $"\n{bonuses}" : string.Empty), Inks.Text);
        Buttons(("LANCER LES DÉS", () =>
        {
            DiceRoll result = roll();
            Throw(result.First, rival: false);
            Throw(result.Second, rival: false);
            Buttons();
            Later(RollSeconds + 0.25f, () =>
            {
                string sum = $"{result.First} + {result.Second}" + (result.Bonus != 0 ? $" {result.Bonus:+ 0;− 0}" : string.Empty) + $" = {result.Total}";
                string why = (result.First, result.Second) switch { (1, 1) => "   ·   DOUBLE UN", (6, 6) => "   ·   DOUBLE SIX", _ => string.Empty };
                Say($"{sum}{why}   ·   {(result.Success ? "RÉUSSI" : "RATÉ")}\n{verdict(result)}", result.Success ? Inks.Good : Inks.Ember);
                Game.Instance.Audio.PlayUi(result.Success ? UiSound.Confirm : UiSound.Error);
                Buttons(("CONTINUER", () =>
                {
                    Close();
                    done(result);
                }));
            });
        }), ("RENONCER", Close));
    }

    // ───────────────────────────── Le Treize ─────────────────────────────

    /// <summary>Une partie de Treize.</summary>
    /// <param name="game">La partie, premiers dés déjà lancés.</param>
    /// <param name="stake">Mise.</param>
    /// <param name="settled">Partie finie : on règle les comptes ; renvoie ce que dit l'adversaire.</param>
    /// <param name="canReplay">Encore une partie aujourd'hui, et de quoi miser ?</param>
    /// <param name="again">Rejouer, si c'est encore possible.</param>
    public void Thirteen(ThirteenGame game, int stake, Func<string> settled, Func<bool> canReplay, Action again)
    {
        Show("LE TREIZE", $"Le plus près de {ThirteenGame.Goal} sans le dépasser. L'autre joue après toi, et s'arrête à {ThirteenGame.RivalStops}. Mise : {Coins.Text(stake)}.", "banner_village");
        foreach (int die in game.Hero)
        {
            Throw(die, rival: false);
        }

        Later(RollSeconds, () => Ask(game, settled, canReplay, again));
        Buttons();
        Say(string.Empty, Inks.Text);
    }

    private void Ask(ThirteenGame game, Func<string> settled, Func<bool> canReplay, Action again)
    {
        if (game.Outcome != ThirteenOutcome.Playing)
        {
            Reveal(game, settled, canReplay, again);
            return;
        }

        Say($"TU AS {game.HeroTotal}", Inks.Gold);
        Buttons(("ENCORE UN DÉ", () =>
        {
            Throw(game.Throw(), rival: false);
            Buttons();
            Later(RollSeconds, () => Ask(game, settled, canReplay, again));
        }), ("JE M'ARRÊTE LÀ", () =>
        {
            game.Stop();
            Reveal(game, settled, canReplay, again);
        }));
    }

    /// <summary>L'autre lance ses dés un à un, puis on compte.</summary>
    private void Reveal(ThirteenGame game, Func<string> settled, Func<bool> canReplay, Action again)
    {
        Buttons();
        string word = settled();
        for (int i = 0; i < game.Rival.Count; i++)
        {
            int die = game.Rival[i];
            int total = game.Rival.Take(i + 1).Sum();
            Later(0.15f + (i * 0.6f), () =>
            {
                Throw(die, rival: true);
                Say($"TU AS {game.HeroTotal}   ·   IL A {total}", Inks.Gold);
            });
        }

        Later((game.Rival.Count * 0.6f) + (game.Rival.Count > 0 ? RollSeconds : 0f), () =>
        {
            string score = game.HeroTotal > ThirteenGame.Goal ? $"{game.HeroTotal} : TROP HAUT" : $"TU AS {game.HeroTotal}   ·   IL A {game.RivalTotal}";
            bool won = game.Outcome == ThirteenOutcome.Won;
            Say($"{score}   ·   {(won ? "GAGNÉ" : game.Outcome == ThirteenOutcome.Even ? "ÉGALITÉ" : "PERDU")}\n{word}", won ? Inks.Good : game.Outcome == ThirteenOutcome.Even ? Inks.Text : Inks.Ember);
            Game.Instance.Audio.Play(won ? Sfx.Coins : Sfx.MugDown);
            var choices = new List<(string, Action)>();
            if (canReplay())
            {
                choices.Add(("REJOUER", again));
            }

            choices.Add(("SE LEVER", Close));
            Buttons(choices.ToArray());
        });
    }

    // ───────────────────────────── Fenêtre et dés ─────────────────────────────

    private void Show(string title, string story, string art)
    {
        _title.Title = title;
        _title.Show(art, 0.55f);
        _text.Text = story;
        foreach (Die die in _dice)
        {
            die.View.QueueFree();
        }

        _dice.Clear();
        Visible = true;
        Game.Instance.Audio.PlayUi(UiSound.Notice);
    }

    private void Close() => Visible = false;

    private void Say(string text, Color color)
    {
        _score.Text = text;
        _score.Tint(color);
    }

    private void Buttons(params (string Label, Action Pressed)[] choices)
    {
        foreach (Node child in _buttons.GetChildren())
        {
            child.QueueFree();
        }

        // La place reste prise, même sans bouton : la fenêtre ne saute pas pendant que les dés roulent.
        _buttons.CustomMinimumSize = new Vector2(0, 48);
        foreach ((string label, Action pressed) in choices)
        {
            var button = new Button { Text = label, CustomMinimumSize = new Vector2(230, 48) }.WithGlyph();
            button.FocusEntered += () => Game.Instance.Audio.PlayUi(UiSound.Hover);
            button.Pressed += pressed;
            _buttons.AddChild(button);
        }
    }

    /// <summary>Appuie sur un bouton par son texte (sondes).</summary>
    public bool Press(string label)
    {
        if (_buttons.GetChildren().OfType<Button>().FirstOrDefault(b => !b.IsQueuedForDeletion() && b.Text == label) is not { } button)
        {
            return false;
        }

        button.EmitSignal(BaseButton.SignalName.Pressed);
        return true;
    }

    private void Later(float seconds, Action action) => GetTree().CreateTimer(seconds).Timeout += () =>
    {
        if (Visible)
        {
            action();
        }
    };

    private void Throw(int value, bool rival)
    {
        var view = _model.Instantiate<Node3D>();
        view.Scale = Vector3.One * DieSize;
        _table.AddChild(view);
        // On amène la bonne face en haut, puis on tourne le dé au hasard sur la table.
        Vector3 face = UpFaces[value];
        Quaternion up = face.Dot(Vector3.Up) < -0.99f ? new Quaternion(Vector3.Right, Mathf.Pi) : face.Dot(Vector3.Up) > 0.99f ? Quaternion.Identity : new Quaternion(face, Vector3.Up);
        _dice.Add(new Die
        {
            View = view,
            Value = value,
            Rival = rival,
            Rest = (new Quaternion(Vector3.Up, _random.RandfRange(-0.5f, 0.5f)) * up).Normalized(),
            Axis = new Vector3(_random.RandfRange(-0.4f, 0.4f), _random.RandfRange(-0.3f, 0.3f), rival ? -1f : 1f).Normalized(),
            From = new Vector3(rival ? -7f : 7f, 2.2f, _random.RandfRange(-0.6f, 0.6f)),
        });
        // Les dés d'un joueur se rangent côte à côte ; à deux, chacun a sa rangée.
        foreach (bool side in new[] { false, true })
        {
            List<Die> row = _dice.Where(d => d.Rival == side).ToList();
            bool shared = _dice.Any(d => d.Rival);
            for (int i = 0; i < row.Count; i++)
            {
                row[i].Spot = new Vector3((i - ((row.Count - 1) * 0.5f)) * 1.7f, DieSize, !shared ? 0f : side ? -1.0f : 1.0f);
            }
        }

        Game.Instance.Audio.Play(Sfx.DiceThrow, 0f, _random.RandfRange(0.94f, 1.06f));
    }

    public override void _Process(double delta)
    {
        if (!Visible)
        {
            return;
        }

        foreach (Die die in _dice)
        {
            die.Time += (float)delta;
            float t = Mathf.Clamp(die.Time / RollSeconds, 0f, 1f);
            float glide = 1f - Mathf.Pow(1f - t, 2.2f);
            // Trois rebonds de plus en plus bas, et le dé finit de tourner en touchant le feutre.
            float bounce = Mathf.Abs(Mathf.Cos(t * Mathf.Pi * 2.5f)) * Mathf.Pow(1f - t, 1.6f) * 2.2f;
            if (die.Time < RollSeconds)
            {
                die.View.Position = die.From.Lerp(die.Spot, glide) with { Y = die.Spot.Y + bounce };
                die.View.Quaternion = new Quaternion(die.Axis, (1f - glide) * Mathf.Pi * 5f) * die.Rest;
            }
            else
            {
                die.View.Position = die.View.Position.Lerp(die.Spot, 1f - Mathf.Exp(-12f * (float)delta));
                die.View.Quaternion = die.Rest;
            }

            die.View.Scale = Vector3.One * DieSize;
        }
    }

    /// <summary>La valeur que chaque dé montre vraiment, face tournée vers le haut (sondes).</summary>
    public IReadOnlyList<(int Wanted, int Shown)> Faces()
        => _dice.Select(d => (d.Value, UpFaces.OrderByDescending(f => (d.View.Quaternion * f.Value).Dot(Vector3.Up)).First().Key)).ToList();
}
