using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Common;

namespace Isekai.Simulation.Town;

/// <summary>Un geste de quelqu'un d'assis (chacun a son animation, voir <c>HallCrowd</c>).</summary>
public enum TalkMove
{
    /// <summary>Parler, d'une main.</summary>
    Speak,

    /// <summary>Parler, les deux mains ouvertes.</summary>
    Explain,

    /// <summary>Raconter en grand : « il était grand comme ça ».</summary>
    Tell,

    /// <summary>S'entêter, l'index planté dans la table.</summary>
    Insist,

    /// <summary>Se pencher pour un secret.</summary>
    Whisper,
    Listen,
    Nod,

    /// <summary>« Non, non. »</summary>
    Refuse,
    Shrug,
    Laugh,

    /// <summary>Rire plié en deux, en tapant la table.</summary>
    LaughSlap,

    /// <summary>Rire renversé en arrière.</summary>
    LaughBack,

    /// <summary>La chope frappe la table, tinte contre les autres, puis on boit.</summary>
    Cheers,

    /// <summary>Lever sa chope en silence.</summary>
    Raise,

    /// <summary>Deux coups de chope sur la table.</summary>
    Pound,
    Drink,
    Eat,

    /// <summary>Se balancer avec la musique.</summary>
    Sway,
    Clap,

    /// <summary>Lever le bras vers la serveuse.</summary>
    Call,

    /// <summary>Secouer les dés dans son poing et les lancer au milieu de la table.</summary>
    RollDice,

    /// <summary>Suivre du doigt les lignes de son livre.</summary>
    Read,

    /// <summary>Tirer ses pièces de sa bourse, une par une.</summary>
    CountCoins,

    /// <summary>Faire briller son casque au chiffon.</summary>
    Polish,

    /// <summary>Se resservir à la bouteille.</summary>
    Pour,

    /// <summary>Boire dans son gobelet.</summary>
    Sip,
}

/// <summary>Ce que quelqu'un a posé à côté de lui sur la table.</summary>
public enum Belonging
{
    None,
    Dice,
    Book,
    Purse,
    Helmet,
}

/// <summary>Sorte de moment partagé à une table.</summary>
public enum TalkKind
{
    /// <summary>On se répond.</summary>
    Chat,

    /// <summary>Une histoire, et toute la table rit à la fin.</summary>
    Story,

    /// <summary>Deux têtus ; un troisième tranche.</summary>
    Quarrel,
    Toast,

    /// <summary>Messes basses.</summary>
    Secret,

    /// <summary>On écoute le barde.</summary>
    Music,

    /// <summary>Chacun mange, boit, se tait.</summary>
    Quiet,

    /// <summary>Une partie de dés : deux joueurs, et ceux qui regardent.</summary>
    Dice,
}

/// <summary>Quelqu'un d'assis à cette table.</summary>
/// <param name="Id">Sa place.</param>
/// <param name="HasMug">Une chope pleine devant lui.</param>
/// <param name="HasFood">Une assiette pleine devant lui.</param>
/// <param name="HasBottle">Une bouteille et son gobelet devant lui.</param>
/// <param name="Aside">Ce qu'il a posé à côté de lui.</param>
public sealed record TalkGuest(int Id, bool HasMug = false, bool HasFood = false, bool HasBottle = false, Belonging Aside = Belonging.None);

/// <summary>Un geste, à un moment de la scène.</summary>
/// <param name="At">Secondes depuis le début de la scène.</param>
/// <param name="Who">Qui le fait.</param>
/// <param name="Move">Ce qu'il fait.</param>
/// <param name="Toward">Vers qui il se tourne (<see cref="TableTalk.Bard"/> : vers la musique ; nul : devant lui).</param>
public sealed record TalkBeat(double At, int Who, TalkMove Move, int? Toward = null);

/// <summary>Un moment complet, joué d'un bout à l'autre par la tablée.</summary>
public sealed record TalkScene(TalkKind Kind, double Seconds, IReadOnlyList<TalkBeat> Beats);

