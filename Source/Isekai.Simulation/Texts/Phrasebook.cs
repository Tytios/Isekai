using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Isekai.Simulation.Texts;

/// <summary>
/// Traduit un texte déjà composé en français : « Tu reçois 3 pièces. » se retrouve par le modèle
/// « Tu reçois {0}. », et ce qui remplit le trou se traduit à son tour.
/// </summary>
/// <remarks>
/// Le jeu n'écrit qu'en français ; la traduction se fait au moment d'afficher. Le reste du code
/// (sauvegardes, réseau, règles) n'a donc jamais à connaître la langue, et deux amis peuvent jouer
/// ensemble chacun dans la sienne. Un texte inconnu ressort tel quel, et se note dans
/// <see cref="Missing"/>.
/// </remarks>
public sealed class Phrasebook
{
    /// <summary>Au-delà, un modèle a assez de mots à lui pour passer avant le découpage en phrases.</summary>
    private const int StrongLetters = 12;

    /// <summary>Les textes changeants (compteurs) ne doivent pas remplir la mémoire.</summary>
    private const int CacheLimit = 6000;

    private static readonly Regex Hole = new(@"\{\w+\}", RegexOptions.Compiled);
    private static readonly Regex Letters = new(@"\p{L}{2,}", RegexOptions.Compiled);
    private static readonly Regex Separators = new(@"(\n+| {2,}[·|] {2,}| · | {2,}|(?<=[.!?…»”])(?<! [:!?»]) (?=[\p{Lu}«“]))", RegexOptions.Compiled);

    /// <summary>Lignes et colonnes seulement : on les sépare d'abord, pour garder entière une réplique de plusieurs phrases.</summary>
    private static readonly Regex Blocks = new(@"(\n+| {2,}[·|] {2,}| · | {2,})", RegexOptions.Compiled);

    /// <summary>Dernier recours, ce qui se colle autour d'un nom : « E : … », « … (chef) », « … ×3 », et les listes.</summary>
    private static readonly Regex[] Joints =
    {
        new(@"^(?<j>— |◆ |« )(?<b>.+)$", RegexOptions.Compiled),
        new(@"^(?<a>.+)(?<j> »)$", RegexOptions.Compiled),
        new(@"^(?<a>.+?)(?<j> : )(?<b>.+)$", RegexOptions.Compiled | RegexOptions.Singleline),
        new(@"^(?<a>.+?)(?<j> ?\()(?<b>.+)(?<e>\))$", RegexOptions.Compiled | RegexOptions.Singleline),
        new(@"^(?<a>.*?\p{L}[^\d]*?)(?<j> *[×+−(]?\d[\d/ ,.%()+−]*)$", RegexOptions.Compiled),
        new(@"^(?<j>[+−]? ?\d[\d/ ,.%()+−×]*)(?<b>\p{L}.*)$", RegexOptions.Compiled),
        new(@"^(?<a>.+?)(?<j>, )(?<b>.+)$", RegexOptions.Compiled),
        new(@"^(?<a>.*[^.])(?<j>[.,…:]+)$", RegexOptions.Compiled),
    };

    private readonly Dictionary<string, string> _exact = new(StringComparer.Ordinal);
    private readonly Dictionary<string, string> _capitals = new(StringComparer.Ordinal);
    private readonly List<Pattern> _strong;
    private readonly List<Pattern> _weak;
    private readonly Dictionary<string, string> _cache = new(StringComparer.Ordinal);
    private readonly HashSet<string> _known = new(StringComparer.Ordinal);
    private readonly HashSet<string> _missing = new(StringComparer.Ordinal);

