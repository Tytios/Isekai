using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Cards;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Hex;

namespace Isekai.Simulation.AI;

/// <summary>
/// IA de combat des monstres, de type « utility AI » : chaque action possible reçoit un score
/// selon la situation, et la meilleure est choisie (notes de conception §9).
/// </summary>
/// <remarks>
/// <para>
/// L'IA décide <b>une action à la fois</b> (<see cref="Decide"/>) : l'affichage peut ainsi
/// animer chaque déplacement ou attaque avant de redemander la suite. <see cref="PlayTurn"/>
/// enchaîne tout le tour d'un coup (serveur, tests).
/// </para>
/// <para>
/// Priorités, dans l'ordre :
/// 1. blessé selon son profil → fuir (rejoindre une sortie, sinon s'éloigner) ;
/// 2. instinct (loup seul) et visé par un coup préparé → sortir de sa portée (il est visible) ;
/// 3. sinon, composer le meilleur tour possible (<see cref="PlanTurn"/>) : des cartes d'où il est,
///    un déplacement, puis des cartes depuis la case d'arrivée.
/// </para>
/// <para>
/// Pourquoi raisonner sur tout le tour ? Choisir « la meilleure carte » puis « la meilleure case »
/// séparément faisait tourner le slime en rond : il reculait pour cracher, puis revenait au
/// contact sans avoir craché. Ici, un déplacement n'est retenu que s'il rapporte quelque chose.
/// </para>
/// <para>
/// L'IA n'utilise que les règles publiques de la session : elle ne triche pas.
/// </para>
/// </remarks>
public static class MonsterBrain
{
    /// <summary>Garde-fou : nombre maximal d'actions par tour.</summary>
    public const int MaxActionsPerTurn = 12;

    /// <summary>Choisit la prochaine action du monstre dont c'est le tour.</summary>
    public static CombatDecision Decide(CombatSession combat, Combatant self)
    {
        if (combat.IsOver || combat.Current != self)
        {
            return CombatDecision.End;
        }

        Combatant? nearest = combat.EnemiesOf(self).OrderBy(e => e.Position.DistanceTo(self.Position)).FirstOrDefault();
        if (nearest is null)
        {
            return CombatDecision.End;
        }

        Dictionary<HexCoord, int> reachable = combat.ReachableCells(self);

        if (WantsToFlee(combat, self) && DecideFlight(combat, self, reachable) is { } flight)
        {
            return flight;
        }

        // Le loup seul esquive d'instinct ; le slime et la meute, non.
        if (((self.Ai is { Instinct: true } && !InPack(combat, self)) || self.Ai is { WaryOfPreparedStrikes: true }) && DecideDodge(combat, self, reachable) is { } dodge)
        {
            return dodge;
        }

        return PlanTurn(combat, self, reachable, nearest);
    }

    /// <summary>
    /// Annonce ce que le monstre fera à son prochain tour, pour l'afficher au joueur (l'idée
    /// des « intentions » de Slay the Spire, plan de production étape 1).
    /// </summary>
    /// <remarks>
    /// Suit les mêmes priorités que <see cref="Decide"/>, mais sans exiger que ce soit son tour
    /// et sans tenir compte de la portée ni des PD : le monstre s'approchera s'il le faut. C'est
    /// donc une annonce, pas une promesse : si le héros s'éloigne ou le blesse entre-temps, le
    /// monstre peut changer d'avis. Elle se base sur sa main actuelle, qui reste la même jusqu'à
    /// son tour (elle n'est que complétée au début de celui-ci).
    /// </remarks>
    public static MonsterIntent Intent(CombatSession combat, Combatant self)
    {
        if (self.Prepared is { } strike)
        {
            return new MonsterIntent(MonsterIntentKind.Prepared, strike.Card, strike.Target);
        }

        if (WantsToFlee(combat, self))
        {
            return new MonsterIntent(MonsterIntentKind.Flee);
        }

        if (((self.Ai is { Instinct: true } && !InPack(combat, self)) || self.Ai is { WaryOfPreparedStrikes: true }) && PreparedThreat(combat, self) is not null)
        {
            return new MonsterIntent(MonsterIntentKind.Dodge);
        }

        CardDefinition? bestCard = null;
        Combatant? bestTarget = null;
        int bestScore = 0;
        foreach (CardInstance card in self.Cards.Hand)
        {
            IEnumerable<Combatant?> targets = card.Definition.Targeting == CardTargeting.Enemy
                ? combat.EnemiesOf(self).Cast<Combatant?>()
                : new Combatant?[] { null };

            foreach (Combatant? target in targets)
            {
                int score = Score(combat, self, card.Definition, target);
                if (score > bestScore)
                {
                    (bestScore, bestCard, bestTarget) = (score, card.Definition, target);
                }
            }
        }

        if (bestCard is null)
        {
            return new MonsterIntent(MonsterIntentKind.Approach);
        }

        MonsterIntentKind kind = bestCard.Effects.OfType<AddStatusCardEffect>().Any()
            ? MonsterIntentKind.Debuff
            : bestCard.Kind == CardKind.Attack ? MonsterIntentKind.Attack : MonsterIntentKind.Skill;
        return new MonsterIntent(kind, bestCard, bestTarget);
    }

