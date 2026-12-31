using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Isekai.Core;
using Isekai.Presentation.Town;
using Isekai.Presentation.UI;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Journal;
using Isekai.Simulation.Living;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Town;
using Isekai.Simulation.World;
using Vec2 = System.Numerics.Vector2;

namespace Isekai.Presentation.World;

/// <summary>Sondes et scènes de capture du monde vivant : repaire, carrioles, escortes, poids, dépeçage, cheval.</summary>
public partial class WorldController
{
    /// <summary>Met en place un repaire et un marchand qui attend son escorte (sondes et captures).</summary>
    private Journey StageBandits(int strength = 4)
    {
        foreach (WorldMonster monster in _monsters.Where(m => m.Herd is not null).ToList())
        {
            _monsters.Remove(monster);
            monster.View.QueueFree();
        }

        HexCoord hideout = FindHideout(Draw.For(Seed, "stage", 1)) ?? new HexCoord(4, 4);
        LivingSave now = _living!.Capture();
        var trip = new Journey { Peddler = Catalog.Living!.Peddlers[0].Id, From = 0, To = 1, Trip = 50, DepartsAt = PlaySeconds + 900, WantsEscort = true };
        _livingSave = now with { Camp = new BanditCamp(2, hideout.Q, hideout.R, strength, 60, WorldDay), Camps = 2, Journeys = new List<Journey> { trip } };
        _ = WakeWorld();
        return trip;
    }

    /// <summary>Prend la quête d'escorte de ce voyage et se présente au portail.</summary>
    private Caravan? MeetCaravan(Journey trip)
    {
        var quest = new QuestDefinition(trip.EscortId, "Escorte", string.Empty, QuestKind.Escort, trip.EscortId, 1, AdventurerRank.F, 10, 10, 1, 0);
        _guild.Post(quest);
        _guild.Accept(quest.Id, _inventory, PlaySeconds);
        Vector3 gate = RoadBetween(trip.From, trip.To)[0];
        StandOn(Grid.WorldToCell(gate));
        _heroView.SnapTo(SettleOnGround(gate + new Vector3(2.4f, 0f, 0f)));
        RefreshFog(force: true);
        RefreshCaravans(_living!);
        return _caravans.FirstOrDefault(c => c.Id == trip.EscortId);
    }

    /// <summary>
    /// Le monde livré à lui-même : les populations respirent sans s'effondrer ni exploser, les prix bougent sans
    /// s'emballer, et les ennuis affichés restent en petit nombre.
    /// </summary>
    private void BalanceWorld(int days)
    {
        if (_living is not { } living)
        {
            Game.Instance.Quit(1);
            return;
        }

        living.IsNear = _ => false;
        var posted = new Dictionary<string, int>();
        int camps = 0, told = 0, lost = 0;
        string? camp = null;
        for (int step = 1; step <= days * 4; step++)
        {
            IReadOnlyList<WorldNews> news = living.Advance(PlaySeconds + (step * LivingWorld.StepSeconds));
            told += news.Count;
            lost += news.Count(n => n.Text.Contains("leurs armes", StringComparison.Ordinal));
            if (living.Camp?.QuestId is { } id && id != camp)
            {
                camp = id;
                camps++;
            }

            foreach (Trouble trouble in living.Notable(new HashSet<string>(), new HashSet<string>()))
            {
                posted[trouble.Kind.ToString()] = posted.GetValueOrDefault(trouble.Kind.ToString()) + 1;
            }

            if (step % (days / 10 * 4) != 0)
            {
                continue;
            }

            List<Herd> herds = living.Wilds.Herds.ToList();
            List<double> factors = living.Towns.SelectMany(t => t.Market.Normal.Keys.Select(k => t.Market.Factor(k))).ToList();
            GD.Print($"Jour {step / 4} : {herds.Sum(h => h.Population)} monstres pour {herds.Sum(h => living.Wilds.Capacity(h.Land))} places, "
                + $"{herds.Count(h => living.Wilds.Excess(h) > 0)}/{herds.Count} territoires débordent, {herds.Count(h => h.Population <= 2 && !h.Land.Loner)} exsangues, "
                + $"{herds.Count(h => _veterans.Of(h.Land.LairKey) is not null)} alphas, bandits {living.Camp?.Strength ?? 0}, prix ×{factors.Min():0.00} à ×{factors.Max():0.00} (moyenne {factors.Average():0.00}), voyages {string.Join("/", living.Journeys.Select(j => j.Trip))}");
        }

        GD.Print($"{camps} repaires, {told} nouvelles, {lost} groupes perdus ; annonces par quart de jour : {string.Join(", ", posted.Select(p => $"{p.Key} {p.Value / (days * 4.0):0.00}"))}");
        Game.Instance.Quit();
    }

    private void Refreshed()
    {
        _deathScreen.Close();
        _awaitingReturn = false;
        _heroHp = MaxHeroHp;
        _stamina.RestFully();
        _engageAllowedAt = 0;
    }

    private async Task ProbeLiving()
    {
        LeaveRoom();
        StepOut();
        EmptySack();
        // Un héros aguerri : on vérifie l'escorte et le repaire, pas l'habileté de l'IA.
        _progress.Apply(new CombatRewards(60000, new Dictionary<string, CardReward>()));
        Probe(_living is { Wilds.Herds.Count: > 10 }, "les territoires ne sont pas peuplés");
        if (_living is null)
        {
            return;
        }

        Probe(_monsters.All(m => m.Herd is not null || m.IsGuardian || _sentinels.Contains(m) || _lookouts.Contains(m)), "un monstre n'appartient à aucune population");
        // Demande de l'auteur : l'introduction tient en moins d'une minute.
        Probe(UI.StoryPlayer.DurationOf(GD.Load<Isekai.Data.StoryResource>("res://Data/Story/prologue.tres")) < 60f, "l'introduction dure plus d'une minute");
        Journey trip = StageBandits();
        await ProbeSack();
        for (int i = 0; i < 100 && _gathering; i++)
        {
            await Pause(0.1f);
        }

        Probe(!_gathering, "le héros reste bloqué après avoir dépecé");
        await ProbeLair();
        _crewOverride = false;
        await ProbeDungeon();
        await ProbeDepths();
        await ProbeEncounters();
        _crewOverride = null;
        Refreshed();
        trip = StageBandits();
        await ProbeEscort(trip);
        Refreshed();
        trip = StageBandits();
        await ProbeAbandon(trip);
        ProbeStables();
        ProbeAbsence();
    }

