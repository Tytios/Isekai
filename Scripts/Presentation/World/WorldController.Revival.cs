using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.Town;
using Isekai.Presentation.UI;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Progression;
using Isekai.Simulation.Town;

namespace Isekai.Presentation.World;

/// <summary>
/// Les villages morts qu'on relève (notes de conception §11.14). Devant chaque lieu en ruine, on lit ce qu'il faudrait :
/// des matériaux, une chasse, ou les deux. Une fois tout réuni, le lieu est rebâti et du monde revient.
/// </summary>
/// <remarks>
/// Rien à escorter ni à défendre, et rien ne se dégrade quand on est ailleurs (demande de l'auteur). Les règles sont
/// dans <see cref="VillageRevival"/> et <see cref="VillageWorks"/> ; ici, on lit, on donne et on rebâtit.
/// </remarks>
public partial class WorldController
{
    /// <summary>Le marqueur de la porte où sont clouées toutes les demandes.</summary>
    private const string NoticeId = "notice";

    /// <summary>Passants à chaque étape de la vie du village.</summary>
    private static readonly int[] FolkByLife = { 0, 1, 3, 6, 9 };

    /// <summary>Ce qui se dit quand le village passe une étape.</summary>
    private static readonly string[] LifeWords =
    {
        string.Empty,
        "Une fumée monte au-dessus d'un toit. Il y a si longtemps qu'on s'arrête pour la regarder.",
        "On n'est plus seulement quelques-uns. Ce soir, il y aura plusieurs fenêtres éclairées.",
        "On se dit bonjour d'une porte à l'autre. C'est un village, à présent.",
        "Il ne reste plus rien à relever. Des voyageurs demandent déjà le chemin.",
    };

    private readonly List<UnitView> _folk = new();
    private Settlement? _folkOf;
    private VillageLife _folkLife;
    private bool _rebuilding;

    /// <summary>Où vit chaque proie demandée par un village.</summary>
    private readonly Dictionary<(string Village, string Species), HexCoord> _preyLairs = new();

    private bool InFallenVillage => Village?.IsFallen == true;

    private VillageLife LifeOf(Settlement town) => VillageRevival.LifeOf(town.Works, Today);

    /// <summary>Le village dort encore : ni musique ni couleurs.</summary>
    private bool IsHushed => InHamlet && _here is { Data.IsFallen: true } here && LifeOf(here) <= VillageLife.Silent;

    private string LookOfVillage(Settlement here) => here.Data.IsFallen && LifeOf(here) <= VillageLife.Embers ? "fallen" : here.Data.Look;

    // ───────────────────────────── Mise en place ─────────────────────────────

    /// <summary>Les proies demandées ont leur repaire tout près : on n'erre pas des heures pour une quête.</summary>
    private void PlacePreys()
    {
        // Une copie : le tableau d'origine appartient à la scène, partagée entre deux parties.
        var spawns = new Godot.Collections.Array<MonsterSpawnResource>(Spawns);
        foreach (Settlement town in _settlements.Where(s => s.Data.IsFallen))
        {
            Dictionary<string, MonsterResource> species = town.Data.Works.Select(w => w.Prey).Concat(town.Data.Favours.SelectMany(f => f.Steps).Select(s => s.Prey)).OfType<MonsterResource>()
                // Les bêtes du coin en dernier : les repaires déjà connus ne bougent pas.
                .Concat(Catalog.Monsters.Where(m => m.Region == town.Data.Id && !m.IsBoss)).DistinctBy(m => m.Id).ToDictionary(m => m.Id);
            foreach ((string id, HexCoord cell) in VillageRevival.LairsAround(town.Cell, species.Keys, c => IsLand(c) && !InVillage(c), Seed))
            {
                _preyLairs[(town.Data.Id, id)] = cell;
                spawns.Add(new MonsterSpawnResource { Monster = species[id], Cell = new Vector2I(cell.Q, cell.R) });
            }
        }

        Spawns = spawns;
    }

    /// <summary>Un village relevé retrouve sa guilde : sa salle n'existe pas avant.</summary>
    private void RaiseGuild(Settlement town)
    {
        if (town.Data.IsFallen && town.Hall is null && town.Data.Works.Any(w => w.OpensGuild && town.Works.StageOf(w.Id, Today) == WorkStage.Done))
        {
            PlaceGuildHall();
        }
    }

    /// <summary>Les annonces de ce tableau : les siennes, ou celles de la Croisée dans un bourg tout neuf.</summary>
    private bool IsPostedHere(string questId) => OwnerOf(questId) is { } owner && (owner == _here || (InFallenVillage && owner == _settlements[0]));

