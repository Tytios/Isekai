using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using Isekai.Core;
using Isekai.Data;

namespace Isekai.Presentation.World;

/// <summary>Sonde des allures : un corps accélère, freine et s'arrête, et l'on surveille ses pieds et ses mains.</summary>
public partial class WorldController
{
    /// <summary>Déplacement d'un membre d'une image à l'autre au-delà duquel l'œil voit un saut (mètres).</summary>
    private const float VisibleJump = 0.2f;

    private async Task ProbeStrides()
    {
        // Le héros, un homme-bête, un loup : deux jambes, autres gestes, quatre pattes.
        var bodies = new List<(string Id, UnitVisualResource Visual)> { ("héros", _heroView.Visual) };
        bodies.AddRange(Species.Where(m => m.Id is "goblin_raider" or "iron_fang_wolf" or "werewolf" or "skeleton_warrior").Select(m => (m.Id, m.Visual!)));
        await Task.WhenAll(bodies.Select((b, i) => ProbeStride(b.Id, b.Visual, i)));
    }

    private async Task ProbeStride(string id, UnitVisualResource visual, int row)
    {
        UnitView view = UnitView.Create(visual, "Probe");
        AddChild(view);
        // Tout près du héros : plus loin, un corps que personne ne voit garde sa pose.
        Vector3 centre = _heroView.GlobalPosition + new Vector3(0f, 0f, 1f + row);
        view.SnapTo(centre);
        var limbs = new List<Node3D>();
        Skeleton3D bones = view.FindChildren("*", nameof(Skeleton3D), true, false).OfType<Skeleton3D>().First();
        foreach (string bone in Enumerable.Range(0, bones.GetBoneCount()).Select(b => bones.GetBoneName(b)).Where(n => n is "foot.l" or "foot.r" or "hand.l" or "hand.r" or "head" || n.StartsWith("Foot", System.StringComparison.Ordinal) || n.StartsWith("Front", System.StringComparison.Ordinal) || n.StartsWith("Back", System.StringComparison.Ordinal)).ToList())
        {
            var limb = new BoneAttachment3D { BoneName = bone };
            bones.AddChild(limb);
            limbs.Add(limb);
        }

        float top = Mathf.Min(visual.SprintPace > 0f ? visual.SprintPace : visual.RunPace, 9f) * visual.Scale;
        // Élan, régime, petit ralenti, reprise, arrêt net, redépart, arrêt.
        (float Speed, float Seconds)[] walk = { (0f, 0.6f), (top * 0.3f, 0.8f), (top * 0.6f, 0.8f), (top, 0.8f), (top * 0.5f, 0.6f), (top * 0.15f, 0.6f), (top * 0.8f, 0.5f), (0f, 0.15f), (top * 0.5f, 0.6f), (0f, 0.8f) };
        int seen = 0;
        float shown = 1f, shownBefore = 1f;
        float clock = 0f, worstTime = 0f, speed = 0f, angle = 0f, worst = 0f, worstAt = 0f, slid = 0f, walked = 0f;
        var bins = new Vector2[7];
        Vector3[]? before = null, step = null;
        foreach ((float wanted, float seconds) in walk)
        {
            // En plein ralenti, il s'accroupit, puis se relève en repartant.
            view.Sneaking = wanted == top * 0.15f;
            for (float t = 0f; t < seconds;)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                float dt = (float)GetProcessDeltaTime();
                t += dt;
                clock += dt;
                speed = Mathf.MoveToward(speed, wanted, (wanted > speed ? 11f : 16f) * dt);
                // En rond autour du héros, sans quitter la zone animée.
                angle += speed * dt / 4f;
                Vector3 at = centre + (new Vector3(Mathf.Sin(angle), 0f, Mathf.Cos(angle) - 1f) * 4f);
                if (speed > 0.01f)
                {
                    view.FaceTowards(at + new Vector3(Mathf.Cos(angle), 0f, -Mathf.Sin(angle)));
                }

                view.GlobalPosition = at;
                Transform3D inside = view.GlobalTransform.AffineInverse();
                Vector3[] now = limbs.Select(l => inside * l.GlobalPosition).ToArray();
                if (before is not null)
                {
                    Vector3[] moved = now.Select((p, i) => p - before[i]).ToArray();
                    // Ordinateur occupé : une image bien plus longue que la précédente déplace tout davantage, ce n'est pas un saut.
                    if (step is not null && shown < 0.03f && shown < shownBefore * 1.5f && shownBefore < shown * 1.5f && clock > 0.5f)
                    {
                        float jump = moved.Select((m, i) => (m - (step[i] * (shown / shownBefore))).Length()).Max();
                        (worst, worstAt, worstTime) = jump > worst ? (jump, speed, clock) : (worst, worstAt, worstTime);
                        if (speed > 0.3f)
                        {
                            // Le pied le plus bas est posé : par rapport au corps, il doit reculer aussi vite que le corps avance.
                            int planted = Enumerable.Range(0, now.Length).Where(i => limbs[i] is BoneAttachment3D b && !b.BoneName.StartsWith("hand") && b.BoneName != "head").OrderBy(i => now[i].Y).First();
                            slid += Mathf.Abs((speed * shown) + moved[planted].Z);
                            walked += speed * shown;
                            bins[Mathf.Clamp((int)(speed / top * 6f), 0, 6)] += new Vector2(Mathf.Abs((speed * shown) + moved[planted].Z), speed * shown);
                        }
                    }

                    step = moved;
                }

                before = now;
                // La pose lue est celle de l'image d'avant : c'est la durée de celle-là qui compte.
                shownBefore = shown;
                shown = dt;
                seen++;
            }
        }

