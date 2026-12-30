using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.Combat;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Cards;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Common;
using Isekai.Simulation.Feel;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Network;
using Isekai.Simulation.World;

namespace Isekai.Presentation.World;

/// <summary>
/// Les combats de l'invité (§12) : ceux qu'il partage avec l'hôte, et ceux qu'il mène seul en surface.
/// </summary>
/// <remarks>
/// <para>
/// <b>À deux</b> : l'hôte envoie le combat complet (<see cref="FightSheet"/>), l'invité le remonte chez lui et le suit ;
/// voir <c>CombatController.Shared.cs</c>. S'il ne peut pas l'ouvrir (un menu, une carte inconnue), le jeu joue son héros.
/// </para>
/// <para>
/// <b>Seul</b> : l'hôte lui confie les monstres rencontrés. C'est alors un combat ordinaire, avec son butin, ses quêtes et
/// sa mort ; à la fin, il dit ce que les monstres sont devenus.
/// </para>
/// </remarks>
public partial class WorldController
{
    private const int GuestFighterId = 50;

    /// <summary>Part des points de vie rendue à qui est tombé, quand l'autre a gagné.</summary>
    private const float RaisedHealth = 0.1f;

    /// <summary>Hôte : le temps que l'invité s'éloigne des monstres qu'il vient de quitter.</summary>
    private const double GuestRespite = 4.0;

    /// <summary>Invité : sa dernière fiche envoyée, telle qu'elle est partie.</summary>
    private string _sentSheet = string.Empty;

    /// <summary>Invité : le compte rendu arrivé avant que son écran de combat ne se ferme.</summary>
    private CombatReportMessage? _pendingReport;

    /// <summary>Invité : les monstres de son combat en solitaire.</summary>
    private List<WorldMonster>? _loneFoes;

    /// <summary>Hôte : les monstres que l'invité combat seul.</summary>
    private List<WorldMonster>? _guestFoes;
    private Brawl? _guestBrawl;
    private double _guestSafeUntil;

    /// <summary>Ce combat se partage avec l'autre joueur : ses messages vont à l'écran de combat.</summary>
    private void OnFightMessage(NetMessage message)
    {
        if (_combat is { Link: not null } fight)
        {
            fight.Receive(message);
        }
    }

    // ───────────────────────────── Fiches ─────────────────────────────

    /// <summary>Le héros de ce joueur, prêt à se battre.</summary>
    private Combatant HeroFighter(HexCoord start, Dictionary<CardDefinition, CardResource> cardData, IRandom shuffle, bool fromShadow)
    {
        // Fatigue moyenne : moins de PD ; fatigue forte : cartes Épuisement dans le deck (§7.8).
        int decisionPoints = System.Math.Max(1, Hero.DecisionPoints + _progress.Rules.BonusDecisionPoints(_progress.Level) + HeroStats.DecisionPoints - _stamina.DecisionPointPenalty);
        var hero = new Combatant(0, Hero.Name, "hero", Team.Players, _progress.Level, MaxHeroHp, decisionPoints, start, HeroDeck(cardData), shuffle, currentHp: _trialPlan is null ? _heroHp : MaxHeroHp)
        {
            KeptDecisionPoints = KeptDecisionPoints,
            Pace = Hero.Pace,
            Combos = HeroCombos(_loadout).Select(c => c.ToDefinition()).ToArray(),
            Power = HeroStats.Power,
            Mastery = _progress.Mastery,
            WeaponPower = PowerOfHands(Held),
            HasTwoBlades = IsAmbidextrous && _loadout.HasTwoBlades,
            SpellPower = HeroSpellPower,
            Mana = _magic.Mana,
            // « --crit » : chaque coup est critique (captures).
            CritChance = OS.GetCmdlineUserArgs().Contains("--crit") ? 100 : Leading(Held).Sum(w => w.CritChance) + Skilled(SkillEffect.Critical),
            Perks = HeroPerks,
            Armor = HeroStats.Armor,
            FromShadow = fromShadow,
            HeldName = HeldName(_loadout),
            HeldFlourish = Flourishes.Of(_loadout.MainHand?.Family ?? string.Empty),
        };
        hero.Reserve = BackSet(cardData, shuffle);
        // Aux poings, on laisse aussi ses fioles à la ceinture.
        hero.Cards.SetBelt(_fistFight ? Enumerable.Empty<CardDefinition>() : BeltCards(cardData));
        return hero;
    }

