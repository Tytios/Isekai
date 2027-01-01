using System.Collections.Generic;
using System.Linq;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.UI;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Common;

namespace Isekai.Presentation.World;

/// <summary>
/// Le terrain d'essai de Hilda (demande de l'auteur du 26/12/2026) : un vieux parchemin y rejoue les bêtes que le héros
/// a déjà croisées. On choisit l'arme, l'adversaire et le nombre ; rien ne s'use, rien ne se gagne, rien ne se perd.
/// </summary>
public partial class WorldController
{
    /// <summary>Vagues d'une série : au bout, on a tenu.</summary>
    private const int SeriesWaves = 10;
    private const int FoesPerPage = 7;
    private const int MostFoes = 4;

    private WeaponResource? _practiceWeapon;
    private MonsterResource? _practiceFoe;
    private int _practiceCount = 1;
    private bool _practiceSeries;

    /// <summary>La plus longue série tenue, sauvegardée avec le personnage.</summary>
    private int _practiceRecord;

    /// <summary>Le parchemin ne montre que ce que le héros a déjà croisé ; les maîtres de donjon ne se laissent pas copier.</summary>
    private List<MonsterResource> PracticeFoes()
        => Species.Where(s => s.Visual is not null && !s.IsBoss && s != Catalog.TrainingDummy && _bestiary.Met(s.Id)).OrderBy(s => s.Level).ThenBy(s => s.Name).ToList();

    private void OpenPractice(string? word = null)
    {
        List<MonsterResource> known = PracticeFoes();
        _practiceFoe = known.Contains(_practiceFoe!) ? _practiceFoe : known.FirstOrDefault();
        string text = word ?? (known.Count == 0
            ? "« Ce parchemin rejoue les bêtes que tu as croisées. Pour l'instant, il est vide. Sors un peu, et reviens. »"
            : IsOtherHilda ? "« Ce vieux parchemin rejoue les bêtes que tu as croisées. Tu vas être formidable. Tu l’es déjà. »"
            : "« Ce vieux parchemin rejoue les bêtes que tu as croisées. Elles cognent comme les vraies, mais tu te relèves sans un bleu. »");
        _choiceMenu.Open($"{InstructorName} · terrain d'essai", text, PracticeLines, "banner_training", aside: true);
    }

    private List<MenuChoice> PracticeLines()
    {
        var lines = new List<MenuChoice>();
        if (_practiceFoe is { } foe)
        {
            lines.Add(new($"ARME : {(_practiceWeapon?.Name ?? "LES MIENNES").ToUpperInvariant()}", () => Turn(OpenPracticeWeapons), true, "Une arme du râtelier s'essaie avec la tienne dans le dos."));
            lines.Add(new($"CONTRE : {foe.Name.ToUpperInvariant()} (NIV. {foe.Level})", () => Turn(() => OpenPracticeFoes(0))));
            lines.Add(new($"COMBIEN : {_practiceCount}", () =>
            {
                _practiceCount = (_practiceCount % MostFoes) + 1;
                return _practiceCount == MostFoes ? "« Quatre. Je vais chercher une chaise. »" : "« Bien. Autre chose ? »";
            }));
            lines.Add(new("COMMENCER", () => Turn(() => BeginPractice(Enumerable.Range(0, _practiceCount).Select(_ => Extra(foe, _heroCell)).ToList(), new FightPlan()))));
            lines.Add(new("LES VAGUES", () => Turn(BeginSeries), true, $"{(_practiceRecord > 0 ? $"Record : {_practiceRecord}. " : string.Empty)}Des groupes de plus en plus durs, tirés de ce que tu connais. Une courte pause entre deux."));
        }

        return lines;
    }

    /// <summary>Un choix qui ouvre autre chose : la fenêtre ne doit rien afficher de plus.</summary>
    private static string? Turn(System.Action next)
    {
        next();
        return null;
    }

    private void OpenPracticeWeapons()
    {
        var lines = new List<MenuChoice> { new("LES MIENNES", () => Turn(() => PickWeapon(null))) };
        lines.AddRange(Catalog.TrialWeapons.Select(w => new MenuChoice(w.Name.ToUpperInvariant(), () => Turn(() => PickWeapon(w)), true, w.Description)));
        _choiceMenu.Open($"{InstructorName} · terrain d'essai", "« Tes armes, ou celles du râtelier ? »", () => lines, "banner_training", aside: true);

        void PickWeapon(WeaponResource? weapon)
        {
            _practiceWeapon = weapon;
            OpenPractice(weapon is null ? "« Les tiennes, donc. Tu les connais, elles te connaissent. »" : $"« {weapon.Name}. {weapon.Description} »");
        }
    }

    private void OpenPracticeFoes(int page)
    {
        List<MonsterResource> known = PracticeFoes();
        List<MenuChoice> lines = known.Skip(page * FoesPerPage).Take(FoesPerPage).Select(s => new MenuChoice($"{s.Name.ToUpperInvariant()} (NIV. {s.Level})", () => Turn(() =>
        {
            _practiceFoe = s;
            OpenPractice(s.Level > _progress.Level + 2 ? "« Celui-là ? Je t'aurai prévenu. »" : "« Bien. Combien ? »");
        }))).ToList();
        int pages = (known.Count + FoesPerPage - 1) / FoesPerPage;
        if (pages > 1)
        {
            lines.Add(new MenuChoice($"D'AUTRES ({page + 1} / {pages})", () => Turn(() => OpenPracticeFoes((page + 1) % pages))));
        }

        _choiceMenu.Open($"{InstructorName} · terrain d'essai", "« Contre quoi ? »", () => lines, "banner_training", aside: true);
    }

