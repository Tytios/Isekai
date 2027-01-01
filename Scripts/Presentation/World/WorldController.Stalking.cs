using System.Collections.Generic;
using System.Linq;
using Godot;
using Isekai.Core;
using Isekai.Data;
using Isekai.Simulation.Hex;
using Isekai.Simulation.Progression;
using Isekai.Simulation.World;

namespace Isekai.Presentation.World;

/// <summary>
/// Sprint du héros, et traque en temps réel (notes de conception §9.1) : chaque créature proche voit,
/// entend, se méfie, puis charge ou détale. Le combat commence au contact, plus à distance.
/// </summary>
/// <remarks>
/// Les règles (vue, ouïe, vigilance, souffle) sont dans la simulation ; ici, on mesure les distances
/// dans le monde, on déplace les corps et on montre la vigilance (cône au sol, « ? » puis « ! »).
/// </remarks>
public partial class WorldController
{
    /// <summary>Distance à laquelle on se touche : le combat s'engage.</summary>
    private const float ContactReach = 1.8f;

    /// <summary>Au-delà, une créature dort pour ce système (elle flâne de dalle en dalle).</summary>
    private const float StalkRange = 60f;

    /// <summary>Un congénère à cette distance entend l'alarme.</summary>
    private const float PackReach = 15f;

    private readonly Dictionary<int, Texture2D> _coneTextures = new();
    private Breath _breath = null!;
    private bool _sprinting;
    private double _nextTiredWarnAt;
    private float _calmFov;

    /// <summary>Vitesse du héros à cet instant (fatigue, sprint).</summary>
    private float HeroSpeed => WalkSpeed * _stamina.WalkSpeedMultiplier * (1f + (HeroStats.Speed / 100f)) * (_sprinting ? _breath.Rules.SpeedMultiplier : 1f)
        * (_crouching ? Stalking.CrouchSpeed : 1f) * (_riding ? Catalog.Living?.HorseSpeed ?? 1f : 1f) * (float)Burden.Speed(_load);

    private HeroPace Pace => _crouching ? HeroMoving ? HeroPace.Crouching : HeroPace.Hiding
        : !HeroMoving ? HeroPace.Still : _sprinting ? HeroPace.Sprinting : HeroPace.Walking;

    /// <summary>Accroupi : lent, presque muet, et plus difficile à voir. C'est de là que partent les coups par surprise.</summary>
    private bool _crouching;

    /// <summary>Peut-on se faire petit ici ? Ni à cheval, ni en carriole, ni au milieu d'un village.</summary>
    private bool CanCrouch => !_riding && !InHamlet && !Indoors && !InCart && !Perched && !_gathering;

    private void Crouch(bool down)
    {
        _crouching = down && CanCrouch;
        _heroView.Sneaking = _crouching;
        Hud.Hushed = _crouching;
    }

    /// <summary>Les sens de cette créature : ceux de son espèce, plus aiguisés chez l'alpha.</summary>
    private static Senses SensesOf(WorldMonster monster) => monster.IsAlpha ? monster.Data.Senses.Sharpened(Stalking.AlphaSenses) : monster.Data.Senses;

    /// <summary>Souffle : consommé en courant, il revient dès qu'on ralentit. La vue s'élargit un peu.</summary>
    private void TickSprint(float delta)
    {
        bool free = _combat is null && !MenuOpen;
        int before = _stamina.Current;
        FeelBurden();
        TickHorse();
        if (_crouching && (_combat is not null || !CanCrouch || (free && Input.IsActionPressed(InputActions.Sprint) && HeroMoving)))
        {
            // Courir, monter en selle ou se battre, c'est se relever.
            Crouch(false);
        }

        _sprinting = _breath.Tick(free && Burden.CanSprint(_load) && Input.IsActionPressed(InputActions.Sprint) && _heroView.Speed > 0.5f, delta, _stamina);
        if (_stamina.Current != before)
        {
            RefreshExplorationHud();
        }

        Hamlet?.Walker.SetWalkSpeed(HeroSpeed);
        Hud.UpdateBreath(_breath.Level, _breath.Winded, free);
        ShowNoise(free);
        _calmFov = _calmFov > 0f ? _calmFov : Camera.Fov;
        Camera.Fov = Mathf.Lerp(Camera.Fov, _calmFov + (_sprinting ? 7f : 0f), 1f - Mathf.Exp(-5f * delta));
    }