    public Phrasebook(IEnumerable<KeyValuePair<string, string>> entries)
    {
        var patterns = new List<Pattern>();
        foreach ((string from, string to) in entries)
        {
            if (to.Length == 0)
            {
                continue;
            }

            if (Hole.IsMatch(from))
            {
                patterns.Add(new Pattern(from.Trim(), to.Trim()));
                continue;
            }

            _exact[from.Trim()] = to.Trim();
            _capitals.TryAdd(from.Trim().ToUpperInvariant(), to.Trim().ToUpperInvariant());
            _known.Add(to.Trim());
        }

        // Le jeu recolle souvent les phrases autrement (l'effet d'une carte change avec son niveau) :
        // chaque phrase d'un texte long compte aussi pour elle-même, si l'anglais en a autant.
        foreach ((string from, string to) in entries)
        {
            string[] french = Separators.Split(from.Trim()), english = Separators.Split(to.Trim());
            if (french.Length < 3 || french.Length != english.Length)
            {
                continue;
            }

            for (int i = 0; i < french.Length; i += 2)
            {
                if (Hole.IsMatch(french[i]))
                {
                    patterns.Add(new Pattern(french[i].Trim(), english[i].Trim()));
                }
                else if (_exact.TryAdd(french[i].Trim(), english[i].Trim()))
                {
                    _capitals.TryAdd(french[i].Trim().ToUpperInvariant(), english[i].Trim().ToUpperInvariant());
                }
            }
        }

        patterns = patterns.Where(p => p.Weight >= 2).OrderByDescending(p => p.Weight).ToList();
        _strong = patterns.Where(p => p.Weight >= StrongLetters).ToList();
        _weak = patterns.Where(p => p.Weight < StrongLetters).ToList();
    }

    /// <summary>Les textes pour lesquels rien n'a été trouvé (pour compléter la traduction).</summary>
    public IReadOnlyCollection<string> Missing => _missing;

    public string Translate(string text)
    {
        if (!Letters.IsMatch(text))
        {
            return text;
        }

        if (_cache.TryGetValue(text, out string? known))
        {
            return known;
        }

        if (_cache.Count > CacheLimit)
        {
            _cache.Clear();
        }

        return _cache[text] = Find(text, 0) ?? Note(text);
    }

    private string Note(string text)
    {
        // Un texte déjà traduit repasse parfois ici : il est à sa place.
        if (!_known.Contains(text.Trim()))
        {
            _missing.Add(text);
        }

        return Punctuate(text);
    }

    /// <summary>Du plus sûr au plus vague : le texte entier, un modèle précis, le découpage, un modèle court.</summary>
    private string? Find(string text, int depth)
    {
        string core = text.Trim();
        if (core.Length == 0 || depth > 8)
        {
            return null;
        }

        string? found = Whole(core)
            ?? Match(_strong, core, depth)
            ?? Quoted(core, depth)
            ?? Split(core, Blocks, depth)
            ?? Split(core, Separators, depth)
            ?? Match(_weak, core, depth)
            ?? Joined(core, depth);
        if (found is null)
        {
            return null;
        }

        // Les blancs du bord servent souvent de séparateur au texte qui suit.
        int start = text.IndexOf(core, StringComparison.Ordinal);
        // Un nom de lieu ou un moment du jour en tête de phrase : la majuscule suit.
        if (char.IsUpper(core[0]) && char.IsLower(found[0]))
        {
            found = Flip(found);
        }

        return text[..start] + found + text[(start + core.Length)..];
    }

    private string? Whole(string text)
    {
        if (_exact.TryGetValue(text, out string? exact))
        {
            return exact;
        }

        if (IsCapitals(text) && _capitals.TryGetValue(text, out string? capitals))
        {
            return capitals;
        }

        // Le même mot, au milieu ou au début d'une phrase.
        string other = Flip(text);
        return _exact.TryGetValue(other, out string? flipped) ? Flip(flipped) : null;
    }

    private string? Match(List<Pattern> patterns, string text, int depth)
    {
        bool capitals = IsCapitals(text);
        foreach (Pattern pattern in patterns)
        {
            if (pattern.Fill(text, capitals, part => Piece(part, depth + 1)) is { } filled)
            {
                return Punctuate(capitals && !pattern.IsCapitals ? filled.ToUpperInvariant() : filled);
            }
        }

        return null;
    }

    /// <summary>Une réplique : les guillemets s'ajoutent souvent autour d'un texte connu.</summary>
    private string? Quoted(string text, int depth)
        => text.Length > 4 && text.StartsWith("« ", StringComparison.Ordinal) && text.IndexOf(" »", StringComparison.Ordinal) == text.Length - 2
            && Find(text[2..^2], depth + 1) is { } inner ? $"“{inner}”" : null;

    private string? Split(string text, Regex separators, int depth)
    {
        string[] parts = separators.Split(text);
        if (parts.Length < 2)
        {
            return null;
        }

        bool any = false;
        var result = new StringBuilder();
        foreach (string part in parts)
        {
            string? found = Letters.IsMatch(part) ? Find(part, depth + 1) : null;
            any |= found is not null;
            result.Append(found ?? (Letters.IsMatch(part) ? Note(part) : part));
        }

        return any ? result.ToString() : null;
    }

