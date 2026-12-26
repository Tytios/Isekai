using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.UI;
using Isekai.Simulation.Journal;
using Isekai.Simulation.Town;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Saves;

namespace Isekai.Presentation.World;

/// <summary>
/// Les premiers jours après la formation : chaque nouveauté du jeu est amenée par quelqu'un, quand on vient de s'en servir
/// ou juste avant. Une ligne sous le cadre du héros, un signe au-dessus de la personne, et rien d'autre.
/// </summary>
public partial class WorldController
{
    private const string HildaId = "hilda";

    private FirstDays _firstDays = new(System.Array.Empty<FirstDay>(), null);
    private Label3D? _firstDayMark;

    private FirstDayResource? FirstStep => IsGuest || !_tutorial.IsDone || _firstDays.Current is not { } day ? null : Catalog.FirstDays.FirstOrDefault(d => d.Id == day.Id);

    private void LoadFirstDays(HeroSave save) => _firstDays = new FirstDays(Days(), save.FirstDay, save.FirstDeeds);

    /// <summary>La formation vient de finir : les premiers jours commencent.</summary>
    private void BeginFirstDays()
    {
        _firstDays = new FirstDays(Days(), Catalog.FirstDays.FirstOrDefault()?.Id);
        Note(NoteKind.Step, "Formation finie");
        RefreshObjective();
    }

    private List<FirstDay> Days() => Catalog.FirstDays.Select(d => d.ToDay()).ToList();

    private void FirstTime(FirstDeed deed)
    {
        // Le terrain d'essai, une partie chez un ami ou la formation elle-même ne comptent pas.
        if (!IsGuest && _tutorial.IsDone && _firstDays.Record(deed))
        {
            Game.Instance.Audio.PlayUi(UiSound.Confirm);
            Note(NoteKind.Step, $"Premiers jours, fait : {FirstStep?.Id ?? deed.ToString()}");
            RefreshObjective();
        }
    }

    /// <summary>Ce qui se lit sur le héros lui-même : pas besoin de guetter l'instant.</summary>
    private void NoticeDeeds()
    {
        if (_progress.Skills.Count > 0)
        {
            FirstTime(FirstDeed.Skill);
        }

        if (_progress.Collection.Any(id => _cardsById.TryGetValue(id, out CardResource? card) && card.Path > 0))
        {
            FirstTime(FirstDeed.Evolve);
        }
    }

    /// <summary>La ligne d'objectif (vide : rien à rappeler).</summary>
    private string FirstDayText()
    {
        if (FirstStep is not { } day)
        {
            return string.Empty;
        }

        return (_firstDays.IsReady ? day.Errand : day.Goal)
            .Replace("{swap}", InputActions.KeyOf(InputActions.SwapWeapon))
            .Replace("{skills}", InputActions.KeyOf(InputActions.Skills))
            .Replace("{trades}", InputActions.KeyOf(InputActions.Trades));
    }

    /// <summary>Où aller le raconter, pour la boussole.</summary>
    private (HexCoord Cell, string Name)? FirstDayPlace()
        => FirstStep is { } day && _firstDays.IsReady
            ? day.Person == HildaId ? (HexCoord.Zero, InstructorName) : (VillageCell, VillagerData(day.Person)?.Name ?? string.Empty)
            : null;

    /// <summary>On raconte à la bonne personne ce qu'on vient de faire : elle répond, donne un petit quelque chose, et parle de la suite.</summary>
    private string? FirstDayTalk(string person)
    {
        if (FirstStep is not { } day || day.Person != person || _firstDays.Tell() is null)
        {
            return null;
        }

        Game.Instance.Audio.PlayUi(UiSound.Victory);
        if (day.Coins > 0)
        {
            _purse.Earn(day.Coins);
            _toasts.Show(null, $"+{Coins.Text(day.Coins)}", GainColor);
        }

        foreach (ItemResource item in day.Items)
        {
            _inventory.Add(item.Id, 1);
            _toasts.Show(item.Icon, item.Name, GainColor);
        }

        if (day.Weapon is { } weapon && !_loadout.Owned.Contains(weapon.Id))
        {
            GainWeapon(weapon);
            _toasts.Show(weapon.Icon, weapon.Name, GainColor);
        }

        Log.Info(LogCategory, $"Premiers jours : {day.Id} raconté à {person}.");
        Note(NoteKind.Step, $"Premiers jours, raconté : {day.Id}");
        RefreshObjective();
        RefreshExplorationHud();
        SaveNow();
        return $"« {day.Speech.Replace("{swap}", InputActions.KeyOf(InputActions.SwapWeapon)).Replace("{skills}", InputActions.KeyOf(InputActions.Skills)).Replace("{trades}", InputActions.KeyOf(InputActions.Trades))} »";
    }

    private MenuChoice GoAlone() => new("JE CONNAIS LE CHEMIN, MERCI", () =>
    {
        _firstDays.Skip();
        Note(NoteKind.Step, "Premiers jours refusés");
        RefreshObjective();
        SaveNow();
        return "« Voilà qui me fera des vacances. Tu sais où me trouver. »";
    }, true, "Plus d'étapes ni de rappels. Tout reste à découvrir par toi-même.");

    /// <summary>Le signe au-dessus de celui qui attend le récit.</summary>
    private void RefreshFirstDayMark()
    {
        if (IsInstanceValid(_firstDayMark))
        {
            _firstDayMark!.QueueFree();
        }

        _firstDayMark = null;
        if (FirstStep is not { } day || !_firstDays.IsReady || day.Person == HildaId || Villagers.FirstOrDefault(v => v.Data.Id == day.Person) is not { } villager)
        {
            return;
        }

        _firstDayMark = NoticeMark();
        villager.View.AddChild(_firstDayMark);
    }
}
