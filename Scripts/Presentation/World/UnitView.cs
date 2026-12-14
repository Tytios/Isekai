using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;
using Isekai.Core;
using Isekai.Data;

namespace Isekai.Presentation.World;

/// <summary>
/// Représentation 3D d'une unité (héros ou monstre) : modèle, animations, arme tenue,
/// étiquette (nom, PV) et textes flottants (dégâts, statuts).
/// </summary>
/// <remarks>
/// <para>
/// Cette classe ne connaît pas les règles : le monde et le combat lui disent quoi jouer.
/// Les méthodes asynchrones (<see cref="MoveAlong"/>, <see cref="PlayAction"/>) se terminent
/// quand l'animation est finie, ce qui permet d'enchaîner les actions avec <c>await</c>.
/// </para>
/// <para>
/// Animations : les personnages KayKit n'en contiennent aucune. Les packs d'animations
/// KayKit partagent leur squelette (« Rig_Medium ») : on fusionne leurs animations dans une
/// seule bibliothèque, ajoutée à un AnimationPlayer placé sous la racine du modèle pour que
/// les chemins des pistes correspondent. Les modèles Quaternius ont leur propre AnimationPlayer.
/// </para>
/// </remarks>
public partial class UnitView : Node3D
{
    private const string LogCategory = "Units";
    private const float FloatingTextRise = 1.2f;
    private const float FloatingTextDuration = 1.1f;

    private UnitVisualResource _visual = null!;
    private AnimationPlayer? _player;
    private Label3D _label = null!;
    private Tween? _moveTween;
    private bool _isDead;
    private readonly System.Collections.Generic.List<BoneAttachment3D> _held = new();
    private Node3D? _model;

    /// <summary>Crée la vue d'une unité à partir de son apparence en données.</summary>
    public static UnitView Create(UnitVisualResource visual, string name)
    {
        var view = new UnitView { Name = name };
        view.Setup(visual);
        return view;
    }

    private void Setup(UnitVisualResource visual)
    {
        _visual = visual;

        if (visual.Model?.Instantiate<Node3D>() is { } model)
        {
            model.Scale = Vector3.One * visual.Scale;
            AddChild(model);
            _model = model;
            _player = SetupAnimations(visual, model);
            AttachWeapon(visual, model);
            ApplyMaterialColors(visual, model);
        }
        else
        {
            Log.Error(LogCategory, $"Modèle manquant pour {Name}.");
        }

        _label = new Label3D
        {
            Name = "Label",
            Position = new Vector3(0f, visual.LabelHeight, 0f),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            NoDepthTest = true,
            FontSize = 40,
            OutlineSize = 10,
            PixelSize = 0.006f,
            Modulate = new Color(0.863f, 0.902f, 0.949f),
            OutlineModulate = new Color(0.027f, 0.04f, 0.07f, 0.9f),
        };
        AddChild(_label);
        PlayIdle();
    }

    /// <summary>Texte de l'étiquette au-dessus de l'unité (vide = masquée).</summary>
    public void SetLabel(string text, Color? color = null)
    {
        _label.Text = text;
        _label.Modulate = color ?? new Color(0.863f, 0.902f, 0.949f);
    }

    public void PlayIdle() => PlayLoop(_visual.IdleAnimation);

    /// <summary>Boucle de marche (déplacement au clavier, piloté image par image).</summary>
    public void PlayWalk() => PlayLoop(_visual.WalkAnimation);

    /// <summary>Tourne l'unité vers un point (au sol). Les modèles regardent vers +Z.</summary>
    public void FaceTowards(Vector3 target)
    {
        Vector3 direction = target - GlobalPosition;
        if (new Vector2(direction.X, direction.Z).LengthSquared() > 0.0001f)
        {
            Rotation = new Vector3(0f, Mathf.Atan2(direction.X, direction.Z), 0f);
        }
    }

    /// <summary>Marche le long des points donnés, à vitesse constante, puis revient au repos.</summary>
    public async Task MoveAlong(IReadOnlyList<Vector3> points, float speed)
    {
        if (points.Count == 0)
        {
            return;
        }

        PlayLoop(_visual.WalkAnimation);
        _moveTween?.Kill();
        _moveTween = CreateTween();
        Vector3 from = GlobalPosition;
        foreach (Vector3 point in points)
        {
            Vector3 target = point;
            float duration = from.DistanceTo(target) / speed;
            _moveTween.TweenCallback(Callable.From(() => FaceTowards(target)));
            _moveTween.TweenProperty(this, "global_position", target, duration);
            from = target;
        }

        await ToSignal(_moveTween, Tween.SignalName.Finished);
        _moveTween = null;
        if (!_isDead)
        {
            PlayIdle();
        }
    }

