using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.Town;
using Isekai.Presentation.UI;
using Isekai.Simulation.Town;

namespace Isekai.Presentation.World;

/// <summary>
/// Le village change grâce au héros : ses chantiers se paient en cuivre, en matériaux ou en quêtes rendues, puis se
/// voient sur place (notes de conception §11). On l'apprend de celui qui tient les comptes, ou devant le chantier.
/// </summary>
/// <remarks>Les règles sont dans <see cref="VillageWorks"/> ; ici, on parle, on paie et on change le décor.</remarks>
public partial class WorldController
{
    /// <summary>On ne bâtit pas sous le nez du héros : le décor change quand il est à cette distance, ou ailleurs.</summary>
    private const float WorkSight = 13f;

    private VillageWorks Works => _here?.Works ?? _noWorks;

    private readonly VillageWorks _noWorks = new(System.Array.Empty<WorkPlan>());

    /// <summary>Le décor posé pour chaque emplacement, par village.</summary>
    private readonly Dictionary<(string Village, string Key), PackedScene?> _shownPieces = new();

    private VillageWorkResource WorkData(string id) => Village!.Works.First(w => w.Id == id);

    /// <summary>Est-il déjà du village ? Certains attendent qu'on leur ait bâti de quoi s'installer.</summary>
    private bool LivesHere(VillagerResource data) => data.NeedsWork.Length == 0 || Works.StageOf(data.NeedsWork, Today) == WorkStage.Done;

    /// <summary>Le village se met au jour : chantiers finis, nouveaux venus, fête du moment.</summary>
    private void TickVillageLife()
    {
        if (_here is not { Hamlet: { } hamlet } here)
        {
            return;
        }

        foreach (string id in here.Works.TakeFinished(Today))
        {
            VillageWorkResource done = WorkData(id);
            here.Standing = Standing.Shift(here.Standing, done.Standing);
            RememberDeed(DeedKind.WorkDone, done.Name);
        }

        hamlet.Dress(() =>
        {
            foreach (VillageWorkResource work in here.Data.Works)
            {
                Show(here, hamlet, work.Id, work.SceneFor(here.Works.StageOf(work.Id, Today)));
            }

            Show(here, hamlet, CoachPiece, CoachRuns && HasCoach(here) ? here.Data.CoachScene : null);
            if (here.Data.LifeScenes.Count > 0)
            {
                Show(here, hamlet, "life", here.Data.LifeScenes[(int)LifeOf(here)]);
            }
        });

        TickFolk();
        TickCoach(here, hamlet);
        if (here.Villagers.Count == 0)
        {
            // Au tout début, SetUpVillagers installe tout le monde.
            TickFestival(here, hamlet);
            return;
        }

        for (int i = 0; i < here.Data.Villagers.Count; i++)
        {
            VillagerResource data = here.Data.Villagers[i];
            if (data.NeedsWork.Length > 0 && data.Visual is not null && here.Villagers.All(v => v.Data.Id != data.Id) && LivesHere(data))
            {
                Settle(data, i);
                Log.Info(LogCategory, $"{data.Name} s'installe au village.");
            }
        }

        // Les gens d'ici d'abord : les visiteurs d'une fête prennent les places qui restent.
        TickFestival(here, hamlet);
    }

    /// <summary>Change un décor, si le héros n'est pas devant.</summary>
    /// <returns>Vrai si le décor voulu est en place.</returns>
    private bool Show(Settlement town, HamletView hamlet, string key, PackedScene? scene)
    {
        if (_shownPieces.TryGetValue((town.Data.Id, key), out PackedScene? shown) ? shown == scene : scene is null)
        {
            return true;
        }

        if (!_rebuilding && InHamlet && !Indoors && _heroView is not null && (Near(hamlet.PieceAt(key)) || Near(scene?.Instantiate<Node3D>(), orphan: true)))
        {
            return false;
        }

        hamlet.SetPiece(key, scene, _atmosphere);
        _shownPieces[(town.Data.Id, key)] = scene;
        if (town.Data.IsFallen && key == $"{town.Data.Id}_entry" && scene == WorkIn(town, key).DoneScene && hamlet.PieceAt(key)?.GetNodeOrNull<Node3D>("M0") is { } gate)
        {
            PaintName(gate, town.Data.Name);
        }

        return true;

        bool Near(Node3D? piece, bool orphan = false)
        {
            if (piece is null)
            {
                return false;
            }

            Vector3 hero = hamlet.ToLocal(_heroView.GlobalPosition);
            bool near = piece.GetChildren().OfType<Node3D>().Where(n => n.Position != Vector3.Zero).Any(n => Flat2(n.Position - hero).Length() < WorkSight);
            if (orphan)
            {
                piece.Free();
            }

            return near;
        }
    }