    /// <summary>L'invité envoie sa fiche de combat quand elle change : deck, équipement, niveau, fatigue.</summary>
    private void SendSheet()
    {
        if (_combat is not null)
        {
            return;
        }

        // Rangée par ordre de cartes : seul un vrai changement la fait repartir.
        FighterSheet sheet = FighterSheet.Of(HeroFighter(HexCoord.Zero, new Dictionary<CardDefinition, CardResource>(), new SeededRandom(1), fromShadow: false)) with { Hp = MaxHeroHp };
        var message = new FighterMessage(sheet);
        string text = System.Text.Encoding.UTF8.GetString(NetCodec.Encode(message));
        if (text != _sentSheet)
        {
            _sentSheet = text;
            Game.Instance.Net.Send(1, message);
        }
    }

    private void OnFighterSheet(long peer, FighterSheet sheet)
    {
        if (_parties.FirstOrDefault(p => p.RemotePeer == peer)?.Members.FirstOrDefault() is not { } member)
        {
            return;
        }

        member.Sheet = sheet;
        member.Data.Level = sheet.Level;
        member.Data.MaxHp = sheet.MaxHp;
        if (_combat is null)
        {
            member.Mana = sheet.Mana;
        }
    }

    /// <summary>Le héros de l'invité, joué par lui : ses vraies cartes, ses enchaînements, sa ceinture.</summary>
    private Combatant? GuestFighter(PartyMember member, int id, HexCoord start, Dictionary<CardDefinition, CardResource> cardData, bool fromShadow)
        => member.Sheet is { } sheet
            ? (sheet with { Id = id, Name = member.Data.Name, Type = GuestId, Team = Team.Players, Q = start.Q, R = start.R, Hp = System.Math.Clamp(member.Hp, 1, sheet.MaxHp), Mana = member.Mana ?? sheet.Mana, Ai = null, FromShadow = fromShadow })
                .Build(CardFinder(cardData), ComboById, new SeededRandom(_lifeRandom.Next(1, int.MaxValue)))
            : null;

    private ComboDefinition? ComboById(string id) => _weaponsById.Values.SelectMany(w => w.Combos).FirstOrDefault(c => c.Id == id)?.ToDefinition();

    /// <summary>Retrouve une carte d'après sa fiche, parmi toutes celles du jeu (joueurs, monstres, aventuriers, ceinture).</summary>
    private System.Func<CardSheet, CardDefinition?> CardFinder(Dictionary<CardDefinition, CardResource> cardData)
    {
        var known = new Dictionary<string, CardResource>();
        IEnumerable<CardResource?> all = _cardsById.Values
            .Concat(DenSpecies().Where(m => m is not null).SelectMany(m => m.Deck))
            .Concat(Parties.SelectMany(p => p.Members).SelectMany(m => m.Deck))
            .Concat(Catalog.Items.Select(i => i.CombatCard)!)
            .Concat(Catalog.Finds.Concat(Catalog.TradeFinds).Select(f => f.Card)!)
            .Append(Fatigue.ExhaustionCard!);
        foreach (CardResource card in all.OfType<CardResource>())
        {
            known.TryAdd(card.Id, card);
        }

        return sheet =>
        {
            if (!known.TryGetValue(sheet.Id, out CardResource? card))
            {
                Log.Warning(LogCategory, $"Carte inconnue ici : {sheet.Id}.");
                return null;
            }

            CardTraitResource? trait = sheet.Trait is { } wanted ? Catalog.CardTraits.FirstOrDefault(t => t.Id == wanted) : null;
            Register(card, cardData);
            RegisterStatuses(trait?.Effects, cardData);
            CardDefinition definition = card.ToDefinition(sheet.Level, sheet.Dead, trait?.ToTrait());
            cardData[definition] = card;
            return definition;
        };
    }

    // ───────────────────────────── À deux : l'hôte ouvre ─────────────────────────────

