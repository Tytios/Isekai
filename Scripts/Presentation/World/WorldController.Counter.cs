using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.Town;
using Isekai.Presentation.UI;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Common;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Town;
using Isekai.Simulation.World;

namespace Isekai.Presentation.World;

/// <summary>
/// Le comptoir de la guilde (notes de conception §10.5). La réceptionniste valide les papiers arrachés
/// au tableau, reçoit les quêtes remplies et reprend celles auxquelles on renonce.
/// </summary>
/// <remarks>
/// Tout passe par elle : tant qu'un papier n'est pas validé, rien ne compte. C'est le moment où le jeu
/// donne un conseil, dans la bouche de quelqu'un qui s'inquiète pour le héros.
/// </remarks>
public partial class WorldController
{
    /// <summary>Le héros a perdu une quête dans un combat : la réceptionniste l'apprend.</summary>
    private bool _fellLately;

    private Camera3D? _counterView;

    private void OpenCounter(Villager clerk)
    {
        LookAtClerk(clerk);
        _receipt.Clear();
        _ = clerk.View.PlayAction("Greet_Bow");
        _choiceMenu.Open($"{clerk.Data.Name} · l'accueil", Greeting(), () => CounterChoices(clerk), "banner_village", aside: true, needs: () => _receipt);
    }

    /// <summary>
    /// Pendant la conversation, on voit la réceptionniste par les yeux du héros, accoudé au comptoir.
    /// La vue revient dès que la fenêtre se ferme.
    /// </summary>
    private void LookAtClerk(Villager clerk)
    {
        if (_counterView is null)
        {
            _counterView = new Camera3D { Name = "CounterView", Fov = 40f, Near = 0.05f, HOffset = 0.62f };
            AddChild(_counterView);
            // Un choix ferme puis rouvre la fenêtre dans la même image : on attend la fin de l'image.
            _choiceMenu.VisibilityChanged += () => Callable.From(LeaveClerk).CallDeferred();
        }

        _counterView.Environment = Camera.Environment;
        _counterView.Attributes = Game.Instance.Settings is { SoftBackdrop: true, Quality: not GraphicsQuality.Light } ? new CameraAttributesPractical { DofBlurFarEnabled = true, DofBlurFarDistance = 2.4f, DofBlurFarTransition = 1.2f, DofBlurAmount = 0.12f } : null;
        _counterView.CullMask = Camera.CullMask;
        Vector3 face = clerk.View.GlobalPosition + (Vector3.Up * 1.27f);
        _counterView.LookAtFromPosition(face + new Vector3(0.05f, 0.12f, 2.05f), face);
        _counterView.MakeCurrent();
        _heroView.Visible = false;
        Hud.Visible = false;
        _objective.Visible = false;
    }

    private void LeaveClerk()
    {
        if (_counterView?.Current == true && !_choiceMenu.IsOpen)
        {
            Camera.MakeCurrent();
            _heroView.Visible = true;
            Hud.Visible = true;
            RefreshObjective();
        }
    }

    /// <summary>Deux papiers en main, au comptoir (captures d'écran).</summary>
    private void DemoCounter()
    {
        foreach (string id in new[] { "gather_herbs", "hunt_goblins" })
        {
            _guild.Accept(id, _inventory, PlaySeconds);
        }

        OpenCounter(Villagers.First(v => v.Data.Post == "desk"));
    }

    private string Greeting()
    {
        if (Village?.Counter is not { } talk)
        {
            return string.Empty;
        }

        if (_lapsed.Count > 0)
        {
            // Le monde n'attend pas : on ne le lui a pas annoncé en pleine forêt, on le lui dit ici.
            string gone = string.Join(", ", _lapsed.Select(l => $"« {l} »"));
            int paid = 4 * _lapsed.Count;
            _lapsed.Clear();
            _purse.Earn(paid);
            return $"« Pour {gone}, ne cherchez plus : c'est réglé, et sans vous. Ça arrive. Prenez ces {Coins.Text(paid)} pour vos semelles. »";
        }

        if (_fellLately)
        {
            _fellLately = false;
            return Say(talk.Fallen);
        }

        if (_guild.Exam is null && ExamFor(_guild.OpenExam) is { } exam)
        {
            return $"« Rang {exam.Rank} : il ne manque qu'une chose, vous voir le mériter. L'épreuve est ouverte. »";
        }

        List<QuestStatus> held = _guild.ActiveQuests.Select(StatusNow).ToList();
        return Say(held.Contains(QuestStatus.Ready) ? talk.Ready
            : _heroHp < MaxHeroHp * 0.5f ? talk.Hurt
            : DayClock.IsNight(WorldHour) ? talk.Night
            : talk.Day);
    }

    private QuestStatus StatusNow(QuestDefinition quest) => _guild.StatusOf(quest, _inventory, PlaySeconds);