/// <summary>
/// La conversation d'une tablée. Au lieu de gestes tirés au hasard chacun dans son coin, la table joue
/// de petites scènes : l'un parle, les autres se tournent vers lui, on lui répond, on rit ensemble.
/// </summary>
/// <remarks>Une instance par table : elle se souvient de sa dernière scène pour ne pas la rejouer.</remarks>
public sealed class TableTalk
{
    /// <summary>« Vers qui ? » : le barde.</summary>
    public const int Bard = -1;

    /// <summary>Durée de chaque geste ; celle des animations (<c>Tools/blender/poses.py</c>).</summary>
    public static readonly IReadOnlyDictionary<TalkMove, double> Seconds = new Dictionary<TalkMove, double>
    {
        [TalkMove.Speak] = 4.6,
        [TalkMove.Explain] = 4.2,
        [TalkMove.Tell] = 7.0,
        [TalkMove.Insist] = 3.6,
        [TalkMove.Whisper] = 4.8,
        [TalkMove.Listen] = 5.6,
        [TalkMove.Nod] = 1.8,
        [TalkMove.Refuse] = 2.4,
        [TalkMove.Shrug] = 2.2,
        [TalkMove.Laugh] = 2.8,
        [TalkMove.LaughSlap] = 3.4,
        [TalkMove.LaughBack] = 3.6,
        [TalkMove.Cheers] = 4.6,
        [TalkMove.Raise] = 3.0,
        [TalkMove.Pound] = 2.0,
        [TalkMove.Drink] = 3.4,
        [TalkMove.Eat] = 4.4,
        [TalkMove.Sway] = 6.4,
        [TalkMove.Clap] = 3.2,
        [TalkMove.Call] = 2.8,
        [TalkMove.RollDice] = 4.0,
        [TalkMove.Read] = 8.0,
        [TalkMove.CountCoins] = 5.6,
        [TalkMove.Polish] = 5.0,
        [TalkMove.Pour] = 3.6,
        [TalkMove.Sip] = 3.4,
    };

    /// <summary>
    /// Ce geste convient-il à ce que cette personne a devant elle ? On ne mange pas ses dés, on ne trinque
    /// pas avec une assiette. Tout geste passe par cette règle avant d'être joué.
    /// </summary>
    /// <param name="guest">La personne et ce qui est posé devant elle.</param>
    /// <param name="move">Le geste.</param>
    /// <param name="dice">Quelqu'un à sa table a des dés : ils passent de main en main.</param>
    public static bool Suits(TalkGuest guest, TalkMove move, bool dice = false) => move switch
    {
        TalkMove.Cheers or TalkMove.Pound or TalkMove.Drink or TalkMove.Sway => guest.HasMug,
        TalkMove.Raise => guest.HasMug || guest.HasBottle,
        TalkMove.Eat => guest.HasFood,
        TalkMove.Pour or TalkMove.Sip => guest.HasBottle,
        TalkMove.RollDice => dice || guest.Aside == Belonging.Dice,
        TalkMove.Read => guest.Aside == Belonging.Book,
        TalkMove.CountCoins => guest.Aside == Belonging.Purse,
        TalkMove.Polish => guest.Aside == Belonging.Helmet,
        _ => true,
    };

    /// <summary>Ce que quelqu'un sort de sa besace en s'asseyant.</summary>
    /// <param name="random">Hasard.</param>
    /// <param name="company">Combien ils sont à table : seul, on ne joue pas aux dés.</param>
    /// <param name="diceOut">Des dés sont déjà sur cette table.</param>
    public static Belonging Unpack(IRandom random, int company, bool diceOut)
    {
        int roll = random.Next(0, 100);
        if (company < 2)
        {
            return roll switch { < 45 => Belonging.None, < 68 => Belonging.Book, < 84 => Belonging.Purse, _ => Belonging.Helmet };
        }

        return roll switch
        {
            < 66 => Belonging.None,
            < 82 => diceOut ? Belonging.None : Belonging.Dice,
            < 89 => Belonging.Purse,
            < 95 => Belonging.Helmet,
            _ => Belonging.Book,
        };
    }