    /// <summary>Arrête tout déplacement en cours et place l'unité exactement au point donné.</summary>
    public void SnapTo(Vector3 position)
    {
        _moveTween?.Kill();
        _moveTween = null;
        GlobalPosition = position;
        if (!_isDead)
        {
            PlayIdle();
        }
    }

    /// <summary>
    /// Joue une animation une fois, puis revient au repos. La tâche se termine après la fraction
    /// <paramref name="waitFraction"/> de l'animation : 0,5 permet par exemple d'afficher les
    /// dégâts au moment de l'impact plutôt qu'à la fin du geste.
    /// </summary>
    public async Task PlayAction(string animation, float waitFraction = 1f)
    {
        if (_player is null || _isDead || string.IsNullOrEmpty(animation) || !_player.HasAnimation(animation))
        {
            await Wait(0.25);
            return;
        }

        Animation clip = _player.GetAnimation(animation);
        clip.LoopMode = Animation.LoopModeEnum.None;
        _player.Play(animation, customBlend: 0.12);
        ReturnToIdleAfter(animation, clip.Length);
        await Wait(clip.Length * waitFraction);
    }

    public void PlayHit()
    {
        if (_player is not null && !_isDead && _player.HasAnimation(_visual.HitAnimation))
        {
            _player.Play(_visual.HitAnimation, customBlend: 0.08);
            ReturnToIdleAfter(_visual.HitAnimation, _player.GetAnimation(_visual.HitAnimation).Length);
        }
    }

    /// <summary>Joue la mort et reste au sol.</summary>
    public async Task Die()
    {
        _isDead = true;
        _label.Text = string.Empty;
        if (_player is null || !_player.HasAnimation(_visual.DeathAnimation))
        {
            await FadeOut();
            return;
        }

        Animation clip = _player.GetAnimation(_visual.DeathAnimation);
        clip.LoopMode = Animation.LoopModeEnum.None;
        _player.Play(_visual.DeathAnimation, customBlend: 0.1);
        await Wait(clip.Length);
    }

    /// <summary>Disparition (fuite réussie, monstre retiré du monde).</summary>
    public async Task FadeOut()
    {
        Tween tween = CreateTween();
        tween.TweenProperty(this, "scale", Vector3.One * 0.01f, 0.45).SetEase(Tween.EaseType.In).SetTrans(Tween.TransitionType.Back);
        await ToSignal(tween, Tween.SignalName.Finished);
        Visible = false;
    }

    /// <summary>Texte qui monte et s'efface au-dessus de l'unité (dégâts, « PARADE »…).</summary>
    public void ShowFloatingText(string text, Color color)
    {
        var label = new Label3D
        {
            Text = text,
            Position = new Vector3(0f, _visual.LabelHeight - 0.3f, 0f),
            Billboard = BaseMaterial3D.BillboardModeEnum.Enabled,
            NoDepthTest = true,
            FontSize = 56,
            OutlineSize = 14,
            PixelSize = 0.006f,
            Modulate = color,
            OutlineModulate = new Color(0.027f, 0.04f, 0.07f, 0.95f),
        };
        AddChild(label);

        Tween tween = label.CreateTween().SetParallel();
        tween.TweenProperty(label, "position:y", label.Position.Y + FloatingTextRise, FloatingTextDuration).SetEase(Tween.EaseType.Out).SetTrans(Tween.TransitionType.Cubic);
        tween.TweenProperty(label, "modulate:a", 0f, FloatingTextDuration * 0.5).SetDelay(FloatingTextDuration * 0.5);
        tween.Chain().TweenCallback(Callable.From(label.QueueFree));
    }

    /// <summary>Revient au repos à la fin d'une animation jouée une fois, si rien d'autre ne l'a remplacée.</summary>
    private void ReturnToIdleAfter(string animation, double seconds)
    {
        GetTree().CreateTimer(seconds).Timeout += () =>
        {
            if (IsInstanceValid(this) && !_isDead && _player?.CurrentAnimation == animation)
            {
                PlayIdle();
            }
        };
    }

    private void PlayLoop(string animation)
    {
        if (_player is null || _isDead || string.IsNullOrEmpty(animation) || !_player.HasAnimation(animation))
        {
            return;
        }

        _player.GetAnimation(animation).LoopMode = Animation.LoopModeEnum.Linear;
        _player.Play(animation, customBlend: 0.2);
    }