    /// <summary>Où l'on porte un héros tombé : le plus proche village où quelqu'un peut le soigner.</summary>
    private void FindRefuge()
    {
        if (_here is { Hall: null } && _settlements.Where(s => s.Hall is not null).MinBy(s => s.Cell.DistanceTo(_heroCell)) is { } refuge)
        {
            GoLiveIn(refuge);
        }
    }

    // ───────────────────────────── Lire, apporter ─────────────────────────────

    private void VisitRuin(string id)
    {
        _heroView.PlayIdle();
        if (id == NoticeId)
        {
            OpenNotice();
            return;
        }

        VillageWorkResource work = WorkData(id);
        switch (Works.StageOf(id, Today))
        {
            case WorkStage.Done when work.DailyItems.Count > 0:
                TakeDaily(work);
                break;
            case WorkStage.Done:
                _choiceMenu.Open(work.Name, work.During, () => new List<MenuChoice>(), "banner_village");
                break;
            case WorkStage.Waiting:
                _choiceMenu.Open(work.Name, $"{work.Before}\n{NotYet(work)}\nCe qu'il faudra : {NeedsOf(work)}.", () => DepositChoices(new[] { work }).ToList(), "banner_village");
                break;
            default:
                ReadRequest(work);
                break;
        }
    }

    private string NotYet(VillageWorkResource work) => work.NeedsDone - Works.DoneCount(Today) is > 1 and int left
        ? $"Trop tôt : il faut d'abord relever encore {left} lieux du village."
        : "Trop tôt : il faut d'abord relever encore un lieu du village.";

    /// <summary>Toutes les demandes, clouées sur la même porte.</summary>
    private void OpenNotice()
        => _choiceMenu.Open($"{Village!.Name} · les demandes", $"{Village!.WorksHello}{InBagText()}", () => DepositChoices(Village!.Works).Concat(Village!.Works.Select(work =>
        {
            WorkStage stage = Works.StageOf(work.Id, Today);
            string state = stage switch
            {
                WorkStage.Done => "C'EST FAIT",
                WorkStage.Waiting => "PLUS TARD",
                _ when Works.IsFunded(work.Id) => "TOUT EST RÉUNI",
                _ => Advance(_here!, work) is var (done, count) ? $"{done} / {count}" : string.Empty,
            };
            return new MenuChoice($"{work.Name.ToUpperInvariant()}  ·  {state}", () =>
            {
                if (stage == WorkStage.Done)
                {
                    return work.During;
                }

                ReadRequest(work);
                return null;
            }, stage != WorkStage.Waiting, stage == WorkStage.Waiting ? NotYet(work) : stage == WorkStage.Open ? NeedsOf(work) : string.Empty);
        })).ToList(), "banner_village");

    /// <summary>Le papier d'un lieu. L'avoir lu suffit : il entre dans le carnet.</summary>
    private void ReadRequest(VillageWorkResource work)
    {
        if (!Works.IsNoted(work.Id))
        {
            Works.Note(work.Id);
            Game.Instance.Audio.Play(Sfx.PaperTouch);
            RefreshExplorationHud();
            SaveNow();
        }

        _choiceMenu.Open(work.Name, $"{work.Before}\n« {work.Pitch} »\n{work.Author}\n\nIl faut encore : {NeedsOf(work)}.{(Works.IsFunded(work.Id) || Useful(new[] { work }).Count > 0 ? string.Empty : "\nTu n'as rien à déposer ici pour l'instant. Tu peux venir en plusieurs fois : ce qui est posé reste.")}", () =>
        {
            var choices = new List<MenuChoice>();
            if (Works.StageOf(work.Id, Today) != WorkStage.Open)
            {
                return choices;
            }

            if (Works.IsFunded(work.Id))
            {
                choices.Add(new MenuChoice("SE METTRE À L'OUVRAGE", () => PutToWork(work), true, "Tout est réuni. Plusieurs mains t'attendent déjà."));
                return choices;
            }

            choices.AddRange(DepositChoices(new[] { work }));
            return choices;
        }, "banner_village");
    }