    // ───────────────────────────── En parler, donner ─────────────────────────────

    private IEnumerable<MenuChoice> WorksChoices(Villager villager)
    {
        if (Village is { Works.Count: > 0, IsFallen: false } village && villager.Data.Id == village.WorksKeeper)
        {
            yield return new MenuChoice("LES TRAVAUX DU VILLAGE", () =>
            {
                OpenWorks(villager);
                return null;
            }, true, "Ce qu'on aimerait bâtir, et ce qui manque pour le faire.");
        }
    }

    private void OpenWorks(Villager keeper)
        => _choiceMenu.Open($"{keeper.Data.Name} · les travaux", Village!.WorksHello, () => Village!.Works.Select(work =>
        {
            WorkStage stage = Works.StageOf(work.Id, Today);
            string state = stage switch
            {
                WorkStage.Waiting => "PLUS TARD",
                WorkStage.Building => $"EN CHANTIER, {Days(Works.DaysLeft(work.Id, Today))}",
                WorkStage.Done => "C'EST FAIT",
                _ => "À FINANCER",
            };
            return new MenuChoice($"{work.Name.ToUpperInvariant()}  ·  {state}", () =>
            {
                switch (stage)
                {
                    case WorkStage.Done:
                        return $"« {work.Thanks} »";
                    case WorkStage.Building:
                        return work.During;
                    default:
                        OpenWork(work, $"« {work.Pitch} »");
                        return null;
                }
            }, stage != WorkStage.Waiting, stage == WorkStage.Waiting ? $"D'abord : {WorkData(work.After).Name}." : string.Empty);
        }).ToList(), "banner_village");

    private static string Days(int count) => count <= 1 ? "ENCORE UN JOUR" : $"ENCORE {count} JOURS";

    /// <summary>Devant le chantier : ce qu'on voit, et la caisse où l'on peut donner.</summary>
    private void VisitWork(string id)
    {
        if (InFallenVillage)
        {
            VisitRuin(id);
            return;
        }

        VillageWorkResource work = WorkData(id);
        _heroView.PlayIdle();
        switch (Works.StageOf(id, Today))
        {
            case WorkStage.Building:
                _choiceMenu.Open(work.Name, $"{work.During}\n{Days(Works.DaysLeft(id, Today))}", () => new List<MenuChoice>(), "banner_village");
                break;
            case WorkStage.Done:
                TakeDaily(work);
                break;
            case WorkStage.Waiting:
                _choiceMenu.Open(work.Name, work.Before, () => new List<MenuChoice>(), "banner_village");
                break;
            default:
                OpenWork(work, work.Before);
                break;
        }
    }

    private void TakeDaily(VillageWorkResource work)
    {
        bool fresh = Works.TakeDaily(work.Id, Today);
        if (fresh)
        {
            foreach ((string item, int count) in work.DailyItems)
            {
                _inventory.Add(item, count);
            }

            _stamina.Recover(work.DailyStamina);
            Game.Instance.Audio.Play(work.DailyItems.Count > 0 ? Sfx.Pluck : Sfx.Rustle);
            RefreshExplorationHud();
            SaveNow();
        }

        string gains = string.Join(", ", work.DailyItems.Select(i => $"{ItemName(i.Key)} ×{i.Value}").Concat(work.DailyStamina > 0 ? new[] { $"+{work.DailyStamina} d'endurance" } : System.Array.Empty<string>()));
        _choiceMenu.Open(work.Name, fresh ? $"{work.DailyText}\n{gains}" : work.DailyDone, () => new List<MenuChoice>(), "banner_village");
    }