    /// <summary>Exécute une décision. Renvoie <c>false</c> si elle était illégale.</summary>
    public static bool Execute(CombatSession combat, Combatant self, CombatDecision decision) => decision.Kind switch
    {
        CombatDecisionKind.Move => combat.TryMove(self, decision.Destination),
        CombatDecisionKind.PlayCard => decision.Card is not null && combat.TryPlayCard(self, decision.Card, decision.Target),
        CombatDecisionKind.Flee => combat.TryFlee(self),
        _ => combat.EndTurn(self),
    };

    /// <summary>Joue tout le tour du monstre (sans animation).</summary>
    public static void PlayTurn(CombatSession combat, Combatant self)
    {
        for (int i = 0; i < MaxActionsPerTurn && combat.Current == self && !combat.IsOver; i++)
        {
            CombatDecision decision = Decide(combat, self);
            if (!Execute(combat, self, decision) || decision.Kind is CombatDecisionKind.EndTurn or CombatDecisionKind.Flee)
            {
                break;
            }
        }

        // Si le tour n'est pas fini (garde-fou ou action refusée), on le termine proprement.
        if (combat.Current == self && !combat.IsOver)
        {
            combat.EndTurn(self);
        }
    }

    /// <summary>Chasse en meute : le profil le permet et au moins un allié est encore sur le terrain.</summary>
    private static bool InPack(CombatSession combat, Combatant self)
        => self.Ai is { PackTactics: true } && Allies(combat, self).Any();

    private static IEnumerable<Combatant> Allies(CombatSession combat, Combatant self)
        => combat.Combatants.Where(c => c != self && c.IsActive && c.Team == self.Team);

    // Poids du plan de tour. L'unité est le dixième de point de carte (une carte à 3 dégâts vaut 30).
    private const int CardWeight = 10;
    private const int ClosenessWeight = 3;
    private const int ContactWeight = 15;
    private const int FlankWeight = 10;

    /// <summary>Une carte envisagée : sa valeur et sa cible depuis une case donnée.</summary>
    private readonly record struct CardOption(int Value, int RepeatValue, Combatant? Target);

