using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Presentation.Town;
using Isekai.Presentation.UI;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Town;

namespace Isekai.Presentation.World;

/// <summary>
/// Le retour après une défaite (§13) : le joueur choisit où il se réveille, et ce qu'il y laisse.
/// Si un soigneur voyage tout près, il peut décider de venir le relever. Règles : <see cref="DeathReturn"/>.
/// </summary>
public partial class WorldController
{
    /// <summary>Le héros est mort et n'a pas encore choisi son retour.</summary>
    private bool _awaitingReturn;

    /// <summary>« Le héros vient de tomber ici » : le menu de retour attend un choix.</summary>
    private void ChooseReturn(HexCoord fallenAt, string? aside = null)
    {
        FindRefuge();
        if (IsFaint)
        {
            // Rien à choisir : il est déjà payé, et il n'attend pas l'avis de ce qu'il porte.
            _rescuer = null;
            _deathScreen.Ask(WithLosses("Aucun bruit de pas : le rôdeur de Hilda te porte déjà. L’expérience de ce combat est perdue."),
                new[] { new MenuChoice("TE RÉVEILLER", () =>
                {
                    WakeUp(DeathReturn.Watched, fallenAt);
                    return null;
                }, true, $"L’infirmerie de la guilde, sans rien payer.\nPV {DeathReturn.Watched.HpRatio * 100:0} %, endurance {DeathReturn.Watched.StaminaRatio * 100:0} %") });
            return;
        }

        (WorldParty Party, PartyMember Healer)? healer = _parties
            .Where(p => p.RemotePeer is null && !p.Busy && p.Cell.DistanceTo(fallenAt) <= DeathReturn.HealerReach)
            .OrderBy(p => p.Cell.DistanceTo(fallenAt))
            .SelectMany(p => p.Members.Where(m => m.Data.IsHealer && m.Hp > 0).Select(m => ((WorldParty, PartyMember)?)(p, m)))
            .FirstOrDefault();
        bool helps = healer is not null && _random.Next(0, 100) < DeathReturn.HealerChance;
        _rescuer = helps ? healer : null;
        string text = helps
            ? $"Une voix, tout près : « Tiens bon ! » {healer!.Value.Healer.Data.Name}, de {healer.Value.Party.Data.Name}, a entendu le combat."
            : healer is not null
                ? $"{healer.Value.Party.Data.Name} passait tout près, mais personne n'est venu. Où veux-tu te réveiller ?"
                : $"{GameTranslation.Say(aside ?? "L'expérience de ce combat est perdue.")} {GameTranslation.Say("Où veux-tu te réveiller ?")}";
        IReadOnlyList<ReturnTerms> options = DeathReturn.Options(_purse.Copper, _progress.Level, Village is null || Tavern is null ? null : InnPrice, helps);
        _deathScreen.Ask(WithLosses(text), options.Select(o => Choice(o, fallenAt)).ToList());
    }

    /// <summary>La même phrase, suivie de ce que la défaite a coûté.</summary>
    private string WithLosses(string text)
    {
        text = GameTranslation.Say(text);
        if (_failedQuest is { } lost)
        {
            text += $"\nTa quête « {lost} » est perdue : quelqu'un ramènera le papier au tableau, dans l'état où on l'aura trouvé.";
            _failedQuest = null;
        }

        if (_robbed is { } theft)
        {
            text += $"\n{theft}";
            _robbed = null;
        }

        if (_leftBelow is { } left)
        {
            text += $"\n{left}";
            _leftBelow = null;
        }

        return text;
    }

