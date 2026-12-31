using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.Town;
using Isekai.Presentation.UI;
using Isekai.Simulation.Common;
using Isekai.Simulation.Town;
using Isekai.Simulation.World;

namespace Isekai.Presentation.World;

/// <summary>
/// Les fêtes de saison (notes de conception §11) : une par saison, sur la place. Un décor, un air de musique, des plats, un
/// jeu d'adresse, un marchand de passage. Les gens en parlent les jours d'avant ; aucun avis ne l'annonce.
/// </summary>
public partial class WorldController
{
    /// <summary>Emplacement du décor de fête dans le village.</summary>
    private const string FeastPiece = "feast";

    /// <summary>Un essai au jeu d'adresse.</summary>
    private const int FairPrice = 5;

    /// <summary>Essais par jour de fête.</summary>
    private const int FairTries = 3;

    /// <summary>Jusqu'où la musique de la place remplace celle du village.</summary>
    private const float BandReach = 26f;

    private FairMenu? _fairMenu;
    private Season? _feastOverride;
    private bool _feastAsked;
    private AudioStreamPlayer3D? _band;
    private int _nextTune;

    /// <summary>La fête d'aujourd'hui au village d'ici, ou rien. « --festival=winter » : tout le temps (essais).</summary>
    private FestivalResource? FeastToday
    {
        get
        {
            if (!_feastAsked)
            {
                _feastAsked = true;
                _feastOverride = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--festival=", StringComparison.Ordinal)) is { } arg && Enum.TryParse(arg["--festival=".Length..], ignoreCase: true, out Season season) ? season : null;
            }

            return _feastOverride is null && !FestivalClock.IsFeastDay(Today, FeastDay) ? null : FeastOf(_feastOverride ?? WeatherClock.SeasonOf(Today));
        }
    }

    private int FeastDay => Village?.FeastDay ?? FestivalClock.FeastDay;

    private FestivalResource? FeastOf(Season season) => _here is { } here && (!here.Data.IsFallen || LifeOf(here) == VillageLife.Town) ? here.Data.Festivals.FirstOrDefault(f => f.IsIn(season)) : null;

    /// <summary>La fête bat son plein.</summary>
    private FestivalResource? FeastNow => WorldHour is >= FestivalClock.From and < FestivalClock.To ? FeastToday : null;

    /// <summary>On entend l'orchestre : pas d'autre musique par-dessus.</summary>
    private bool NearTheBand => _band is { Playing: true } band && band.GlobalPosition.DistanceTo(_heroView.GlobalPosition) < BandReach;

    /// <summary>Ce que fait cet habitant à cette heure, fête comprise. Ceux qui servent en salle restent à leur poste.</summary>
    private ScheduleEntry? EntryOf(Villager villager, double hour)
    {
        ScheduleEntry? now = Routine.Current(villager.Schedule, hour);
        return villager.Data.Post.Length > 0 || FeastToday is null || Hamlet?.PieceAt(FeastPiece) is null
            ? now
            : FestivalClock.During(now, hour, villager.Data.IsTrader || villager.Data.ServiceLabel.Length > 0 || villager.Data.Teaches.Count > 0);
    }

    /// <summary>Le décor et les gens de passage arrivent avec la fête et repartent avec elle.</summary>
    private void TickFestival(Settlement here, HamletView hamlet)
    {
        FestivalResource? feast = FeastToday;
        bool ready = Show(here, hamlet, FeastPiece, feast?.Scene);
        if (feast is not null && ready && here.Villagers.Count > 0)
        {
            foreach (VillagerResource guest in new[] { feast.Merchant, feast.Musician }.OfType<VillagerResource>().Where(g => here.Villagers.All(v => v.Data.Id != g.Id)))
            {
                Settle(guest, here.Data.Villagers.Count + 1);
            }
        }
        else if (feast is null)
        {
            var guests = here.Data.Festivals.SelectMany(f => new[] { f.Merchant?.Id, f.Musician?.Id }).ToHashSet();
            foreach (Villager gone in here.Villagers.Where(v => guests.Contains(v.Data.Id) && !v.View.Visible).ToList())
            {
                here.Villagers.Remove(gone);
                gone.View.QueueFree();
            }
        }

        TickCrowd(here, hamlet, ready ? feast : null);
        TickBand(here);
    }

    private readonly List<UnitView> _feastCrowd = new();