    /// <summary>
    /// Compose le meilleur tour (cartes d'ici, déplacement, cartes de là-bas) et en renvoie la
    /// première action. Le reste est recalculé après chaque action, avec le même résultat.
    /// </summary>
    /// <remarks>
    /// Recherche complète : au plus 6 cartes, chacune « jouée avant », « jouée après » ou « gardée »,
    /// pour chaque case atteignable. La limite de PD coupe presque toutes les branches.
    /// </remarks>
    private static CombatDecision PlanTurn(CombatSession combat, Combatant self, Dictionary<HexCoord, int> reachable, Combatant nearest)
    {
        List<CardInstance> hand = self.Cards.Hand.ToList();
        int[] costs = hand.Select(c => combat.CardCost(self, c)).ToArray();
        CardOption[] here = hand.Select(c => BestOption(combat, self, c.Definition, self.Position, moved: false)).ToArray();
        var there = new CardOption[hand.Count];

        // Rester sur place est le premier plan examiné : à valeur égale, on ne bouge pas.
        (int Value, HexCoord Cell, int FirstCard) best = (int.MinValue, self.Position, -1);
        foreach ((HexCoord cell, int steps) in reachable.OrderBy(kv => kv.Value).ThenBy(kv => kv.Key.Q).ThenBy(kv => kv.Key.R))
        {
            bool moves = cell != self.Position;
            if (moves && combat.IsOccupied(cell, self))
            {
                continue;
            }

            int budget = self.DecisionPoints - (moves ? combat.MoveCost(self, steps) : 0);
            if (budget < 0)
            {
                continue;
            }

            for (int i = 0; i < hand.Count; i++)
            {
                there[i] = moves ? BestOption(combat, self, hand[i].Definition, cell, moved: true) : default;
            }

            int place = PlaceValue(combat, self, cell, nearest) - steps;
            Search(0, budget, place, -1, 0);

            // Essaie chaque carte : gardée, jouée avant de bouger, jouée après.
            void Search(int index, int left, int value, int first, int used)
            {
                if (index == hand.Count)
                {
                    if (value > best.Value)
                    {
                        best = (value, cell, first);
                    }

                    return;
                }

                Search(index + 1, left, value, first, used);
                if (costs[index] > left)
                {
                    return;
                }

                // Un second exemplaire du même statut n'apporte plus que ses dégâts.
                bool repeated = false;
                for (int j = 0; j < index; j++)
                {
                    repeated |= (used & (1 << j)) != 0 && hand[j].Definition == hand[index].Definition;
                }

                int now = repeated ? here[index].RepeatValue : here[index].Value;
                if (now > 0)
                {
                    // Première action du plan : la carte la plus utile parmi celles jouées d'ici.
                    bool leads = first < 0 || here[index].Value > here[first].Value;
                    Search(index + 1, left - costs[index], value + now, leads ? index : first, used | (1 << index));
                }

                int later = repeated ? there[index].RepeatValue : there[index].Value;
                if (later > 0)
                {
                    Search(index + 1, left - costs[index], value + later, first, used | (1 << index));
                }
            }
        }

        if (best.FirstCard >= 0)
        {
            return CombatDecision.Play(hand[best.FirstCard], here[best.FirstCard].Target);
        }

        return best.Cell != self.Position ? CombatDecision.MoveTo(best.Cell) : CombatDecision.End;
    }

    /// <summary>Valeur d'une carte jouée depuis <paramref name="from"/>, sur sa meilleure cible.</summary>
    private static CardOption BestOption(CombatSession combat, Combatant self, CardDefinition card, HexCoord from, bool moved)
    {
        if (card.Targeting != CardTargeting.Enemy)
        {
            // Parades et statuts : évalués sur place (le plan est refait après un déplacement).
            int own = moved ? 0 : Score(combat, self, card, null) * CardWeight;
            return new CardOption(own, own, null);
        }

        // Celui qui cherche le contact ne tire de loin que ce qu'il ne pourrait pas jouer au contact.
        bool far = combat.EnemiesOf(self).All(e => e.Position.DistanceTo(from) > 1);
        int patience = !moved && far && self.Ai is { SeeksContact: true } ? 5 : 0;
        CardOption best = default;
        foreach (Combatant enemy in combat.EnemiesOf(self))
        {
            if (!combat.CanTargetFrom(card, from, enemy))
            {
                continue;
            }

            int value = Score(combat, self, card, enemy) * CardWeight - patience;
            if (value > best.Value)
            {
                best = new CardOption(value, Score(combat, self, card, enemy, countStatus: false) * CardWeight - patience, enemy);
            }
        }

        return best;
    }

    /// <summary>
    /// Valeur d'une case où finir le déplacement : près de l'ennemi, et au contact pour ceux qui
    /// le cherchent. En meute, elle prend la cible en tenaille (à l'opposé d'un allié déjà au
    /// contact) et évite de s'agglutiner.
    /// </summary>
    private static int PlaceValue(CombatSession combat, Combatant self, HexCoord cell, Combatant target)
    {
        int distance = cell.DistanceTo(target.Position);
        int value = -distance * ClosenessWeight;
        bool inPack = InPack(combat, self);
        if (distance != 1 || !(inPack || self.Ai is { SeeksContact: true }))
        {
            return value;
        }

        value += ContactWeight;
        if (inPack && self.Position.DistanceTo(target.Position) > 1)
        {
            // Seulement à l'arrivée au contact : les loups ne dansent pas autour de leur proie.
            foreach (Combatant ally in Allies(combat, self))
            {
                if (ally.Position.DistanceTo(target.Position) == 1)
                {
                    value += cell == target.Position * 2 - ally.Position ? 2 * FlankWeight : ally.Position.DistanceTo(cell) == 2 ? FlankWeight : 0;
                }

                value -= ally.Position.DistanceTo(cell) <= 1 ? ClosenessWeight : 0;
            }
        }
        else if (inPack)
        {
            value += cell == self.Position ? 2 * FlankWeight : 0;
        }

        return value;
    }