    private readonly IRandom _random;
    private readonly List<TalkBeat> _beats = new();
    private readonly Dictionary<int, double> _busyUntil = new();
    private TalkKind? _last;
    private int _lastSpeaker = -1;

    public TableTalk(IRandom random) => _random = random;

    /// <summary>Le moment suivant.</summary>
    /// <param name="guests">Ceux qui sont assis et éveillés.</param>
    /// <param name="music">Le barde joue-t-il ?</param>
    /// <param name="somber">De retour d'une quête ratée : pas de rire, on lève son verre en silence.</param>
    public TalkScene Next(IReadOnlyList<TalkGuest> guests, bool music, bool somber = false)
    {
        _beats.Clear();
        _busyUntil.Clear();
        TalkKind kind = Choose(guests, music, somber);
        _last = kind;
        double end = kind switch
        {
            TalkKind.Chat => Chat(guests, somber),
            TalkKind.Story => Story(guests),
            TalkKind.Quarrel => Quarrel(guests),
            TalkKind.Toast => somber ? Tribute(guests) : Toast(guests),
            TalkKind.Secret => Secret(guests),
            TalkKind.Music => Music(guests),
            TalkKind.Dice => Dice(guests),
            _ => Quiet(guests, music),
        };
        // Un silence entre deux moments, plus long quand le cœur n'y est pas.
        double pause = (somber ? 5 : 1.2) + (_random.Next(0, 30) / 10.0);
        return new TalkScene(kind, end + pause, _beats.OrderBy(b => b.At).ToList());
    }

    private TalkKind Choose(IReadOnlyList<TalkGuest> guests, bool music, bool somber)
    {
        var weights = new List<(TalkKind Kind, int Weight)> { (TalkKind.Quiet, guests.Count < 2 ? 60 : somber ? 60 : 12) };
        int mugs = guests.Count(g => g.HasMug);
        if (music && !somber)
        {
            weights.Add((TalkKind.Music, guests.Count < 2 ? 40 : 10));
        }

        if (guests.Count >= 2)
        {
            weights.Add((TalkKind.Chat, 34));
            if (mugs >= 2)
            {
                weights.Add((TalkKind.Toast, somber ? 14 : 20));
            }

            if (!somber)
            {
                if (guests.Any(g => g.Aside == Belonging.Dice))
                {
                    // Qui sort des dés n'est pas venu pour les regarder.
                    weights.Add((TalkKind.Dice, 60));
                }

                weights.Add((TalkKind.Story, 20));
                weights.Add((TalkKind.Quarrel, 10));
                weights.Add((TalkKind.Secret, 8));
            }
        }

        // Jamais deux fois le même moment de suite, sauf s'il n'y a rien d'autre à faire.
        if (weights.Count > 1)
        {
            weights.RemoveAll(w => w.Kind == _last);
        }

        int roll = _random.Next(0, weights.Sum(w => w.Weight));
        foreach ((TalkKind kind, int weight) in weights)
        {
            if ((roll -= weight) < 0)
            {
                return kind;
            }
        }

        return weights[^1].Kind;
    }

