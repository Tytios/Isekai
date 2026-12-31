using System;
using System.Collections.Generic;
using Godot;
using Isekai.Core;
using Isekai.Simulation.Saves;

namespace Isekai.Presentation.UI;

/// <summary>
/// Les trois emplacements de sauvegarde : reprendre, commencer, renommer ou effacer une partie.
/// S'ouvre par-dessus le menu principal.
/// </summary>
public partial class SaveSlotsPanel : ColorRect
{
    private VBoxContainer _rows = null!;
    private int? _toDelete;

    /// <summary>On choisit le personnage qu'on emmène chez cet ami.</summary>
    public Visit? Visit { get; init; }

    /// <summary>La fenêtre se ferme sans lancer de partie.</summary>
    public event Action? Closed;

    /// <summary>Une partie est prête : le menu peut passer à l'exploration.</summary>
    public event Action? GameChosen;

    public override void _Ready()
    {
        Color = new Color(0.01f, 0.02f, 0.05f, 0.94f);
        // Déjà dans l'arbre : sans remettre aussi les marges à zéro, la fenêtre garderait sa taille nulle.
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        var center = new CenterContainer();
        center.SetAnchorsPreset(LayoutPreset.FullRect);
        AddChild(center);
        var window = new PanelContainer { ThemeTypeVariation = "SystemWindow", CustomMinimumSize = new Vector2(860, 0) };
        center.AddChild(window);
        var box = new VBoxContainer();
        box.AddThemeConstantOverride("separation", 12);
        window.AddChild(box);
        box.AddChild(new MenuBanner("menu_background", Visit is null ? "PARTIES" : "AVEC QUEL PERSONNAGE ?", 110f, 0.5f));
        _rows = new VBoxContainer();
        _rows.AddThemeConstantOverride("separation", 10);
        box.AddChild(_rows);
        box.AddChild(new Label
        {
            Text = Visit is { } visit ? $"{visit.Who} t'attend. Tu emmènes le personnage de la partie choisie ; le monde de cette partie attendra ton retour." : $"Sauvegarde automatique toutes les {SaveService.AutoSaveSeconds / 60:0} minutes, après chaque combat et en quittant.",
            ThemeTypeVariation = "MutedLabel",
            HorizontalAlignment = HorizontalAlignment.Center,
        });
        Button back = MakeButton("RETOUR", 220, Close);
        back.SizeFlagsHorizontal = SizeFlags.ShrinkCenter;
        box.AddChild(back);
        WindowDressing.Dress(window);
        AddChild(new MenuFocus(window));
        Refresh();
    }

    public void Close()
    {
        Game.Instance.Audio.PlayUi(UiSound.Cancel);
        QueueFree();
        Closed?.Invoke();
    }

    private void Refresh()
    {
        foreach (Node row in _rows.GetChildren())
        {
            row.QueueFree();
        }

        IReadOnlyList<SaveSummary?> slots = Game.Instance.Saves.Slots();
        for (int i = 0; i < slots.Count; i++)
        {
            _rows.AddChild(BuildRow(i, slots[i]));
        }
    }

    private PanelContainer BuildRow(int slot, SaveSummary? save)
    {
        var panel = new PanelContainer { ThemeTypeVariation = "Row" };
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 12);
        panel.AddChild(row);

        var texts = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        row.AddChild(texts);
        var name = new LineEdit
        {
            Text = save?.Name ?? string.Empty,
            PlaceholderText = SaveSlots.DefaultName(slot),
            MaxLength = SaveSlots.MaxNameLength,
            TooltipText = "Clique pour changer le nom, puis Entrée.",
        };
        texts.AddChild(name);
        texts.AddChild(new Label
        {
            Text = save is null
                ? "Emplacement libre"
                : $"Niveau {save.Level}   ·   {save.PlayTimeText} de jeu   ·   {save.SavedAtUtc.ToLocalTime():dd/MM/yyyy à HH:mm}",
            ThemeTypeVariation = "MutedLabel",
        });

        if (save is null)
        {
            void Start()
            {
                Game.Instance.Saves.StartNewGame(slot, name.Text);
                Choose();
            }

            name.TextSubmitted += _ => Start();
            row.AddChild(MakeButton(Visit is null ? "NOUVELLE PARTIE" : "NOUVEAU PERSONNAGE", 240, Start));
            return panel;
        }

        // Le nom est gardé dès qu'on valide ou qu'on quitte le champ : pas de bouton à chercher.
        void Keep()
        {
            string wanted = SaveSlots.CleanName(name.Text, slot);
            if (wanted != save.Name)
            {
                Game.Instance.Saves.Rename(slot, wanted);
                save = save with { Name = wanted };
            }

            name.Text = wanted;
        }

        name.FocusExited += Keep;
        name.TextSubmitted += _ =>
        {
            Keep();
            Game.Instance.Audio.PlayUi(UiSound.Confirm);
        };
        if (_toDelete == slot)
        {
            row.AddChild(MakeButton("EFFACER POUR DE BON", 210, () =>
            {
                Game.Instance.Saves.Delete(slot);
                _toDelete = null;
                Game.Instance.Audio.PlayUi(UiSound.Cancel);
                Callable.From(Refresh).CallDeferred();
            }));
            row.AddChild(MakeButton("GARDER", 120, () => AskDelete(null)));
        }
        else
        {
            row.AddChild(MakeButton(Visit is null ? "CONTINUER" : "EMMENER", 180, () =>
            {
                Keep();
                if (Game.Instance.Saves.ContinueGame(slot))
                {
                    Choose();
                }
                else
                {
                    Game.Instance.Audio.PlayUi(UiSound.Error);
                }
            }));
            row.AddChild(MakeButton("EFFACER", 120, () => AskDelete(slot)));
        }

        return panel;
    }

    private void AskDelete(int? slot)
    {
        _toDelete = slot;
        Game.Instance.Audio.PlayUi(UiSound.Click);
        Callable.From(Refresh).CallDeferred();
    }

    private void Choose()
    {
        Game.Instance.Audio.PlayUi(UiSound.Confirm);
        GameChosen?.Invoke();
    }

    private static Button MakeButton(string text, float width, Action pressed)
    {
        var button = new Button { Text = text, CustomMinimumSize = new Vector2(width, 46), SizeFlagsVertical = SizeFlags.ShrinkCenter }.WithGlyph();
        button.MouseEntered += () => Game.Instance.Audio.PlayUi(UiSound.Hover);
        button.Pressed += pressed;
        return button;
    }
}