    /// <summary>Le poids ralentit par paliers, puis cloue sur place ; un quartier se démantèle à la guilde.</summary>
    private async Task ProbeSack()
    {
        FeelBurden();
        float light = HeroSpeed;
        _inventory.Add("iron_ore", (int)(SackCapacity * 1.2 / _itemsById["iron_ore"].Weight));
        FeelBurden();
        float heavy = HeroSpeed;
        _inventory.Add("iron_ore", (int)(SackCapacity * 1.4 / _itemsById["iron_ore"].Weight));
        FeelBurden();
        Probe(light > heavy && heavy > 0.2f && HeroSpeed < 0.05f, $"le poids ne ralentit pas par paliers ({light:0.0}, {heavy:0.0}, {HeroSpeed:0.0})");
        ((IBagHost)this).DropItem("iron_ore", 9999);
        FeelBurden();
        Probe(Mathf.IsEqualApprox(HeroSpeed, light), "jeter ne libère pas");

        var species = Species.Where(m => m.CarcassKilos > 0).ToList();
        Probe(species.Count >= 10 && species.All(m => _itemsById.ContainsKey(Butchery.QuarterOf(m.Id))), "un quartier manque au catalogue");
        var beast = new Carcass(species[0].Id, _heroCell.Q, _heroCell.R, Butchery.Quarters(species[0].CarcassKilos), PlaySeconds);
        _carcasses.Add(beast);
        RefreshCarcasses();
        await Frames(2);
        Probe(_carcassViews.ContainsKey(beast), "la bête abattue ne reste pas au sol");
        TakeQuarters(beast, 1);
        Probe(_inventory.Count(Butchery.QuarterOf(beast.Species)) == 1, "on ne peut pas emporter un quartier");
        int copper = _purse.Copper;
        GuildDismantles(sell: true);
        Probe(_purse.Copper > copper && _inventory.Count(Butchery.QuarterOf(beast.Species)) == 0, "la guilde n'achète pas les quartiers");
        _carcasses.Clear();
        RefreshCarcasses();

        // Les plus grosses : ni le couteau du héros, ni son sac. On les marque, et la guilde les ramène.
        Data.MonsterResource big = Species.First(m => Butchery.NeedsKnacker(m.CarcassKilos));
        var heavyBeast = new Carcass(big.Id, _heroCell.Q, _heroCell.R, Butchery.Quarters(big.CarcassKilos), PlaySeconds);
        _carcasses.Add(heavyBeast);
        RefreshCarcasses();
        await Frames(2);
        OpenCarcass(heavyBeast);
        MarkForKnacker(heavyBeast);
        _choiceMenu.Close();
        Probe(_hauled.Count == 1 && _carcasses.Count == 0 && !((IBagHost)this).CanDismantle(Butchery.QuarterOf(big.Id)), "une très grosse bête ne va pas au dépeceur");
        GuildDismantles(sell: false);
        Probe(_hauled.Count == 0, "le dépeceur ne débite pas la bête de sa table");

        // Un noyau ne s'ouvre que chez le maître : extrait, il sert à graver ; vendu tout de suite ou plus tard, il rapporte autant.
        Data.MonsterResource chief = Species.First(m => HasCore(m) && m.IsBoss && !m.GreatCore);
        Data.MonsterResource giant = Species.First(m => m.GreatCore);
        _purse.Earn(4 * (FeeFor(chief.Id) + FeeFor(giant.Id)));
        _inventory.Add(ManaCores.BlockOf(chief.Id), 2);
        _inventory.Add(ManaCores.BlockOf(giant.Id), 1);
        copper = _purse.Copper;
        ExtractCores();
        Probe(Blocks().Count == 0 && PureCores().Sum(c => c.Count) == 3 && _purse.Copper == copper - (2 * FeeFor(chief.Id)) - FeeFor(giant.Id), "le maître n'extrait pas les noyaux");
        copper = _purse.Copper;
        SellCores();
        Probe(_purse.Copper == copper + (2 * ManaCores.Worth(chief.Level)) && PureCores().Single().Species == giant.Id, "les noyaux se vendent mal");
        _inventory.TryRemove(ManaCores.PureOf(giant.Id), 1);

        // Graver une carte : un noyau, une carte, et un trait pour toujours.
        foreach (Data.MonsterResource beast_ in Catalog.Monsters.Where(HasCore))
        {
            Probe(Catalog.CardTraits.Count(t => t.Species.Contains(beast_.Id)) == 1, $"le noyau de {beast_.Id} doit porter un trait et un seul");
        }

        _inventory.Add(ManaCores.PureOf(chief.Id), 1);
        string engraved = Engravable().First().Id;
        ChooseCore();
        ChooseCard(chief.Id, TraitIn(chief.Id)!);
        Engrave(chief.Id, engraved);
        Probe(PureCores().Count == 0 && TraitOf(engraved) == TraitIn(chief.Id), "la carte n'est pas gravée");
        // Une ancienne partie, avec des noyaux en route : rien ne se perd.
        string? second = _progress.Collection.FirstOrDefault(id => _progress.Card(id).Trait is null && _cardsById.GetValueOrDefault(id) is { } card && Simulation.Cards.CardTrait.CanHold(card.ToDefinition()));
        ReturnShipments(new[] { new CoreShipment(chief.Id, chief.Level, 0, second), new CoreShipment(giant.Id, giant.Level, 0) });
        Probe((second is null || TraitOf(second) == TraitIn(chief.Id)) && PureCores().Any(c => c.Species == giant.Id), "un noyau envoyé autrefois est perdu");
        _inventory.TryRemove(ManaCores.PureOf(giant.Id), 1);
        _inventory.TryRemove(ManaCores.PureOf(chief.Id), 1);
        Probe(HeroDeck(new Dictionary<Simulation.Cards.CardDefinition, Data.CardResource>()).Any(c => c.Id == engraved && c.Trait is not null && c.Description.Contains(TraitIn(chief.Id)!.Text)), "la gravure ne se voit pas en combat");
        _choiceMenu.Close();
    }

    private async Task ProbeLair()
    {
        BanditCamp camp = _living!.Camp!;
        StandOn(camp.Cell);
        RefreshLair();
        await Frames(2);
        RefreshFog(force: true);
        RefreshLair();
        Probe(LairOffer(_heroView.GlobalPosition) is not null, "on ne propose pas de descendre dans le repaire");
        ProbeRoadside();
        _guild.Post(new QuestDefinition(camp.QuestId, "Repaire", string.Empty, QuestKind.Raid, camp.QuestId, 1, AdventurerRank.F, 10, 10, 1, 0));
        _guild.Accept(camp.QuestId, _inventory, PlaySeconds);
        EnterDen();
        Probe(InDen && _guards.Count >= 3 && _heroView.GlobalPosition.Y < -50f, "on n'entre pas dans le repaire");
        if (!InDen)
        {
            return;
        }

        // La caméra se pose en un clin d'œil ; à cent images par seconde comme à mille.
        for (int i = 0; i < 240 && !_den!.HoldsCamera(Camera.GlobalPosition); i++)
        {
            await Frames(1);
        }

        await Frames(20);
        Probe(CameraRig.Shoulder && _den!.HoldsCamera(Camera.GlobalPosition), $"la caméra sort des murs du repaire ({Camera.GlobalPosition - _heroView.GlobalPosition})");
        await ProbeSneak();
        Crouch(true);
        await Frames(2);
        Probe(Hud.Noise.Waves == 0 && Hud.Noise.Wanted, "sous terre, le signe de bruit ne se montre pas");
        Crouch(false);
        Probe(FindOffer()?.Text.Contains("remonter", StringComparison.Ordinal) == true, "on ne peut pas ressortir du repaire");
        foreach (DenRoom room in _den!.Plan.Rooms)
        {
            if (_guards.All(g => g.Room != room))
            {
                continue;
            }

            Refreshed();
            _heroView.SnapTo(_den.At(room.Center));
            // On vérifie le repaire, pas l'habileté de l'IA.
            _guards.ForEach(g => g.Man.Hp = 1);
            // Du bond, comme un joueur accroupi : il quitte le sol, et la salle se bat quand il retombe.
            Crouch(true);
            StrikeBelow(_guards.First(g => g.Room == room).Man);
            float height = 0f;
            for (int i = 0; i < 900 && _combat is null && _leap is not null; i++)
            {
                await Frames(1);
                height = Mathf.Max(height, _heroView.GlobalPosition.Y - Footing(_heroView.GlobalPosition).Y);
            }

            Probe(height > 0.2f, $"le héros ne bondit pas ({height:0.00} m)");
            Probe(_combat is not null, "la salle ne se bat pas");
            if (_combat is null)
            {
                break;
            }

            await PlayFight(60);
            await Frames(2);
            if (!InDen)
            {
                break;
            }
        }

        Probe(!InDen || (_denCleared && _living.Camp is null && _hoard > 0), "vider le repaire ne le détruit pas");
        if (InDen)
        {
            Probe(StatusNow(_guild.Quests.First(q => q.Id == camp.QuestId)) == QuestStatus.Ready, "la quête du repaire n'est pas remplie");
            int copper = _purse.Copper;
            LeaveDen();
            Probe(_purse.Copper > copper, "le coffre du chef est resté en bas");
        }

        Probe(!InDen && Grid.Visible && Flat2(_heroView.GlobalPosition - Grid.CellToWorld(camp.Cell)).Length() < 12f, "on ne ressort pas devant le repaire");
    }