    private string Say(string[] lines) => lines.Length == 0 ? string.Empty : $"« {lines[_talkRandom.Next(0, lines.Length)]} »";

    private List<MenuChoice> CounterChoices(Villager clerk)
    {
        // À chaque sujet son onglet : tout sur une page, on ne lisait plus rien (retour de l'auteur, 30/12/2026).
        var choices = new List<MenuChoice>();
        foreach (QuestDefinition quest in _guild.ActiveQuests.OrderBy(q => StatusNow(q) == QuestStatus.Ready ? 0 : 1))
        {
            switch (StatusNow(quest))
            {
                case QuestStatus.Ready:
                    choices.Add(new MenuChoice(quest.Title.ToUpperInvariant(), () =>
                    {
                        Stamp(clerk);
                        return TurnInQuest(quest.Id) ?? "Il manque quelque chose.";
                    }, true, TargetText(quest)) { Glyph = "check" });
                    if (QuestSource(quest.Id) is { Bidder.Length: > 0 } wanted)
                    {
                        choices.Add(new MenuChoice(wanted.Bidder.ToUpperInvariant(), () =>
                        {
                            Stamp(clerk);
                            return TurnInQuest(quest.Id, wanted) ?? "Il manque quelque chose.";
                        }, true, $"« {wanted.Bid} »  {Coins.Text(BidGold(quest, wanted))}") { Glyph = "coin" });
                    }

                    break;
                case QuestStatus.Active:
                    choices.Add(new MenuChoice(quest.Title.ToUpperInvariant(), () => AdviceFor(quest), true, TargetText(quest)) { Page = AdvicePage, Glyph = "paper" });
                    break;
            }
        }

        choices.InsertRange(0, ExamChoices(clerk));
        choices.AddRange(SpoilChoices(clerk));
        if (_guild.ActiveQuests.Any())
        {
            choices.Add(new MenuChoice("ME DÉSISTER", () =>
            {
                AskWithdrawal(clerk);
                return null;
            }, true, "Rendre le papier d'une quête : il retourne au tableau.") { Page = AdvicePage });
        }

        choices.AddRange(BedChoices().Concat(new[] { new MenuChoice("DISCUTER", () => Talk(clerk.Data.Id).Replace($"{clerk.Data.Name} : ", string.Empty)) }).Concat(TradeChoices(clerk))
            .Select(c => c with { Page = ServicePage }));
        return choices.Select(c => c.Page.Length > 0 ? c : c with { Page = TurnInPage }).ToList();
    }

    private const string TurnInPage = "À RENDRE", AdvicePage = "MES QUÊTES", ServicePage = "AUTRE CHOSE";

    /// <summary>Ce que la dernière quête rendue a rapporté : des chiffres sous la phrase, pas un paragraphe.</summary>
    private readonly List<MenuNeed> _receipt = new();

    /// <summary>Le conseil écrit avec la quête, ou un conseil général pour les annonces nées en cours de partie.</summary>
    private string AdviceFor(QuestDefinition quest)
    {
        string where = PlaceOf(quest) is { } place ? Heading(place, Grid.CellToWorld(VillageCell)) : string.Empty;
        string known = where.Length > 0 ? $"\n« C'est {where}. Suivez-la dans votre carnet : l'aiguille dorée vous y mène. »" : string.Empty;
        return quest.Kind switch
        {
            QuestKind.Raid => $"« Ils sont sous terre, {where}. Mangez avant. Je vous fais une croix sur la carte. »",
            QuestKind.Delve => $"« C'est {where}. Deux salles, pas plus : personne ne vous demande d'aller saluer le maître des lieux. »",
            QuestKind.Escort => "« On vous attend au portail. Le marché n'attend personne, et les marchands encore moins. »",
            _ => GeneralAdvice(quest) + known,
        };
    }

    private string GeneralAdvice(QuestDefinition quest)
        => QuestSource(quest.Id) is { Advice.Length: > 0 } source ? $"« {source.Advice} »"
            : Say((quest.Kind is QuestKind.Hunt or QuestKind.Alpha ? Village?.Counter?.HuntAdvice : Village?.Counter?.GatherAdvice) ?? System.Array.Empty<string>());

