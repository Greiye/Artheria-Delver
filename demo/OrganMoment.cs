using Godot;
using ParkourClasses;

// What the player's screen does about organs and eyes: a side goes dark with the eye on it, and, if switched on, a slow moment with
// the foe's figure when an organ is what ended them.
public partial class OrganMoment : CanvasLayer
{
    public DemoPlayer Player { get; init; }
    public const float Slow = 0.5f, Shown = 1.6f;       // real seconds

    private readonly ShaderMaterial _dark = new() { Shader = new Shader { Code = """
        shader_type canvas_item;
        uniform float left;
        uniform float right;
        uniform float red;
        void fragment() {
            float l = left * (1.0 - smoothstep(0.25, 0.62, UV.x)), r = right * smoothstep(0.38, 0.75, UV.x);
            float edge = smoothstep(0.1, 0.5, distance(UV, vec2(0.5))) * left * right;     // both: only a blur in the middle
            COLOR = vec4(0.10 * red, 0.0, 0.0, clamp(max(max(l, r), max(edge, left * right * 0.72)), 0.0, 0.97));
        }
        """ } };
    private ColorRect _veil;
    private BodyOverlay _figure;
    private Vector2 _shut;
    private float _left;

    public bool IsShowing => _figure.Visible;
    public Vector2 Shut => _shut;       // how dark the left and right are, 0 to 1

    public override void _Ready()
    {
        Layer = 0;      // under the rest of the screen's words
        AddChild(_veil = new ColorRect { Material = _dark, MouseFilter = Control.MouseFilterEnum.Ignore, Visible = false });
        _veil.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        AddChild(_figure = new BodyOverlay());
        _figure.SetAnchorsPreset(Control.LayoutPreset.CenterRight);
        (_figure.OffsetLeft, _figure.OffsetTop, _figure.OffsetRight, _figure.OffsetBottom) = (-60f - BodyOverlay.Wide, -BodyOverlay.High * 0.5f, -60f, BodyOverlay.High * 0.5f);
    }

    public override void _EnterTree() => Organs.Killed += Show;
    public override void _ExitTree() => Organs.Killed -= Show;

    private void Show(Combatant who, int organ)
    {
        if (!Organs.Rules.KillMoment || who == Player.Classes.Self || who.Body.GlobalPosition.DistanceTo(Player.GlobalPosition) > 40f) return;
        Player.SlowMotion.Linger(Slow);
        (_figure.Of, _left) = (who, Shown);
        _figure.SetDisplayed(true);
    }

    public override void _Process(double delta)
    {
        float real = (float)(delta / Engine.TimeScale);
        if (_figure.Visible && ((_left -= real) <= 0f || !IsInstanceValid(_figure.Of) || !_figure.Of.IsInsideTree())) _figure.SetDisplayed(false);
        var self = Player.Classes.Self;
        float Goal(Small eye) => !self.HasSmall || !self.IsAlive ? 0f : self.Parts.Gone(eye) ? 1f : Mathf.Min(1f, self.Parts.Left(eye)) * 0.85f;
        _shut = _shut.MoveToward(new Vector2(Goal(Small.LeftEye), Goal(Small.RightEye)), real * 5f);
        _veil.Visible = _shut != Vector2.Zero;
        if (!_veil.Visible) return;
        _dark.SetShaderParameter("left", _shut.X);
        _dark.SetShaderParameter("right", _shut.Y);
        _dark.SetShaderParameter("red", self.Parts.Gone(Small.LeftEye) || self.Parts.Gone(Small.RightEye) ? 0.3f : 1f);
    }
}