    /// <summary>Un donjon : on y entre, une salle vidée le reste, le fond rend son coffre, puis d'autres s'installent.</summary>
    private async Task ProbeDungeon()
    {
        Probe(_dungeonSites.Count == Catalog.Dungeons.Count && Catalog.Dungeons.Count >= 3, "les donjons ne sont pas placés");
        Probe(_dungeonSites.All(d => d.Data.MasterCard is not null && _guild.Quests.Any(q => q.Once && q.TargetId == d.Data.Keepsake?.Id && PlaceOf(q) == d.Cell)), "un donjon n'a ni carte ni contrat à lui");
        Probe(_dungeonSites.All(d => d.Data.Dwellers.Count > 0 && d.Data.Master is not null), "un donjon est sans occupants");
        Probe(_dungeonSites.All(d => Grid.FootingAt(d.At, GateFootprint, 0f).IsSound), "une entrée de donjon dépasse sur l'eau ou dans le vide");
        foreach (DungeonSite each in _dungeonSites)
        {
            StandOn(each.Cell);
            _heroView.SnapTo(Grid.OnGround(each.At + (new Vector3(Mathf.Sin(GateYaw(each)), 0f, Mathf.Cos(GateYaw(each))) * 3f)));
            RefreshGates();
            await Frames(2);
            RefreshFog(force: true);
            RefreshGates();
            Probe(GateOffer(_heroView.GlobalPosition) is not null, $"on ne propose pas de descendre : {each.Data.Id}");
            EnterDungeon(each);
            Probe(InDen && _guards.Count >= each.Data.Rooms, $"{each.Data.Id} est vide");
            Probe(_guards.All(g => g.Man.Level >= each.Data.Level), $"{each.Data.Id} : un occupant est trop faible");
            await Frames(2);
            LeaveDen();
        }

        ProbeJournal();
        await ProbeSides();
        Refreshed();
        DungeonSite site = _dungeonSites[0];
        StandOn(site.Cell);
        EnterDungeon(site);
        for (int i = 0; i < site.Data.Rooms && InDen; i++)
        {
            DenRoom room = _den!.Plan.Rooms[i];
            Refreshed();
            _heroView.SnapTo(_den.At(room.Center));
            _guards.ForEach(g => g.Man.Hp = 1);
            if (_guards.All(g => g.Room != room))
            {
                continue;
            }

            FightRoom(_guards.First(g => g.Room == room).Man, surprise: true);
            await PlayFight(60);
            await Frames(2);
            if (i == 0 && InDen)
            {
                Probe(StateOf(site).IsCleared(0), "la première salle n'est pas acquise");
                LeaveDen();
                EnterDungeon(site);
                Probe(_guards.Count > 0 && _guards.All(g => g.Room != _den!.Plan.Rooms[0]), "une salle vidée s'est repeuplée aussitôt");
                Probe(StateOf(site).LeftAt is not null, "ressortir sans finir n'est pas noté");
            }
        }

        Probe(InDen && _denCleared && _hoard > 0 && StateOf(site).EmptyAt is not null, "le donjon n'est pas vidé");
        int copper = _purse.Copper;
        LeaveDen();
        Probe(_purse.Copper > copper && StateOf(site).Looted, "le coffre du donjon est resté en bas");
        Probe(StateOf(site).EmptyAt is not null && _outing is null, "le maître battu, le donjon n'est pas fini");
        Probe(site.Data.MasterCard is { } gift && _progress.Collection.Contains(gift.Id) && _cardsById.ContainsKey(gift.Id), "le maître du donjon n'a pas laissé sa carte");
        Probe(site.Data.Keepsake is { } keepsake && _inventory.Count(keepsake.Id) == 1, "l'objet de l'histoire n'était pas dans le coffre");
        _choiceMenu.Close();
        _living!.Depths.Open(LandOf(site), StateOf(site) with { EmptyAt = PlaySeconds - (Dungeons.ReturnDays * DayClock.DayLengthSeconds) - LivingWorld.StepSeconds });
        _living.Depths.Step(LivingStep, LivingWorld.StepSeconds);
        EnterDungeon(site);
        Probe(_guards.Count > 0 && StateOf(site).Times == 1, "personne ne s'est réinstallé dans le donjon");
        LeaveDen();
        await ProbeOuting(site);
        await ProbeOtherFloors();
    }

    /// <summary>Les cinq autres donjons : trois étages chacun, par le passage qui n'existe que là, et ce qu'il rapporte.</summary>
    private async Task ProbeOtherFloors()
    {
        var before = new Outing(0, _inventory.Items, 0);
        int purse = _purse.Copper;
        foreach (DungeonSite site in _dungeonSites.Where(s => s.Data.OwnWay != OutingWay.Crowd).ToList())
        {
            string id = site.Data.Id;
            Refreshed();
            _purse.Earn(5000);
            Probe(site.Data.Below.Count == 3 && site.Data.DeepCards.Count == 2 && site.Data.HatchText.Length > 0, $"{id} : étages incomplets");
            for (int depth = 1; depth <= 3; depth++)
            {
                (OutingWay left, OutingWay right) = Outings.Ways(Seed, id, 1, depth, OwnWayOf(site));
                Probe(left != right && (left == site.Data.OwnWay || right == site.Data.OwnWay), $"{id} : son passage manque à l'étage {depth}");
                GoDeeper(site, site.Data.OwnWay);
                Probe(OnAFloor && _outing!.Depth == depth && _guards.Count > 0, $"{id}, étage {depth} : vide");
                _guards.ForEach(g => g.Man.View.QueueFree());
                _guards.Clear();
                _denCleared = true;
                _hoard = 1;
                int prize = site.Data.OwnPrize is { } item ? _inventory.Count(item.Id) : 0;
                _heroView.SnapTo(_den!.Chest!.GlobalPosition);
                OpenDungeonChest(_dungeon!);
                Probe(site.Data.OwnPrize is not { } own || _inventory.Count(own.Id) >= prize + site.Data.OwnPrizeCount, $"{id}, étage {depth} : son passage ne paie pas");
                Probe(!Outings.Tempers(site.Data.OwnWay) || _outing!.Temper == depth, $"{id}, étage {depth} : l'arme n'est pas retrempée");
                if (FloorCards(_outing!, Draw.For(Seed, "probe")) is { Count: > 0 } cards && (depth == 3 || Outings.HoldsCard(site.Data.OwnWay)))
                {
                    TakeFloorCard(_dungeon!, cards[0]);
                }

                _choiceMenu.Close();
                await Frames(1);
            }

            Probe(_outing!.Cards.Count == (Outings.HoldsCard(site.Data.OwnWay) ? 2 : 1), $"{id} : {_outing.Cards.Count} carte(s) au bout");
            LeaveDen();
            Probe(RecordOf(site).Deepest == 3 && _progress.Collection.Any(c => site.Data.DeepCards.Any(d => d.Id == c)), $"{id} : remonté les mains vides");
            Probe(site.Data.LeadsTo.Length == 0 || SiteOf(site.Data.LeadsTo) is not null, $"{id} : mène à un donjon inconnu");
            _choiceMenu.Close();
            _outingRecords.Remove(id);
        }

        foreach ((string id, int count) in before.Haul(_inventory.Items))
        {
            _inventory.TryRemove(id, count);
        }

        _purse.TrySpend(_purse.Copper - purse);
    }