    /// <summary>Ce qu'il manque encore : matériaux, puis bêtes à chasser. Traduit morceau par morceau, avant d'être mis bout à bout.</summary>
    private string NeedsOf(VillageWorkResource work)
    {
        List<string> needs = work.Materials.Keys.Select(m => (Item: m, Left: Works.MaterialLeft(work.Id, m))).Where(n => n.Left > 0).Select(n => GameTranslation.Say($"{ItemName(n.Item)} ×{n.Left} (tu en as {_inventory.Count(n.Item)})")).ToList();
        if (Works.KillsLeft(work.Id) is > 0 and int kills)
        {
            needs.Add(GameTranslation.Say($"chasser {work.Prey!.Name} ×{kills}"));
        }

        return needs.Count > 0 ? string.Join(", ", needs) : "plus rien, tout est réuni";
    }

    /// <summary>Ce que le sac peut donner à ces lieux, dans l'ordre : ce qui va au premier ne va plus au suivant.</summary>
    private List<(VillageWorkResource Work, string Item, int Count)> Useful(IEnumerable<VillageWorkResource> works)
    {
        var left = new Dictionary<string, int>();
        var useful = new List<(VillageWorkResource, string, int)>();
        // Les lieux qu'on peut déjà relever d'abord, ceux qui attendent ensuite.
        foreach (VillageWorkResource work in works.Where(w => Works.StageOf(w.Id, Today) is WorkStage.Open or WorkStage.Waiting).OrderBy(w => Works.StageOf(w.Id, Today) == WorkStage.Open ? 0 : 1))
        {
            foreach (string item in work.Materials.Keys)
            {
                int owned = left.GetValueOrDefault(item, _inventory.Count(item)), count = System.Math.Min(owned, Works.MaterialLeft(work.Id, item));
                left[item] = owned - count;
                if (count > 0)
                {
                    useful.Add((work, item, count));
                }
            }
        }

        return useful;
    }

    /// <summary>« Vacoa ×3, Bois ×6 » : un même objet n'est dit qu'une fois.</summary>
    private string Listed(IEnumerable<(VillageWorkResource Work, string Item, int Count)> things)
        => string.Join(", ", things.GroupBy(t => t.Item).Select(g => GameTranslation.Say($"{ItemName(g.Key)} ×{g.Sum(t => t.Count)}")));

    private string InBagText() => Useful(Village!.Works) is { Count: > 0 } useful ? $"\nDans ton sac, de quoi servir ici : {Listed(useful)}." : string.Empty;

    /// <summary>Tout ce qu'on a d'utile, d'un seul geste. Rien à donner : pas de bouton, le texte dit pourquoi.</summary>
    private IEnumerable<MenuChoice> DepositChoices(IReadOnlyCollection<VillageWorkResource> works)
    {
        if (Useful(works) is { Count: > 0 } useful)
        {
            yield return new MenuChoice(works.Count > 1 ? "DÉPOSER TOUT CE QUI PEUT SERVIR" : "DÉPOSER CE QUE J'AI", () => Deposit(works), true, Listed(useful));
        }
    }

    private string Deposit(IReadOnlyCollection<VillageWorkResource> works)
    {
        List<(VillageWorkResource Work, string Item, int Count)> given = Useful(works);
        foreach ((VillageWorkResource work, string item, int count) in given)
        {
            // On pose seulement : c'est le héros qui dit quand on s'y met, un lieu à la fois.
            _inventory.TryRemove(item, Works.GiveMaterial(work.Id, item, count, Today, start: false));
            Works.Note(work.Id);
        }

        Game.Instance.Audio.Play(Sfx.Stow);
        RefreshExplorationHud();
        SaveNow();
        Log.Info(LogCategory, $"Déposé au village : {string.Join(", ", given.Select(g => $"{g.Item} ×{g.Count} ({g.Work.Id})"))}.");
        IEnumerable<string> news = given.Select(g => g.Work).Distinct().Select(w => Works.IsFunded(w.Id)
            ? GameTranslation.Say($"{w.Name} : tout est réuni.")
            : GameTranslation.Say($"{w.Name} : il faut encore {NeedsOf(w)}."));
        return $"C'est posé, bien au sec : {Listed(given)}.\n{string.Join("\n", news)}";
    }

    private string? PutToWork(VillageWorkResource work)
    {
        if (Works.Finish(work.Id, Today))
        {
            _ = Rebuild(work);
        }

        return null;
    }

    // ───────────────────────────── Rebâtir ─────────────────────────────