    /// <summary>Un chantier à financer : ce qu'il manque, et ce que le héros peut donner tout de suite.</summary>
    private void OpenWork(VillageWorkResource work, string words)
        => _choiceMenu.Open(work.Name, $"{words}\n{Missing(work)}", () =>
        {
            var gifts = new List<MenuChoice>();
            if (Works.StageOf(work.Id, Today) != WorkStage.Open)
            {
                return gifts;
            }

            int left = Works.CopperLeft(work.Id);
            foreach (int sum in new[] { 20, 100, left }.Where(s => s > 0 && s <= left).Distinct().OrderBy(s => s))
            {
                gifts.Add(new MenuChoice(sum == left ? $"DONNER TOUT CE QUI MANQUE  ·  {Coins.Text(sum).ToUpperInvariant()}" : $"DONNER  ·  {Coins.Text(sum).ToUpperInvariant()}", () => GiveCopper(work, sum), _purse.Copper >= sum));
            }

            foreach (string item in work.Materials.Keys)
            {
                int missing = Works.MaterialLeft(work.Id, item), owned = _inventory.Count(item);
                if (missing > 0)
                {
                    int count = System.Math.Clamp(owned, 1, missing);
                    gifts.Add(new MenuChoice($"DONNER  ·  {count} × {ItemName(item).ToUpperInvariant()}", () => GiveMaterial(work, item, count), owned > 0, $"Il en manque {missing}. Tu en as {owned}."));
                }
            }

            return gifts;
        }, "banner_village");

    private string Missing(VillageWorkResource work)
    {
        List<string> needs = work.Materials.Keys.Select(m => (Name: ItemName(m), Left: Works.MaterialLeft(work.Id, m))).Where(n => n.Left > 0).Select(n => $"{n.Name} ×{n.Left}").ToList();
        if (Works.CopperLeft(work.Id) is > 0 and int copper)
        {
            needs.Insert(0, Coins.Text(copper));
        }

        return $"Il manque : {string.Join(", ", needs)}.\nChaque quête rendue ici donne aussi du cœur à l'ouvrage.";
    }

    private string? GiveCopper(VillageWorkResource work, int copper)
    {
        if (!_purse.TrySpend(copper))
        {
            return null;
        }

        _purse.Earn(copper - Works.GiveCopper(work.Id, copper, Today));
        Game.Instance.Audio.Play(Sfx.Coins);
        return AfterGift(work);
    }

    private string? GiveMaterial(VillageWorkResource work, string item, int count)
    {
        count = System.Math.Min(count, _inventory.Count(item));
        int taken = Works.GiveMaterial(work.Id, item, count, Today);
        if (taken == 0 || !_inventory.TryRemove(item, taken))
        {
            return null;
        }

        Game.Instance.Audio.Play(Sfx.Stow);
        return AfterGift(work);
    }

    private string AfterGift(VillageWorkResource work)
    {
        RefreshExplorationHud();
        SaveNow();
        bool started = Works.StageOf(work.Id, Today) == WorkStage.Building;
        Log.Info(LogCategory, $"Don pour « {work.Name} » ({(started ? "le chantier commence" : "il manque encore de quoi")}).");
        return started ? $"Tout est là. On cherche déjà les pelles.\nLe chantier commence : {Days(work.Days).ToLowerInvariant()}." : $"C'est noté dans le cahier, avec ton nom à côté.\n{Missing(work)}";
    }

    /// <summary>Une quête rendue : ceux du village s'y mettent aussi. Ce qu'on en dit au comptoir, ou rien.</summary>
    private string? HelpTheVillage(string questId)
    {
        Settlement? here = _here;
        _here = OwnerOf(questId) ?? here;
        string? line = Works.Help(Today) is { } id
            ? Works.StageOf(id, Today) == WorkStage.Building
                ? $"Au village, on a trouvé ce qui manquait : « {WorkData(id).Name} », le chantier commence."
                : $"Du coup, des gens sont allés donner un coup de main : « {WorkData(id).Name} » avance."
            : null;
        _here = here;
        return line;
    }
}