    /// <summary>
    /// Où dormir : la grande guilde de la capitale loue ses propres lits (idée de l'auteur) ; ailleurs, on montre le
    /// chemin de l'auberge, sans quoi elle passe inaperçue.
    /// </summary>
    private IEnumerable<MenuChoice> BedChoices()
    {
        if (Village is not { } village)
        {
            yield break;
        }

        if (village.GuildBedPrice is > 0 and int price)
        {
            yield return new MenuChoice($"UN LIT  ·  {Coins.Text(price).ToUpperInvariant()}", () =>
            {
                if (Inn.Rest(MaxHeroHp, _stamina, _purse, price) is not { } hp)
                {
                    return "« Je vous garde un lit. Revenez avec de quoi le payer. »";
                }

                _ = SleepThrough(hp, WakeHour);
                return null;
            }, _purse.Copper >= price, "Les dortoirs de la cour. Une nuit complète : PV, endurance et mana.");
        }
        else if (village.Tavern is { } tavern && (_here is { TavernSeen: false } || NeedsBed))
        {
            yield return new MenuChoice("OÙ DORMIR ?", () =>
            {
                _innAskedUntil = _time + 600;
                _nextCompassAt = 0;
                return $"« À l'auberge, {tavern.Name} : {Coins.Text(InnPrice)} la nuit, soupe comprise. Le petit lit, en haut de votre écran, vous y mène. »";
            });
        }
    }

    private double _innAskedUntil;

    private bool NeedsBed => _heroHp < MaxHeroHp * 0.5f || _stamina.Stage > FatigueStage.Rested || DayClock.IsNight(WorldHour);

    private void AskWithdrawal(Villager clerk)
        => _choiceMenu.Open($"{clerk.Data.Name} · l'accueil", Say(Village?.Counter?.AskWithdraw ?? System.Array.Empty<string>()), () =>
        {
            List<MenuChoice> choices = _guild.ActiveQuests
                .Select(q => new MenuChoice(q.Title.ToUpperInvariant(), () =>
                {
                    WithdrawQuest(q.Id);
                    Game.Instance.Audio.Play(Sfx.PaperTouch, 4f);
                    return Say(Village?.Counter?.Withdrawn ?? System.Array.Empty<string>());
                }, true, _guild.Progress(q, _inventory) == 0 ? "Rien n'est commencé : le papier retourne intact au tableau." : "L'avancement de cette quête sera perdu."))
                .ToList();
            choices.Add(new MenuChoice("TOUT GARDER", () =>
            {
                OpenCounter(clerk);
                return null;
            }));
            return choices;
        }, "banner_village", aside: true);

    /// <summary>Le héros renonce à une quête : son papier retourne au tableau, à sa punaise.</summary>
    private void WithdrawQuest(string questId)
    {
        bool begun = _guild.Quests.FirstOrDefault(q => q.Id == questId) is { } dropped && _guild.Progress(dropped, _inventory) > 0;
        if (!_guild.Abandon(questId))
        {
            return;
        }

        if (begun)
        {
            RememberDeed(DeedKind.QuestDropped, _guild.Quests.FirstOrDefault(q => q.Id == questId)?.Title ?? "cette quête");
            // Une quête commencée puis laissée garde un mot sur son papier ; un papier rendu tout de suite, non.
            _fates.Mark(questId, QuestFate.GivenUp, _boardRandom.Next(0, 100000));
        }

        OwnerOf(questId)?.Board.Return(questId, _guild);
        RefreshBoard();
        AfterCounter();
    }

    private void Stamp(Villager clerk)
    {
        _ = clerk.View.PlayAction("Interact");
        Game.Instance.Audio.Play(Sfx.Page, -4f);
        GetTree().CreateTimer(0.35).Timeout += () => Game.Instance.Audio.Play(Sfx.MugDown, 8f, 0.7f);
    }

    private void AfterCounter()
    {
        RefreshObjective();
        RefreshExplorationHud();
        SaveNow();
    }

    /// <summary>Une arme reprise à un alpha : elle avait un propriétaire.</summary>
    private IEnumerable<MenuChoice> SpoilChoices(Villager clerk)
    {
        foreach (Spoil spoil in _spoils.Where(s => _weaponsById.ContainsKey(s.WeaponId)).ToList())
        {
            WeaponResource weapon = _weaponsById[spoil.WeaponId];
            int thanks = 10 + (weapon.BuyPrice / 4);
            yield return new MenuChoice($"RENDRE  ·  {Coins.Text(thanks).ToUpperInvariant()}", () =>
            {
                Stamp(clerk);
                _spoils.Remove(spoil);
                _purse.Earn(thanks);
                _here!.Standing++;
                _guild.AddRankPoints(8);
                RememberDeed(DeedKind.SpoilReturned, spoil.Party);
                AfterCounter();
                return $"« C'était à {spoil.Party}. Je connais quelqu'un qui dormira mieux ce soir. La caisse vous doit {Coins.Text(thanks)}, et moi, un peu plus que ça. »";
            }, true, $"{weapon.Name} : elle était à {spoil.Party}. +8 points de rang, et le village s'en souviendra.");
            bool owned = _loadout.Owned.Contains(weapon.Id);
            yield return new MenuChoice("LA GARDER", () =>
            {
                _spoils.Remove(spoil);
                GainWeapon(weapon);
                AfterCounter();
                return "« Celui qui la rapporte peut la garder, c'est la règle. Je n'ai pas dit que je l'aimais. »";
            }, !owned, owned ? $"{weapon.Name} : tu en as déjà une." : $"{weapon.Name} : c'est permis, elle rejoint tes armes.");
        }
    }