    /// <summary>Deux ou trois répliques ; qui n'est pas concerné écoute, boit ou mange.</summary>
    private double Chat(IReadOnlyList<TalkGuest> guests, bool somber)
    {
        TalkGuest speaker = NewSpeaker(guests);
        double t = 0;
        int lines = somber ? 1 : _random.Next(2, 4);
        for (int i = 0; i < lines; i++)
        {
            TalkGuest to = Other(guests, speaker);
            TalkMove line = _random.Next(0, 100) < 50 ? TalkMove.Speak : TalkMove.Explain;
            Add(t, speaker, line, to.Id);
            double length = Seconds[line];
            // Celui à qui l'on parle réagit avant la fin : on ne s'écoute pas comme des statues.
            Add(t + 0.35, to, TalkMove.Nod, speaker.Id);
            Add(t + length - 1.4, to, _random.Next(0, 100) switch { < 45 => TalkMove.Nod, < 65 => TalkMove.Shrug, < 80 => TalkMove.Refuse, _ => TalkMove.Nod }, speaker.Id);
            foreach (TalkGuest listener in guests.Where(g => g != speaker && g != to))
            {
                Add(t + Delay(2, 9), listener, Idle(listener), speaker.Id);
            }

            // La réponse mord sur la fin de la phrase.
            t += length - 0.2;
            speaker = to;
        }

        if (!somber && _random.Next(0, 100) < 40)
        {
            return LaughTogether(guests, t, null);
        }

        return t + 1.2;
    }

    /// <summary>L'un raconte, tous le regardent, puis la table éclate de rire.</summary>
    private double Story(IReadOnlyList<TalkGuest> guests)
    {
        TalkGuest teller = NewSpeaker(guests);
        Add(0, teller, TalkMove.Speak, Other(guests, teller).Id);
        double told = Seconds[TalkMove.Speak] - 0.2;
        Add(told, teller, TalkMove.Tell);
        foreach (TalkGuest listener in guests.Where(g => g != teller))
        {
            Add(Delay(3, 10), listener, TalkMove.Listen, teller.Id);
            Add(told + 1.6 + Delay(0, 15), listener, _random.Next(0, 100) < 60 ? TalkMove.Nod : TalkMove.Shrug, teller.Id);
        }

        // On rit au moment où la bête s'abat sur la table (aux six dixièmes du récit).
        return LaughTogether(guests, told + (Seconds[TalkMove.Tell] * 0.66), teller);
    }

    private double Quarrel(IReadOnlyList<TalkGuest> guests)
    {
        TalkGuest first = NewSpeaker(guests);
        TalkGuest second = Other(guests, first);
        List<TalkGuest> others = guests.Where(g => g != first && g != second).ToList();
        Add(0, first, TalkMove.Insist, second.Id);
        Add(1.2, second, TalkMove.Refuse, first.Id);
        double t = Seconds[TalkMove.Insist];
        Add(t, second, TalkMove.Insist, first.Id);
        Add(t + 1.0, first, TalkMove.Refuse, second.Id);
        foreach (TalkGuest other in others)
        {
            Add(Delay(4, 14), other, TalkMove.Listen, first.Id);
        }

        t += Seconds[TalkMove.Insist];
        if (others.Count > 0)
        {
            // Le troisième tranche, et les deux têtus finissent par rire.
            TalkGuest judge = others[_random.Next(0, others.Count)];
            Add(t + 0.2, judge, TalkMove.Explain, first.Id);
            Add(t + 1.2, first, TalkMove.Nod, judge.Id);
            Add(t + 1.5, second, TalkMove.Shrug, judge.Id);
            t += Seconds[TalkMove.Explain];
        }
        else
        {
            Add(t, first, TalkMove.Shrug, second.Id);
            t += 1.4;
        }

        return LaughTogether(guests, t, null);
    }

    /// <summary>Un coup de chope pour réclamer le silence, puis toutes les chopes ensemble.</summary>
    private double Toast(IReadOnlyList<TalkGuest> guests)
    {
        List<TalkGuest> drinkers = guests.Where(g => g.HasMug).ToList();
        TalkGuest host = drinkers[_random.Next(0, drinkers.Count)];
        _lastSpeaker = host.Id;
        Add(0, host, TalkMove.Pound);
        foreach (TalkGuest guest in guests.Where(g => g != host))
        {
            Add(0.5 + Delay(0, 4), guest, TalkMove.Nod, host.Id);
        }

        // La chope frappe la table une première fois dès 2,5 s.
        double clink = 2.5;
        foreach (TalkGuest guest in guests)
        {
            // À quelques centièmes près : les chopes frappent presque d'un seul coup, pas au métronome.
            Add(clink + (_random.Next(0, 7) / 100.0), guest, guest.HasMug ? TalkMove.Cheers : guest.HasBottle ? TalkMove.Raise : TalkMove.Clap);
        }

        double end = clink + Seconds[TalkMove.Cheers];
        return _random.Next(0, 100) < 45 ? LaughTogether(guests, end, null) : end;
    }