    /// <summary>Prépare le lien avec l'écran de l'invité, s'il se bat ici et joue lui-même. Le combat lui est envoyé.</summary>
    private FightLink? ShareFight(CombatSession session, HexMap display, int radius, ArenaPlace place, int seed, double? preparation, IReadOnlyList<HexCoord> foes,
        IEnumerable<(Combatant Combatant, WorldParty Party, PartyMember Member)> allies)
    {
        if (allies.FirstOrDefault(a => a.Party.RemotePeer is not null) is not { Combatant: { Ai: null } guest, Party.RemotePeer: { } peer } ally)
        {
            return null;
        }

        List<HexCoord> starts = CombatArenaGenerator.StartChoices(session.Arena, guest.Position, foes, radius);
        Game.Instance.Net.Send(peer, new FightOpenMessage(FightSheet.Of(session, display, radius, place, seed), guest.Id, preparation, starts.SelectMany(c => new[] { c.Q, c.R }).ToList()));
        return new FightLink
        {
            Drives = true,
            HeroId = 0,
            Other = guest,
            OtherStarts = starts,
            OtherProfile = ally.Member.Data.ToAiProfile(),
            Send = message => Game.Instance.Net.Send(peer, message),
        };
    }

    // ───────────────────────────── À deux : l'invité suit ─────────────────────────────

    private void OpenSharedFight(FightOpenMessage open)
    {
        var cardData = new Dictionary<CardDefinition, CardResource>();
        System.Func<CardSheet, CardDefinition?> cards = CardFinder(cardData);
        CombatSession? session = _combat is null && !MenuOpen && !_changingRoom ? open.Sheet.Build(Rules.ToRules(), cards, ComboById) : null;
        if (session?.ById(open.You) is not { } hero || session.Combatants.Concat(session.Waves.SelectMany(w => w)).Any(c => c != hero && FighterVisual(c) is null))
        {
            Log.Info(LogCategory, "Combat de l'hôte impossible à suivre maintenant : le jeu joue ce héros.");
            Game.Instance.Net.Send(1, new FightLeaveMessage());
            Hud.Flash("COMBAT", "Tu as les mains prises : ton héros se bat sans toi.", 2.4);
            return;
        }

        StopWalking();
        LeaveHorse();
        _pendingReport = null;
        _foughtFrom = _heroView.GlobalPosition;
        var views = new Dictionary<Combatant, UnitView>();
        var portraits = new Dictionary<Combatant, Texture2D>();
        foreach (Combatant combatant in session.Combatants.Concat(session.Waves.SelectMany(w => w)))
        {
            AddFighterView(combatant, combatant == hero, views, portraits);
        }

        HideStandIns();
        CountHits(session, hero);
        System.IDisposable careerWatch = session.Events.Subscribe<CardPlayedEvent>(e =>
        {
            if (e.Source == hero)
            {
                _career.Record(cardData.TryGetValue(e.Card, out CardResource? played) ? played.Family : string.Empty, e.Card);
            }
        });
        foreach (string species in session.Combatants.Where(c => c.Team == Team.Monsters).Select(c => c.DefinitionId).Distinct())
        {
            _bestiary.Meet(species);
        }

        ShowArena(open.Sheet.Display(), open.Sheet.Radius, open.Sheet.Place, views, session);
        _combat = new CombatController
        {
            Name = "Combat",
            PreparationSeconds = open.Preparation,
            Link = new FightLink
            {
                Drives = false,
                HeroId = hero.Id,
                Other = session.Combatants.FirstOrDefault(c => c.Ai is null && c != hero),
                Send = message => Game.Instance.Net.Send(1, message),
                Welcome = sheet =>
                {
                    if (sheet.Build(cards, ComboById) is not { } newcomer || FighterVisual(newcomer) is null)
                    {
                        return null;
                    }

                    AddFighterView(newcomer, false, views, portraits);
                    views[newcomer].Armed = true;
                    return newcomer;
                },
            },
        };
        AddChild(_combat);
        _combat.PauseAsked += () => _pauseMenu.Open(fighting: true);
        _combat.Finished += finished =>
        {
            careerWatch.Dispose();
            CloseSharedFight(finished, hero, views);
        };
        _combat.Portraits = portraits;
        _combat.HeroPortrait = Hero.Portrait;
        SetUpFightFeel(_combat, cardData);
        _combat.OutcomeDetails = finished => string.Join("\n", SharedOutcome(finished, hero).Where(line => line.Length > 0));
        List<HexCoord> starts = Enumerable.Range(0, open.Starts.Count / 2).Select(i => new HexCoord(open.Starts[2 * i], open.Starts[(2 * i) + 1])).ToList();
        List<Combatant> foes = session.Combatants.Where(c => c.Team == Team.Monsters).ToList();
        _fightMusic = MusicPicker.Fighting(_progress.Level, foes.Max(f => f.Level), foes.Count, DenSpecies().Any(m => m.IsBoss && foes.Any(f => f.DefinitionId == m.Id)));
        Log.Info(LogCategory, $"Combat partagé : {session.Combatants.Count} combattants, héros {hero.Name}.");
        _combat.Begin(session, _arenaGrid!, Camera, Hud, views, cardData, starts);
    }

