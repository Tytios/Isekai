using System;
using System.Collections.Generic;
using System.Linq;

namespace Isekai.Simulation.Controls;

/// <summary>Disposition du clavier : détectée, ou imposée par le joueur.</summary>
public enum KeyboardLayout
{
    Auto,
    Azerty,
    Qwerty,
}

/// <summary>Résultat d'une réaffectation.</summary>
public enum RebindResult
{
    Done,

    /// <summary>La touche servait déjà : les deux commandes ont échangé leurs touches.</summary>
    Swapped,

    /// <summary>Touche réservée au jeu (Échap, flèches, chiffres…) : rien n'a changé.</summary>
    Reserved,
}

/// <summary>
/// Touches choisies par le joueur. Les touches sont des positions physiques (des nombres pour cette
/// classe) : elles restent valables quand on change de disposition de clavier.
/// </summary>
public sealed class KeyBindings
{
    private readonly Dictionary<string, long> _defaults;
    private readonly Dictionary<string, long> _keys;
    private readonly HashSet<long> _reserved;
    private readonly HashSet<(string, string)> _sharing = new();

    /// <param name="defaults">Commande → touche d'origine.</param>
    /// <param name="reserved">Touches qu'on ne peut pas attribuer.</param>
    public KeyBindings(IReadOnlyDictionary<string, long> defaults, IEnumerable<long> reserved)
    {
        _defaults = new Dictionary<string, long>(defaults);
        _keys = new Dictionary<string, long>(defaults);
        _reserved = reserved.ToHashSet();
        // Deux commandes qui partagent une touche d'origine (interagir / tourner la vue) ne servent
        // jamais au même moment : elles ont le droit de la partager encore.
        foreach (string a in defaults.Keys)
        {
            foreach (string b in defaults.Keys.Where(b => b != a && defaults[a] == defaults[b]))
            {
                _sharing.Add((a, b));
            }
        }
    }

    public IEnumerable<string> Actions => _defaults.Keys;

    public long this[string action] => _keys[action];

    public bool IsDefault(string action) => _keys[action] == _defaults[action];

    /// <summary>Donne une touche à une commande. Aucune commande ne se retrouve jamais sans touche.</summary>
    public RebindResult Rebind(string action, long key)
    {
        if (!_keys.TryGetValue(action, out long previous))
        {
            throw new ArgumentException($"Commande inconnue : {action}", nameof(action));
        }

        if (_reserved.Contains(key))
        {
            return RebindResult.Reserved;
        }

        List<string> holders = _keys.Where(p => p.Value == key && p.Key != action && !_sharing.Contains((p.Key, action))).Select(p => p.Key).ToList();
        foreach (string holder in holders)
        {
            _keys[holder] = previous;
        }

        _keys[action] = key;
        return holders.Count > 0 ? RebindResult.Swapped : RebindResult.Done;
    }

    /// <summary>Relit une touche enregistrée ; une valeur abîmée ou réservée est ignorée.</summary>
    public void Load(string action, long key)
    {
        if (_keys.ContainsKey(action) && key > 0 && !_reserved.Contains(key))
        {
            _keys[action] = key;
        }
    }

    public void Reset()
    {
        foreach ((string action, long key) in _defaults)
        {
            _keys[action] = key;
        }
    }

    /// <summary>
    /// Lettre imprimée sur la touche située à la place de <paramref name="qwerty"/> (lettre d'un
    /// clavier QWERTY). Sur AZERTY : A↔Q, W↔Z, et le M à droite du L.
    /// </summary>
    public static char Letter(char qwerty, KeyboardLayout layout) => layout != KeyboardLayout.Azerty ? qwerty : qwerty switch
    {
        'Q' => 'A',
        'A' => 'Q',
        'W' => 'Z',
        'Z' => 'W',
        ';' => 'M',
        'M' => ',',
        ',' => ';',
        _ => qwerty,
    };

    /// <summary>Devine la disposition d'après la lettre que donne la première touche de la rangée du haut.</summary>
    public static KeyboardLayout Detect(char firstTopRowLetter) => char.ToUpperInvariant(firstTopRowLetter) == 'A' ? KeyboardLayout.Azerty : KeyboardLayout.Qwerty;
}