    private string? Joined(string text, int depth)
    {
        foreach (Regex joint in Joints)
        {
            if (joint.Match(text) is not { Success: true } match)
            {
                continue;
            }

            string a = match.Groups["a"].Value, b = match.Groups["b"].Value;
            string? left = Find(a, depth + 1), right = Find(b, depth + 1);
            if (left is not null || right is not null)
            {
                return (left ?? Piece(a, depth + 1)) + Punctuate(match.Groups["j"].Value) + (right ?? Piece(b, depth + 1)) + match.Groups["e"].Value;
            }
        }

        return null;
    }

    /// <summary>Ce qui remplit un trou : un nom propre ou un nombre ressort tel quel.</summary>
    private string Piece(string part, int depth)
    {
        if (!Letters.IsMatch(part))
        {
            return part;
        }

        return Find(part, depth) ?? Note(part);
    }

    /// <summary>La ponctuation anglaise n'a pas d'espace devant, et d'autres guillemets.</summary>
    private static string Punctuate(string text) => text
        .Replace("« ", "“", StringComparison.Ordinal).Replace(" »", "”", StringComparison.Ordinal)
        .Replace(" !", "!", StringComparison.Ordinal).Replace(" ?", "?", StringComparison.Ordinal)
        .Replace(" : ", ": ", StringComparison.Ordinal);

    private static bool IsCapitals(string text) => string.Equals(text, text.ToUpperInvariant(), StringComparison.Ordinal);

    private static string Flip(string text)
        => (char.IsUpper(text[0]) ? char.ToLowerInvariant(text[0]) : char.ToUpperInvariant(text[0])) + text[1..];

    /// <summary>Un texte à trous et son équivalent. Les trous peuvent changer d'ordre, ou disparaître.</summary>
    private sealed class Pattern
    {
        private readonly string _to;
        private readonly string _anchor;
        private readonly string _source;
        private readonly List<string> _holes;
        private Regex? _regex;

        public Pattern(string from, string to)
        {
            _to = to;
            _source = from;
            _holes = Hole.Matches(from).Select(m => m.Value).ToList();
            string[] fixedParts = Hole.Split(from);
            Weight = fixedParts.Sum(p => p.Count(char.IsLetter));
            _anchor = fixedParts.OrderByDescending(p => p.Length).First();
            IsCapitals = Phrasebook.IsCapitals(string.Concat(fixedParts));
        }

        /// <summary>Nombre de lettres hors des trous : plus il y en a, plus on est sûr de soi.</summary>
        public int Weight { get; }

        public bool IsCapitals { get; }

        /// <summary>
        /// Un trou reste sur sa ligne et dans sa partie, sauf s'il finit le modèle : sinon « {0} dégâts »
        /// avalerait la ligne d'au-dessus, et mettrait le début de la phrase anglaise au mauvais endroit.
        /// </summary>
        private string Expression()
        {
            string[] parts = Hole.Split(_source);
            var expression = new System.Text.StringBuilder("^").Append(Regex.Escape(parts[0]));
            for (int i = 1; i < parts.Length; i++)
            {
                bool last = i == parts.Length - 1 && parts[i].Length == 0;
                expression.Append(last ? "(.*?)" : @"((?:(?!\n| · ).)*?)").Append(Regex.Escape(parts[i]));
            }

            return expression.Append('$').ToString();
        }

        public string? Fill(string text, bool anyCase, Func<string, string> piece)
        {
            // Presque tous les modèles s'éliminent ici, sans expression régulière.
            if (!text.Contains(_anchor, anyCase ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal))
            {
                return null;
            }

            _regex ??= new Regex(Expression(), RegexOptions.Singleline | RegexOptions.CultureInvariant);
            Match match = anyCase
                ? Regex.Match(text, _regex.ToString(), RegexOptions.Singleline | RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)
                : _regex.Match(text);
            if (!match.Success)
            {
                return null;
            }

            var values = new Dictionary<string, string>(StringComparer.Ordinal);
            for (int i = 0; i < _holes.Count; i++)
            {
                values.TryAdd(_holes[i], piece(match.Groups[i + 1].Value));
            }

            return Hole.Replace(_to, m => values.GetValueOrDefault(m.Value, m.Value));
        }
    }
}
