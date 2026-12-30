using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Presentation.UI;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Town;
using Isekai.Simulation.World;

namespace Isekai.Presentation.World;

/// <summary>
/// La boussole en haut de l'écran (demande de l'auteur du 26/12/2026) : le nord, les lieux connus proches, et ce que le
/// héros cherche. Elle ne montre rien que la carte ne sache déjà.
/// </summary>
public partial class WorldController
{
    /// <summary>Au-delà (dalles), un donjon connu n'encombre plus la barre.</summary>
    private const int CompassNearby = 12;

    private CompassBar? _compass;
    private double _nextCompassAt;

    private void SetUpCompass()
    {
        var layer = new CanvasLayer { Name = "Compass", Layer = 3 };
        AddChild(layer);
        _compass = new CompassBar { Name = "Bar", Visible = false };
        layer.AddChild(_compass);
    }

    /// <summary>À cette distance de la porte, on la voit.</summary>
    private const float DoorInSight = 9f;

    private void TickCompass()
    {
        if (_compass is null)
        {
            // Le monde se construit encore.
            return;
        }

        TickQuestPanel();
        // L'objectif suit le cadre du héros, qu'il soit replié ou ouvert.
        float top = Hud.HeroPanelBottom + 12f;
        _objective.Position = _objective.Position with { Y = top };
        if (_questPanel is not null)
        {
            _questPanel.Position = _questPanel.Position with { Y = _objective.Visible ? top + ObjectiveLine.Tall + 4f : top };
            // Une consigne de débutant est affichée : ses quêtes restent aussi.
            _questPanel.Stays = _objective.Visible;
        }


        // Sous un toit, on n'a rien à chercher ; sous terre, elle ne montre que la sortie ; en combat, le haut de l'écran sert à autre chose.
        _compass.Visible = Game.Instance.Settings.Compass && _combat is null && !Indoors && !MenuOpen && Hud.Visible;
        if (!_compass.Visible)
        {
            _nextCompassAt = 0;
            return;
        }

        if (_time >= _nextCompassAt)
        {
            _nextCompassAt = _time + 0.5;
            _compass.SetMarks(CompassMarks());
        }

        Vector3 ahead = CameraRig.GlobalBasis * Vector3.Forward;
        _compass.Turn(Compass.Bearing(ahead.X, ahead.Z), Flat2(_heroView.GlobalPosition), Grid.Layout.TileWidth, Hud.HeroPanelEnd);
    }

