using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Isekai.Core;
using Isekai.Presentation.Town;
using Isekai.Simulation.Town;

namespace Isekai.Presentation.World;

/// <summary>
/// Visite du hameau (notes de conception §11.1) : en arrivant au village, le héros entre dans une
/// scène à part, sans dalles, où il se promène et parle aux habitants.
/// </summary>
/// <remarks>
/// <para>
/// Comme pour le combat, la scène du hameau est posée à l'endroit du village et le monde est
/// masqué le temps de la visite : rien n'est déchargé, la partie reprend telle quelle à la
/// sortie. Le monde est figé pendant la visite (monstres, aventuriers) ; seuls l'heure et les
/// habitants continuent de vivre.
/// </para>
/// <para>
/// Les fenêtres existantes (guilde, marchand, auberge, habitants, entraînement) restent : on les
/// ouvre depuis un objet ou un personnage du hameau.
/// </para>
/// </remarks>
public partial class WorldController
{
    /// <summary>Distance de caméra dans le hameau (plus près qu'en exploration).</summary>
    private const float HamletZoom = 21f;

    /// <summary>Les habitants s'écartent un peu plus de leur lieu qu'en exploration (échelle du hameau).</summary>
    private const float HamletJitter = 4f;

    private HamletView? _hamlet;

    /// <summary>Scène du hameau visitable (aucune : on ouvre directement la fenêtre du village).</summary>
    [ExportGroup("Village")]
    [Export]
    public PackedScene? HamletScene { get; set; }

    private bool InHamlet => _hamlet is not null;

    private void EnterHamlet()
    {
        _openVillageOnArrival = false;
        if (HamletScene?.Instantiate() is not HamletView hamlet)
        {
            OpenVillage();
            return;
        }

        _heroPath.Clear();
        _keyboardWalking = false;
        hamlet.Name = "Hamlet";
        hamlet.Position = Grid.CellToWorld(_village);
        AddChild(hamlet);
        _hamlet = hamlet;
        hamlet.IsPaused = () => _villageMenu.IsOpen || _bagMenu.IsOpen || _pauseMenu.IsOpen || _campMenu.IsOpen;
        hamlet.People = HamletPeople;
        hamlet.Interacted += OnHamletInteraction;

        // Le monde s'efface, comme pendant un combat.
        Grid.Visible = false;
        _campfire.Visible = false;
        foreach (WorldMonster monster in _monsters)
        {
            monster.View.Visible = false;
        }

        HideWorldLife();

        hamlet.Enter(_heroView, CameraRig, Camera, WalkSpeed * 1.15f);
        CameraRig.AllowRotation = false;
        CameraRig.FollowTarget = _heroView;
        CameraRig.SnapTo(_heroView.GlobalPosition);
        CameraRig.ZoomTo(HamletZoom);

        foreach (Villager villager in _villagers)
        {
            villager.HomeBound = false;
            villager.View.SnapTo(HamletSpot(villager, villager.Current?.Place ?? "square"));
        }

        RefreshVillagersVisibility();
        Hud.ShowHamlet();
        Hud.Flash(Village!.Name.ToUpperInvariant(), "Approche-toi des gens et des lieux, puis E :\nparler, lire les avis de la guilde, commercer, dormir.", 2.8);
        Log.Info(LogCategory, $"Entrée dans le hameau : {Village.Name}.");
    }

    private void LeaveHamlet()
    {
        if (_hamlet is null)
        {
            return;
        }

        _hamlet.QueueFree();
        _hamlet = null;

        Grid.Visible = true;
        _campfire.Visible = true;
        foreach (WorldMonster monster in _monsters)
        {
            monster.View.Visible = _fog.IsVisible(monster.Cell);
        }

        // Retour sur la place du village, sur la carte.
        _heroView.SnapTo(Grid.CellToWorld(_village));
        _heroView.PlayIdle();
        foreach (Villager villager in _villagers)
        {
            villager.HomeBound = false;
            villager.View.SnapTo(PlacePosition(villager.Current?.Place ?? "square") + villager.Jitter);
        }

        CameraRig.AllowRotation = true;
        CameraRig.FollowTarget = _heroView;
        CameraRig.SnapTo(_heroView.GlobalPosition);
        CameraRig.ZoomTo(ExplorationZoom);
        Hud.ShowExploration();
        RefreshFog();
        RefreshExplorationHud();
        SaveNow();
        Log.Info(LogCategory, "Sortie du hameau.");
    }

    /// <summary>Les habitants présents, comme interactions « parler à … ».</summary>
    private IEnumerable<TownInteraction> HamletPeople()
        => _hamlet is null
            ? Enumerable.Empty<TownInteraction>()
            : _villagers
                .Where(v => v.View.Visible && v.Current?.Place != "home")
                .Select(v => new TownInteraction(v.Data.Id, TownInteractionKind.Talk, $"parler à {v.Data.Name}", _hamlet.GroundOf(v.View), 2.4f));

    private void OnHamletInteraction(TownInteraction interaction)
    {
        switch (interaction.Kind)
        {
            case TownInteractionKind.Leave:
                LeaveHamlet();
                break;
            case TownInteractionKind.Talk:
                if (_villagers.FirstOrDefault(v => v.Data.Id == interaction.Id) is { } villager)
                {
                    villager.View.FaceTowards(_heroView.GlobalPosition);
                    _heroView.FaceTowards(villager.View.GlobalPosition);
                    Hud.Flash(villager.Data.Name.ToUpperInvariant(), Talk(villager.Data.Id).Replace($"{villager.Data.Name} : ", string.Empty), 3.2);
                }

                break;
            default:
                _heroView.PlayIdle();
                _villageMenu.Open(this, int.TryParse(interaction.Id, out int tab) ? tab : null);
                break;
        }
    }

    /// <summary>Où se tient un habitant dans le hameau pour telle activité.</summary>
    private Vector3 HamletSpot(Villager villager, string place)
        => _hamlet!.PlacePosition(place, villager.Index) + (place == "home" ? Vector3.Zero : villager.Jitter * HamletJitter);

    /// <summary>
    /// Un habitant change d'activité pendant la visite : il marche jusqu'au lieu (en contournant
    /// les bâtiments) ; s'il rentre chez lui, il reste visible jusqu'à sa porte.
    /// </summary>
    private async Task WalkInHamlet(Villager villager, string place)
    {
        if (_hamlet is null)
        {
            return;
        }

        villager.HomeBound = place == "home";
        RefreshVillagersVisibility();
        IReadOnlyList<Vector3> path = _hamlet.PathBetween(villager.View.GlobalPosition, HamletSpot(villager, place));
        await villager.View.MoveAlong(path, VillagerWalkSpeed * 1.6f);
        villager.HomeBound = false;
        if (_hamlet is not null)
        {
            RefreshVillagersVisibility();
        }
    }
}