    private int BidGold(QuestDefinition quest, QuestResource wanted) => (int)System.Math.Round(_guild.GoldOf(quest) * wanted.BidShare);

    /// <summary>Rend une quête, à celui qui l'a écrite ou à l'autre preneur.</summary>
    private string? TurnInQuest(string questId, QuestResource? bidder = null)
    {
        QuestDefinition? quest = _guild.Quests.FirstOrDefault(q => q.Id == questId);
        (ClauseResource Clause, bool Kept)? clause = quest is null ? null : ClauseOf(quest);
        int bid = quest is null || bidder is null ? 0 : BidGold(quest, bidder);
        if (quest is null || _guild.TurnIn(questId, _inventory, PlaySeconds) is not { } reward)
        {
            return null;
        }

        // La prime relevée par les échecs des autres revient à celui qui réussit.
        reward = reward with { Gold = reward.Gold + _fates.GoldFor(quest) - quest.RewardGold };
        int extra = clause is { Kept: true } kept ? kept.Clause.ToDefinition().BonusOn(reward.Gold) : 0;
        reward = reward with { Gold = reward.Gold + extra };
        if (bidder is not null)
        {
            reward = reward with { Gold = bid };
            Settlement? home = OwnerOf(questId);
            if (home is not null)
            {
                home.Standing = Standing.Shift(home.Standing, bidder.BidStanding);
            }

            Log.Info(LogCategory, $"Rendue à l'autre preneur : {bidder.Bidder}.");
        }

        _clauses.Forget(questId);
        _fates.Clear(questId);
        OwnerOf(questId)?.Board.Forget(questId);
        if (quest.Kind == QuestKind.Gather && bidder is null)
        {
            // Ce qu'on rapporte sert vraiment : le village en a de nouveau, et le prix retombe.
            OwnerOf(questId)?.Market.Flow(quest.TargetId, _guild.CountOf(quest));
        }

        _questsDone++;
        RememberDeed(DeedKind.QuestDone, quest.Title);
        FirstTime(FirstDeed.Quest);
        _purse.Earn(reward.Gold);
        ProgressReport report = _progress.Apply(new CombatRewards(reward.Xp, new Dictionary<string, CardReward>()));
        // Les PV gagnés avec un niveau s'ajoutent aussi aux PV actuels, comme après un combat.
        _heroHp = System.Math.Min(MaxHeroHp, _heroHp + report.HpGained);
        Log.Info(LogCategory, $"Quête rendue : {questId} (+{reward.Gold} cuivre, +{reward.Xp} XP, +{reward.RankPoints} pts).");

        var lines = new List<string>();
        lines.Add(bidder is not null ? $"{bidder.Bidder} : « {bidder.BidThanks} »" : QuestSource(questId) is { Thanks.Length: > 0 } source ? $"{source.Author} : « {source.Thanks} »" : Say(Village?.Counter?.TurnedIn ?? System.Array.Empty<string>()));

        _receipt.Clear();
        _receipt.Add(new MenuNeed(null, "bourse", $"+{Coins.Text(reward.Gold)}", false));
        _receipt.Add(new MenuNeed(null, "expérience", $"+{reward.Xp} XP", true));
        if (_guild.NextRankPoints is not null)
        {
            _receipt.Add(new MenuNeed(null, $"rang {_guild.Rank}", $"{System.Math.Min(_guild.RankQuests, Guild.QuestsPerRank)} / {Guild.QuestsPerRank}", _guild.OpenExam is not null));
        }

        if (clause is { Kept: true } won)
        {
            _receipt.Add(new MenuNeed(null, GameTranslation.Say(won.Clause.Short), "clause tenue", true));
        }

        if (bidder is not null && bidder.BidStanding != 0)
        {
            _receipt.Add(new MenuNeed(null, "réputation au village", $"{bidder.BidStanding:+0;−0}", bidder.BidStanding > 0));
        }

        if (bidder is null && HelpTheVillage(questId) is { } help)
        {
            lines.Add(help);
        }

        if (reward.Exam is { } rank)
        {
            lines.Add($"[ SYSTÈME ]  L'épreuve du rang {rank} est ouverte, ici, au comptoir.");
        }

        if (report.LevelsGained > 0)
        {
            lines.Add($"NIVEAU {_progress.Level} ATTEINT.");
        }

        if (report.DeckSlotsGained > 0)
        {
            lines.Add($"+{report.DeckSlotsGained} emplacement de deck : à remplir au feu de camp.");
        }

        AfterCounter();
        return string.Join("\n", lines);
    }
}