    /// <summary>Le noir, des marteaux, et le lieu est debout : on ne regarde pas des gens empiler des planches.</summary>
    private async Task Rebuild(VillageWorkResource work)
    {
        if (_here is not { Hamlet: { } hamlet } here)
        {
            return;
        }

        VillageLife before = VillageRevival.LifeOf(Works.DoneCount(Today) - 1, Works.Plans.Count), now = LifeOf(here);
        _changingRoom = true;
        _choiceMenu.Close();
        await Curtain(1f, 0.45);
        foreach (Sfx knock in new[] { Sfx.Chop, Sfx.Craft, Sfx.Chop, Sfx.Craft })
        {
            Game.Instance.Audio.Play(knock, -3f);
            await ToSignal(GetTree().CreateTimer(0.26), SceneTreeTimer.SignalName.Timeout);
        }

        Raise(here, hamlet, work);
        string gains = Reward(work);
        SaveNow();
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        await Curtain(0f, 0.7);
        _changingRoom = false;
        Villager? back = Villagers.FirstOrDefault(v => v.Data.NeedsWork == work.Id);
        _choiceMenu.Open(back is null ? work.Name : $"{back.Data.Name} · {back.Data.Role}", $"« {work.Thanks} »{(now > before ? $"\n{LifeWords[(int)now]}" : string.Empty)}\n\n{gains}", () => new List<MenuChoice>(), "banner_village");
        Log.Info(LogCategory, $"{here.Data.Name} : « {work.Name} » relevé, {Works.DoneCount(Today)} sur {Works.Plans.Count} ({now}).");
    }

    /// <summary>Le décor, les gens et la salle de guilde, d'un seul coup.</summary>
    private void Raise(Settlement here, HamletView hamlet, VillageWorkResource work)
    {
        _rebuilding = true;
        TickVillageLife();
        _rebuilding = false;
        if (here.Hall is null && work.OpensGuild)
        {
            RaiseGuild(here);
            ServeRooms();
            Villagers.Where(v => v.Data.Post.Length > 0).ToList().ForEach(PutInPlace);
        }

        // Le nouveau bâtiment peut tenir plus de place que ses ruines : on se retrouve devant sa porte.
        if (hamlet.PieceAt(work.Id)?.GetNodeOrNull("Interactions")?.GetChild(0) is Node3D front && hamlet.PieceAt(work.Id)!.GetNodeOrNull<Node3D>("M0") is { } model)
        {
            _heroView.SnapTo(front.GlobalPosition);
            _heroView.FaceTowards(model.GlobalPosition);
            CameraRig.SnapTo(_heroView.GlobalPosition);
        }

        RefreshVillagersVisibility();
    }

    private static VillageWorkResource WorkIn(Settlement town, string id) => town.Data.Works.First(w => w.Id == id);

    /// <summary>Le nom du village, peint sur l'enseigne de l'entrée, des deux côtés (cotes en unités du modèle).</summary>
    private void PaintName(Node3D gate, string name)
    {
        const float pixel = 0.0062f, plank = 2.2f;
        string text = GameTranslation.Say(name);
        float wide = (MapFont ?? ThemeDB.FallbackFont).GetStringSize(text, fontSize: 64).X * pixel;
        foreach (float side in new[] { 1f, -1f })
        {
            gate.AddChild(new Label3D
            {
                Text = text,
                Font = MapFont,
                FontSize = 64,
                OutlineSize = 6,
                OutlineModulate = new Color(0.13f, 0.08f, 0.05f),
                Modulate = Inks.Gold,
                PixelSize = pixel * Mathf.Min(1f, plank / Mathf.Max(wide, 0.01f)),
                DoubleSided = false,
                Shaded = false,
                Position = new Vector3(0f, 2.69f, side * 0.08f),
                Rotation = new Vector3(0f, side > 0f ? 0f : Mathf.Pi, 0f),
            });
        }
    }

    private string Reward(VillageWorkResource work)
    {
        foreach ((string item, int count) in work.Gifts)
        {
            _inventory.Add(item, count);
        }

        ProgressReport report = _progress.Apply(new CombatRewards(work.RewardXp, new Dictionary<string, CardReward>()));
        _heroHp = System.Math.Min(MaxHeroHp, _heroHp + report.HpGained);
        RefreshExplorationHud();
        return string.Join(", ", work.Gifts.Select(g => GameTranslation.Say($"{ItemName(g.Key)} ×{g.Value}")).Prepend($"+{work.RewardXp} XP"))
            + (report.LevelsGained > 0 ? $"\nNIVEAU {_progress.Level} ATTEINT." : string.Empty);
    }

    // ───────────────────────────── Passants ─────────────────────────────

