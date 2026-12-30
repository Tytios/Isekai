using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;

namespace Isekai.Simulation.Town;

/// <summary>De quoi parle une rumeur.</summary>
public enum RumorKind
{
    Ruin,
    Monster,

    /// <summary>Un groupe d'aventuriers blessé, quelque part dehors.</summary>
    Party,
    Village,

    /// <summary>Ce qui s'est passé dernièrement : rien à marquer sur la carte.</summary>
    News,

    /// <summary>L'entrée d'un donjon.</summary>
    Dungeon,
}

/// <summary>Une rumeur : toujours vraie au moment où on la raconte.</summary>
/// <param name="Kind">Nature.</param>
/// <param name="Subject">De qui ou de quoi : deux rumeurs du même sujet n'en font qu'une.</param>
/// <param name="Text">Ce qu'on raconte.</param>
/// <param name="Q">Case, s'il y a un lieu à marquer sur la carte.</param>
/// <param name="R">Case.</param>
/// <param name="Day">Jour où le héros l'a entendue.</param>
public sealed record Rumor(RumorKind Kind, string Subject, string Text, int? Q = null, int? R = null, int Day = 0)
{
    [System.Text.Json.Serialization.JsonIgnore]
    public HexCoord? Cell => Q is { } q && R is { } r ? new HexCoord(q, r) : null;

    /// <summary>Un monstre rôde, un groupe se déplace : au bout de ce temps, le renseignement est périmé.</summary>
    public bool IsStale(int day) => Kind is RumorKind.Monster or RumorKind.Party && day - Day >= (Kind == RumorKind.Party ? 1 : 3);
}

/// <summary>
/// Ce que le héros a entendu dans les tavernes. On paie à boire, les langues se délient ; ce qu'on apprend
/// est vrai, et va sur la carte.
/// </summary>
public sealed class RumorBook
{
    /// <summary>Au-delà, on n'écoute plus les vieilles nouvelles.</summary>
    private const int MaxNews = 6;

    private readonly List<Rumor> _known;
    private readonly List<string> _news;

    public RumorBook(IEnumerable<Rumor>? known = null, IEnumerable<string>? news = null)
    {
        _known = known?.ToList() ?? new List<Rumor>();
        _news = news?.ToList() ?? new List<string>();
    }

    public IReadOnlyList<Rumor> Known => _known;

    /// <summary>Nouvelles du pays que le héros n'a pas encore entendues.</summary>
    public IReadOnlyList<string> News => _news;

    /// <summary>Il s'est passé quelque chose : on en parlera à la taverne, pas au milieu des bois.</summary>
    public void Spread(string news)
    {
        _news.Remove(news);
        _news.Add(news);
        if (_news.Count > MaxNews)
        {
            _news.RemoveAt(0);
        }
    }

    /// <summary>Cette nouvelle a déjà été racontée au héros : la taverne en parlera d'une autre.</summary>
    public void Heard(string news) => _news.Remove(news);

    public bool Knows(RumorKind kind, HexCoord cell) => _known.Any(r => r.Kind == kind && r.Cell == cell);

    /// <summary>Reste-t-il quelque chose à apprendre ?</summary>
    public bool HasMore(IEnumerable<Rumor> facts) => _news.Count > 0 || facts.Any(IsNew);

    /// <summary>Quelqu'un parle : un fait encore inconnu, noté si l'on peut y aller ; <c>null</c> s'il n'y a rien de neuf.</summary>
    /// <param name="facts">Ce qui est vrai en ce moment.</param>
    /// <param name="day">Jour.</param>
    /// <param name="random">Hasard.</param>
    public Rumor? Hear(IEnumerable<Rumor> facts, int day, IRandom random)
    {
        List<Rumor> fresh = facts.Where(IsNew).ToList();
        // Un lieu où aller vaut mieux qu'un ragot : on ne paie pas à boire pour rien.
        if (_news.Count > 0 && (fresh.Count == 0 || random.Next(0, 100) < 30))
        {
            string news = _news[^1];
            _news.RemoveAt(_news.Count - 1);
            return new Rumor(RumorKind.News, news, news, Day: day);
        }

        if (fresh.Count == 0)
        {
            return null;
        }

        Rumor heard = fresh[random.Next(0, fresh.Count)] with { Day = day };
        _known.RemoveAll(r => r.Kind == heard.Kind && r.Subject == heard.Subject);
        _known.Add(heard);
        return heard;
    }

    /// <summary>Un fait trouvé soi-même ; faux si on le savait déjà.</summary>
    public bool Learn(Rumor fact, int day)
    {
        if (!IsNew(fact))
        {
            return false;
        }

        _known.Add(fact with { Day = day });
        return true;
    }

    /// <summary>Oublie ce qui n'est plus vrai (ruine fouillée, monstre abattu) ou trop vieux.</summary>
    public void Prune(int day, Func<Rumor, bool> isOver) => _known.RemoveAll(r => r.IsStale(day) || isOver(r));

    private bool IsNew(Rumor fact) => !_known.Any(r => r.Kind == fact.Kind && r.Subject == fact.Subject);
}