    /// <summary>L'expédition : descendre, choisir, remonter avec tout ; puis retomber et n'en garder que la moitié.</summary>
    private async Task ProbeOuting(DungeonSite site)
    {
        void Empty()
        {
            _guards.ForEach(g => g.Man.View.QueueFree());
            _guards.Clear();
            _denCleared = true;
        }

        var bag = new Outing(0, _inventory.Items, 0);
        string potion = _itemsById.Values.First(i => !IsSafeBelow(i.Id)).Id;
        string blade = _itemsById.Values.First(i => i.Gear != GearKind.None).Id;
        _choiceMenu.Close();
        _outingRecords.Clear();
        Refreshed();
        EnterDungeon(site);
        Probe(_den!.Hatch is not null && !OnAFloor && _outing is { Number: 1 }, "la trappe manque sous le maître");
        Probe(HatchOffer(_den, _den.At(_den.Plan.Hatch)) is not null, "on ne peut pas se glisser jusqu'à la trappe");
        Probe(_den.Plan.Nooks.Any(n => n.Side is { Loop: true, Kind: DenSideKind.Crawl, Guards: > 0 } && _den.PropAt(n.FarHole) is not null), "pas de fissure gardée vers la trappe");
        Empty();
        _hoard = 0;
        Probe(HatchOffer(_den, _den.At(_den.Plan.Hatch)) is not null && _den.Plan.IsWalkable(_den.Plan.Hatch + (Vec2.Normalize(_den.Plan.Rooms[^1].Center - _den.Plan.Hatch) * 1.4f)), "la trappe ne s'atteint pas");
        Probe(HatchChoices(site).Count() == 2, "la trappe n'offre pas deux passages");
        for (int depth = 1; depth <= site.Data.Below.Count; depth++)
        {
            GoDeeper(site, Outings.Ways(Seed, site.Data.Id, 1, depth).Left);
            Probe(InDen && OnAFloor && _outing!.Depth == depth && _guards.Count >= 4, $"étage {depth} : vide");
            Probe(_guards.All(g => g.Man.Level >= site.Data.Below[depth - 1].Level), $"étage {depth} : occupants trop faibles");
            Probe((_den!.Hatch is not null) == (depth < site.Data.Below.Count), $"étage {depth} : trappe de trop, ou qui manque");
            Probe(StateOf(site).Times == 1 && _living!.Depths.IsHeld?.Invoke(site.Data.Id) == true, "le donjon du dessus se repeuple pendant la sortie");
            Probe(HatchOffer(_den, _den.At(_den.Plan.Hatch)) is null, $"étage {depth} : la trappe s'ouvre sans se battre");
            Probe(_den.Plan.Nooks is [{ Side.Loop: true }], $"étage {depth} : une seule route");
            Empty();
            _hoard = Outings.Hoard(5, _outing!.Way);
            _heroView.SnapTo(_den.Chest!.GlobalPosition);
            OpenDungeonChest(_dungeon!);
            Probe(_hoard == 0 && _choiceMenu.Visible, $"étage {depth} : le coffre ne s'ouvre pas");
            if (site.Data.Below[depth - 1].Master is not null)
            {
                Probe(FloorCards(_outing!, Draw.For(Seed, "probe")).Count == 2, $"étage {depth} : pas deux cartes au choix");
                TakeFloorCard(_dungeon!, FloorCards(_outing!, Draw.For(Seed, "probe"))[0]);
                Probe(_outing!.Cards.Count == depth / 2, $"étage {depth} : pas de carte à choisir");
            }

            _choiceMenu.Close();
            await Frames(1);
        }

        List<string> cards = _outing!.Cards.ToList();
        Probe(cards.All(c => HeroDeck(new()).Any(d => d.Id == c)), "une carte trouvée en bas ne se joue pas tout de suite");
        Probe(cards.Count == 2 && !cards.Any(_progress.Collection.Contains), "une carte est apprise avant d'être remonté");
        LeaveDen();
        Probe(cards.All(_progress.Collection.Contains) && RecordOf(site).Deepest == 5 && _outing is null, "remonté, on n'a pas tout gardé");
        Probe(_living!.Depths.Capture().All(s => !s.Id.Contains('#')), "un étage quitté reste en mémoire");
        Probe(CaptureSave().Hero.Outings.GetValueOrDefault(site.Data.Id) is { Count: 1, Deepest: 5 }, "le record n'est pas sauvegardé");
        _choiceMenu.Close();

        // Par la trappe, puis la chute : la moitié du butin reste, l'équipement jamais.
        int had = _inventory.Count(potion);
        int blades = _inventory.Count(blade);
        int purse = _purse.Copper;
        Probe(ShortcutChoices(site).Count() == 1, "la trappe connue ne s'ouvre pas du porche");
        GoDeeper(site, OutingWay.Dark);
        Probe(_outing is { Number: 2, Depth: 1 }, "la deuxième sortie n'est pas une nouvelle sortie");
        _inventory.Add(potion, 5);
        _inventory.Add(blade, 1);
        _purse.Earn(100);
        _outing!.Find("outing_wall");
        LoseHaul();
        LeaveDen();
        Probe(_inventory.Count(potion) == had + 2 && _inventory.Count(blade) == blades + 1 && _purse.Copper == purse + 50, $"la chute a mal compté : {_inventory.Count(potion) - had} objets, {_purse.Copper - purse} pièces");
        Probe(_leftBelow is not null && _outing is null, "la chute ne dit pas ce qui est resté en bas");
        _leftBelow = null;
        _choiceMenu.Close();

        // Le sac attend à son étage : on le reprend, et il est de nouveau en jeu.
        Probe(CaptureSave().Hero.Outings[site.Data.Id].Bag is { Depth: 1, Copper: 50 } && BagText(site).Length > 0, "le sac perdu n'est pas sauvegardé");
        GoDeeper(site, OutingWay.Dark);
        Probe(_lostBag is not null && BagOffer(_heroView.GlobalPosition) is null && BagOffer(_lostBag.GlobalPosition) is not null, "le sac perdu n'est pas à son étage");
        TakeLostBag();
        Probe(_inventory.Count(potion) == had + 5 && _purse.Copper == purse + 100 && _outing!.Cards.Contains("outing_wall") && RecordOf(site).Bag is null, "le sac repris n'a pas tout rendu");
        LoseHaul();
        LeaveDen();
        Probe(_inventory.Count(potion) == had + 3 && RecordOf(site).Bag is { Depth: 1 }, "le sac repris n'est plus en jeu");
        _outingRecords.Remove(site.Data.Id);
        _leftBelow = null;
        _choiceMenu.Close();

        // Le sac repart comme il était : la suite pèse ce qu'il porte.
        foreach ((string id, int count) in bag.Haul(_inventory.Items))
        {
            _inventory.TryRemove(id, count);
        }
    }

    /// <summary>Un donjon oublié déborde, la guilde s'en émeut, et l'on y croise des gens.</summary>
    /// <summary>Pose cette rencontre près du héros, là où elle a le droit d'être.</summary>
    private bool PlaceEncounter(Data.EncounterResource encounter)
    {
        ClearEncounter();
        HexCoord from = _settlements[0].Cell;
        foreach (HexCoord cell in HexCoord.Range(from, 18).Where(c => c.DistanceTo(from) > 5).OrderBy(c => c.DistanceTo(from)).ThenBy(c => c.Q).ThenBy(c => c.R))
        {
            if (!IsLand(cell) || cell.Neighbors().Any(OnAnyRoad) != encounter.ByRoad)
            {
                continue;
            }

            StandOn(cell);
            if (EncounterGround(cell) == encounter.ByRoad)
            {
                _trailLog = _trailLog with { Open = encounter.OnTrail ? Trails.Toward(encounter.Trail, cell, System.Array.Empty<HexCoord>()) : null };
                _encounters = encounter.OnTrail ? new EncounterState() : new EncounterState { Slot = Encounters.SlotOf(Today, WorldHour), Id = encounter.Id, CellQ = cell.Q, CellR = cell.R };
                StageEncounter(encounter, cell);
                return true;
            }
        }

        return false;
    }

    /// <summary>Chaque rencontre se pose, se propose, se conclut, et s'en va quand on s'éloigne.</summary>
    private async Task ProbeEncounters()
    {
        _tutorial.Skip();
        foreach (Data.EncounterResource encounter in Catalog.Encounters)
        {
            Probe(encounter.Props.Count == encounter.PropSpots.Count && encounter.People.Count == encounter.PeopleSpots.Count, $"{encounter.Id} : quelqu'un n'a pas de place");
            Probe(encounter.Choices.Any(c => c.Gives is null && c.Copper >= 0), $"{encounter.Id} : rien à faire les mains vides");
            for (int i = 0; i < encounter.Choices.Count; i++)
            {
                Data.EncounterChoiceResource choice = encounter.Choices[i];
                Probe(PlaceEncounter(encounter), $"{encounter.Id} ne trouve pas de place");
                await Frames(1);
                RefreshFog(force: true);
                TickEncounters();
                _stamina.RestFully();
                Vector3 at = _encounterView!.GlobalPosition;
                Probe(EncounterOffer(at) is not null, $"{encounter.Id} ne propose rien");
                if (choice.Gives is { } gift)
                {
                    _inventory.Add(gift.Id, 1);
                }

                int before = choice.Gets is { } item ? _inventory.Count(item.Id) : 0;
                int copper = _purse.Copper;
                OpenEncounter(encounter);
                Probe(Answer(choice) is { Length: > 0 }, $"{encounter.Id} : « {choice.Label} » ne marche pas");
                _choiceMenu.Close();
                Probe(_purse.Copper == copper + choice.Copper && (choice.Gets is not { } got || _inventory.Count(got.Id) == before + choice.GetsCount), $"{encounter.Id} : la récompense manque");
                Probe(Answer(choice) is null && EncounterOffer(at) is null && _encounters.Id is null, $"{encounter.Id} se répète");
                _heroCell = _encounterCell + new HexCoord(Encounters.Farthest + 4, 0);
                TickEncounters();
                Probe(_encounter != encounter || !_encounterOver, $"{encounter.Id} reste plantée là");
            }
        }

        ClearEncounter();
        StandOn(HexCoord.Zero);
    }