    /// <summary>Dix vagues prises dans les espèces connues, de plus en plus lourdes.</summary>
    private void BeginSeries()
    {
        List<MonsterResource> known = PracticeFoes();
        var dice = new SeededRandom(Seed ^ (int)(_time * 1000));
        var waves = Enumerable.Range(1, SeriesWaves).Select(wave =>
        {
            int left = System.Math.Max(2, (int)(_progress.Level * (0.45f + (0.2f * wave))));
            var foes = new List<WorldMonster>();
            while (foes.Count < 3 && known.Where(s => s.Level <= left).ToList() is { Count: > 0 } fits)
            {
                MonsterResource next = fits[dice.Next(0, fits.Count)];
                foes.Add(Extra(next, _heroCell));
                left -= next.Level;
            }

            if (foes.Count == 0)
            {
                foes.Add(Extra(known[0], _heroCell));
            }

            // Ce qui reste endurcit la première bête : même qui ne connaît que des gobelins finit par peiner.
            foes[0].LevelBonus = System.Math.Clamp(left / 2, 0, 8);
            foes[0].Hp = foes[0].MaxHp;
            return foes;
        }).ToList();
        _practiceSeries = true;
        BeginPractice(waves[0], new FightPlan { Goal = new FightGoal(FightGoalKind.Waves), Waves = waves.Skip(1).ToList() });
    }

    private void BeginPractice(List<WorldMonster> foes, FightPlan plan)
    {
        _ownLoadout = _loadout;
        if (_practiceWeapon is { } lent)
        {
            // L'arme du râtelier en main, la sienne dans le dos : de quoi essayer aussi le changement d'arme.
            string? own = _loadout.MainHand?.Id;
            _trialWeapon = lent;
            _loadout = NewLoadout(new[] { lent.Id, own }.OfType<string>().Distinct(), lent.Id, null);
            if (own is not null && own != lent.Id)
            {
                _loadout.PutOnBack(own);
            }
        }

        foes.ForEach(f => f.View.Visible = true);
        ShowHeldItems();
        _trialPlan = plan;
        if (TryEngage(heroHasInitiative: true, foes[0], training: true, foes: foes))
        {
            return;
        }

        _trialPlan = null;
        _practiceSeries = false;
        ReturnTrialWeapon();
        ShowHeldItems();
        foes.Concat(plan.Waves.SelectMany(w => w)).ToList().ForEach(f => f.View.QueueFree());
    }

    /// <summary>La leçon des deux armes : un mannequin, un arc prêté, l'épée dans le dos, et quelque chose ramassé par terre.</summary>
    private void BeginSwapLesson()
    {
        if (Catalog.TrainingDummy is not { } dummy)
        {
            return;
        }

        WeaponResource? before = _practiceWeapon;
        _practiceWeapon = Catalog.TrialWeapons.LastOrDefault(w => w.Id != _loadout.MainHand?.Id && w.Family != Held.FirstOrDefault()?.Family);
        BeginPractice(new List<WorldMonster> { Extra(dummy, _heroCell) }, new FightPlan());
        _practiceWeapon = before;
        if (_combat is not null)
        {
            _objective.Text = $"Sors l'arme de ton dos [{InputActions.KeyOf(InputActions.SwapWeapon)}], puis frappe";
            _objective.Visible = true;
        }
    }

    /// <summary>De retour devant Hilda, qui a compté.</summary>
    private void EndPractice(CombatSession session)
    {
        _trialPlan = null;
        // Les fenêtres s'ouvrent une image plus tard : le monde vient à peine de revenir.
        if (!_practiceSeries)
        {
            Godot.Callable.From(() => OpenPractice(session.Outcome == CombatOutcome.Victory ? "« Propre. On recommence ? »" : "« Tu tiens debout ? Alors tu n'as rien appris de grave. Encore ? »")).CallDeferred();
            return;
        }

        _practiceSeries = false;
        int held = session.Outcome == CombatOutcome.Victory ? SeriesWaves : session.WavesSeen - 1;
        bool best = held > _practiceRecord;
        _practiceRecord = System.Math.Max(held, _practiceRecord);
        Log.Info(LogCategory, $"Terrain d'essai : {held} vague(s) tenue(s), record {_practiceRecord}.");
        SaveNow();
        string count = held switch { 0 => "Même pas une vague", 1 => "Une vague", SeriesWaves => "Dix. Toutes", _ => $"{held} vagues" };
        Godot.Callable.From(() => OpenPractice(best ? $"« {count}. Tu n'avais jamais fait mieux. Ne le répète pas, mais je suis fière. »" : $"« {count}. Ton record tient toujours : {_practiceRecord}. »")).CallDeferred();
    }
}