    /// <summary>À cette distance d'une créature, le bruit qu'on fait commence à compter.</summary>
    private const float NoiseMatters = 32f;

    /// <summary>L'oreille et ses ondes : dehors et sous terre, les mêmes règles, donc le même signe.</summary>
    private void ShowNoise(bool free)
    {
        if (!free || !CanCrouch)
        {
            Hud.Noise.Set(false, 0, false, _crouching);
            return;
        }

        HeroPace pace = Pace;
        float carries = Stalking.NoiseOf(pace);
        bool near = false, heard = false;
        foreach (WorldMonster monster in InDen ? _guards.Select(g => g.Man) : _monsters)
        {
            if (monster.Busy || !monster.View.Visible || monster.Data.Id == "training_dummy")
            {
                continue;
            }

            float distance = Flat2(monster.View.GlobalPosition - _heroView.GlobalPosition).Length();
            near |= distance < NoiseMatters;
            heard |= distance < SensesOf(monster).HearingRange * carries;
        }

        Hud.Noise.Set(near, pace switch { HeroPace.Still or HeroPace.Hiding => 0, HeroPace.Crouching => 1, HeroPace.Walking => 2, _ => 3 }, heard, _crouching);
    }

    // ───────────────────────────── Traque ─────────────────────────────

    /// <summary>Chaque monstre s'occupe du plus proche : le héros, ou l'ami qui joue avec lui.</summary>
    private void Stalk(float delta)
    {
        List<Prey> preys = SurfacePreys();
        bool shown = _combat is null && !InDen;
        foreach (WorldMonster monster in _monsters.ToList())
        {
            if (monster.Busy || preys.Count == 0)
            {
                Calm(monster);
                continue;
            }

            Prey prey = preys.Count == 1 ? preys[0] : preys.MinBy(p => Flat2(p.At - monster.View.GlobalPosition).LengthSquared());
            Vector3 toHero = prey.At - monster.View.GlobalPosition;
            toHero.Y = 0f;
            float distance = toHero.Length();
            if (distance > StalkRange)
            {
                Calm(monster);
                continue;
            }

            bool safe = prey.Safe;
            Temperament temper = TemperOf(monster, prey.Level);
            Perception felt = safe || _time < monster.HomingUntil ? default : Perceive(monster, prey, toHero, distance);
            bool spotted = monster.Awareness.Tick(felt.Rate, delta, monster.Data.Memory, felt.Ceiling);
            if (spotted)
            {
                Spot(monster, temper, prey.Friend is null);
            }

            if (distance < ContactReach && !safe)
            {
                if (prey.Friend is null ? Touch(monster, temper, toHero) : TouchFriend(monster, temper, prey.Friend))
                {
                    return;
                }
            }

            if (_time < monster.HomingUntil)
            {
                GoHome(monster, delta);
            }
            else if (monster.ShunsRoads && temper == Temperament.Aggressive && monster.Awareness.Alerted && NearRoad(prey.Cell, reach: 0) && (!monster.Hunting || NearRoad(monster.Cell)))
            {
                // Une bête ne s'aventure pas sur un chemin : elle s'arrête au bord, regarde, puis s'en retourne.
                StopAtRoadside(monster, prey);
            }
            else if (monster.Awareness.Alerted && temper != Temperament.Placid && !(safe && temper == Temperament.Aggressive))
            {
                if (!monster.Hunting)
                {
                    monster.ChasedFrom = monster.View.GlobalPosition;
                }

                monster.NoiseAt = null;
                Run(monster, temper, toHero, distance, delta);
                if (temper == Temperament.Aggressive && Flat2(monster.View.GlobalPosition - monster.ChasedFrom).Length() > Stalking.ChaseRange(monster.Data.Memory, monster.IsAlpha))
                {
                    // Trop loin de chez elle : elle a mieux à faire que de courir après lui toute la journée.
                    Calm(monster);
                    monster.AlertUntil = 0;
                    monster.HomingUntil = _time + HomingSeconds;
                    Log.Info(LogCategory, $"{monster.DisplayName} s'est trop éloigné : il rentre.");
                }
            }
            else if (monster.Hunting)
            {
                // Perdu de vue, ou réfugié au camp : elle renonce et reprend sa vie.
                monster.Hunting = false;
                monster.NextThinkAt = _time + 1.5;
                Log.Info(LogCategory, $"{monster.DisplayName} renonce.");
            }
            else if (monster.Awareness.Suspicious || monster.NoiseAt is not null)
            {
                Wonder(monster, temper, prey, felt, delta);
            }

            if (shown)
            {
                ShowAwareness(monster, prey.Friend is null ? distance : Flat2(_heroView.GlobalPosition - monster.View.GlobalPosition).Length(), SensesOf(monster));
            }
        }
    }