    private async Task ProbeDepths()
    {
        LivingWorld living = _living!;
        DungeonSite site = _dungeonSites[0];
        Delve land = LandOf(site);
        Overflow(site);
        Probe(living.Depths.Outside(land) == Depths.MaxOutside && living.Depths.IsWorrying(land), "un donjon oublié ne déborde pas");
        Trouble? trouble = living.Troubles().FirstOrDefault(t => t.Kind == TroubleKind.Depths && t.Subject == land.Id);
        Probe(trouble is not null, "personne ne s'inquiète d'un donjon qui déborde");
        StandOn(site.Cell);
        ShowHerds();
        await Frames(2);
        // Le héros regarde le porche : ceux qui manquent n'arrivent que hors de sa vue.
        _heroCell = site.Cell;
        Probe(_monsters.Any(m => m.Herd?.Land.Id == land.StrayId) || HomeFor(living.Wilds.Of(land.StrayId)!) is null, "ceux qui sont sortis ne se voient pas");

        if (trouble is not null)
        {
            _guild.Post(trouble.Quest);
            Probe(_guild.Accept(trouble.Quest.Id, _inventory, PlaySeconds), "on ne peut pas prendre le papier du donjon");
            Probe(PlaceOf(trouble.Quest) == site.Cell && TargetText(trouble.Quest).Contains(site.Data.Name, StringComparison.Ordinal), "le papier du donjon ne dit pas où aller");
        }

        Refreshed();
        // Ceux qui se battent au loin y restent : libérés de force, la fin de leur combat enterrerait un allié en plein donjon.
        for (int i = 0; i < 1200 && !_parties.Any(p => !p.Busy && p.Members.Count > 0 && p.RemotePeer is null); i++)
        {
            await Frames(1);
        }

        WorldParty? free = _parties.FirstOrDefault(p => !p.Busy && p.Members.Count > 0 && p.RemotePeer is null);
        Probe(free is not null, "aucun groupe dans le monde");
        _crewOverride = true;
        foreach (WorldParty party in _parties.Where(p => !p.Busy))
        {
            party.Cell = _dungeonSites[1].Cell;
            party.IsMoving = false;
        }

        RefreshFog(force: true);
        EnterDungeon(site);
        await Frames(2);
        Probe(_crew is not null && _crew.Members.All(m => m.View.Visible), "le groupe n'est pas dans le donjon");
        if (_crew is { } crew)
        {
            Probe(_crewBeaten || StateOf(site).IsCleared(0), "le groupe n'a pas vidé la première salle");
            _heroView.SnapTo(crew.Members[0].View.GlobalPosition + new Vector3(1.2f, 0f, 0f));
            Probe(DenOffer(_heroView.GlobalPosition) is { } offer && offer.Text.Contains(crew.Data.Name, StringComparison.Ordinal), "on ne peut pas parler au groupe");
            OpenCrewMenu(crew);
            _choiceMenu.Close();
            JoinCrew(crew);
            int fighters = crew.Members.Count;
            _guards.ForEach(g => g.Man.Hp = 1);
            _engageAllowedAt = 0;
            FightRoom(_guards[0].Man, surprise: true);
            Probe(_lastAllies == fighters, "le groupe ne se bat pas avec le héros");
            await PlayFight(90);
            await Frames(2);
            Probe(!InDen || _crew is null || _crew.Members.All(m => m.View.Visible && Flat2(m.View.GlobalPosition - _heroView.GlobalPosition).Length() < 20f), "le groupe s'est perdu après le combat");
            if (trouble is not null && InDen)
            {
                Probe(_guild.Progress(trouble.Quest, _inventory) >= 1, "une salle vidée ne compte pas pour la guilde");
            }

            LeaveDen();
            Probe(_crew is null && !crew.Busy, "le groupe reste sous terre");
        }

        if (trouble is not null)
        {
            _guild.Abandon(trouble.Quest.Id);
            _guild.Withdraw(trouble.Quest.Id);
        }

        _crewOverride = false;
    }

    /// <summary>Des semaines sans personne pour y descendre.</summary>
    private void Overflow(DungeonSite site)
    {
        for (int i = 0; i < 160; i++)
        {
            _living!.Depths.Step(LivingStep + i, LivingWorld.StepSeconds);
        }

        Log.Info(LogCategory, $"{site.Data.Id} : {StateOf(site).Population} dedans, {_living!.Depths.Outside(LandOf(site))} dehors.");
    }

    /// <summary>Capture d'un donjon : son porche, sa première salle, un combat, le fond.</summary>
    private void ShowDungeon(string what, DungeonSite site)
    {
        StandOn(site.Cell);
        _engageAllowedAt = double.MaxValue;
        if (what is "gate" or "gatefull" or "gatemenu")
        {
            if (what == "gatefull")
            {
                Overflow(site);
            }

            RefreshGates();
            float yaw = GateYaw(site);
            _heroView.SnapTo(Grid.OnGround(site.At + (new Vector3(Mathf.Sin(yaw), 0f, Mathf.Cos(yaw)) * 4f)));
            CameraRig.RestoreYaw(yaw);
            CameraRig.SnapTo(_heroView.GlobalPosition);
            RefreshFog(force: true);
            RefreshGates();
            if (what == "gatemenu")
            {
                OpenGate(site);
            }

            if (what == "gatefull")
            {
                // Pour la photo : ils sont là, au lieu d'arriver dans le dos du héros.
                Herd strays = _living!.Wilds.Of(LandOf(site).StrayId)!;
                foreach (HexCoord cell in _lairsOf[strays.Land.Id].Lairs.Take(strays.Population))
                {
                    SpawnMonster(site.Data.Dwellers[0], cell, strays);
                }
            }

            return;
        }

        _crewOverride = what == "dungeoncrew";
        DenSideKind? wanted = what switch { "cache" => DenSideKind.Cache, "wounded" => DenSideKind.Wounded, "rest" => DenSideKind.Rest, "crawl" or "farcrawl" => DenSideKind.Crawl, "fork" or "corner" or "side" => DenSideKind.Rest, _ => null };
        if (wanted is { } side)
        {
            // Des occupants qui ont ce recoin-là chez eux.
            int times = Enumerable.Range(0, 200).First(t => Dungeons.Sides(Seed, site.Data.Rooms, new DungeonState(site.Data.Id, Times: t), secret: IsDeep(site)).Any(s => s.Kind == side));
            _living!.Depths.Open(LandOf(site), new DungeonState(site.Data.Id, Times: times));
        }

        EnterDungeon(site);
        if (wanted is { } kind)
        {
            DenView den = _den!;
            DenNook nook = den.Plan.Nooks.First(n => n.Side.Kind == kind);
            Vec2 into = Vec2.Normalize(nook.Room.Center - nook.Spot);
            if (what is "corner" or "side")
            {
                // La seconde route : son coin, puis sa salle.
                DenPiece bend = den.Plan.Pieces.Last(p => p.Model.Contains("corner", StringComparison.Ordinal));
                DenNook beside = den.Plan.Nooks.First(n => n.Side.Loop);
                _heroView.SnapTo(den.At(what == "side" ? beside.Room.Center + (DenPlan.Forward(beside.Yaw) * -2.5f) : bend.At + (DenPlan.Forward(bend.Yaw) * 5f)));
                CameraRig.SnapTo(_heroView.GlobalPosition);
                CameraRig.RestoreYaw(bend.Yaw);
                return;
            }

            _heroView.SnapTo(den.At(what switch { "fork" => nook.Side.Loop ? den.Plan.Pieces.First(p => p.Model.Contains("fork", StringComparison.Ordinal)).At : nook.Room.Center + (DenPlan.Forward(nook.Yaw) * -4.6f), "farcrawl" => nook.FarSpot, _ => den.Plan.Step(nook.Spot + (into * 1.6f), into * 0.01f) }));
            _heroView.FaceNow(den.At(what == "farcrawl" ? nook.FarHole : nook.Spot));
            CameraRig.SnapTo(_heroView.GlobalPosition);
            CameraRig.RestoreYaw(what == "farcrawl" ? nook.Yaw + Mathf.Pi : nook.Yaw);
            return;
        }

        if (_crew is not null)
        {
            _heroView.SnapTo(_den!.At(_den.Plan.Rooms[0].Center + new Vec2(0f, 0.6f)));
            CameraRig.SnapTo(_heroView.GlobalPosition);
            return;
        }

        DenRoom room = what is "dungeonend" or "dungeonmaster" ? _den!.Plan.Rooms[^1] : _den!.Plan.Rooms[what == "dungeonfight" ? 0 : 1];
        _heroView.SnapTo(_den.At(room.Center));
        CameraRig.SnapTo(_heroView.GlobalPosition);
        if (what == "dungeonfight")
        {
            FightRoom(_guards[0].Man, surprise: true);
        }
        else if (what == "dungeonmaster")
        {
            FightRoom(_guards.First(g => g.Man.IsMaster).Man, surprise: true);
        }
    }