    private SignalAwaiter Wait(double seconds) => ToSignal(GetTree().CreateTimer(seconds), SceneTreeTimer.SignalName.Timeout);

    private static AnimationPlayer? SetupAnimations(UnitVisualResource visual, Node3D model)
    {
        if (visual.AnimationSources.Count == 0)
        {
            // Modèle qui embarque ses animations (Quaternius).
            return model.FindChild("AnimationPlayer", recursive: true, owned: false) as AnimationPlayer;
        }

        AnimationLibrary library = MergeAnimationSources(visual);

        var player = new AnimationPlayer { Name = "AnimationPlayer" };
        model.AddChild(player);
        player.AddAnimationLibrary(string.Empty, library);
        return player;
    }

    /// <summary>Rassemble les animations de plusieurs fichiers dans une seule bibliothèque.</summary>
    private static AnimationLibrary MergeAnimationSources(UnitVisualResource visual)
    {
        var merged = new AnimationLibrary();
        foreach (PackedScene source in visual.AnimationSources)
        {
            Node root = source.Instantiate();
            if (root.FindChild("AnimationPlayer", recursive: true, owned: false) is AnimationPlayer sourcePlayer)
            {
                foreach (StringName libraryName in sourcePlayer.GetAnimationLibraryList())
                {
                    AnimationLibrary library = sourcePlayer.GetAnimationLibrary(libraryName);
                    foreach (StringName animationName in library.GetAnimationList())
                    {
                        if (!merged.HasAnimation(animationName))
                        {
                            merged.AddAnimation(animationName, library.GetAnimation(animationName));
                        }
                    }
                }
            }

            root.Free();
        }

        return merged;
    }

    /// <summary>Remplace la couleur des matériaux listés dans les données (copie : le modèle d'origine n'est pas modifié).</summary>
    private static void ApplyMaterialColors(UnitVisualResource visual, Node3D model)
    {
        if (visual.MaterialColors.Count == 0)
        {
            return;
        }

        foreach (Node node in model.FindChildren("*", nameof(MeshInstance3D), true, false))
        {
            var meshInstance = (MeshInstance3D)node;
            for (int surface = 0; surface < meshInstance.GetSurfaceOverrideMaterialCount(); surface++)
            {
                if (meshInstance.Mesh.SurfaceGetMaterial(surface) is BaseMaterial3D material
                    && visual.MaterialColors.TryGetValue(material.ResourceName, out Color color))
                {
                    var recolored = (BaseMaterial3D)material.Duplicate();
                    recolored.AlbedoColor = color;
                    recolored.Metallic = 0f;
                    recolored.Roughness = 0.45f;
                    meshInstance.SetSurfaceOverrideMaterial(surface, recolored);
                }
            }
        }
    }

    /// <summary>
    /// Remplace les objets tenus en main (équipement du héros) : chaque modèle est accroché à son os.
    /// </summary>
    public void SetHeldItems(IEnumerable<(PackedScene Model, string Bone)> items)
    {
        foreach (BoneAttachment3D attachment in _held)
        {
            attachment.QueueFree();
        }

        _held.Clear();
        if (_model is null)
        {
            return;
        }

        foreach ((PackedScene scene, string bone) in items)
        {
            if (Attach(_model, scene, bone) is { } attachment)
            {
                _held.Add(attachment);
            }
        }
    }

    /// <summary>Accroche l'arme à l'os de la main (BoneAttachment3D suit l'os pendant les animations).</summary>
    private void AttachWeapon(UnitVisualResource visual, Node3D model)
    {
        if (visual.Weapon is not null && Attach(model, visual.Weapon, visual.WeaponBone) is { } attachment)
        {
            _held.Add(attachment);
        }
    }

    private static BoneAttachment3D? Attach(Node3D model, PackedScene item, string bone)
    {
        if (model.FindChildren("*", nameof(Skeleton3D), true, false) is not { Count: > 0 } skeletons)
        {
            Log.Warning(LogCategory, "Aucun squelette pour accrocher l'arme.");
            return null;
        }

        var skeleton = (Skeleton3D)skeletons[0];
        if (skeleton.FindBone(bone) < 0)
        {
            Log.Warning(LogCategory, $"Os introuvable pour l'arme : {bone}");
            return null;
        }

        var attachment = new BoneAttachment3D { BoneName = bone };
        skeleton.AddChild(attachment);
        attachment.AddChild(item.Instantiate());
        return attachment;
    }
}