    /// <summary>
    /// Le monstre veut-il fuir ? Très blessé, ou moral effondré (chef abattu, meute décimée, §7.9).
    /// Seuls les monstres capables de fuir (<see cref="AiProfile.FleeHealthRatio"/> &gt; 0) le font :
    /// un slime affamé ne recule jamais.
    /// </summary>
    private static bool WantsToFlee(CombatSession combat, Combatant self)
        => self.Ai is { FleeHealthRatio: > 0f } profile
            && (self.Hp <= self.MaxHp * profile.FleeHealthRatio || combat.MoraleBroken(self));

    private static CombatDecision? DecideFlight(CombatSession combat, Combatant self, Dictionary<HexCoord, int> reachable)
    {
        if (combat.ExitCells.Contains(self.Position))
        {
            return CombatDecision.Flee;
        }

        HexCoord? exit = reachable.Keys.Where(combat.ExitCells.Contains).OrderBy(c => reachable[c]).Cast<HexCoord?>().FirstOrDefault();
        if (exit is { } exitCell)
        {
            return CombatDecision.MoveTo(exitCell);
        }

        // Aucune sortie à portée : s'éloigner le plus possible de l'ennemi le plus proche.
        int DistanceToEnemies(HexCoord cell) => combat.EnemiesOf(self).Min(e => e.Position.DistanceTo(cell));
        int current = DistanceToEnemies(self.Position);
        HexCoord best = reachable.Keys.OrderByDescending(DistanceToEnemies).First();
        return DistanceToEnemies(best) > current ? CombatDecision.MoveTo(best) : null;
    }

    private static CombatDecision? DecideDodge(CombatSession combat, Combatant self, Dictionary<HexCoord, int> reachable)
    {
        Combatant? threat = PreparedThreat(combat, self);
        if (threat?.Prepared is not { } strike)
        {
            return null;
        }

        HexCoord? safe = reachable.Keys
            .Where(c => c != self.Position && !combat.IsOccupied(c, self))
            .Where(c => { int d = c.DistanceTo(threat.Position); return d > strike.Card.MaxRange || d < strike.Card.MinRange; })
            .OrderBy(c => reachable[c])
            .Cast<HexCoord?>()
            .FirstOrDefault();

        return safe is { } cell ? CombatDecision.MoveTo(cell) : null;
    }

    /// <summary>L'ennemi dont le coup préparé vise ce monstre et le toucherait d'où il est.</summary>
    private static Combatant? PreparedThreat(CombatSession combat, Combatant self)
        => combat.EnemiesOf(self).FirstOrDefault(e => e.Prepared?.Target == self && combat.CanTargetFrom(e.Prepared.Card, e.Position, self));

    private static int Score(CombatSession combat, Combatant self, CardDefinition card, Combatant? target, bool countStatus = true)
    {
        // Se débarrasser d'un statut encombrant est toujours un peu utile.
        int score = card.Kind == CardKind.Status ? 3 : 0;
        foreach (ICardEffect effect in card.Effects)
        {
            if (!countStatus && effect is AddStatusCardEffect)
            {
                continue;
            }

            int effectScore = effect.Score(combat, self, target);
            if (effectScore > 0 && effect is AddStatusCardEffect && !InPack(combat, self))
            {
                effectScore += self.Ai?.StatusPreference ?? 0;
            }

            score += effectScore;
        }

        // En meute, le corps à corps passe avant les cartes à distance.
        if (card.MaxRange > 1 && InPack(combat, self))
        {
            score /= 2;
        }

        return score;
    }
}