    /// <summary>Les passages de côté : chaque sorte de recoin se trouve, se visite une fois, et le donjon s'en souvient.</summary>
    /// <summary>Le journal de partie s'écrit ligne à ligne et se relit : dans un fichier à part, jeté ensuite.</summary>
    private void ProbeJournal()
    {
        if (_journalFile is not null || !Game.Instance.Settings.Journal)
        {
            return;
        }

        string file = System.IO.Path.Combine(OS.GetUserDataDir(), "journal_probe");
        _journalFile = file;
        Note(NoteKind.Session, PlayJournal.Opened);
        Note(NoteKind.Rare, "Essai");
        WriteJournalReport();
        _journalReport.Wait();
        _journalFile = null;
        List<JournalNote> read = PlayJournal.Read(System.IO.File.ReadLines(file + ".jsonl")).ToList();
        Probe(read.Count >= 2 && read[1].What == "Essai", "le journal de partie ne se relit pas");
        Probe(System.IO.File.ReadAllText(file + ".txt").Contains("Essai"), "le résumé du journal est vide");
        System.IO.File.Delete(file + ".jsonl");
        System.IO.File.Delete(file + ".txt");
        _journal.Clear();
        _journalDirty = false;
    }

    private async Task ProbeSides()
    {
        var met = new HashSet<DenSideKind>();
        DungeonSite site = _dungeonSites.First(d => d.Data.Rooms == 4);
        Delve land = LandOf(site);
        DungeonState before = StateOf(site);
        _crewOverride = false;
        foreach (int times in Enumerable.Range(0, 200).Where(t => Dungeons.Sides(Seed, 4, new DungeonState(land.Id, Times: t)).Any(s => !met.Contains(s.Kind))).ToList())
        {
            if (Dungeons.Sides(Seed, 4, new DungeonState(land.Id, Times: times)).All(s => met.Contains(s.Kind)))
            {
                continue;
            }

            _living!.Depths.Open(land, before with { Times = times, Sides = 0 });
            Refreshed();
            StandOn(site.Cell);
            EnterDungeon(site);
            await Frames(2);
            foreach (DenNook nook in _den!.Plan.Nooks.Where(n => met.Add(n.Side.Kind)))
            {
                DenView den = _den;
                _engageAllowedAt = double.MaxValue;
                Vec2 stand = nook.Spot + (Vec2.Normalize(nook.Room.Center - nook.Spot) * 1.2f);
                _heroView.SnapTo(den.At(stand));
                await Frames(2);
                switch (nook.Side.Kind)
                {
                    case DenSideKind.Cache:
                        Probe(NookOffer(den, _heroView.GlobalPosition) is null, "on ouvre le coffre sous le nez de ses gardiens");
                        int population = StateOf(site).Population;
                        _guards.ForEach(g => g.Man.Hp = 1);
                        FightRoom(_guards.First(g => g.Room == nook.Room).Man, surprise: true);
                        await PlayFight(60);
                        await Frames(2);
                        Probe(StateOf(site).IsUnguarded(nook.Index) && StateOf(site).Population == population, "les gardiens d'un recoin comptent comme une salle");
                        _heroView.SnapTo(den.At(stand));
                        int copper = _purse.Copper;
                        NookOffer(den, _heroView.GlobalPosition)?.Open();
                        Probe(_purse.Copper > copper, "le coffre à l'écart est vide");
                        _choiceMenu.Close();
                        break;
                    case DenSideKind.Wounded:
                        Probe(_stray is not null && NookOffer(den, _heroView.GlobalPosition) is not null, "personne à secourir dans le recoin");
                        _inventory.Add(_itemsById.Values.First(i => i.IsDressing).Id, 1);
                        int points = _guild.RankPoints;
                        Tend(site, nook, 5);
                        Probe(_guild.RankPoints > points && _chronicle.Deeds.Any(d => d.Kind == DeedKind.TendedWounded), "un blessé secouru, et personne ne le sait");
                        break;
                    case DenSideKind.Rest:
                        Probe(NookOffer(den, _heroView.GlobalPosition) is not null, "on ne peut pas s'approcher des braises");
                        _heroHp = 1;
                        _emberOverride = false;
                        Rest(site, nook);
                        Probe(_heroHp > 1 && _combat is null, "les braises ne reposent pas");
                        _emberOverride = null;
                        break;
                    default:
                        Probe(CrawlOffer(den, _heroView.GlobalPosition) is not null, "la fissure ne se voit pas");
                        Squeeze(den, nook.FarSpot, nook);
                        Probe(CrawlOffer(den, _heroView.GlobalPosition) is not null && den.PropAt(nook.FarHole) is not null, "on ne peut pas revenir par la fissure");
                        break;
                }

                _choiceMenu.Close();
                Probe(nook.Side.Kind == DenSideKind.Crawl || (StateOf(site).IsSpent(nook.Index) && NookOffer(den, den.At(stand)) is null), $"le recoin {nook.Side.Kind} sert deux fois");
            }

            LeaveDen();
            _choiceMenu.Close();
        }

        Probe(met.Count == 4, $"on n'a croisé que {met.Count} sortes de recoins");
        _crewOverride = null;
        _living!.Depths.Open(land, before);
    }

    /// <summary>Un bruit de course au loin : il vient voir, sans donner l'alarme, puis retourne à son poste.</summary>
    private async Task ProbeNoise(DenView den, WorldMonster man, DenPost post)
    {
        Calm(man);
        TakePost(man, post);
        _heroView.SnapTo(den.At(den.Plan.Entrance));
        Vec2 heard = den.Plan.Rooms[0].Center - (Vec2.Normalize(den.Plan.Rooms[0].Center) * 4.4f);
        HearBelow(den, man, post.At, den.At(heard));
        Probe(man.Errand.Count > 0, "le garde n'a pas de chemin vers le bruit");
        float nearest = float.MaxValue;
        // Ses yeux restent ouverts : on se tient hors de sa vue, au pied des marches.
        _engageAllowedAt = double.MaxValue;
        for (double until = _time + 25; _time < until && (man.Errand.Count > 0 || man.NoiseAt is not null);)
        {
            nearest = Mathf.Min(nearest, Vec2.Distance(den.On(man.View.GlobalPosition), heard));
            await Frames(1);
        }

        Probe(nearest < 1.6f, $"le garde ne va pas voir le bruit ({nearest:0.0} m)");
        Probe(_denAlarm is null && _combat is null && Vec2.Distance(den.On(man.View.GlobalPosition), post.At) < 0.6f, "le garde ne revient pas à son poste");
        // Une course, hors de sa vue : elle l'attire, elle ne le jette pas sur nous.
        var ears = new Senses(DenSight, 60f, man.Data.HearingRange);
        Perception far = NoticeBelow(den, man, den.On(man.View.GlobalPosition), ears, man.View.GlobalPosition - (man.View.Forward * man.Data.HearingRange * 1.4f), HeroPace.Sprinting);
        Probe(far.Loudness > 0f && far.Ceiling < 1f, "un bruit dans son dos suffit à donner l'alarme");
        _engageAllowedAt = 0;
    }

    /// <summary>Les bêtes vivent loin des chemins, les brigands au bord ; une bête en chasse s'arrête au bord et renonce.</summary>
    private void ProbeRoadside()
    {
        List<WorldMonster> beasts = _monsters.Where(m => m.ShunsRoads).ToList();
        int near = beasts.Count(m => NearRoad(m.Home));
        Log.Info(LogCategory, $"Au bord d'un chemin : {near} bête(s) sur {beasts.Count}, {_lookouts.Count} guetteur(s).");
        Probe(_lookouts.Count > 0 && _lookouts.All(m => NearRoad(m.Home) && !m.ShunsRoads), "aucun brigand ne guette le chemin");
        Probe(near * 10 <= beasts.Count, $"{near} bêtes sur {beasts.Count} vivent au bord d'un chemin");
        WorldMonster? beast = beasts.FirstOrDefault(m => !m.Busy && m.Data.Temperament == Temperament.Aggressive);
        HexCoord road = HexCoord.Range(_heroCell, 14).FirstOrDefault(c => NearRoad(c, reach: 0) && !InCampZone(c), HexCoord.Zero);
        if (beast is null || road == HexCoord.Zero)
        {
            return;
        }

        (Vector3 at, HexCoord cell) = (beast.View.GlobalPosition, beast.Cell);
        beast.Awareness.Alert();
        beast.Hunting = true;
        beast.Cell = road;
        StopAtRoadside(beast, new Prey(Grid.CellToWorld(road), road, HeroPace.Walking, 1, false, null, false));
        Probe(!beast.Hunting && beast.HomingUntil > _time, "une bête poursuit jusque sur le chemin");
        (beast.Cell, beast.HomingUntil) = (cell, 0);
        beast.View.SnapTo(at);
    }