    /// <summary>À ceux qui ne sont pas revenus : les chopes se lèvent, sans un mot.</summary>
    private double Tribute(IReadOnlyList<TalkGuest> guests)
    {
        foreach (TalkGuest guest in guests.Where(g => g.HasMug))
        {
            Add(Delay(0, 8), guest, TalkMove.Raise);
            Add(3.6 + Delay(0, 6), guest, TalkMove.Drink);
        }

        return 8;
    }

    private double Secret(IReadOnlyList<TalkGuest> guests)
    {
        TalkGuest teller = NewSpeaker(guests);
        TalkGuest to = Other(guests, teller);
        Add(0, teller, TalkMove.Whisper, to.Id);
        Add(0.3, to, TalkMove.Listen, teller.Id);
        foreach (TalkGuest other in guests.Where(g => g != teller && g != to))
        {
            Add(Delay(2, 12), other, Idle(other), teller.Id);
        }

        double t = Seconds[TalkMove.Listen] + 0.4;
        if (_random.Next(0, 100) < 50)
        {
            Add(t, to, TalkMove.LaughSlap, teller.Id);
            Add(t + 0.4, teller, TalkMove.Laugh, to.Id);
            return t + Seconds[TalkMove.LaughSlap];
        }

        Add(t, to, TalkMove.Refuse, teller.Id);
        Add(t + 0.8, teller, TalkMove.Nod, to.Id);
        return t + Seconds[TalkMove.Refuse];
    }

    /// <summary>Un moment à écouter l'air ; tout le monde ne s'y laisse pas prendre.</summary>
    private double Music(IReadOnlyList<TalkGuest> guests)
    {
        double end = 0;
        foreach (TalkGuest guest in guests)
        {
            double at = Delay(0, 14);
            TalkMove move = !guest.HasMug ? TalkMove.Listen : _random.Next(0, 100) < 65 ? TalkMove.Sway : TalkMove.Drink;
            Add(at, guest, move, Bard);
            end = Math.Max(end, at + Seconds[move]);
        }

        return end;
    }

    private double Quiet(IReadOnlyList<TalkGuest> guests, bool music)
    {
        double end = 2;
        foreach (TalkGuest guest in guests.Where(g => g.HasFood || g.HasMug || g.HasBottle || g.Aside is not (Belonging.None or Belonging.Dice) || _random.Next(0, 100) < 25))
        {
            double at = Delay(0, 40);
            TalkMove move = Idle(guest);
            Add(at, guest, move, move == TalkMove.Listen && music ? Bard : null);
            end = Math.Max(end, at + Seconds[move]);
        }

        return end;
    }

    /// <summary>Chacun lance à son tour ; le perdant peste, l'autre rit, et la table avec lui.</summary>
    private double Dice(IReadOnlyList<TalkGuest> guests)
    {
        TalkGuest first = guests.First(g => g.Aside == Belonging.Dice);
        TalkGuest second = Other(guests, first);
        // On prend les dés tour à tour : le meneur n'est pas toujours le même.
        if (_random.Next(0, 2) == 1)
        {
            (first, second) = (second, first);
        }

        _lastSpeaker = first.Id;
        double t = 0.2;
        foreach (TalkGuest other in guests.Where(g => g != first && g != second))
        {
            Add(Delay(2, 10), other, TalkMove.Listen, first.Id);
        }

        foreach ((TalkGuest roller, TalkGuest rival) in new[] { (first, second), (second, first) })
        {
            _busyUntil.Remove(roller.Id);
            _dice = true;
            Add(t, roller, TalkMove.RollDice);
            _dice = false;
            Add(t + Seconds[TalkMove.RollDice] - 0.6, rival, TalkMove.Nod, roller.Id);
            t += Seconds[TalkMove.RollDice] + 1.0;
        }

        bool firstWins = _random.Next(0, 2) == 0;
        (TalkGuest winner, TalkGuest loser) = firstWins ? (first, second) : (second, first);
        _busyUntil.Clear();
        Add(t, loser, _random.Next(0, 2) == 0 ? TalkMove.Refuse : TalkMove.Shrug, winner.Id);
        return LaughTogether(guests.Where(g => g != loser).ToList(), t + 0.2, null);
    }