    private void SetUpFightFeel(CombatController fight, Dictionary<CardDefinition, CardResource> cardData)
    {
        fight.CardXp = definition => cardData.TryGetValue(definition, out CardResource? card) && _progress.Collection.Contains(card.Id)
            ? Isekai.Simulation.Progression.XpGauge.Fill(_progress.Card(card.Id).Xp, _progress.Rules.CardLevelThresholds)
            : null;
        fight.Feel = Rules.ToImpactTuning(Game.Instance.Settings.ScreenShake);
        fight.Defense = Rules.ToDefenseTuning();
        fight.ExpertiseOf = ExpertiseOf;
        fight.Habits = _habits;
        Isekai.Simulation.Progression.Loadout? back = _loadout.Back;
        fight.ComboData = HeroCombos(_loadout).Concat(back is null ? Enumerable.Empty<ComboResource>() : HeroCombos(back)).Distinct().ToDictionary(c => c.ToDefinition());
        fight.ComboKnown = c => !c.Hidden || _progress.DiscoveredCombos.Contains(c.Id);
        fight.ComboLines = fromBack => fromBack && back is not null ? ComboLines(back, DeckOf(back)) : ComboLines();
        fight.ShowWeapon = ShowSwap;
        fight.DiscoverCombo = c => c.Hidden && _progress.DiscoverCombo(c.Id);
        fight.FindModels = Catalog.Finds.Concat(Catalog.TradeFinds).Where(f => f.Card is not null && f.Model is not null).ToDictionary(f => f.Card!.Id, f => f.Model!);
        fight.AnimationSpeed = Rules.AnimationSpeed;
        fight.FastSpeed = Rules.FastSpeed;
    }

    /// <summary>Ce que l'invité sait déjà en fin de combat ; sa part de butin et d'expérience vient de l'hôte.</summary>
    private IEnumerable<string> SharedOutcome(CombatSession session, Combatant hero)
    {
        if (session.Outcome != CombatOutcome.Defeat)
        {
            foreach (Combatant slain in session.Combatants.Where(c => c.Team == Team.Monsters && !c.IsAlive))
            {
                _bestiary.RecordKill(slain.DefinitionId);
            }

            foreach (string line in AdvanceQuests(session, hero, new Dictionary<string, int>()))
            {
                yield return line;
            }
        }

        yield return ApplyCombatFatigue(session, hero);
        yield return SettleWear(session, hero);
    }

    private void CloseSharedFight(CombatSession session, Combatant hero, Dictionary<Combatant, UnitView> views)
    {
        _combat = null;
        Game.Instance.Audio.Muffled = false;
        UnitView.Settle = SettleOnGround;
        _engageAllowedAt = _time + EngageCooldown;
        SpendBelt(session, hero);
        KeepDrawn(hero);
        foreach (UnitView view in views.Values.Where(v => v != _heroView && IsInstanceValid(v)))
        {
            view.QueueFree();
        }

        _heroHp = System.Math.Clamp(hero.Hp, 1, MaxHeroHp);
        if (!hero.IsAlive)
        {
            // Un corps tombé ne se relève pas : il en faut un neuf.
            _heroView.QueueFree();
            _heroView = NewHeroView();
        }

        BringHeroBack(_foughtFrom);
        foreach (Shade shade in _shades.Values)
        {
            shade.View.Visible = true;
        }

        ReturnToWorld();
        if (_pendingReport is { } report)
        {
            _pendingReport = null;
            ApplyReport(report);
        }
    }

    /// <summary>Les silhouettes de l'exploration laissent la place aux combattants.</summary>
    private void HideStandIns()
    {
        foreach (UnitView view in _puppets.Values.Select(p => p.View).Concat(_shades.Values.Select(s => s.View)))
        {
            view.Visible = false;
        }
    }

    private void AddFighterView(Combatant combatant, bool hero, Dictionary<Combatant, UnitView> views, Dictionary<Combatant, Texture2D> portraits)
    {
        if (hero)
        {
            views[combatant] = _heroView;
            return;
        }

        UnitView view = UnitView.Create(FighterVisual(combatant)!, $"Fighter{combatant.Id}");
        AddChild(view);
        views[combatant] = view;
        if (combatant.Team == Team.Monsters && DenSpecies().FirstOrDefault(m => m.Id == combatant.DefinitionId)?.Portrait is { } portrait)
        {
            portraits[combatant] = portrait;
        }
    }