    /// <summary>Développement, « --show=leap[:secondes] » : le bond dans le dos d'une bête, figé à ce moment du saut (sans rien : jusqu'au combat).</summary>
    private async Task ShowLeap(float at)
    {
        WorldMonster prey = _monsters.First(m => !m.Busy && m.Data.Id != "training_dummy" && !InCampZone(m.Cell) && !InVillage(m.Cell) && CellBeside(m) is not null);
        prey.NextThinkAt = _time + 600;
        Vector3 behind = Grid.OnGround(prey.View.GlobalPosition - (prey.View.Forward * 3.6f));
        _heroView.SnapTo(behind);
        _heroCell = Grid.WorldToCell(behind);
        _heroView.FaceNow(prey.View.GlobalPosition);
        RefreshFog(force: true);
        CameraRig.RestoreYaw(_heroView.Rotation.Y + 1.7f);
        CameraRig.SnapTo(behind);
        CameraRig.CloseUp(behind + Vector3.Up + (prey.View.Forward * 1.6f), 5f);
        await ToSignal(GetTree().CreateTimer(1.0), SceneTreeTimer.SignalName.Timeout);
        prey.Awareness.Reset();
        _engageAllowedAt = 0;
        Crouch(true);
        await Frames(4);
        Attack(prey);
        for (int i = 0; i < 600 && _combat is null && (_leap?.Age ?? 0f) < at; i++)
        {
            await Frames(1);
        }

        Log.Info(LogCategory, $"Bond : {_leap?.Age ?? -1f:0.00} s, à {_heroView.GlobalPosition.Y - Grid.OnGround(_heroView.GlobalPosition).Y:0.00} m du sol, combat {(_combat is null ? "pas encore" : "engagé")}.");
        if (_combat is null)
        {
            GetTree().Paused = true;
        }
    }

    /// <summary>Au fond du repaire : personne ne nous attend, on peut frapper dans le dos, et se montrer donne l'alarme.</summary>
    private async Task ProbeSneak()
    {
        DenView den = _den!;
        (WorldMonster man, _, DenPost post) = _guards.First(g => g.Post.Task is not (DenTask.Watch or DenTask.Doze));
        _engageAllowedAt = 0;
        Crouch(true);
        Probe(Villagers.All(v => !v.View.Visible), "les habitants du village se voient depuis le repaire");
        Probe(_crouching && _heroView.Sneaking && HeroSpeed < WalkSpeed * 0.6f, "le héros ne s'accroupit pas");
        Vec2 back = post.At - (DenPlan.Forward(post.Yaw) * 1.9f);
        _heroView.SnapTo(den.At(back));
        // En temps de jeu, pas en images : sans fenêtre, une image ne dure presque rien.
        for (double until = _time + 0.3; _time < until;)
        {
            await Frames(1);
        }

        Probe(!man.Awareness.Alerted && _combat is null, "accroupi dans son dos, le bandit nous repère quand même");
        Offer? offer = FindOffer();
        Probe(offer is { Hold: > 0f } && offer.Text.Contains("surprise", StringComparison.Ordinal), $"on ne propose pas de frapper par surprise ({offer?.Text})");
        Probe(Stalking.IsSneakAttack(Pace, man.Awareness.Alerted), "le coup ne partirait pas de l'ombre");
        Probe(_heroView.CanPlay(LeapClip), "le héros n'a pas de geste pour bondir");

        await ProbeNoise(den, man, post);

        // Debout, en pleine lumière, juste sous ses yeux : toute la salle est debout.
        Crouch(false);
        _heroView.SnapTo(den.At(post.At + (DenPlan.Forward(post.Yaw) * 1.5f)));
        for (double until = _time + 4.0; _time < until && _denAlarm is null && _combat is null;)
        {
            await Frames(1);
        }

        DenRoom? room = _denAlarm is { } caller ? _guards.First(g => g.Man == caller).Room : null;
        Probe(room is not null && _guards.Where(g => g.Room == room).All(g => g.Man.Awareness.Alerted), "se montrer ne donne pas l'alarme");
        _denAlarm = null;
        _engageAllowedAt = double.MaxValue;
        foreach ((WorldMonster friend, _, DenPost where) in _guards)
        {
            Calm(friend);
            TakePost(friend, where);
        }

        _heroView.SnapTo(den.At(den.Plan.Entrance));
        await Frames(2);
    }

    private async Task ProbeEscort(Journey trip)
    {
        Caravan? caravan = MeetCaravan(trip);
        Probe(caravan is not null, "la carriole n'attend pas au portail");
        if (caravan is null)
        {
            return;
        }

        Probe(caravan.Road.Zip(caravan.Road.Skip(1), (a, b) => a.DistanceTo(b)).Max() < 4f && _settlements.All(s => caravan.Road.All(p => Flat2(p - Grid.CellToWorld(s.Cell)).Length() > 27f)), "la route traverse un village ou saute");
        Probe(CaravanOffer(_heroView.GlobalPosition) is not null, "on ne peut pas parler au marchand");
        SetOff(caravan, ride: true);
        Probe(InCart && caravan.Escorted, "on ne monte pas dans la carriole");
        await Frames(4);
        Probe(_heroView.GlobalPosition.DistanceTo(caravan.View.Seat) < 0.6f, "le héros n'est pas assis sur le banc");
        bool fought = false;
        double speed = Engine.TimeScale;
        Engine.TimeScale = 5;
        ulong limit = Time.GetTicksMsec() + 60000;
        while (caravan.Escorted && Time.GetTicksMsec() < limit)
        {
            if (_combat is not null)
            {
                fought = true;
                Engine.TimeScale = 1;
                await PlayFight(60);
                Engine.TimeScale = 5;
            }

            await Frames(1);
        }

        Engine.TimeScale = speed;
        Probe(fought, "les bandits n'ont pas tendu d'embuscade");
        Probe(!caravan.Escorted && !InCart, $"l'escorte n'arrive jamais ({caravan.At:0} m sur {caravan.Length:0}, hameau {InHamlet}, fenêtre {MenuOpen}, combat {_combat is not null}, embuscade {_living!.JourneyFor(trip.EscortId)?.AmbushAt:0.00})");
        Probe(_guild.Quests.Any(q => q.Id == trip.EscortId) && StatusNow(_guild.Quests.First(q => q.Id == trip.EscortId)) == QuestStatus.Ready, "l'escorte arrivée ne compte pas");
        Probe(Flat2(_heroView.GlobalPosition - Grid.CellToWorld(_settlements[1].Cell)).Length() < 40f, "la carriole ne mène pas à l'autre village");
    }

    /// <summary>S'éloigner prévient, laisse du temps, puis fait perdre la quête.</summary>
    private async Task ProbeAbandon(Journey trip)
    {
        if (MeetCaravan(trip) is not { } caravan)
        {
            Probe(false, "pas de seconde carriole");
            return;
        }

        SetOff(caravan, ride: false);
        Probe(!InCart, "suivre fait monter dans la carriole");
        _heroView.SnapTo(caravan.Road[0] + ((caravan.Road[0] - caravan.Road[^1]) with { Y = 0f }).Normalized() * 30f);
        await Frames(3);
        Probe(caravan is { AloneSince: not null, Escorted: true }, "on perd l'escorte sans avertissement");
        caravan.AloneSince = _time - EscortGrace - 1;
        await Frames(2);
        Probe(!caravan.Escorted && _guild.ActiveQuests.All(q => q.Id != trip.EscortId), "abandonner le marchand ne coûte rien");
    }

    /// <summary>Trois jours loin du jeu : le monde a vécu, l'escorte et le repaire promis attendent toujours.</summary>
    private void ProbeAbsence()
    {
        Journey trip = StageBandits();
        BanditCamp camp = _living!.Camp!;
        var promised = new QuestDefinition(trip.EscortId, "Escorte", string.Empty, QuestKind.Escort, trip.EscortId, 1, AdventurerRank.F, 10, 10, 1, 0);
        var raid = promised with { Id = camp.QuestId, Kind = QuestKind.Raid, TargetId = camp.QuestId };
        foreach (QuestDefinition quest in new[] { promised, raid })
        {
            _guild.Post(quest);
            _guild.Accept(quest.Id, _inventory, PlaySeconds);
        }

        double hour = DayClock.Hour(PlaySeconds);
        int step = _living.LastStep;
        _daysAway = WorldCatchUp.MaxDays;
        Simulation.Saves.SaveGame later = WorldCatchUp.Skip(CaptureSave(), _daysAway);
        _playSecondsAtLoad += later.World.PlaySeconds - PlaySeconds;
        _livingSave = later.World.Living;
        _ = WakeWorld();
        Probe(_living.LastStep >= step + (WorldCatchUp.MaxDays * 4), $"le monde n'a pas vécu pendant l'absence ({step} → {_living.LastStep})");
        Probe(System.Math.Abs(DayClock.Hour(PlaySeconds) - hour) < 0.1, "on ne revient pas à la même heure");
        Probe(_living.Camp == camp, "le repaire promis au héros a changé pendant l'absence");
        Probe(new[] { promised, raid }.All(q => _guild.ActiveQuests.Any(a => a.Id == q.Id) && !IsOver(q)), "une quête du héros s'est perdue pendant l'absence");
        _guild.Abandon(promised.Id);
        _guild.Abandon(raid.Id);
    }