    /// <summary>Les dés circulent : le geste est permis à qui n'a pas les siens (voir <see cref="Suits"/>).</summary>
    private bool _dice;

    /// <summary>Le rire gagne la table de proche en proche ; celui qui a fait rire ne rit pas, il savoure.</summary>
    private double LaughTogether(IReadOnlyList<TalkGuest> guests, double at, TalkGuest? cause)
    {
        double end = at;
        foreach (TalkGuest guest in guests.Where(g => g != cause))
        {
            double start = at + Delay(0, 6);
            TalkMove laugh = _random.Next(0, 3) switch { 0 => TalkMove.LaughSlap, 1 => TalkMove.LaughBack, _ => TalkMove.Laugh };
            Add(start, guest, laugh, cause?.Id);
            end = Math.Max(end, start + Seconds[laugh]);
        }

        return end;
    }

    /// <summary>Ce que l'on fait pendant que d'autres parlent.</summary>
    private TalkMove Idle(TalkGuest guest)
    {
        var moves = new List<(TalkMove Move, int Weight)> { (TalkMove.Listen, 40) };
        foreach ((TalkMove move, int weight) in new[] { (TalkMove.Eat, 55), (TalkMove.Drink, 60), (TalkMove.Sip, 40), (TalkMove.Pour, 20), (TalkMove.Read, 60), (TalkMove.CountCoins, 35), (TalkMove.Polish, 35) })
        {
            if (Suits(guest, move))
            {
                moves.Add((move, weight));
            }
        }

        int roll = _random.Next(0, moves.Sum(m => m.Weight));
        return moves.First(m => (roll -= m.Weight) < 0).Move;
    }

    private TalkGuest NewSpeaker(IReadOnlyList<TalkGuest> guests)
    {
        List<TalkGuest> fresh = guests.Where(g => g.Id != _lastSpeaker).ToList();
        TalkGuest speaker = fresh[_random.Next(0, fresh.Count)];
        _lastSpeaker = speaker.Id;
        return speaker;
    }

    private TalkGuest Other(IReadOnlyList<TalkGuest> guests, TalkGuest than)
    {
        List<TalkGuest> others = guests.Where(g => g != than).ToList();
        return others[_random.Next(0, others.Count)];
    }

    /// <summary>
    /// Ajoute un geste, sauf si la personne est encore au milieu du précédent : on ne coupe un geste que
    /// pour rire ou trinquer, qui l'emportent sur tout.
    /// </summary>
    private void Add(double at, TalkGuest guest, TalkMove move, int? toward = null)
    {
        if (!Suits(guest, move, _dice))
        {
            throw new InvalidOperationException($"Geste sans son objet : {move} pour {guest}.");
        }

        bool urgent = move is TalkMove.Laugh or TalkMove.LaughBack or TalkMove.LaughSlap or TalkMove.Cheers;
        if (!urgent && _busyUntil.TryGetValue(guest.Id, out double until) && at < until - 0.3)
        {
            return;
        }

        _busyUntil[guest.Id] = at + Seconds[move];
        _beats.Add(new TalkBeat(at, guest.Id, move, toward));
    }

    private double Delay(int from, int to) => _random.Next(from, to + 1) / 10.0;
}
