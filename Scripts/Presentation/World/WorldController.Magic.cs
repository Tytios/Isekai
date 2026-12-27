using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.UI;
using Isekai.Simulation.Cards;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Saves;
using Isekai.Simulation.Town;
using Isekai.Simulation.World;

namespace Isekai.Presentation.World;

/// <summary>
/// La magie du héros, et ce qu'il sait des monstres. Le monde croit la magie innée ; un fragment de sort,
/// tombé d'un monstre faible, éveille chez lui un noyau d'un point de mana (<see cref="MagicPath"/>). Il
/// l'élargit en méditant, gagne une expérience de magie à part, et un maître finit par lui ouvrir sa porte.
/// </summary>
public partial class WorldController
{
    /// <summary>Distance (en dalles) à laquelle un monstre hostile empêche de fermer les yeux.</summary>
    private const int MeditationThreatRange = 2;

    private MagicPath _magic = null!;
    private Bestiary _bestiary = new();
    private MeditationMenu _meditationMenu = null!;
    private BestiaryMenu _bestiaryMenu = null!;

    /// <summary>Réglages de la magie, fragments et sorts du maître.</summary>
    [Export]
    public MagicRulesResource Magic { get; set; } = null!;

    MagicPath IVillageHost.Magic => _magic;

    MagicRulesResource IVillageHost.MagicRules => Magic;

    IReadOnlyList<(SpellLessonResource Lesson, bool Learned)> IVillageHost.SpellLessons
        => Magic.Lessons.Where(l => l.Card is not null).Select(l => (l, Knows(l.Card!))).ToList();

    private int Today => DayClock.Day(PlaySeconds);

    private void SetUpMagic()
    {
        _magic = new MagicPath(Magic.ToRules());
        foreach (CardResource card in Magic.Fragments.Concat(Magic.Lessons.Select(l => l.Card).OfType<CardResource>()).SelectMany(c => c.WithEvolutions()))
        {
            _cardsById[card.Id] = card;
        }

        _meditationMenu = new MeditationMenu { Name = "MeditationMenu" };
        AddChild(_meditationMenu);
        _meditationMenu.Finished += result =>
        {
            Log.Info(LogCategory, $"Méditation : noyau +{result.Progress}, mana {_magic.Mana} / {_magic.MaxMana}, magie niveau {_magic.Level}.");
            SaveNow();
        };
        _meditationMenu.Closed += () =>
        {
            RefreshExplorationHud();
            SaveNow();
        };
        SetUpSkills();
        _bestiaryMenu = new BestiaryMenu { Name = "BestiaryMenu" };
        AddChild(_bestiaryMenu);
    }

    private void LoadMagic(SaveGame save)
    {
        _magic = new MagicPath(Magic.ToRules(), save.Hero.Magic);
        _bestiary = new Bestiary(save.World.Bestiary);
        if (!_magic.Awakened && _progress.Collection.Any(IsSpell))
        {
            // Avant la voie du noyau, un bâton suffisait pour connaître des sorts : on ne les reprend pas.
            _magic.Awaken();
        }
    }

    private bool IsSpell(string cardId) => _cardsById.TryGetValue(cardId, out CardResource? card) && card.IsMagic;

    /// <summary>Le héros connaît cette carte, ou l'une de ses évolutions.</summary>
    private bool Knows(CardResource card) => card.WithEvolutions().Any(c => _progress.Collection.Contains(c.Id));

    private void OpenMeditation()
    {
        StopWalking();
        _meditationMenu.Open(_magic, () => Today, () => Indoors || InHamlet || !_monsters.Any(m => m.Cell.DistanceTo(_heroCell) <= MeditationThreatRange && TemperOf(m) == Temperament.Aggressive)
            ? null
            : "Quelque chose rôde tout près. Ce n'est pas le moment de fermer les yeux.");
    }

    private void OpenBestiary()
    {
        StopWalking();
        _bestiaryMenu.Open(CollectionFacts());
    }

    /// <summary>Un sort appris chez le maître ; <c>null</c> s'il refuse.</summary>
    string? IVillageHost.LearnSpell(string cardId)
    {
        if (Magic.Lessons.FirstOrDefault(l => l.Card?.Id == cardId) is not { Card: { } card } lesson
            || Knows(card) || !_magic.WorthyOfMaster || _magic.Level < lesson.MinLevel || !_purse.TrySpend(lesson.Price))
        {
            return null;
        }

        _progress.TryAddToCollection(card.Id);
        Log.Info(LogCategory, $"Sort appris : {card.Id}.");
        SaveNow();
        return $"{card.Name} appris. « Ne me remerciez pas : je n'ai rien vu. » Place la carte dans ton deck au feu de camp.";
    }