    private void ProbeStables()
    {
        foreach (Settlement village in _settlements.Where(s => !s.Data.IsFallen))
        {
            StandOn(village.Cell);
            Vector3 gate = Hamlet!.ToGlobal(new Vector3(0f, 0f, Hamlet.Plan.Edge - 0.5f));
            Marker3D? door = Hamlet.GetNodeOrNull<Marker3D>("Interactions/StableDoor");
            Probe(door is not null && Hamlet.CanReach(gate, door.GlobalPosition), $"{village.Data.Name} : l'écurie est inaccessible");
        }

        _purse.Earn(5000);
        double before = SackCapacity;
        float walk = HeroSpeed;
        BuyHorse();
        StepOut();
        StandOn(_ruins[0]);
        MountUp();
        Probe(_riding && _horse is not null && SackCapacity > before && HeroSpeed > walk, "le cheval ne porte rien ou ne va pas plus vite");
        Dismount();
        Probe(!_riding && _horse is null, "on ne descend pas de cheval");
    }

    /// <summary>Scènes de capture du monde vivant ; faux si ce n'en est pas une.</summary>
    private async Task<bool> ShowLiving(string scene)
    {
        if (scene.Split(':') is [("gate" or "gatefull" or "gatemenu" or "dungeoncrew" or "dungeon" or "dungeonfight" or "dungeonend" or "dungeonmaster" or "cache" or "wounded" or "rest" or "crawl" or "fork" or "farcrawl" or "corner" or "side") and var what, var number])
        {
            ShowDungeon(what, _dungeonSites[int.Parse(number, System.Globalization.CultureInfo.InvariantCulture)]);
            return true;
        }

        // « fish » : une ligne à l'eau ; « fish:bite », « fish:fight » : l'instant voulu, qui dure.
        if (scene.Split(':')[0] == "fish")
        {
            ShowFishing(scene.Split(':').ElementAtOrDefault(1) ?? string.Empty);
            return true;
        }

        // « fight:open », far, tired, refused ou engaged : l'icône de chaque état.
        if (scene.Split(':') is ["fight", var state])
        {
            _engageAllowedAt = double.MaxValue;
            if (StageFight(state == "far" ? 17f : 8f) is { } fight)
            {
                if (state == "tired")
                {
                    _stamina.Tire(_stamina.Max);
                }
                else if (state == "refused")
                {
                    _partyMoods[fight.Party.Data.Name] = -PartyHelp.MoodLimit;
                }
                else if (state == "engaged")
                {
                    _pendingFights.Remove(fight);
                    _brawls.Add(new Brawl(fight.At, Beasts: false));
                }

                Vector3 look = fight.At - _heroView.GlobalPosition;
                _heroView.FaceNow(fight.At);
                CameraRig.RestoreYaw(Mathf.Atan2(-look.X, -look.Z));
                CameraRig.SnapTo(_heroView.GlobalPosition);
            }

            return true;
        }

        if (scene.Split(':') is ["trace", var beast])
        {
            ShowTraceOf(beast);
            return true;
        }

        if (scene.Split(':') is ["encounter", var id])
        {
            PlaceEncounter(Catalog.Encounters.First(e => e.Id == id));
            Vector3 at = _encounterView!.GlobalPosition;
            _heroView.SnapTo(Grid.OnGround(at + new Vector3(2.5f, 0f, 3.6f)));
            _heroView.FaceNow(at);
            _engageAllowedAt = double.MaxValue;
            CameraRig.SnapTo(_heroView.GlobalPosition);
            RefreshFog(force: true);
            _encounterView.Visible = true;
            return true;
        }

        if (scene is not ("lair" or "den" or "denroom" or "sneak" or "wayout" or "denfight" or "chest" or "cart" or "ride" or "escort" or "ambush" or "horse" or "stable" or "carcass" or "caravan" or "quests"))
        {
            return false;
        }

        Journey trip = StageBandits(6);
        switch (scene)
        {
            case "lair":
                StandOn(_living!.Camp!.Cell);
                RefreshLair();
                _engageAllowedAt = double.MaxValue;
                _heroView.SnapTo(Grid.OnGround(_lairView!.ToGlobal(new Vector3(-0.3f, 0f, -1.7f))));
                CameraRig.RestoreYaw(_lairView.Rotation.Y + Mathf.Pi);
                CameraRig.SnapTo(_heroView.GlobalPosition);
                RefreshFog(force: true);
                RefreshLair();
                break;
            case "den" or "denroom" or "denfight" or "chest" or "sneak" or "wayout":
                StandOn(_living!.Camp!.Cell);
                EnterDen();
                DenRoom room = scene == "chest" ? _den!.Plan.Rooms[^1] : _den!.Plan.Rooms[0];
                _engageAllowedAt = double.MaxValue;
                if (scene != "den")
                {
                    _heroView.SnapTo(_den.At(room.Center));
                }

                if (scene == "wayout")
                {
                    // Comme en revenant des salles.
                    _heroView.SnapTo(_den.At(new System.Numerics.Vector2(0f, -1.2f)));
                    _heroView.FaceNow(_den.At(_den.Plan.WayOut));
                    CameraRig.RestoreYaw(Mathf.Pi);
                    CameraRig.SnapTo(_heroView.GlobalPosition);
                }

                if (scene == "sneak")
                {
                    // Accroupi dans le dos d'un bandit occupé (pas aux dés : son partenaire nous ferait face).
                    DenPost seat = _guards.Select(g => g.Post).FirstOrDefault(p => p.Task is DenTask.Drink or DenTask.Rummage or DenTask.Idle) ?? _guards[0].Post;
                    Crouch(true);
                    _heroView.SnapTo(_den.At(seat.At - (DenPlan.Forward(seat.Yaw) * 1.7f)));
                    _heroView.FaceNow(_den.At(seat.At));
                    CameraRig.RestoreYaw(seat.Yaw + 0.7f);
                    CameraRig.SnapTo(_heroView.GlobalPosition);
                }

                if (scene == "denfight")
                {
                    FightRoom(_guards[0].Man, surprise: true);
                }

                break;
            case "horse" or "ride":
                _ownsHorse = true;
                StandOn(_ruins[0].Neighbors().First(IsLand));
                MountUp();
                RefreshFog(force: true);
                CameraRig.RestoreYaw(Mathf.DegToRad(scene == "ride" ? 100f : 215f));
                CameraRig.ZoomTo(6f);
                CameraRig.SnapTo(_heroView.GlobalPosition);
                break;
            case "carcass":
                StandOn(_ruins[0].Neighbors().First(IsLand));
                _carcasses.Add(new Carcass("ice_bear", _heroCell.Q, _heroCell.R, 4, PlaySeconds));
                RefreshFog(force: true);
                RefreshCarcasses();
                CameraRig.SnapTo(_heroView.GlobalPosition);
                CameraRig.ZoomTo(7f);
                break;
            case "quests":
                // Trois papiers du tableau, dont un entamé : la ligne de quête sous le cadre du héros.
                foreach (QuestDefinition paper in _guild.Quests.Where(q => q.Kind == QuestKind.Hunt).Take(3).ToList())
                {
                    _guild.Accept(paper.Id, _inventory, PlaySeconds);
                }

                _guild.RecordKill(_guild.ActiveQuests.First().TargetId);
                RefreshTracking();
                break;
            case "stable":
                StandOn(_settlements[0].Cell);
                EnterHamlet();
                _heroView.SnapTo(Hamlet!.GetNode<Marker3D>("Interactions/StableDoor").GlobalPosition);
                break;
            default:
                if (MeetCaravan(trip) is not { } caravan)
                {
                    Log.Error(LogCategory, "Pas de carriole à montrer.");
                    break;
                }

                if (scene == "caravan")
                {
                    OpenCaravan(caravan);
                }
                else if (scene != "cart")
                {
                    SetOff(caravan, ride: true);
                    caravan.At = caravan.Length * (scene == "ambush" ? 0.48f : 0.25f);
                    if (scene == "escort")
                    {
                        CameraRig.ZoomTo(9f);
                    }
                }

                break;
        }

        return true;
    }
}