        Log.Info("Sonde", $"allures {id} : saut {worst:0.000} m à {worstAt:0.0} m/s ({worstTime:0.00} s), glisse {slid / Mathf.Max(0.01f, walked):0.00} ({string.Join(" ", bins.Select((b, i) => $"{i * top / 6f:0.0}:{b.X / Mathf.Max(0.01f, b.Y):0.00}"))})");
        Probe(seen > 60 && worst > 0f, $"{id} : trop peu d'images pour juger ses allures");
        Probe(worst < VisibleJump, $"{id} : un membre saute de {worst:0.00} m en une image à {worstAt:0.0} m/s");
        view.QueueFree();
    }

    /// <summary>« --show=strides » : le même corps à sept vitesses, figé côte à côte de profil (« strides:wolf » pour une bête).</summary>
    private async Task ShowStrides(UnitVisualResource visual)
    {
        const float LeadSeconds = 2.4f;
        const int Lanes = 7;
        float top = Mathf.Max(visual.SprintPace, visual.RunPace) * visual.Scale;
        Vector3 along = Vector3.Right.Rotated(Vector3.Up, CameraRig.Yaw);
        Vector3 middle = _heroView.GlobalPosition;
        // « --facing=front » ou « back » : vers la caméra ou de dos, et de près, pour juger épaules et bras.
        string? facing = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--facing=", System.StringComparison.Ordinal))?.Split('=')[1];
        Vector3 heading = facing switch { "front" => Vector3.Back.Rotated(Vector3.Up, CameraRig.Yaw), "back" => Vector3.Forward.Rotated(Vector3.Up, CameraRig.Yaw), _ => along };
        _heroView.Visible = false;
        if (facing is not null)
        {
            CameraRig.ZoomTo(6f);
        }

        var views = new List<UnitView>();
        for (int lane = 0; lane < Lanes; lane++)
        {
            UnitView view = UnitView.Create(visual, "Stride");
            AddChild(view);
            views.Add(view);
        }

        for (float t = 0f; t < LeadSeconds; t += (float)GetProcessDeltaTime())
        {
            for (int lane = 0; lane < Lanes; lane++)
            {
                float speed = top * (lane + 0.5f) / Lanes;
                views[lane].GlobalPosition = middle + (along * ((lane - 3) * 1.25f)) + (heading * ((t - LeadSeconds) * speed));
                views[lane].FaceTowards(views[lane].GlobalPosition + heading);
                views[lane].SetLabel(facing is null ? $"{speed:0.0} m/s" : string.Empty);
            }

            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }

        if (facing is not null)
        {
            Hud.Visible = false;
        }

        views.ForEach(v => v.ProcessMode = ProcessModeEnum.Disabled);
    }

    /// <summary>« --show=blows » : une rangée de victimes, chacune frappée par une autre arme ; « blows:eyes » : les paupières closes.</summary>
    private async Task ShowBlows(bool eyes)
    {
        (string Kind, Core.StrikeSound Strike)[] cast =
        {
            ("stone_golem", Core.StrikeSound.Axe), ("fallen_knight", Core.StrikeSound.Blade), ("lich", Core.StrikeSound.Arcane),
            ("bandit", Core.StrikeSound.Fire), ("hobgoblin", Core.StrikeSound.Frost), ("goblin_raider", Core.StrikeSound.Venom),
        };
        Vector3 along = Vector3.Right.Rotated(Vector3.Up, CameraRig.Yaw), toward = Vector3.Back.Rotated(Vector3.Up, CameraRig.Yaw);
        Vector3 middle = _heroView.GlobalPosition;
        _heroView.Visible = false;
        var views = new List<UnitView>();
        for (int i = 0; i < cast.Length; i++)
        {
            UnitView view = UnitView.Create(Species.First(m => m.Id == cast[i].Kind).Visual!, "Victim");
            AddChild(view);
            view.SnapTo(Grid.OnGround(middle + (along * ((i - 2.5f) * 1.7f))));
            view.FaceTowards(view.GlobalPosition + toward);
            views.Add(view);
        }

        CameraRig.ZoomTo(eyes ? 5f : 8f);
        Hud.Visible = false;
        await Frames(40);
        for (int round = 0; round < 60 && IsInsideTree(); round++)
        {
            for (int i = 0; i < cast.Length; i++)
            {
                if (eyes)
                {
                    views[i].CloseEyes();
                    continue;
                }

                Vector3 from = views[i].GlobalPosition + toward;
                views[i].PlayImpact(from, 0.8f);
                views[i].Shatter(from, cast[i].Strike, 0.9f, lit: true);
                if (i == 1)
                {
                    views[i].Clang(from, lit: true);
                }
            }

            await ToSignal(GetTree().CreateTimer(eyes ? 0.05 : 0.35), SceneTreeTimer.SignalName.Timeout);
        }
    }
}