    /// <summary>
    /// Après une victoire : un monstre faible portait-il un fragment de sort ? Très rare ; c'est la seule
    /// façon d'éveiller son noyau.
    /// </summary>
    private IEnumerable<string> SearchFragments(CombatSession session, Combatant hero)
    {
        foreach (Combatant monster in session.Combatants.Where(c => c.Team != hero.Team && !c.IsAlive))
        {
            if (Species.FirstOrDefault(m => m.Id == monster.DefinitionId) is not { } species || species.Level > Magic.FragmentMonsterLevel)
            {
                continue;
            }

            bool found = _dropChanceOverride is { } chance ? !_magic.Awakened && _random.Next(0, 10_000) < chance * 10_000 : _magic.SearchFragment(_random);
            if (found && Magic.Fragments.Count > 0)
            {
                CardResource spell = Magic.Fragments[_random.Next(0, Magic.Fragments.Count)];
                _magic.Awaken();
                _progress.TryAddToCollection(spell.Id);
                Log.Info(LogCategory, $"Fragment de sort trouvé : {spell.Id}. Le noyau s'éveille.");
                yield return $"[ SYSTÈME ]  UN FRAGMENT DE SORT SE CONSUME DANS TA MAIN.\nQuelque chose s'ouvre en toi. Ils disaient tous que c'était impossible.\nNOYAU DE MANA ÉVEILLÉ : 1 point. Carte acquise : {spell.Name.ToUpperInvariant()}.\n{InputActions.KeyOf(InputActions.Meditate)} : méditer pour élargir ton noyau.\n";
            }
        }
    }

    /// <summary>Les sorts lancés font grandir la magie, à part du niveau de personnage.</summary>
    private IEnumerable<string> GrowMagic(int manaLeft, int casts)
    {
        if (!_magic.Awakened)
        {
            yield break;
        }

        int gained = _magic.AfterCombat(manaLeft, casts);
        if (casts > 0)
        {
            yield return $"MAGIE +{casts * _magic.Rules.XpPerCast} XP  ·  MANA {_magic.Mana} / {_magic.MaxMana}";
        }

        if (gained > 0)
        {
            yield return $"MAGIE DE NIVEAU {_magic.Level}." + (_magic.Level >= _magic.Rules.MasterLevel && _magic.Level - gained < _magic.Rules.MasterLevel ? $" {Magic.MasterName} pourrait accepter de te recevoir : va lui parler, à la Croisée." : string.Empty);
        }
    }

    /// <summary>Puissance des sorts : ce que le héros tient, et sa propre magie.</summary>
    private int HeroSpellPower => Held.Sum(w => w.SpellPower) + _magic.Power;

    /// <summary>Un combat commence : les espèces entrent au bestiaire.</summary>
    private void MeetSpecies(IEnumerable<WorldMonster> fighters)
    {
        foreach (string id in fighters.Select(m => m.Data.Id).Distinct())
        {
            _bestiary.Meet(id);
        }
    }

    /// <summary>« --awaken[=mana] », « --meditate », « --bestiary[=full] » : essais et captures.</summary>
    private void ApplyMagicOptions(string[] args)
    {
        if (args.FirstOrDefault(a => a == "--awaken" || a.StartsWith("--awaken=", System.StringComparison.Ordinal)) is { } awaken)
        {
            int mana = int.TryParse(awaken.Split('=').ElementAtOrDefault(1), out int wanted) ? wanted : 1;
            _magic = new MagicPath(Magic.ToRules(), new MagicSave(mana, mana, 40, mana * 40, -1, 0, 0));
            foreach (CardResource spell in Magic.Fragments)
            {
                _progress.TryAddToCollection(spell.Id);
            }

            RefreshExplorationHud();
        }

        if (args.Contains("--meditate"))
        {
            _meditationMenu.Demo = true;
            Callable.From(OpenMeditation).CallDeferred();
        }

        if (args.FirstOrDefault(a => a.StartsWith("--bestiary", System.StringComparison.Ordinal)) is { } book)
        {
            if (book.EndsWith("=full", System.StringComparison.Ordinal))
            {
                foreach (MonsterResource monster in Species)
                {
                    for (int i = 0; i < Bestiary.KillsToKnow; i++)
                    {
                        _bestiary.RecordKill(monster.Id);
                    }
                }
            }

            // « --bestiary=fish », « --bestiary=finds » : ces pages, à demi remplies.
            if (book.EndsWith("=fish", System.StringComparison.Ordinal) || book.EndsWith("=finds", System.StringComparison.Ordinal))
            {
                Catalog.Fish.Take(8).ToList().ForEach(f => _fishLog.Best[f.Item.Id] = (f.MinSize + f.MaxSize) / 2);
                Catalog.Gathering.Take(9).ToList().ForEach(g => _collection.Found[g.ItemId] = 4 + g.Rarity);
                _bestiaryMenu.Page = book.EndsWith("fish", System.StringComparison.Ordinal) ? CollectionKind.Fish : CollectionKind.Finds;
            }

            Callable.From(OpenBestiary).CallDeferred();
        }
    }
}