    private UnitVisualResource? FighterVisual(Combatant combatant)
        => combatant.Team == Team.Monsters ? DenSpecies().FirstOrDefault(m => m.Id == combatant.DefinitionId)?.Visual
            : combatant.Ai is null ? VisualOf(_hostLook)
            : Parties.SelectMany(p => p.Members).FirstOrDefault(m => m.Id == combatant.DefinitionId)?.Visual ?? Catalog.Living?.Peddlers.FirstOrDefault(p => p.Id == combatant.DefinitionId)?.Visual;

    // ───────────────────────────── Seul, en surface ─────────────────────────────

    /// <summary>Hôte : l'invité rencontre ces monstres sans nous. On les lui confie jusqu'à la fin du combat.</summary>
    private void SendGuestToFight(WorldParty guest, WorldMonster foe, bool heroFirst, bool shadow = false)
    {
        if (guest.RemotePeer is not { } peer || _guestFoes is not null)
        {
            return;
        }

        _guestFoes = PackOf(foe);
        guest.Busy = true;
        guest.Members[0].View.Armed = true;
        guest.Members[0].View.FaceTowards(foe.View.GlobalPosition);
        foreach (WorldMonster monster in _guestFoes)
        {
            monster.Busy = true;
            monster.View.FaceTowards(guest.Members[0].View.GlobalPosition);
        }

        _guestBrawl = new Brawl((guest.Members[0].View.GlobalPosition + foe.View.GlobalPosition) / 2f, Beasts: false);
        _brawls.Add(_guestBrawl);
        Game.Instance.Net.Send(peer, new LoneFightMessage(_guestFoes.Select(m => new LoneFoe(m.NetId, m.Data.Id, m.DisplayName, m.Hp, m.LevelBonus, m.Toughness)).ToList(), heroFirst, shadow));
        Log.Info(LogCategory, $"{guest.Data.Name} affronte seul {foe.DisplayName} ×{_guestFoes.Count}.");
    }

    /// <summary>Hôte : l'invité a fini (ou n'a pas pu commencer, ou est parti).</summary>
    private void SettleLoneFight(WorldParty guest, LoneFightOverMessage result)
    {
        if (_guestFoes is not { } foes)
        {
            return;
        }

        _guestFoes = null;
        _friendWalk = null;
        _guestSafeUntil = _time + GuestRespite;
        if (_guestBrawl is not null)
        {
            _brawls.Remove(_guestBrawl);
            _guestBrawl = null;
        }

        guest.Busy = false;
        SheatheWeapons(guest);
        foreach (WorldMonster monster in foes.Where(_monsters.Contains))
        {
            monster.Busy = false;
            monster.NextThinkAt = _time + 2.0;
            if (result.Fates.FirstOrDefault(f => f.Id == monster.NetId) is not { } fate)
            {
                continue;
            }

            monster.Hp = System.Math.Clamp(fate.Hp, 0, monster.MaxHp);
            if (monster.Hp > 0 && !fate.Gone)
            {
                continue;
            }

            if (monster.Hp <= 0 && Bury(monster, byHero: false, withFriend: true) is { Length: > 0 } fall)
            {
                Log.Info(LogCategory, fall);
            }

            _monsters.Remove(monster);
            BuryView(monster.View);
        }

        if (result.Fell)
        {
            PromoteWinner(foes.Where(m => _monsters.Contains(m) && m.Hp > 0), guest.Data.Name, victimIsHero: false);
        }

        RefreshWorldLifeVisibility();
        Log.Info(LogCategory, $"{guest.Data.Name} a fini son combat : {(result.Fates.Count == 0 ? "sans suite" : result.Fell ? "tombé" : $"{foes.Count(m => !_monsters.Contains(m))} monstre(s) en moins")}.");
    }