    private MenuChoice Choice(ReturnTerms terms, HexCoord fallenAt)
    {
        string label = terms.Place switch
        {
            ReturnPlace.Healer => "LE SOIGNEUR",
            ReturnPlace.Hamlet => (Village?.Name ?? "le point de départ").ToUpperInvariant(),
            ReturnPlace.Inn => "L'AUBERGE",
            _ => "LA GUILDE",
        };
        string cost = terms.GoldCost > 0 ? $"−{Coins.Text(terms.GoldCost)}" : "gratuit";
        string stamina = terms.StaminaRatio is { } ratio ? $", endurance {ratio * 100:0} %" : string.Empty;
        string hint = terms.Place switch
        {
            ReturnPlace.Healer => "Tu te relèves sur place, en le dédommageant de quelques pièces.",
            ReturnPlace.Hamlet => "Des passants te ramènent… et se servent dans ta bourse.",
            ReturnPlace.Inn => "On te porte jusqu'à une chambre : cher, mais tu te réveilles en pleine forme.",
            _ => "La guilde ne te demande rien, mais tu repars avec des courbatures.",
        };
        return new MenuChoice($"{label}  ·  {cost}", () =>
        {
            WakeUp(terms, fallenAt);
            return null;
        }, true, $"{hint}\nPV {terms.HpRatio * 100:0} %{stamina}");
    }

    private void WakeUp(ReturnTerms terms, HexCoord fallenAt)
    {
        _awaitingReturn = false;
        if (terms.Place != ReturnPlace.Ranger)
        {
            Erase();
        }

        _purse.TrySpend(terms.GoldCost);
        _heroHp = System.Math.Max(1, Mathf.CeilToInt(MaxHeroHp * terms.HpRatio));
        if (terms.StaminaRatio is { } ratio)
        {
            int target = Mathf.RoundToInt(_stamina.Max * ratio);
            if (target >= _stamina.Max)
            {
                _stamina.RestFully();
            }
            else if (_stamina.Current > target)
            {
                _stamina.Spend(_stamina.Current - target);
            }
        }

        bool onTheSpot = terms.Place == ReturnPlace.Healer;
        _heroCell = onTheSpot || Village is null ? (onTheSpot ? fallenAt : HexCoord.Zero) : VillageCell;
        RefreshChunks();
        Vector3 at = StandingSpot(_heroCell);
        if (!onTheSpot && Hamlet is not null)
        {
            at = terms.Place switch
            {
                ReturnPlace.Inn when Tavern is not null => Hamlet.PlacePosition("tavern_door", 0),
                ReturnPlace.Inn or ReturnPlace.Guild or ReturnPlace.Ranger => Hamlet.PlacePosition("hall_door", 0),
                // À découvert, entre les étals et la place : on doit voir ce qui se passe.
                _ => PushOut(Hamlet.PlacePosition("market", 0).Lerp(Hamlet.PlacePosition("square", 0), 0.45f)),
            };
        }

        // Déjà dans une salle : on en sort avant d'être porté ailleurs.
        LeaveRoom();
        _heroView.SnapTo(at);
        CameraRig.SnapTo(at);
        _engageAllowedAt = _time + (EngageCooldown * 2f);
        RefreshFog(force: true);
        if (terms.Place is ReturnPlace.Inn or ReturnPlace.Guild or ReturnPlace.Ranger)
        {
            EnterRoom(terms.Place == ReturnPlace.Inn ? InnRoom ?? (RoomView?)Tavern ?? Hall : Infirmary ?? (RoomView?)Hall);
        }

        RefreshExplorationHud();
        SaveNow();
        Log.Info(LogCategory, $"Réveil : {terms.Place}, −{terms.GoldCost} cuivre, PV {_heroHp} / {MaxHeroHp}, endurance {_stamina.Current}.");
        _ = PlayWaking(terms.Place);
        Hud.Flash("TU REPRENDS CONSCIENCE", terms.Place switch
        {
            ReturnPlace.Healer => "Une main tendue, quelques pièces en moins.",
            ReturnPlace.Inn => "Un vrai lit, une soupe chaude. Te revoilà d'attaque.",
            ReturnPlace.Ranger => "L’infirmerie de la guilde. Personne n’a vu qui t’a déposé.",
            ReturnPlace.Guild => "L'infirmerie de la guilde. Tout ton corps te fait mal.",
            _ => "Quelqu'un t'a déposé près du marché. Ta bourse est plus légère.",
        }, 2.4);
    }
}
