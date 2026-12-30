using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Presentation.UI;
using Isekai.Simulation.Combat;
using Isekai.Simulation.Common;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Town;
using Isekai.Simulation.World;

namespace Isekai.Presentation.World;

/// <summary>
/// Arriver au milieu d'une bagarre : deux bandes se battent déjà ; attendre, choisir un camp, ou taper sur tout le monde.
/// Et le dernier debout, qui préfère parfois discuter.
/// </summary>
public partial class WorldController
{
    /// <summary>Une mêlée qu'on regarde dure assez longtemps pour décider ; loin des yeux, on l'abrège.</summary>
    private const double WatchedBrawlTime = 40;

    /// <summary>Ceux qu'on a aidés laissent le héros tranquille un moment.</summary>
    private const double Gratitude = 90;

    /// <summary>L'autre bande d'un combat à rejoindre.</summary>
    /// <param name="Others">Ses membres.</param>
    /// <param name="Helped">Elle se bat du côté du héros ; sinon, contre tout le monde.</param>
    private sealed record Melee(List<WorldMonster> Others, bool Helped);

    /// <summary>Le dernier ennemi épargné, et ce qu'il a promis.</summary>
    private (WorldMonster Foe, Plea Plea, PleaResource Words)? _spared;

    /// <summary>Vérifications : ce qu'il propose, à coup sûr.</summary>
    private Plea? _pleaOverride;

    private bool WithFriend => _parties.Any(p => p.RemotePeer is not null);

    private Offer? BrawlOffer(Vector3 hero)
    {
        if (WithFriend || _time < _engageAllowedAt)
        {
            return null;
        }

        Brawl? brawl = _brawls.Where(b => b.Joinable && Flat2(b.At - hero).Length() <= JoinReach).MinBy(b => Flat2(b.At - hero).Length());
        return brawl is null ? null : new Offer("se mêler de la bagarre", () => OpenBrawlMenu(brawl), ContourKind.Attack, brawl.SideA.Concat(brawl.SideB).Select(m => m.View).ToArray<Node3D>());
    }

    private void OpenBrawlMenu(Brawl brawl)
    {
        StopWalking();
        _heroView.FaceTowards(brawl.At);
        string Side(List<WorldMonster> side) => $"{side[0].DisplayName} ×{side.Count}, niv. {side.Max(m => m.Level)}";
        MenuChoice Help(List<WorldMonster> friends, List<WorldMonster> foes) => new($"AIDER : {Side(friends)}", () => JoinBrawl(brawl, foes, new Melee(friends, Helped: true)), brawl.Joinable, "Ils se battent à tes côtés, et le butin se partage. Même avec ceux qui n'ont pas de poches.");
        _choiceMenu.Open("Ils sont occupés", "À se taper dessus. Tu peux aussi attendre : il en restera moins.", () => !brawl.Joinable
            ? new List<MenuChoice>()
            : new List<MenuChoice>
            {
                Help(brawl.SideA, brawl.SideB),
                Help(brawl.SideB, brawl.SideA),
                new("TAPER SUR TOUT LE MONDE", () => JoinBrawl(brawl, brawl.SideA, new Melee(brawl.SideB, Helped: false)), true, "Chacun pour soi. Ils se taperont dessus aussi, et tout le butin est pour toi."),
            });
    }

    private string? JoinBrawl(Brawl brawl, List<WorldMonster> foes, Melee melee)
    {
        if (!brawl.Joinable)
        {
            return "Trop tard : c'est fini.";
        }

        List<WorldMonster> all = foes.Concat(melee.Others).ToList();
        brawl.Joined = true;
        _brawls.Remove(brawl);
        // Ils se tapaient déjà dessus : personne n'arrive frais au combat.
        all.ForEach(m =>
        {
            m.Busy = false;
            m.Hp = System.Math.Max(1, m.Hp - (int)(m.MaxHp * brawl.Wear));
        });
        if (!TryEngage(heroHasInitiative: true, foes[0], foes: foes, melee: melee))
        {
            Log.Info(LogCategory, "La bagarre s'est finie sans le héros.");
        }

        return null;
    }