    /// <summary>Ceux des fermes d'alentour prennent les places libres, le temps de la fête.</summary>
    private void TickCrowd(Settlement here, HamletView hamlet, FestivalResource? feast)
    {
        if (feast is null)
        {
            _feastCrowd.ForEach(c => c.QueueFree());
            _feastCrowd.Clear();
            return;
        }

        int seats = hamlet.FeastSeats;
        if (_feastCrowd.Count == 0 && seats > 0 && here.Villagers.Count > 0)
        {
            var taken = here.Villagers.Where(v => v.Data.Post.Length == 0).Select(v => v.Index % seats).ToHashSet();
            foreach ((UnitVisualResource look, int seat) in feast.Crowd.Zip(Enumerable.Range(0, seats).Where(s => !taken.Contains(s)).OrderBy(s => (s * 7) % seats)))
            {
                UnitView view = UnitView.Create(look, $"feast_{seat}");
                AddChild(view);
                view.SnapTo(hamlet.PlacePosition(FestivalClock.Place, seat));
                view.FaceNow(view.GlobalPosition + (hamlet.FacingAt(FestivalClock.Place, seat) ?? Vector3.Back));
                _feastCrowd.Add(view);
            }
        }

        RefreshCrowd();
    }

    private void RefreshCrowd() => _feastCrowd.ForEach(c => c.Visible = _combat is null && !InDen && FeastNow is not null);

    /// <summary>L'air vient de l'estrade : on l'entend de loin, et mieux de près.</summary>
    private void TickBand(Settlement here)
    {
        Villager? player = FeastNow is { Musician: { } who } ? here.Villagers.FirstOrDefault(v => v.Data.Id == who.Id) : null;
        bool plays = player is { View.Visible: true, Current.Place: "feast_stage" } && _combat is null && !Indoors && FeastNow!.Tunes.Count > 0
            && player.View.GlobalPosition.DistanceTo(Hamlet!.PlacePosition("feast_stage", 0)) < 1.5f;
        if (!plays)
        {
            _band?.Stop();
            return;
        }

        if (_band is null)
        {
            _band = new AudioStreamPlayer3D { Name = "Band", Bus = AudioService.MusicBus, UnitSize = 9f, MaxDb = 2f, PanningStrength = 0.7f, AttenuationFilterCutoffHz = 20500f };
            AddChild(_band);
        }

        player!.View.Posture = "Lute_Play";
        _band.GlobalPosition = player.View.GlobalPosition + Vector3.Up;
        if (!_band.Playing)
        {
            AudioStream tune = FeastNow!.Tunes[_nextTune++ % FeastNow.Tunes.Count];
            if (tune is AudioStreamOggVorbis ogg)
            {
                ogg.Loop = false;
            }

            _band.Stream = tune;
            _band.Play();
        }
    }

    // ───────────────────────────── Ce qu'on en dit ─────────────────────────────

    /// <summary>Pendant la fête, on parle d'elle ; les deux jours d'avant, un habitant sur deux aussi.</summary>
    private string? FeastTalk(Villager villager)
    {
        if (FeastNow is { } feast)
        {
            return villager.Data.Id == feast.Merchant?.Id ? $"« {feast.MerchantHello} »"
                : villager.Current?.Place != FestivalClock.Place || feast.Hello.Length == 0 ? null
                : $"« {feast.Hello[villager.Index % feast.Hello.Length]} »";
        }

        int wait = FestivalClock.DaysUntil(Today, FeastDay);
        if (wait is not (1 or 2) || _feastOverride is not null || FeastOf(WeatherClock.SeasonOf(Today + wait)) is not { Coming.Length: > 0 } next || Draw.For(Seed, "feast-" + villager.Data.Id, Today).Next(0, 2) != 0)
        {
            return null;
        }

        string text = next.Coming[villager.Index % next.Coming.Length].Replace("{quand}", wait == 1 ? "demain" : "après-demain");
        return $"« {char.ToUpperInvariant(text[0])}{text[1..]} »";
    }

    private IEnumerable<MenuChoice> FeastChoices(Villager villager)
    {
        if (FeastNow is { } feast && villager.Data.Id == feast.Merchant?.Id)
        {
            yield return new MenuChoice("LA CARRIOLE", () =>
            {
                OpenFeastGoods(villager, feast);
                return null;
            }, true, "Des choses qu'on ne trouve pas ici d'habitude. Demain, la carriole sera loin.");
        }
    }

    // ───────────────────────────── Marchand, table, jeu ─────────────────────────────

    /// <summary>Ce que le héros a fait aujourd'hui : la page d'une autre fête ne compte plus.</summary>
    private FestivalSave FeastPage => _here!.Festival.Day == Today ? _here.Festival : new FestivalSave { Day = Today };

    private void OpenFeastGoods(Villager merchant, FestivalResource feast)
        => _choiceMenu.Open($"{merchant.Data.Name} · {merchant.Data.Role}", "« Regarde avec les yeux. Les mains, c'est après avoir payé. »", () => feast.Goods.Select(good =>
        {
            int left = good.Value - FeastPage.Bought.GetValueOrDefault(good.Key);
            int price = MerchantStore.PriceOf(_itemsById[good.Key].BuyPrice, _itemsById[good.Key].Price);
            return new MenuChoice(left > 0 ? $"{ItemName(good.Key).ToUpperInvariant()} ×{left}  ·  {Coins.Text(price).ToUpperInvariant()}" : $"{ItemName(good.Key).ToUpperInvariant()}  ·  VENDU", () => BuyAtFeast(good.Key, price), left > 0 && _purse.Copper >= price, _itemsById[good.Key].Description);
        }).ToList(), "banner_trade");

