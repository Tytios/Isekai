using System;
using System.Collections.Generic;
using System.Linq;
using Isekai.Simulation.Town;

namespace Isekai.Simulation.World;

/// <summary>Le domaine où un petit dieu accorde sa bénédiction.</summary>
public enum Boon
{
    /// <summary>Aucune (Élumine : elle repose, c'est tout).</summary>
    None,

    /// <summary>Les prochaines plantes et le prochain bois donnent un de plus.</summary>
    Plants,

    /// <summary>Le poisson mord plus vite et se ferre plus facilement.</summary>
    Fish,

    /// <summary>Les prochains filons donnent un de plus.</summary>
    Ore,

    /// <summary>Marcher fatigue deux fois moins.</summary>
    Road,

    /// <summary>Le vent emporte le bruit et l'odeur : les bêtes sentent et entendent moins bien.</summary>
    Wind,
}

/// <summary>Une bénédiction reçue, telle qu'on la sauvegarde.</summary>
/// <param name="Boon">Son domaine.</param>
/// <param name="Day">Le jour de l'offrande.</param>
/// <param name="Until">Secondes de jeu où elle s'éteint.</param>
/// <param name="Left">Fois où elle peut encore servir (-1 : autant qu'on veut).</param>
public sealed record Blessing(Boon Boon, int Day, double Until, int Left);

/// <summary>
/// Les bénédictions mineures des petits dieux. Chaque dieu écoute une fois par jour, quel que soit l'autel ; celles de dieux
/// différents se cumulent, puisqu'elles ne touchent jamais la même chose. Aucune n'aide à frapper.
/// </summary>
public sealed class Blessings
{
    /// <summary>Récoltes bénies par offrande.</summary>
    public const int Harvests = 3;

    /// <summary>Ce que coûte un pas sous la bénédiction des chemins.</summary>
    public const float RoadEffort = 0.5f;

    /// <summary>Part de l'ouïe et du flair des bêtes sous la bénédiction du vent.</summary>
    public const float WindHush = 0.75f;

    /// <summary>Largeur de la bande où ferrer, sous la bénédiction du lac.</summary>
    public const double FishReach = 1.25;

    private readonly Dictionary<Boon, Blessing> _received = new();

    /// <summary>Ce dieu a-t-il encore une oreille pour nous aujourd'hui ?</summary>
    public bool Listens(Boon boon, int today) => Shrines.IsListening(_received.GetValueOrDefault(boon)?.Day, today);

    /// <summary>Reçoit une bénédiction, pour une journée entière. Rien si le dieu a déjà écouté aujourd'hui.</summary>
    public bool Receive(Boon boon, int today, double now)
    {
        if (boon == Boon.None || !Listens(boon, today))
        {
            return false;
        }

        _received[boon] = new Blessing(boon, today, now + DayClock.DayLengthSeconds, boon is Boon.Plants or Boon.Ore ? Harvests : -1);
        return true;
    }

    public bool Has(Boon boon, double now) => _received.GetValueOrDefault(boon) is { Left: not 0 } blessing && now < blessing.Until;

    /// <summary>S'en sert une fois ; faux si elle est éteinte ou épuisée.</summary>
    public bool Use(Boon boon, double now)
    {
        if (!Has(boon, now))
        {
            return false;
        }

        Blessing blessing = _received[boon];
        _received[boon] = blessing with { Left = blessing.Left < 0 ? -1 : blessing.Left - 1 };
        return true;
    }

    /// <summary>Celles qui agissent en ce moment.</summary>
    public IEnumerable<Blessing> Active(double now) => _received.Values.Where(b => Has(b.Boon, now)).OrderBy(b => b.Boon);

    public List<Blessing> Capture() => _received.Values.OrderBy(b => b.Boon).ToList();

    public void Restore(IEnumerable<Blessing> saved)
    {
        _received.Clear();
        foreach (Blessing blessing in saved.Where(b => Enum.IsDefined(b.Boon) && b.Boon != Boon.None))
        {
            _received[blessing.Boon] = blessing;
        }
    }
}