    /// <summary>Invité : l'hôte lui confie ces monstres ; c'est un combat comme en solo.</summary>
    private void OpenLoneFight(LoneFightMessage message)
    {
        var foes = new List<WorldMonster>();
        if (_combat is null && !MenuOpen && !InDen && !_changingRoom && !InHamlet)
        {
            foreach (LoneFoe foe in message.Foes)
            {
                if (AllSpecies().FirstOrDefault(m => m.Id == foe.Type) is not { Visual: { } visual } species)
                {
                    continue;
                }

                UnitView view = UnitView.Create(visual, $"Lone{foe.Id}");
                AddChild(view);
                HexCoord cell = _puppets.TryGetValue(foe.Id, out Puppet? puppet) ? puppet.Cell : _heroCell.Neighbors().First();
                view.SnapTo(Grid.CellToWorld(cell));
                foes.Add(new WorldMonster { NetId = foe.Id, Data = species, View = view, Home = cell, Cell = cell, Hp = foe.Hp, LevelBonus = foe.LevelBonus, Toughness = foe.Toughness, DisplayName = foe.Name });
            }
        }

        _loneFoes = foes;
        Log.Info(LogCategory, $"Combat en solitaire : {message.Foes.Count} monstre(s), menu {MenuOpen}, porte {_changingRoom}, hameau {InHamlet}.");
        if (foes.Count == 0 || !TryEngage(message.HeroFirst, foes[0], foes: foes, fromShadow: message.Shadow))
        {
            EndLoneFight(null, null);
            return;
        }

        HideStandIns();
        if (!message.HeroFirst)
        {
            Hud.Flash("ATTAQUÉ", $"{foes[0].DisplayName} s'est jeté sur toi : l'ennemi joue le premier.", 1.6);
        }
        else if (message.Shadow)
        {
            Hud.Flash("ATTAQUE FURTIVE", $"Tu joues le premier, et tes coups font {Rules.SneakDamage * 100:0} % de dégâts en plus à ce tour.", 1.8);
        }
    }

    /// <summary>Invité : son combat est fini ; l'hôte apprend ce que ses monstres sont devenus.</summary>
    private void EndLoneFight(CombatSession? session, IReadOnlyDictionary<Combatant, WorldMonster>? byCombatant)
    {
        if (_loneFoes is not { } foes)
        {
            return;
        }

        _loneFoes = null;
        List<LoneFate> fates = byCombatant?.Select(p => new LoneFate(p.Value.NetId, p.Key.Hp, p.Key.HasFled)).ToList() ?? new List<LoneFate>();
        Game.Instance.Net.Send(1, new LoneFightOverMessage(fates, session?.Outcome == CombatOutcome.Defeat));
        foreach (WorldMonster foe in foes.Where(f => IsInstanceValid(f.View) && !f.View.IsQueuedForDeletion()))
        {
            foe.View.QueueFree();
        }
    }

    /// <summary>Invité : frapper le premier un monstre de la surface. C'est l'hôte qui dit s'il est encore là.</summary>
    private Offer? GuestStrikeOffer(Vector3 hero)
    {
        if (!IsGuest || !_stamina.CanEngage)
        {
            return null;
        }

        return _puppets.Values
            .Where(p => p.Entity is { Kind: NetEntityKind.Monster, Busy: false } && p.View.Visible && Flat2(p.View.GlobalPosition - hero).Length() < AttackReach)
            .OrderBy(p => Flat2(p.View.GlobalPosition - hero).Length())
            .Select(p => new Offer($"attaquer {p.Entity.Name}  ·  niv. {p.Entity.Level}", () => Game.Instance.Net.Send(1, new StrikeMessage(p.Entity.Id)), ContourKind.Attack, p.View) { Detail = $"{p.Entity.Name}  ·  niv. {p.Entity.Level}", Danger = p.Entity.Level > _progress.Level })
            .FirstOrDefault();
    }

    /// <summary>Hôte : l'invité veut frapper ce monstre, en surface.</summary>
    private void OnSurfaceStrike(long peer, int target)
    {
        if (_parties.FirstOrDefault(p => p.RemotePeer == peer) is { Busy: false } guest
            && _monsters.FirstOrDefault(m => m.NetId == target && !m.Busy) is { } monster
            && monster.Cell.DistanceTo(guest.Cell) <= CoopRules.JoinRange)
        {
            // Comme en solo : qui a repéré l'autre en premier commence, et frapper accroupi sans être vu paie.
            bool hunted = monster.Awareness.Alerted && TemperOf(monster, guest.Members[0].Data.Level) == Temperament.Aggressive;
            bool first = Stalking.HeroStrikesFirst(hunted, false);
            SendGuestToFight(guest, monster, first, first && _friendWalk is { } walk && Stalking.IsSneakAttack(walk.Pace, monster.Awareness.Alerted));
        }
    }
}