    private string? BuyAtFeast(string item, int price)
    {
        if (!_purse.TrySpend(price))
        {
            return null;
        }

        FestivalSave page = FeastPage;
        _here!.Festival = page with { Bought = new Dictionary<string, int>(page.Bought) { [item] = page.Bought.GetValueOrDefault(item) + 1 } };
        _inventory.Add(item, 1);
        Game.Instance.Audio.Play(Sfx.Coins);
        RefreshExplorationHud();
        SaveNow();
        return $"« Et voilà. Pas d'échange, pas de retour, et pas de pluie, j'espère. » {ItemName(item)} dans le sac. {BurdenText}";
    }

    private void OpenBanquet()
    {
        _heroView.PlayIdle();
        if (FeastNow is not { } feast)
        {
            _choiceMenu.Open("La grande table", "Les bancs sont encore humides, les nappes pliées. Il est trop tôt, ou trop tard.", () => new List<MenuChoice>(), "banner_village");
            return;
        }

        _choiceMenu.Open($"{feast.Name} · la grande table", "Quelqu'un se pousse pour te faire une place. Personne ne demande qui tu es, tout le monde le sait.", () => feast.Dishes.Select(dish =>
        {
            string effects = string.Join("  ·  ", new[] { ItemText.Stats(dish.ToMeal().Stats), dish.Fatigue < 1f ? $"Fatigue −{Mathf.RoundToInt((1f - dish.Fatigue) * 100f)} %" : string.Empty }.Where(e => e.Length > 0));
            return new MenuChoice($"{dish.Name.ToUpperInvariant()}  ·  {Coins.Text(dish.Price).ToUpperInvariant()}", () => Eat(dish, dish.Price), _purse.Copper >= dish.Price && ActiveMeal?.Id != dish.Id, $"{effects}\n{dish.Description}") { Glyph = "food" };
        }).ToList(), "banner_village");
    }

    private void OpenFair()
    {
        _heroView.PlayIdle();
        if (FeastNow is not { } feast)
        {
            _choiceMenu.Open("La cible", "Personne pour tenir les comptes. La cible attend, elle a l'habitude.", () => new List<MenuChoice>(), "banner_village");
            return;
        }

        int beat = FairGame.ScoreToBeat(Seed, Today);
        FestivalSave page = FeastPage;
        string best = page.Tries == 0 ? string.Empty : $"\nTon meilleur score : {page.Best}.";
        _choiceMenu.Open(feast.GameName, $"{feast.GameText}\nÀ battre : {feast.Champion}, {beat} points.{best}", () =>
        {
            FestivalSave now = FeastPage;
            return new List<MenuChoice>
            {
                new(now.Tries >= FairTries ? "TERMINÉ" : $"JOUER  ·  {Coins.Text(FairPrice).ToUpperInvariant()}", () =>
                {
                    PlayFair(feast, beat);
                    return null;
                }, now.Tries < FairTries && _purse.Copper >= FairPrice, now.Tries >= FairTries ? "Plus d'essai aujourd'hui." : $"Cinq coups. Essai {Math.Min(now.Tries + 1, FairTries)} sur {FairTries}. Le prix : {ItemName(feast.Prize)}."),
            };
        }, "banner_village");
    }

    private void PlayFair(FestivalResource feast, int beat)
    {
        if (!_purse.TrySpend(FairPrice))
        {
            return;
        }

        FestivalSave page = FeastPage;
        _here!.Festival = page with { Tries = page.Tries + 1 };
        var game = new FairGame(feast.ToRules(), Seed, Today, page.Tries);
        RefreshExplorationHud();
        _choiceMenu.Close();
        _fairMenu?.Play(game, feast, beat, () => SettleFair(feast, game.Total, beat));
    }

    /// <summary>Partie finie : le score, et le prix la première fois qu'on bat le champion.</summary>
    private string SettleFair(FestivalResource feast, int total, int beat)
    {
        FestivalSave page = FeastPage;
        bool wins = total > beat && !page.Won;
        _here!.Festival = page with { Best = Math.Max(page.Best, total), Won = page.Won || wins };
        if (wins)
        {
            _inventory.Add(feast.Prize, 1);
            _here.Standing = Standing.Shift(_here.Standing, 1);
            RememberDeed(DeedKind.FairWon, feast.Name);
        }

        RefreshExplorationHud();
        SaveNow();
        return wins ? $"Tu bats {feast.Champion}. On applaudit, et tu repars avec : {ItemName(feast.Prize)}."
            : total > beat ? "Encore mieux que l'autre fois. Le prix, lui, est déjà dans ton sac."
            : total == beat ? $"Égalité avec {feast.Champion}. Et en cas d'égalité, c'est le village qui gagne."
            : $"{feast.Champion} garde sa place. Pour l'instant.";
    }
}