    /// <summary>Le chemin l'arrête. En chasse, elle renonce ; sinon, elle surveille le passant sans approcher.</summary>
    private void StopAtRoadside(WorldMonster monster, Prey prey)
    {
        monster.NextThinkAt = _time + 1.5;
        monster.NoiseAt = null;
        if (!monster.Hunting)
        {
            monster.View.Halt();
            monster.View.FaceTowards(prey.At);
            return;
        }

        Calm(monster);
        monster.AlertUntil = 0;
        monster.HomingUntil = _time + HomingSeconds;
        Log.Info(LogCategory, $"{monster.DisplayName} s'arrête au bord du chemin.");
    }

    private readonly Dictionary<HexCoord, bool> _roadCells = new();

    /// <summary>Un chemin passe-t-il sur cette dalle, ou à ce nombre de dalles d'elle ? Les chemins ne bougent pas : on s'en souvient.</summary>
    private bool NearRoad(HexCoord cell, int reach = 1)
    {
        foreach (HexCoord at in HexCoord.Range(cell, reach))
        {
            if (!_roadCells.TryGetValue(at, out bool road))
            {
                _roadCells[at] = road = OnAnyRoad(at);
            }

            if (road)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Le temps de rentrer ; ensuite, elle reprend sa vie où elle est.</summary>
    private const double HomingSeconds = 14;

    /// <summary>Allure d'une créature qui va voir : ni flânerie, ni charge.</summary>
    private const float InquirySpeed = 3.4f;

    /// <summary>
    /// Quelque chose a craqué. Elle s'arrête et tend l'oreille ; si le bruit est net, elle va voir d'où il venait, regarde
    /// autour d'elle, puis hausse les épaules. En chemin, elle a toujours ses yeux.
    /// </summary>
    private void Wonder(WorldMonster monster, Temperament temper, Prey prey, Perception felt, float delta)
    {
        monster.NextThinkAt = _time + 1.0;
        bool clear = felt.Loudness > 0f && (prey.Pace == HeroPace.Sprinting || monster.Awareness.Searching);
        if (clear)
        {
            if (monster.NoiseAt is null)
            {
                monster.View.Halt();
                monster.View.FaceTowards(prey.At);
                PopMark(monster);
                Log.Info(LogCategory, $"{monster.DisplayName} a entendu quelque chose.");
            }

            // Le bruit, pas le héros : s'il se tait et s'écarte, elle arrive là où il n'est plus.
            monster.NoiseAt = prey.At;
            monster.NoiseUntil = _time + Stalking.InquirySeconds;
        }

        if (monster.NoiseAt is not { } noise || temper != Temperament.Aggressive)
        {
            monster.View.Halt();
            monster.NoiseAt = null;
            if (monster.Awareness.Searching)
            {
                monster.View.FaceTowards(prey.At);
            }

            return;
        }

        Vector3 way = (noise - monster.View.GlobalPosition) with { Y = 0f };
        if (way.Length() > 1.6f && StepTowards(monster, way.Normalized(), InquirySpeed * delta))
        {
            return;
        }

        // Arrivée : un regard d'un côté, un regard de l'autre.
        monster.View.FaceTowards(monster.View.GlobalPosition + way.Normalized().Rotated(Vector3.Up, Mathf.Sin((float)_time * 1.6f) * 1.4f));
        monster.NoiseUntil = System.Math.Min(monster.NoiseUntil, _time + (_time < monster.NoiseUntil - 3 ? 3 : monster.NoiseUntil - _time));
        if (_time >= monster.NoiseUntil)
        {
            monster.NoiseAt = null;
        }
    }

    private void GoHome(WorldMonster monster, float delta)
    {
        monster.NextThinkAt = _time + 1.0;
        Vector3 way = (monster.ChasedFrom - monster.View.GlobalPosition) with { Y = 0f };
        if (way.Length() < 2f || !StepTowards(monster, way.Normalized(), monster.Data.ChaseSpeed * 0.7f * delta))
        {
            monster.HomingUntil = 0;
        }
    }

    /// <summary>Un monstre a rattrapé l'ami : le combat est à lui.</summary>
    private bool TouchFriend(WorldMonster monster, Temperament temper, WorldParty friend)
    {
        if (!monster.Awareness.Alerted || temper != Temperament.Aggressive)
        {
            return false;
        }

        Log.Info(LogCategory, $"{monster.DisplayName} a rattrapé {friend.Data.Name}.");
        SendGuestToFight(friend, monster, heroFirst: false);
        return true;
    }

    /// <summary>Un monstre bien plus faible que le héros craint tout, quel que soit son caractère.</summary>
    private Temperament TemperOf(WorldMonster monster, int? level = null)
        => _time < monster.WaryUntil || ExplorationAi.Avoids(monster.Level, level ?? _progress.Level, monster.Data.AvoidLevelGap) ? Temperament.Timid : monster.Data.Temperament;

    /// <summary>Secondes pendant lesquelles ceux qui ont hésité (<see cref="Muster"/>) préfèrent s'éloigner.</summary>
    private const double WaryTime = 45;

    private Perception Perceive(WorldMonster monster, Prey prey, Vector3 toHero, float distance)
    {
        if ((Pouncing || _leap is not null) && _pounced == monster && prey.Friend is null)
        {
            return default;
        }

        // Le héros vient de le fuir (§8.2) : il sait où il est.
        if (prey.Friend is null && _time < monster.AlertUntil)
        {
            return new Perception(2f, true, 0f);
        }

        // Chez lui, un monstre territorial (§9) devine l'intrus de tous côtés, sauf s'il se fait tout petit. Il vient voir ;
        // il ne charge que s'il l'a vraiment vu.
        bool intruder = prey.Pace is not (HeroPace.Crouching or HeroPace.Hiding) && ExplorationAi.Defends(monster.Home, prey.Cell, monster.Data.TerritoryRadius);
        float angle = Mathf.Abs(Mathf.RadToDeg(Flat2(monster.View.Forward).AngleTo(Flat2(toHero))));
        bool clear = HexPathfinder.HasLineOfSight(_map, monster.Cell, prey.Cell);
        Senses senses = Weather.Dull(SensesOf(monster));
        if (prey.Hushed)
        {
            senses = senses with { HearingRange = senses.HearingRange * Blessings.WindHush, SmellRange = senses.SmellRange * Blessings.WindHush };
        }

        Perception felt = Stalking.Perceive(senses, distance, angle, prey.Pace, clear, _atmosphere.Darkness);
        return intruder && !felt.Seen ? Stalking.Hunch(felt, Stalking.Perceive(senses, distance, 0f, prey.Pace, clear, _atmosphere.Darkness)) : felt;
    }

    /// <summary>Elle vient de repérer le héros : un cri, et toute la meute le sait.</summary>
    private void Spot(WorldMonster monster, Temperament temper, bool onHero)
    {
        Log.Info(LogCategory, $"{monster.DisplayName} repère {(onHero ? "le héros" : "l'ami")} ({temper}).");
        if (temper == Temperament.Placid)
        {
            return;
        }

        if (onHero)
        {
            Game.Instance.Audio.PlayUi(UiSound.Notice);
        }

        Game.Instance.Audio.PlayVoice(monster.Data.Visual!.Voice, VoiceCue.Alert, 0f, monster.Data.Visual.SoundPitch);
        PopMark(monster);
        foreach (WorldMonster friend in _monsters.Where(m => m != monster && !m.Busy && m.Data.Id == monster.Data.Id
            && m.View.GlobalPosition.DistanceTo(monster.View.GlobalPosition) < PackReach))
        {
            if (friend.Awareness.Alert())
            {
                PopMark(friend);
            }
        }
    }

    /// <summary>Contact : attaque du héros, ou de la créature qui l'a rattrapé.</summary>
    /// <returns>Vrai si un combat commence.</returns>
    private bool Touch(WorldMonster monster, Temperament temper, Vector3 toHero)
    {
        if (_leap is not null)
        {
            // En l'air : c'est en retombant qu'il frappe.
            return false;
        }

        bool hunted = monster.Awareness.Alerted && temper == Temperament.Aggressive;
        float heading = HeroMoving ? Mathf.RadToDeg(Mathf.Abs(Flat2(_heroVelocity).AngleTo(Flat2(-toHero)))) : 180f;
        bool wanted = _chased == monster || (HeroMoving && heading < 60f);
        if (!hunted && !wanted)
        {
            return false;
        }

        if (!hunted && !_stamina.CanEngage)
        {
            if (_time >= _nextTiredWarnAt)
            {
                _nextTiredWarnAt = _time + 6.0;
                Hud.Flash("ÉPUISÉ", "Trop de fatigue pour attaquer.\nSeule une nuit dans un vrai lit te remettra d'aplomb.");
            }

            return false;
        }

        return Clash(monster, Stalking.HeroStrikesFirst(hunted, _chased == monster && _chargedFirst));
    }

    /// <summary>Le héros s'était lancé sur sa proie avant qu'elle ne le repère.</summary>
    private bool _chargedFirst;

    /// <summary>Le combat s'engage, et on dit tout de suite pourquoi l'un ou l'autre commence.</summary>
    /// <param name="monster">Le monstre au contact.</param>
    /// <param name="first">Le héros joue le premier.</param>
    /// <param name="pack">Ses compagnons, s'ils sont déjà connus.</param>
    /// <param name="pace">Allure de celui qui frappe, si ce n'est pas le héros.</param>
    private bool Clash(WorldMonster monster, bool first, List<WorldMonster>? pack = null, HeroPace? pace = null)
    {
        // À lire avant le combat, qui efface sa vigilance et relève le héros.
        bool noticed = monster.Awareness.Alerted;
        bool shadow = first && Stalking.IsSneakAttack(pace ?? Pace, noticed);
        Log.Info(LogCategory, $"Contact avec {monster.DisplayName} : {(shadow ? "attaque furtive" : first ? "le héros frappe le premier" : "le héros est attaqué")}.");
        if (!TryEngage(first, monster, foes: pack, fromShadow: shadow))
        {
            return false;
        }

        if (!first)
        {
            Hud.Flash("ATTAQUÉ", $"{monster.DisplayName} s'est jeté sur toi : l'ennemi joue le premier.", 1.6);
        }
        else if (shadow)
        {
            Hud.Flash("ATTAQUE FURTIVE", $"Tu joues le premier, et tes coups font {Rules.SneakDamage * 100:0} % de dégâts en plus à ce tour.", 1.8);
        }
        else if (!noticed)
        {
            Hud.Flash("PAR SURPRISE", $"{monster.DisplayName} ne t'a pas vu venir : tu joues le premier.", 1.4);
        }

        return true;
    }

    /// <summary>Charge ou fuite, en ligne droite, en glissant le long des obstacles.</summary>
    private void Run(WorldMonster monster, Temperament temper, Vector3 toHero, float distance, float delta)
    {
        if (!monster.Hunting)
        {
            monster.Hunting = true;
            monster.View.Halt();
        }

        monster.ProwlTarget = null;
        monster.NextThinkAt = _time + 1.0;
        Vector3 way = toHero / Mathf.Max(0.01f, distance);
        if (temper == Temperament.Timid)
        {
            way = -way;
        }
        else if (distance < ContactReach * 0.8f)
        {
            return;
        }

        // Élan : elle n'atteint pas sa pleine vitesse d'un coup.
        monster.RunSpeed = Mathf.MoveToward(monster.RunSpeed, monster.Data.ChaseSpeed, monster.Data.ChaseSpeed * 1.6f * delta);
        StepTowards(monster, way, monster.RunSpeed * delta);
    }

    /// <summary>Un pas dans cette direction, en glissant le long des obstacles. Faux si tout est bouché.</summary>
    private bool StepTowards(WorldMonster monster, Vector3 way, float length)
    {
        Vector3 from = monster.View.GlobalPosition;
        foreach (float turn in new[] { 0f, 0.6f, -0.6f, 1.2f, -1.2f, 1.8f, -1.8f })
        {
            Vector3 step = way.Rotated(Vector3.Up, turn) * length;
            Vector3 to = SettleOnGround(from + step);
            HexCoord cell = Grid.WorldToCell(to);
            float moved = new Vector2(to.X - from.X, to.Z - from.Z).Length();
            if (InCampZone(cell) || !CanStandAt(to) || moved < step.Length() * 0.3f)
            {
                continue;
            }

            monster.View.GlobalPosition = to;
            monster.View.FaceTowards(to + step);
            if (cell != monster.Cell)
            {
                monster.Cell = cell;
                monster.View.Visible = _combat is null && _fog.IsVisible(cell);
            }

            return true;
        }

        return false;
    }

    private static Vector2 Flat2(Vector3 v) => new(v.X, v.Z);

    // ───────────────────────────── Ce que voit le joueur ─────────────────────────────

    /// <summary>Oublie le héros et masque ses signes (loin, occupé, ou combat).</summary>
    private static void Calm(WorldMonster monster)
    {
        monster.Awareness.Reset();
        monster.Hunting = false;
        monster.RunSpeed = 0f;
        monster.NoiseAt = null;
        if (monster.Cone is not null)
        {
            monster.Cone.Visible = false;
            monster.Mark!.Visible = false;
        }
    }

    /// <summary>
    /// Le cône au sol montre ce que la créature voit : on lit d'un coup d'œil son angle mort. Il vire
    /// au doré quand elle se méfie, puis cède la place au « ! ».
    /// </summary>
    private void ShowAwareness(WorldMonster monster, float distance, Senses senses)
    {
        // Accroupi, on n'est vu que de plus près : le cône rétrécit, et c'est lui qu'on contourne.
        float sight = senses.SightRange * Weather.Sight * Mathf.Lerp(1f, Stalking.NightSight, InDen ? DenDarkness : _atmosphere.Darkness) * (_crouching ? Stalking.CrouchSight : 1f);
        if (!monster.Awareness.Alerted && !monster.Hunting)
        {
            monster.RunSpeed = 0f;
        }

        if (monster.Cone is null)
        {
            if (distance > sight + 12f)
            {
                return;
            }

            monster.Cone = new Decal
            {
                TextureAlbedo = ConeTexture(Mathf.RoundToInt(senses.SightHalfAngle)),
                UpperFade = 0.05f,
                LowerFade = 0.05f,
                NormalFade = 0.3f,
            };
            monster.Mark = new Label3D
            {
                Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
                FontSize = 110,
                PixelSize = 0.0075f,
                OutlineSize = 26,
                OutlineModulate = new Color(0.02f, 0.03f, 0.07f),
                NoDepthTest = true,
                Position = Vector3.Up * (monster.Data.Visual!.LabelHeight + 0.55f),
            };
            monster.View.AddChild(monster.Cone);
            monster.View.AddChild(monster.Mark);
        }

        float level = monster.Awareness.Level;
        bool alerted = monster.Awareness.Alerted;
        float near = Mathf.Clamp((sight + 12f - distance) / 6f, 0f, 1f);
        Color calm = new(0.40f, 0.75f, 1f);
        Color wary = new(1f, 0.76f, 0.30f);
        monster.Cone.Visible = !alerted && near > 0f;
        monster.Cone.Size = new Vector3(sight * 2f, 9f, sight * 2f);
        monster.Cone.Modulate = calm.Lerp(wary, level) with { A = near * Mathf.Lerp(0.30f, 0.75f, level) };
        monster.Mark!.Visible = level > 0.05f || alerted;
        monster.Mark.Text = alerted ? "!" : "?";
        monster.Mark.Modulate = alerted ? new Color(1f, 0.30f, 0.37f) : wary with { A = Mathf.Clamp(level * 1.6f, 0.2f, 1f) };
    }

    /// <summary>Le « ! » jaillit.</summary>
    private void PopMark(WorldMonster monster)
    {
        if (monster.Mark is { } mark)
        {
            mark.Scale = Vector3.One * 2.2f;
            mark.CreateTween().TweenProperty(mark, "scale", Vector3.One, 0.35).SetTrans(Tween.TransitionType.Back).SetEase(Tween.EaseType.Out);
        }
    }

    /// <summary>Éventail dégradé, plus net au bord ; une image par angle de vision.</summary>
    private Texture2D ConeTexture(int halfAngle)
    {
        if (_coneTextures.TryGetValue(halfAngle, out Texture2D? known))
        {
            return known;
        }

        const int size = 256;
        var image = Image.CreateEmpty(size, size, true, Image.Format.Rgba8);
        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                // La créature est au centre et regarde vers le bas de l'image (+Z).
                var at = new Vector2((x + 0.5f) / size - 0.5f, (y + 0.5f) / size - 0.5f) * 2f;
                float radius = at.Length();
                float angle = Mathf.RadToDeg(Mathf.Abs(Mathf.Atan2(at.X, at.Y)));
                float inside = Mathf.Clamp((halfAngle - angle) * radius * 0.6f, 0f, 1f) * Mathf.Clamp((0.98f - radius) * 60f, 0f, 1f);
                float rim = Mathf.Max(Mathf.Pow(radius, 14f), Mathf.Clamp(1f - ((halfAngle - angle) * radius * 0.35f), 0f, 1f) * 0.6f);
                image.SetPixel(x, y, new Color(1f, 1f, 1f, inside * Mathf.Clamp(0.10f + (0.85f * rim), 0f, 1f) * Mathf.Clamp((radius - 0.05f) * 8f, 0f, 1f)));
            }
        }

        image.GenerateMipmaps();
        return _coneTextures[halfAngle] = ImageTexture.CreateFromImage(image);
    }
}
