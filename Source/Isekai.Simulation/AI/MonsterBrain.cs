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
/// 1. un ennemi peut mourir ce tour-ci → le tuer (<see cref="FindKill"/>), avant toute prudence ;
/// 2. blessé selon son profil → fuir (rejoindre une sortie, sinon s'éloigner), en portant un dernier coup s'il a
///    de quoi le payer et sortir quand même (<see cref="PartingShot"/>) ;
/// 3. sinon, composer le meilleur tour possible (<see cref="PlanTurn"/>) : des cartes d'où il est,
///    un déplacement, puis des cartes depuis la case d'arrivée. L'instinct (loup seul) y compte le
///    coup préparé qui le vise comme un danger : il mord d'abord s'il en a les moyens, puis recule.
/// </para>
/// <para>
/// Pourquoi raisonner sur tout le tour ? Choisir « la meilleure carte » puis « la meilleure case »
/// séparément faisait tourner le slime en rond : il reculait pour cracher, puis revenait au
/// contact sans avoir craché. Ici, un déplacement n'est retenu que s'il rapporte quelque chose.
/// </para>
/// <para>
/// Un allié du héros suit la consigne reçue (<see cref="AllyOrder"/>) sans être piloté : elle change
/// la valeur des cases et des cibles, et il compose toujours son tour lui-même.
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
        if (!combat.CanAct(self))
        {
            return CombatDecision.End;
        }

        Combatant? nearest = combat.EnemiesOf(self).OrderBy(e => e.Position.DistanceTo(self.Position)).ThenBy(e => self.Position.ClockTo(e.Position)).FirstOrDefault();
        if (nearest is null || self.Ai is { IsHelpless: true } || combat.IsChanting(self))
        {
            return CombatDecision.End;
        }

        AllyOrder? order = combat.OrderFor(self);
        nearest = order switch
        {
            { Kind: AllyOrderKind.Focus, Target: { } marked } => marked,
            { Kind: AllyOrderKind.Protect } => combat.EnemiesOf(self).OrderBy(e => e.Position.DistanceTo(order.Leader.Position)).ThenBy(e => e.Id).First(),
            _ => nearest,
        };

        // Un chemin de feu qui le tuerait n'est pas un chemin.
        Dictionary<HexCoord, int> reachable = combat.ReachableCells(self);
        if (!combat.Ground.IsEmpty)
        {
            reachable = reachable.Where(c => c.Key == self.Position || combat.FireOnTheWay(self, c.Key) < self.Hp).ToDictionary(c => c.Key, c => c.Value);
        }

        if (order?.Kind != AllyOrderKind.FallBack && FindKill(combat, self, reachable, self.DecisionPoints) is { } kill)
        {
            return kill;
        }

        if (WantsToFlee(combat, self) && DecideFlight(combat, self, reachable) is { } flight)
        {
            return flight;
        }

        return WantsOtherWeapon(combat, self) ? CombatDecision.Swap : PlanTurn(combat, self, reachable, nearest);
    }

    /// <summary>
    /// Changer d'arme quand celle du dos atteint quelqu'un d'ici et que celle qu'on tient n'y peut rien (une lame trop
    /// courte, un arc sous le nez). Simple à dessein : seuls les héros joués par le jeu ont deux armes.
    /// </summary>
    private static bool WantsOtherWeapon(CombatSession combat, Combatant self)
    {
        if (self.Reserve is not { } reserve || !combat.CanSwapWeapon(self))
        {
            return false;
        }

        bool Hits(CardInstance card, int points) => card.Definition.Kind == CardKind.Attack && card.Definition.Targeting == CardTargeting.Enemy && !card.Definition.IsDead
            && combat.CardCost(self, card) <= points && MagicHasMana(self, card) && combat.EnemiesOf(self).Any(e => combat.CanTargetFrom(card.Definition, self.Position, e));

        return !Playable(self).Any(c => Hits(c, self.DecisionPoints)) && reserve.Cards.Hand.Any(c => Hits(c, self.DecisionPoints - combat.SwapCostOf(self)));
    }

    /// <summary>Ce qu'il a sous la main, ses postures comprises ; un chapardeur compte aussi ce qu'il a ramassé.</summary>
    private static IEnumerable<CardInstance> Playable(Combatant self) => self.Ai is { Scavenges: true } ? self.Cards.Playable : self.Cards.Hand.Concat(self.Cards.ReadyStances);

    private static bool MagicHasMana(Combatant self, CardInstance card) => CombatSession.HasManaFor(self, card.Definition);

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

        if (combat.IsMaster(self) && combat.Blow.Count > 0)
        {
            return new MonsterIntent(MonsterIntentKind.GreatBlow);
        }

        if (combat.IsChanting(self))
        {
            return new MonsterIntent(MonsterIntentKind.Chant);
        }

        // Il tuera s'il le peut : l'annoncer plutôt qu'une fuite ou une esquive qui n'aura pas lieu.
        int points = combat.ExpectedDecisionPoints(self);
        Dictionary<HexCoord, int> cells = combat.CellsWithin(self, combat.ExpectedSteps(self));
        CombatDecision? kill = FindKill(combat, self, cells, points);
        if (kill is null && WantsToFlee(combat, self))
        {
            return new MonsterIntent(MonsterIntentKind.Flee);
        }

        if (kill is null && FearsPreparedStrikes(combat, self) && PreparedThreat(combat, self) is not null)
        {
            return new MonsterIntent(MonsterIntentKind.Dodge);
        }

        CardDefinition? bestCard = null;
        Combatant? bestTarget = null;
        int bestScore = 0;
        foreach (CardInstance card in Playable(self))
        {
            IEnumerable<Combatant?> targets = card.Definition.Targeting == CardTargeting.Enemy
                ? combat.EnemiesOf(self).Cast<Combatant?>()
                : new Combatant?[] { null };

            foreach (Combatant? target in targets)
            {
                if (card.Definition.IsCry && !CriesFrom(combat, self, self.Position))
                {
                    continue;
                }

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
        CombatDecisionKind.SwapWeapon => combat.TrySwapWeapon(self),
        _ => combat.EndTurn(self),
    };

    /// <summary>Joue tout le tour du monstre (sans animation).</summary>
    public static void PlayTurn(CombatSession combat, Combatant self)
    {
        for (int i = 0; i < MaxActionsPerTurn && combat.CanAct(self); i++)
        {
            CombatDecision decision = Decide(combat, self);
            if (!Execute(combat, self, decision) || decision.Kind is CombatDecisionKind.EndTurn or CombatDecisionKind.Flee)
            {
                break;
            }
        }

        // Si le tour n'est pas fini (garde-fou ou action refusée), on le termine proprement.
        if (combat.CanAct(self))
        {
            combat.EndTurn(self);
        }
    }

    /// <summary>Chasse en meute : le profil le permet et au moins un allié est encore sur le terrain.</summary>
    private static bool InPack(CombatSession combat, Combatant self)
        => self.Ai is { PackTactics: true } && Allies(combat, self).Any();

    private static IEnumerable<Combatant> Allies(CombatSession combat, Combatant self)
        => combat.Combatants.Where(c => c != self && c.IsActive && c.Team == self.Team);

    /// <summary>
    /// Cherche un tour qui tue un ennemi avec les cartes en main : depuis la case actuelle, ou après
    /// un déplacement, à une ou plusieurs cartes. Renvoie la première action du tour le moins cher.
    /// </summary>
    /// <remarks>
    /// Traité à part du score : deux morsures qui tuent ensemble valent bien plus que la somme de
    /// deux morsures. La réaction du joueur (parade) peut toujours le sauver : l'IA ne la devine pas.
    /// </remarks>
    private static CombatDecision? FindKill(CombatSession combat, Combatant self, Dictionary<HexCoord, int> reachable, int points)
    {
        (int Cost, int Steps, CombatDecision Decision)? best = null;
        foreach (Combatant enemy in combat.EnemiesOf(self))
        {
            foreach ((HexCoord cell, int steps) in reachable)
            {
                bool moves = cell != self.Position;
                if (moves && combat.IsOccupied(cell, self))
                {
                    continue;
                }

                List<(CardInstance Card, int Cost, int Damage, bool Pierces)> attacks = Playable(self)
                    .Where(c => !c.Definition.IsDead && c.Definition.Targeting == CardTargeting.Enemy && combat.CanTargetFrom(c.Definition, cell, enemy))
                    .Select(c => (c, combat.CardCost(self, c), DirectDamage(combat, self, c.Definition, enemy, moves, cell), c.Definition.Effects.OfType<DamageEffect>().Any(e => e.IgnoresBlock)))
                    .Where(a => a.Item3 > 0)
                    .ToList();

                for (int set = 1; set < 1 << attacks.Count; set++)
                {
                    int cost = 0, plain = 0, piercing = 0, ending = 0;
                    for (int i = 0; i < attacks.Count; i++)
                    {
                        if ((set & (1 << i)) != 0)
                        {
                            cost += attacks[i].Cost;
                            plain += attacks[i].Pierces ? 0 : attacks[i].Damage;
                            piercing += attacks[i].Pierces ? attacks[i].Damage : 0;
                            ending += attacks[i].Card.Definition.EndsTurn ? 1 : 0;
                        }
                    }

                    // Une carte qui finit le tour ne peut servir que seule.
                    bool alone = (set & (set - 1)) == 0;
                    if (cost > points || (ending > 0 && !alone) || piercing + System.Math.Max(0, plain - enemy.Block) < enemy.Hp
                        || (best is { } known && (cost, steps).CompareTo((known.Cost, known.Steps)) >= 0))
                    {
                        continue;
                    }

                    int first = Enumerable.Range(0, attacks.Count).Where(i => (set & (1 << i)) != 0).OrderByDescending(i => attacks[i].Damage).First();
                    best = (cost, steps, moves ? CombatDecision.MoveTo(cell) : CombatDecision.Play(attacks[first].Card, enemy));
                }
            }
        }

        return best?.Decision;
    }

    /// <summary>Dégâts immédiats d'une carte (moral compris, avant parade). La charge n'est comptée que sur place : son élan dépend du départ.</summary>
    private static int DirectDamage(CombatSession combat, Combatant self, CardDefinition card, Combatant enemy, bool moved, HexCoord from)
        => card.Effects.Sum(effect => effect switch
        {
            // Calculé d'ici, puis corrigé de ce que la case d'arrivée gagne ou perd à la tenaille.
            DamageEffect hit => System.Math.Max(1, combat.PreviewDamage(self, enemy, hit.Amount, card) + combat.PincerBonus(self, from, enemy, card) - combat.PincerBonus(self, self.Position, enemy, card)) * hit.Hits,
            AreaDamageEffect area => combat.PreviewDamage(self, enemy, area.Amount, card),
            ChargeEffect charge when !moved && charge.Score(combat, self, enemy) > 0 => combat.PreviewDamage(self, enemy, charge.Amount, card),
            _ => 0,
        });

    // Poids du plan de tour. L'unité est le dixième de point de carte (une carte à 3 dégâts vaut 30).
    private const int CardWeight = 10;
    private const int ClosenessWeight = 3;
    private const int ContactWeight = 15;
    private const int FlankWeight = 10;
    private const int CutOffWeight = 5;
    private const int WallWeight = 6;
    private const int RestlessWeight = 30;
    private const int WoundedPreyWeight = 10;

    /// <summary>
    /// Une carte envisagée : sa valeur et sa cible depuis une case donnée. <c>Plain</c> : les dégâts que la parade de la
    /// cible peut absorber (0 pour une attaque perçante, ou si ce n'est pas une attaque).
    /// </summary>
    private readonly record struct CardOption(int Value, int RepeatValue, Combatant? Target, int Plain = 0);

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
        List<CardInstance> hand = Playable(self).ToList();
        int[] costs = hand.Select(c => combat.CardCost(self, c)).ToArray();
        CardOption[] here = hand.Select(c => BestOption(combat, self, c.Definition, self.Position, moved: false)).ToArray();
        var there = new CardOption[hand.Count];
        List<Combatant> guarded = combat.EnemiesOf(self).Where(e => e.Block > 0).ToList();

        // À trois pas par tour, un mur se contourne en plusieurs tours : on compte les pas, pas la ligne droite.
        Dictionary<HexCoord, int> toNearest = HexPathfinder.Reachable(combat.Arena, nearest.Position, combat.Arena.Coords.Count());

        // Rester sur place est le premier plan examiné : à valeur égale, on ne bouge pas.
        (int Value, HexCoord Cell, int FirstCard) best = (int.MinValue, self.Position, -1);
        foreach ((HexCoord cell, int steps) in reachable.OrderBy(kv => kv.Value).ThenBy(kv => kv.Key.Q).ThenBy(kv => kv.Key.R))
        {
            bool moves = cell != self.Position;
            if (moves && combat.IsOccupied(cell, self))
            {
                continue;
            }

            for (int i = 0; i < hand.Count; i++)
            {
                there[i] = moves ? BestOption(combat, self, hand[i].Definition, cell, moved: true) : default;
            }

            int place = PlaceValue(combat, self, cell, nearest, toNearest) + Pickings(combat, self, cell, moves) + Shelter(combat, self, cell) - DangerAt(combat, self, cell) - FireCost(combat, self, cell) - steps;
            // Une lance en arrêt fait hésiter, sans clouer sur place : il faudra bien passer.
            place -= moves ? combat.BraceToll(self, cell) * CardWeight / 2 : 0;
            // Il a déjà bougé ce tour : repartir doit en valoir la peine, sinon il danse autour de sa proie.
            place -= moves && self.MovesThisTurn > 0 ? RestlessWeight : 0;
            Search(0, self.DecisionPoints, place, -1, 0, 0);

            // Essaie chaque carte : gardée, jouée avant de bouger, jouée après.
            void Search(int index, int left, int value, int first, int used, int late)
            {
                if (index == hand.Count)
                {
                    value += Breakthrough(used, late);
                    if (value > best.Value)
                    {
                        best = (value, cell, first);
                    }

                    return;
                }

                Search(index + 1, left, value, first, used, late);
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
                    Search(index + 1, left - costs[index], value + now, leads ? index : first, used | (1 << index), late);
                }

                int later = repeated ? there[index].RepeatValue : there[index].Value;
                if (later > 0)
                {
                    Search(index + 1, left - costs[index], value + later, first, used | (1 << index), late | (1 << index));
                }
            }

            // Chaque carte a été jugée seule, comme si elle butait sur toute la parade. Or la parade ne sert qu'une
            // fois : le deuxième coup passe là où le premier l'a usée.
            int Breakthrough(int used, int late)
            {
                int gain = 0;
                foreach (Combatant enemy in guarded)
                {
                    int total = 0;
                    int stopped = 0;
                    for (int i = 0; i < hand.Count; i++)
                    {
                        CardOption option = (late & (1 << i)) != 0 ? there[i] : here[i];
                        if ((used & (1 << i)) != 0 && option.Target == enemy)
                        {
                            total += option.Plain;
                            stopped += System.Math.Min(enemy.Block, option.Plain);
                        }
                    }

                    gain += (stopped - System.Math.Min(enemy.Block, total)) * (CardWeight - (CardWeight / DamageEffect.BlockWear));
                }

                return gain;
            }
        }

        if (best.FirstCard >= 0)
        {
            return CombatDecision.Play(hand[best.FirstCard], here[best.FirstCard].Target);
        }

        return best.Cell != self.Position ? CombatDecision.MoveTo(best.Cell) : CombatDecision.End;
    }

    /// <summary>
    /// Une bête ne hurle que de loin, en approche. Au contact, elle mord ; et elle ne s'écarte pas de sa proie pour aller
    /// crier plus loin (demandé par l'auteur le 31/12/2026). Son cri d'adieu, lui, couvre sa fuite (<see cref="DecideFlight"/>).
    /// </summary>
    private static bool CriesFrom(CombatSession combat, Combatant self, HexCoord from)
        => self.Ai is { KeepsDistance: true } || combat.EnemiesOf(self).All(e => e.Position.DistanceTo(from) > 1 && e.Position.DistanceTo(self.Position) > 1);

    /// <summary>Un dernier hurlement avant de détaler : celui qui a peur poursuit moins bien.</summary>
    private static CombatDecision? PartingCry(CombatSession combat, Combatant self)
    {
        foreach (CardInstance card in Playable(self).Where(c => c.Definition.IsCry && combat.CardCost(self, c) <= self.DecisionPoints))
        {
            // Un seul cri suffit : qui a déjà peur n'en entend pas un deuxième.
            HashSet<string> scares = card.Definition.Effects.OfType<AddStatusCardEffect>().Select(e => e.StatusCard.Id).ToHashSet();
            Combatant? heard = combat.EnemiesOf(self).Where(e => !e.Cards.Hand.Any(c => scares.Contains(c.Definition.Id)) && combat.CanTargetFrom(card.Definition, self.Position, e) && Score(combat, self, card.Definition, e) > 0)
                .OrderBy(e => e.Position.DistanceTo(self.Position)).ThenBy(e => self.Position.ClockTo(e.Position)).FirstOrDefault();
            if (heard is not null)
            {
                return CombatDecision.Play(card, heard);
            }
        }

        return null;
    }

    /// <summary>Valeur d'une carte jouée depuis <paramref name="from"/>, sur sa meilleure cible.</summary>
    private static CardOption BestOption(CombatSession combat, Combatant self, CardDefinition card, HexCoord from, bool moved)
    {
        if (card.Targeting != CardTargeting.Enemy)
        {
            // Un tourbillon vaut ce qu'il toucherait depuis la case d'arrivée.
            int swept = card.Effects.OfType<AreaDamageEffect>().Sum(area => area.ScoreFrom(combat, self, from, null, card)) * CardWeight;
            if (swept > 0 || card.Effects.Any(e => e is AreaDamageEffect))
            {
                return new CardOption(swept, swept, null);
            }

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
            if (!combat.CanTargetFrom(card, from, enemy) || (card.IsCry && !CriesFrom(combat, self, from)))
            {
                continue;
            }

            // Une carte inutile le reste, même sur la cible désignée.
            int score = Score(combat, self, card, enemy);
            int hits = card.Effects.Sum(e => e is DamageEffect hit ? hit.Hits : e is AreaDamageEffect ? 1 : 0);
            int called = score > 0 ? OrderBonus(combat, self, enemy) + PreyBonus(self, enemy) : 0;
            // Les dégâts sont calculés d'ici ; depuis une butte, il frapperait plus fort.
            int climb = hits * (combat.HeightBonus(from, enemy.Position) - combat.HeightBonus(self.Position, enemy.Position) + combat.PincerBonus(self, from, enemy, card)) * CardWeight;
            int value = score * CardWeight - patience + called + (score > 0 ? climb : 0);
            if (value > best.Value)
            {
                best = new CardOption(value, Score(combat, self, card, enemy, countStatus: false) * CardWeight - patience, enemy,
                    card.Effects.OfType<DamageEffect>().Where(e => !e.IgnoresBlock).Sum(e => combat.PreviewDamage(self, enemy, e.Amount) * e.Hits));
            }
        }

        return best;
    }

    /// <summary>
    /// Valeur d'une case où finir le déplacement : près de l'ennemi, et au contact pour ceux qui
    /// le cherchent. En meute, elle prend la cible en tenaille (à l'opposé d'un allié déjà au
    /// contact) et évite de s'agglutiner.
    /// </summary>
    private static int PlaceValue(CombatSession combat, Combatant self, HexCoord cell, Combatant target, Dictionary<HexCoord, int> toTarget)
    {
        int distance = cell.DistanceTo(target.Position);
        switch (combat.OrderFor(self))
        {
            // « Recule » : chaque case d'écart compte, jusqu'à être hors d'atteinte.
            case { Kind: AllyOrderKind.FallBack }:
                return System.Math.Min(SafeDistance, combat.EnemiesOf(self).Min(e => e.Position.DistanceTo(cell))) * RetreatWeight;

            // « Protège-moi » : d'abord à côté du héros, puis du côté d'où vient le danger.
            case { Kind: AllyOrderKind.Protect } order:
                return -System.Math.Max(0, cell.DistanceTo(order.Leader.Position) - 1) * GuardWeight - distance * ClosenessWeight + (distance == 1 ? ContactWeight : 0);
        }

        // Inutile d'avancer plus près que la portée de ses attaques : à portée, il garde sa place.
        // « À portée » veut dire qu'un de ses coups toucherait d'ici : se fier à la portée écrite sur la carte laissait deux
        // adversaires se regarder sans fin, l'un comptant sur une charge que l'obstacle entre eux rendait impossible.
        int value = InReach(combat, self, cell, target) ? 0 : -System.Math.Max(1, toTarget.GetValueOrDefault(cell, 2 * distance) - 1) * ClosenessWeight;
        if (self.Ai is { KeepsDistance: true })
        {
            // Se faire coller, c'est perdre : il recule tant que ses attaques portent encore.
            int nearestFoe = combat.EnemiesOf(self).Min(e => e.Position.DistanceTo(cell));
            return value - (nearestFoe <= 1 ? 2 * ContactWeight : nearestFoe == 2 ? ContactWeight : 0);
        }

        bool inPack = InPack(combat, self);
        if (distance != 1 || !(inPack || self.Ai is { SeeksContact: true }))
        {
            return value;
        }

        value += ContactWeight;
        // Dos au mur : du côté où la proie n'a plus de case derrière elle, elle ne reculera pas.
        if (self.Ai is { Instinct: true } or { PackTactics: true } && self.Position.DistanceTo(target.Position) > 1)
        {
            HexCoord behind = target.Position * 2 - cell;
            value += !combat.Arena.IsWalkable(behind) || combat.IsOccupied(behind, self) ? WallWeight : 0;
        }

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

            // Une proie affaiblie voudra s'enfuir : on se place entre elle et la sortie.
            if (target.Hp * 2 <= target.MaxHp && combat.ExitCells.Count > 0
                && combat.ExitCells.Min(e => e.DistanceTo(cell)) < combat.ExitCells.Min(e => e.DistanceTo(target.Position)))
            {
                value += CutOffWeight;
            }
        }
        else if (inPack)
        {
            value += cell == self.Position ? 2 * FlankWeight : 0;
        }

        return value;
    }

    /// <summary>Un chapardeur fait un détour pour ce qui traîne, tant qu'il a les mains vides.</summary>
    private static int Pickings(CombatSession combat, Combatant self, HexCoord cell, bool moves)
        => moves && self.Ai is { Scavenges: true } && self.Cards.Belt.Count == 0 && combat.Litter.Count > 0
            ? combat.PathTo(self, cell) is { } path && path.Any(combat.Litter.ContainsKey) ? FindWeight : 0
            : 0;

    /// <summary>Celui qui encaisse pour les autres reste à côté d'eux, à valeur presque égale.</summary>
    private static int Shelter(CombatSession combat, Combatant self, HexCoord cell)
        => self.Ai is { Guards: true } && !combat.IsMaster(self) && Allies(combat, self).Any(a => a.Ai is { Guards: false } && a.Position.DistanceTo(cell) == 1) ? ShelterWeight : 0;

    // Moins qu'un coup au contact, plus que quelques pas de travers.
    private const int FindWeight = 25;
    private const int ShelterWeight = 8;

    // Poids des consignes données aux alliés (même unité que ci-dessus).
    private const int SafeDistance = 5;
    private const int RetreatWeight = 20;
    private const int GuardWeight = 25;
    private const int CalledTargetBonus = 30;

    /// <summary>
    /// Les rusés (instinct, meute, tireurs) s'acharnent sur le plus blessé de ceux qu'ils peuvent atteindre ; les brutes
    /// cognent sans choisir. Ne départage que des coups à peu près équivalents.
    /// </summary>
    private static int PreyBonus(Combatant self, Combatant enemy)
        => self.Ai is { Instinct: true } or { PackTactics: true } or { KeepsDistance: true }
            ? WoundedPreyWeight * (enemy.MaxHp - enemy.Hp) / System.Math.Max(1, enemy.MaxHp)
            : 0;

    /// <summary>Ce qu'ajoute la consigne en cours à l'intérêt d'une cible.</summary>
    private static int OrderBonus(CombatSession combat, Combatant self, Combatant enemy) => combat.OrderFor(self) switch
    {
        { Kind: AllyOrderKind.Focus } order when order.Target == enemy => CalledTargetBonus,
        { Kind: AllyOrderKind.Protect } order when order.Leader.Position.DistanceTo(enemy.Position) <= 1 => CalledTargetBonus / 2,
        _ => 0,
    };

    /// <summary>Ce que coûte le feu pour finir le tour sur cette case : le chemin, puis le début du tour suivant.</summary>
    private static int FireCost(CombatSession combat, Combatant self, HexCoord cell)
    {
        if (combat.Ground.IsEmpty || self.IsFireproof)
        {
            return 0;
        }

        int damage = combat.FireOnTheWay(self, cell) + (combat.Burns(self, cell) ? combat.FireDamage(self) : 0);
        return damage * CardWeight * (damage >= self.Hp ? 10 : 1);
    }

    /// <summary>La case le satisfait-elle : au contact s'il le cherche, sinon là d'où l'une de ses attaques toucherait vraiment ?</summary>
    private static bool InReach(CombatSession combat, Combatant self, HexCoord cell, Combatant target)
        => cell.DistanceTo(target.Position) <= 1 || (!InPack(combat, self) && self.Ai is not { SeeksContact: true }
            && Playable(self).Concat(self.Cards.Stances).Concat(self.Cards.DrawPile).Concat(self.Cards.Discard).Select(c => c.Definition)
                .Any(c => c.Kind == CardKind.Attack && c.Targeting == CardTargeting.Enemy && combat.CanTargetFrom(c, cell, target)
                    && (!c.Effects.Any(e => e is ChargeEffect) || ChargeEffect.Lands(combat, cell, target))));

    /// <summary>
    /// Le monstre veut-il fuir ? Très blessé, ou moral effondré (chef abattu, meute décimée, §7.9).
    /// Seuls les monstres capables de fuir (<see cref="AiProfile.FleeHealthRatio"/> &gt; 0) le font :
    /// un slime affamé ne recule jamais.
    /// </summary>
    private static bool WantsToFlee(CombatSession combat, Combatant self)
        => combat.IsMakingOff(self) || (!combat.IsMaster(self) && self.Ai is { FleeHealthRatio: > 0f } profile
            && (self.Hp <= self.MaxHp * profile.FleeHealthRatio || combat.MoraleBroken(self)));

    private static CombatDecision? DecideFlight(CombatSession combat, Combatant self, Dictionary<HexCoord, int> reachable)
    {
        if (PartingCry(combat, self) is { } cry)
        {
            return cry;
        }

        if (combat.ExitCells.Contains(self.Position))
        {
            return PartingShot(combat, self) ?? CombatDecision.Flee;
        }

        HexCoord? exit = reachable.Keys.Where(combat.ExitCells.Contains).OrderBy(c => reachable[c]).Cast<HexCoord?>().FirstOrDefault();
        if (exit is { } exitCell)
        {
            return PartingShot(combat, self) ?? CombatDecision.MoveTo(exitCell);
        }

        // Aucune sortie à portée : s'éloigner le plus possible de l'ennemi le plus proche.
        int DistanceToEnemies(HexCoord cell) => combat.EnemiesOf(self).Min(e => e.Position.DistanceTo(cell));
        int current = DistanceToEnemies(self.Position);
        HexCoord best = reachable.Keys.OrderByDescending(DistanceToEnemies).First();
        return DistanceToEnemies(best) > current ? CombatDecision.MoveTo(best) : null;
    }

    /// <summary>Le coup d'adieu : sa meilleure attaque portée d'ici, avant de partir.</summary>
    private static CombatDecision? PartingShot(CombatSession combat, Combatant self)
    {
        CombatDecision? best = null;
        int bestValue = 0;
        foreach (CardInstance card in Playable(self))
        {
            // Une carte qui finit le tour le laisserait sur place.
            if (card.Definition.Kind != CardKind.Attack || card.Definition.EndsTurn || combat.CardCost(self, card) > self.DecisionPoints)
            {
                continue;
            }

            CardOption option = BestOption(combat, self, card.Definition, self.Position, moved: false);
            if (option.Value > bestValue)
            {
                (bestValue, best) = (option.Value, CombatDecision.Play(card, option.Target));
            }
        }

        return best;
    }

    /// <summary>Le loup seul esquive d'instinct ; le slime et la meute, non, sauf si l'espèce a appris.</summary>
    private static bool FearsPreparedStrikes(CombatSession combat, Combatant self)
        => (self.Ai is { Instinct: true } && !InPack(combat, self)) || self.Ai is { WaryOfPreparedStrikes: true };

    /// <summary>Finir son tour là où l'eau arrive coûte des PD : compté comme autant de dégâts.</summary>
    private const int TideWorry = 5;

    /// <summary>Ce que coûterait de finir le tour sur cette case, à portée d'un coup préparé (0 : à l'abri).</summary>
    /// <remarks>
    /// Compté dans le plan, et non traité avant lui : sinon le monstre esquivait, revenait au
    /// contact, esquivait encore… jusqu'à épuiser ses points de déplacement.
    /// </remarks>
    private static int DangerAt(CombatSession combat, Combatant self, HexCoord cell)
    {
        // Les cases rouges, tout le monde les voit.
        int danger = (combat.BlowDamage(self, cell) + (combat.NextFlood().Contains(cell) ? TideWorry : 0) + (!self.IsFireproof && combat.NextEmbers().Contains(cell) ? combat.FireDamage(self) : 0)) * CardWeight;
        if (!FearsPreparedStrikes(combat, self))
        {
            return danger;
        }

        foreach (Combatant enemy in combat.EnemiesOf(self))
        {
            if (enemy.Prepared is not { } strike || strike.Target != self)
            {
                continue;
            }

            int distance = cell.DistanceTo(enemy.Position);
            if (distance < strike.Card.MinRange || distance > combat.EffectiveMaxRange(strike.Card, enemy.Position, cell)
                || (strike.Card.RequiresLineOfSight && !combat.Sees(enemy.Position, cell)))
            {
                continue;
            }

            int damage = combat.PreviewDamage(enemy, self, strike.Amount, strike.Card);
            // Mourir sur place est pire que tout ce qu'une carte peut rapporter.
            danger += damage * CardWeight * (damage >= self.Hp + self.Block ? 10 : 1);
        }

        return danger;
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

        // Qui ne se défend pas ne presse pas : on garde ses coups pour celui qui en rend.
        return target?.Ai is { IsHelpless: true } ? score / 2 : score;
    }
}