    private List<CompassMark> CompassMarks()
    {
        if (_den is { } den)
        {
            Vector2 door = Flat2(den.At(den.Plan.WayOut));
            return door.DistanceTo(Flat2(_heroView.GlobalPosition)) < DoorInSight ? new List<CompassMark>() : new List<CompassMark> { new(door, "La sortie", MapSign.Dungeon, IsGoal: true) };
        }

        Vector2 Ground(HexCoord cell) => Flat2(Grid.CellToWorld(cell));
        var marks = new List<CompassMark>();
        void Add(HexCoord cell, string name, MapSign kind, bool goal = false)
        {
            // On y est : plus rien à indiquer. Un but l'emporte sur le lieu où il se trouve.
            if (cell.DistanceTo(_heroCell) > 1 && marks.All(m => m.At != Ground(cell)))
            {
                marks.Add(new CompassMark(Ground(cell), name, kind, goal));
            }
        }

        foreach (QuestDefinition quest in _guild.ActiveQuests.Where(q => _tracking.Follows(q.Id)))
        {
            if (GuideOf(quest) is { } place)
            {
                Add(place, StatusNow(quest) == QuestStatus.Ready ? "Quête à rendre" : quest.Title, MapSign.Beast, goal: true);
            }
        }

        foreach ((Settlement town, Isekai.Data.VillageWorkResource work) in RuinRequests().Where(r => r.Town.Works.KillsLeft(r.Work.Id) > 0 && _tracking.Follows(r.Work.Id)))
        {
            if (_preyLairs.TryGetValue((town.Data.Id, work.Prey!.Id), out HexCoord lair))
            {
                Add(lair, work.Name, MapSign.Beast, goal: true);
            }
        }

        foreach ((HexCoord cell, string name, _) in FavourHunts().Where(h => _tracking.Follows(h.Id)))
        {
            Add(cell, name, MapSign.Beast, goal: true);
        }

        foreach ((HexCoord cell, string name) in StoriesOnMap())
        {
            Add(cell, name, MapSign.Friend, goal: true);
        }

        foreach ((HexCoord cell, string name) in TrailsOnMap())
        {
            Add(cell, name, MapSign.Beast, goal: true);
        }

        if (FirstDayPlace() is { } telling)
        {
            Add(telling.Cell, telling.Name, MapSign.Friend, goal: true);
        }

        if (ExamPlace is { } exam)
        {
            Add(exam, "Ton épreuve", MapSign.Beast, goal: true);
        }

        if (_hunt is { } hunt)
        {
            Add(new HexCoord(hunt.Q, hunt.R), $"{hunt.Request.QuarryName} alpha", MapSign.Beast, goal: true);
        }

        // Au village, l'auberge, tant qu'on ne la connaît pas ou quand on a besoin d'un lit.
        if (Hamlet?.GetNodeOrNull<Node3D>("Interactions/TavernDoor") is { } inn && Village?.Tavern is { } tavern && (_here is { TavernSeen: false } || NeedsBed || _time < _innAskedUntil)
            && Flat2(inn.GlobalPosition).DistanceTo(Flat2(_heroView.GlobalPosition)) is < 70f and > 3f)
        {
            marks.Add(new CompassMark(Flat2(inn.GlobalPosition), tavern.Name, MapSign.Bed, _time < _innAskedUntil));
        }

        Add(_camp, "Mon camp", MapSign.Camp);
        foreach (Settlement settlement in _settlements.Where(s => s.Known && s.Cell.DistanceTo(_heroCell) > s.Data.SafeRadius))
        {
            Add(settlement.Cell, settlement.Data.Name, settlement.Data.IsRemote ? MapSign.City : MapSign.Village);
        }

        foreach (DungeonSite site in _dungeonSites.Where(d => _fog.Explored.Contains(d.Cell) && d.Cell.DistanceTo(_heroCell) <= CompassNearby))
        {
            Add(site.Cell, site.Data.Name, MapSign.Dungeon);
        }

        return marks;
    }

    private void ProbeCompass()
    {
        LeaveRoom();
        StandOn(HexCoord.Zero);
        Settlement village = _settlements[0];
        CompassMark? mark = CompassMarks().FirstOrDefault(m => m.Name == village.Data.Name);
        Probe(mark is { IsGoal: false } && CompassMarks().Any(m => m.Kind == MapSign.Camp), "la boussole ne montre ni le camp ni le hameau");
        StandOn(village.Cell);
        Probe(CompassMarks().All(m => m.Name != village.Data.Name), "la boussole indique le hameau où l'on se trouve");
        StandOn(HexCoord.Zero);
        // Le réglage du joueur est remis tel quel à la fin.
        bool wanted = Game.Instance.Settings.Compass;
        Game.Instance.Settings.SetCompass(false);
        TickCompass();
        Probe(!_compass!.Visible, "la boussole ne s'éteint pas");
        Game.Instance.Settings.SetCompass(true);
        TickCompass();
        Probe(_compass.Visible && _compass.Marks.Count > 0, "la boussole ne se rallume pas");
        Game.Instance.Settings.SetCompass(wanted);

        // Le cadre du héros : la même commande l'ouvre et le replie.
        bool open = Hud.IsHeroPanelOpen;
        Hud.ToggleHeroPanel();
        Probe(Hud.IsHeroPanelOpen != open && Game.Instance.Settings.HeroPanelOpen != open, "le cadre du héros ne change pas d'état, ou l'oublie");
        Hud.ToggleHeroPanel();
        Probe(Hud.IsHeroPanelOpen == open, "le cadre du héros ne revient pas");
    }
}