    /// <summary>Les gens sans nom qui reviennent peu à peu : on voit d'un coup d'œil où en est le village.</summary>
    private void TickFolk()
    {
        VillageLife life = _here is { Data.IsFallen: true, Hamlet: not null } here ? LifeOf(here) : VillageLife.Silent;
        if (_folkOf == _here && _folkLife == life)
        {
            return;
        }

        (_folkOf, _folkLife) = (_here, life);
        _folk.ForEach(f => f.QueueFree());
        _folk.Clear();
        if (life == VillageLife.Silent)
        {
            return;
        }

        foreach ((UnitVisualResource look, int spot) in _here!.Data.Folk.Take(FolkByLife[(int)life]).Select((look, i) => (look, i + 1)))
        {
            UnitView view = UnitView.Create(look, $"folk_{spot}");
            AddChild(view);
            view.SnapTo(_here.Hamlet!.PlacePosition($"folk_{spot}", 0));
            view.FaceNow(view.GlobalPosition + (_here.Hamlet.FacingAt($"folk_{spot}") ?? Vector3.Back));
            _folk.Add(view);
        }
    }

    /// <summary>La nuit, chacun est chez soi.</summary>
    private void RefreshFolk() => _folk.ForEach(f => f.Visible = _combat is null && !InDen && _folkOf == _here && WorldHour is >= 7 and < 21);

    // ───────────────────────────── Chasses et carnet ─────────────────────────────

    /// <summary>Les bêtes abattues comptent pour tous les lieux qui les attendaient.</summary>
    private IEnumerable<string> AdvanceRuins(IEnumerable<string> slain)
    {
        var touched = new HashSet<(Settlement Town, string Id)>();
        foreach (string species in slain)
        {
            foreach (Settlement town in _settlements.Where(s => s.Data.IsFallen))
            {
                touched.UnionWith(town.Works.RecordKill(species, Today).Select(id => (town, id)));
            }
        }

        // Une demande pas encore lue avance aussi, mais sans rien dire : on aura la bonne surprise sur place.
        foreach ((Settlement town, string id) in touched.Where(t => t.Town.Works.IsNoted(t.Id)))
        {
            string name = town.Data.Works.First(w => w.Id == id).Name;
            yield return town.Works.KillsLeft(id) is > 0 and int left ? $"« {name} » : encore {left} à chasser."
                : town.Works.IsFunded(id) ? $"« {name} » : tout est réuni. Il ne reste qu'à retourner sur place."
                : $"« {name} » : la chasse est finie, il manque des matériaux.";
        }
    }

    /// <summary>Demandes lues et pas encore satisfaites, du village le plus proche au plus lointain.</summary>
    private IEnumerable<(Settlement Town, VillageWorkResource Work)> RuinRequests(bool nearOnly = false)
        => _settlements.Where(s => s.Data.IsFallen && (!nearOnly || s == _here)).OrderBy(s => s.Cell.DistanceTo(_heroCell))
            .SelectMany(s => s.Data.Works.Where(w => s.Works.IsNoted(w.Id) && s.Works.StageOf(w.Id, Today) == WorkStage.Open).Select(w => (s, w)));

    private static (int Done, int Count) Advance(Settlement town, VillageWorkResource work)
    {
        int count = work.Kills + work.Materials.Values.Sum();
        return (count - town.Works.KillsLeft(work.Id) - work.Materials.Keys.Sum(m => town.Works.MaterialLeft(work.Id, m)), count);
    }

    private IEnumerable<JournalEntry> RuinEntries() => RuinRequests().Take(4).Select(r =>
    {
        (int done, int count) = Advance(r.Town, r.Work);
        string goal = string.Join(", ", r.Work.Materials.Select(m => GameTranslation.Say($"{m.Value} × {ItemName(m.Key)}")).Concat(r.Work.Kills > 0 ? new[] { GameTranslation.Say($"{r.Work.Kills} × {r.Work.Prey!.Name}") } : System.Array.Empty<string>()));
        var paper = new PaperText(r.Work.Id, r.Work.Name, r.Work.Pitch, goal, $"{r.Work.RewardXp} XP", r.Work.Author, 1, AdventurerRank.F, true) { Seed = r.Work.Id.Aggregate(17, (h, c) => ((h * 31) + c) % 99991), Dirt = 0.35f };
        return new JournalEntry(r.Work.Id, paper, done, count, done >= count, string.Empty) { Next = $"Retourne sur place : {r.Town.Data.Name}", Return = $"TOUT EST RÉUNI : RETOURNE SUR PLACE ({r.Town.Data.Name})" };
    });
}