    /// <summary>Une mêlée posée au bout d'une piste : deux bandes que tout oppose, au niveau du héros ou presque.</summary>
    private void StageBrawl(HexCoord at)
    {
        SeededRandom dice = Draw.For(Seed, "trail-brawl", _trailLog.Count);
        int level = _progress.Level;
        List<MonsterResource> locals = Species.Where(m => m.Visual is not null && !m.IsBoss && m.Region.Length == 0 && m != Catalog.Rival?.Beast && m.Level <= level + 2 && m.Level >= System.Math.Min(level - 4, 3) && m.Temperament == Temperament.Aggressive).OrderBy(m => m.Id, System.StringComparer.Ordinal).ToList();
        dice.Shuffle(locals);
        List<HexCoord> spots = at.Neighbors().Prepend(at).Where(c => _map.IsWalkable(c) && c != _heroCell && _monsters.All(m => m.Cell != c)).ToList();
        if (locals.FirstOrDefault() is not { } first || locals.FirstOrDefault(m => m != first && (m.Clan.Length == 0 || m.Clan != first.Clan)) is not { } second || spots.Count < 2)
        {
            return;
        }

        int size = level >= 4 ? 3 : 2;
        HexCoord there = spots.Skip(1).OrderBy(c => c.DistanceTo(_heroCell)).First();
        List<WorldMonster> Band(MonsterResource kind, HexCoord cell)
        {
            var band = new List<WorldMonster>();
            Vector3 center = Grid.CellToWorld(cell);
            for (int i = 0; i < size; i++)
            {
                SpawnMonster(kind, cell);
                WorldMonster one = _monsters[^1];
                one.View.GlobalPosition = Grid.OnGround(center + new Vector3(2.2f, 0f, 0f).Rotated(Vector3.Up, i * Mathf.Tau / size));
                band.Add(one);
            }

            return band;
        }

        StartClash(Band(first, spots[0]), Band(second, there));
    }

    /// <summary>Celles qu'on a aidées repartent de leur côté, avec leurs blessures.</summary>
    private void PartFromHelped(Dictionary<Combatant, WorldMonster> helped)
    {
        foreach ((Combatant fighter, WorldMonster monster) in helped)
        {
            monster.Hp = fighter.Hp;
            if (!fighter.IsAlive || fighter.HasFled)
            {
                if (!fighter.IsAlive)
                {
                    Bury(monster, byHero: false);
                }

                _monsters.Remove(monster);
                monster.View.QueueFree();
                continue;
            }

            monster.View.SnapTo(Grid.CellToWorld(monster.Cell));
            monster.WaryUntil = _time + Gratitude;
            monster.NextThinkAt = _time + 1.0;
        }
    }

    // ───────────────────────────── Se rendre ─────────────────────────────

    /// <summary>Le dernier debout se rendra-t-il ? Prépare sa phrase ; rien si celui-là ne discute pas.</summary>
    private System.Func<Combatant, Task<bool>>? PleaFor(Dictionary<Combatant, WorldMonster> foes, int seed)
    {
        _spared = null;
        // « --plea » : il se rend toujours (captures, vérifications).
        bool shown = OS.GetCmdlineUserArgs().Contains("--plea");
        Plea? drawn = _pleaOverride ?? Plea.Draw(new SeededRandom(seed ^ 0x91EA)) ?? (shown ? new Plea(PleaKind.Stash, false) : null);
        return IsGuest || InDen || drawn is not { } plea ? null : async foe =>
        {
            if (!foes.TryGetValue(foe, out WorldMonster? monster) || monster.FugitiveId is not null || !CanComeBack(monster)
                || Catalog.Pleas.FirstOrDefault(p => p.Clan == monster.Data.Clan && p.Kind == plea.Kind && p.Lie == plea.Lie) is not { } words)
            {
                return false;
            }

            var answer = new TaskCompletionSource<bool>();
            string? Say(bool yes)
            {
                answer.TrySetResult(yes);
                return null;
            }

            _choiceMenu.Open("Il lâche son arme", words.Text, () => new List<MenuChoice>
            {
                new("LE LAISSER PARTIR", () => Say(true), true, "Le combat s'arrête là. Reste à savoir s'il dit vrai."),
                new("NE PAS L'ÉCOUTER", () => Say(false), true, "Il se battra jusqu'au bout."),
            }, mustChoose: true);
            if (!await answer.Task)
            {
                return false;
            }

            _spared = (monster, plea, words);
            return true;
        };
    }

    /// <summary>Tient (ou non) la promesse de celui qu'on a épargné, une fois revenu dans le monde.</summary>
    private string SettlePlea()
    {
        if (_spared is not { } deal)
        {
            return string.Empty;
        }

        int coins = 14 + (5 * deal.Foe.Level);
        if (deal.Plea is { Kind: PleaKind.Purse, Lie: false })
        {
            _purse.Earn(coins);
            Game.Instance.Audio.Play(Sfx.Coins);
        }
        else if (deal.Plea.Kind == PleaKind.Stash && !OpenHideout(deal.Plea.Lie ? deal.Foe.Data.Id : null))
        {
            // Nulle part où cacher quoi que ce soit par ici : il s'en sort avec sa bourse.
            _purse.Earn(coins);
            return $"Il n'a pas de cachette, finalement. Il te laisse sa bourse : {Coins.Text(coins)}.";
        }

        Log.Info(LogCategory, $"{deal.Foe.DisplayName} épargné ({deal.Plea}).");
        return deal.Words.After.Replace("{coins}", Coins.Text(coins));
    }
}
