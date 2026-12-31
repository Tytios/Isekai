using Godot;

namespace Isekai.Presentation.UI;

/// <summary>Bords de l'écran : un éclair rouge quand le héros encaisse, un pouls quand il est près de tomber.</summary>
public partial class CombatHud
{
    private ShaderMaterial _woundMaterial = null!;
    private float _wound;
    private float _danger;

    /// <summary>Le héros vient d'être touché (0 : effleuré, 1 : coup terrible).</summary>
    public void Wound(float strength) => _wound = Mathf.Max(_wound, strength);

    /// <summary>Le héros est accroupi : le monde se resserre autour de lui.</summary>
    public bool Hushed { get; set; }

    private float _hush;

    private ColorRect BuildWound()
    {
        _woundMaterial = new ShaderMaterial { Shader = GD.Load<Shader>("res://Assets/Shaders/wound_vignette.gdshader") };
        var veil = new ColorRect { Name = "Wound", Material = _woundMaterial, MouseFilter = Control.MouseFilterEnum.Ignore };
        veil.SetAnchorsPreset(Control.LayoutPreset.FullRect);
        return veil;
    }

    public override void _Process(double delta)
    {
        // En temps réel : l'arrêt sur image ne doit pas figer l'éclair.
        _wound = Mathf.MoveToward(_wound, 0f, (float)delta / Mathf.Max((float)Engine.TimeScale, 0.05f) * 1.8f);
        _hush = Mathf.MoveToward(_hush, Hushed ? 1f : 0f, (float)delta * 4f);
        _woundMaterial.SetShaderParameter("hush", _hush);
        Noise.Position = new Vector2(_heroPanel.Position.X, HeroPanelBottom + 12f);
        float beat = Mathf.Pow(0.5f + (0.5f * Mathf.Sin(Time.GetTicksMsec() * 0.0055f)), 3f);
        _woundMaterial.SetShaderParameter("strength", Mathf.Clamp(_wound + (_danger * (0.18f + (0.3f * beat))), 0f, 1f));
    }
}
