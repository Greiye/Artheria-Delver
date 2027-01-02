using System.Linq;
using Godot;
using ParkourClasses;
using ParkourMovement;
using ParkourWeapons;

// What is thrown, as the player sees it: the ring on the ground where it will land, the way there, and the thing in the hand. Also the two wheels of the D-pad:
// left held chooses what to throw, down held is the camera's (photo, video and the rest). A tap of down still starts and stops a recording.
public partial class DemoPlayer
{
    public PickWheel ItemWheel { get; private set; }
    public PickWheel SkillWheel { get; private set; }
    public PickWheel CaptureWheel { get; private set; }
    public bool DungeonTools { get; set; }              // the piton and the flare have the taps of D-pad left and down

    private Node3D _landing, _inHand;
    private MeshInstance3D _ring;
    private MeshInstance3D[] _way;
    private StandardMaterial3D _ringPaint;
    private int _handHas = -1;

    private void SetUpItems()
    {
        Classes.Items = new Throwables();
        Classes.ItemSaid += text => Flash(text);
        ClassController.BindItems();
        Hud.GetParent().AddChild(ItemWheel = new PickWheel { Name = "ItemWheel" });
        Hud.GetParent().AddChild(SkillWheel = new PickWheel { Name = "SkillWheel" });
        Classes.SlowTime = seconds => SlowMotion.Linger(seconds);
        Hud.GetParent().AddChild(CaptureWheel = new PickWheel { Name = "CaptureWheel" });
        AddChild(new CaptureMenu { Player = this });

        _ringPaint = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded, Transparency = BaseMaterial3D.TransparencyEnum.Alpha, NoDepthTest = true };
        AddChild(_landing = new Node3D { Name = "Landing", TopLevel = true, Visible = false });
        _landing.AddChild(_ring = new MeshInstance3D { Mesh = new TorusMesh { InnerRadius = 0.95f, OuterRadius = 1f, Rings = 48, RingSegments = 4 }, MaterialOverride = _ringPaint, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
        _way = new MeshInstance3D[14];
        var dot = new SphereMesh { Radius = 0.035f, Height = 0.07f, RadialSegments = 8, Rings = 4 };
        for (int i = 0; i < _way.Length; i++) _landing.AddChild(_way[i] = new MeshInstance3D { Mesh = dot, MaterialOverride = _ringPaint, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off });
    }

    private string ItemLine() => Classes.Shares && Classes.InCombat ? $", {Classes.Items.Now.Name.ToLower()} {Classes.Items.Count(Classes.Items.Index)}" : "";

    private void ReadSkillWheel()
    {
        if (Classes.ChoosingSkill)
        {
            if (!SkillWheel.IsOpen) SkillWheel.Open([.. Classes.Skills.Select(Classes.SkillText)], Classes.SkillPicked);
            SkillWheel.Point(Classes.LookStick);
            Classes.SkillPicked = SkillWheel.Index;
        }
        else if (SkillWheel.IsOpen) SkillWheel.Close();
    }

    private void ReadItems()
    {
        ReadSkillWheel();
        var items = Classes.Items;
        if (Classes.ChoosingItem)
        {
            if (!ItemWheel.IsOpen)
            {
                ItemWheel.Notes = [.. Throwables.All.Select(k => k.Does)];
                ItemWheel.Open([.. Throwables.All.Select((k, i) => $"{k.Name} {items.Count(i)}")], items.Index);
            }
            ItemWheel.Point(Classes.LookStick);
            items.Index = ItemWheel.Index;
        }
        else if (ItemWheel.IsOpen) ItemWheel.Close();

        _landing.Visible = Classes.Throwing;
        if (_handHas != (Classes.Throwing ? items.Index : -1))
        {
            _handHas = Classes.Throwing ? items.Index : -1;
            _inHand?.GetParent().QueueFree();
            _inHand = _handHas < 0 ? null : WeaponModels.InHand(Weapons.Skeleton, items.Now.Model(), "Left");
        }
        if (!Classes.Throwing) return;
        _landing.GlobalPosition = Classes.ThrowsTo + Vector3.Up * 0.04f;
        _ring.Scale = new(items.Now.Radius, 1f, items.Now.Radius);
        _ringPaint.AlbedoColor = items.Now.Color with { A = 0.85f };
        Vector3 from = Classes.ThrowsFrom, speed = Throwables.SpeedTo(from, Classes.ThrowsTo);
        float time = (Classes.ThrowsTo - from) is var to ? (to with { Y = 0f }).Length() / Mathf.Max(0.01f, (speed with { Y = 0f }).Length()) : 0f;
        for (int i = 0; i < _way.Length; i++)
        {
            float t = time * (i + 1) / (_way.Length + 1);
            _way[i].GlobalPosition = from + speed * t + Vector3.Down * (0.5f * Throwables.Fall * t * t);
        }
    }
}

// D-pad down, for the camera. Its own node, so that it also works where the player can't act
public partial class CaptureMenu : Node
{
    public DemoPlayer Player { get; init; }
    public const float HoldFor = 0.25f;
    private float _held = -1f;
    private bool _bound;
    private int _far;
    private static readonly float[] Distances = [0f, 0.5f, -0.35f];

    private CaptureTool.CaptureTool Tool => Player.Capture;
    private PickWheel Wheel => Player.CaptureWheel;

    public override void _Ready() => ProcessMode = ProcessModeEnum.Always;

    // Nothing but the weapon works while LT steers it, and the Bard plays notes with the D-pad
    private bool Busy => Player.Classes.BladeHeld || Player.Classes.Kit is BardKit { Playing: true };

    public override void _PhysicsProcess(double delta)
    {
        if (Tool == null) return;
        if (!_bound) { _bound = true; Tool.Defers = e => e is InputEventJoypadButton; }
        StringName action = CaptureTool.CaptureTool.RecordAction;
        bool pad = false;
        foreach (var e in InputMap.ActionGetEvents(action)) pad |= e is InputEventJoypadButton { } b && Input.GetConnectedJoypads().Append(0).Any(p => Input.IsJoyButtonPressed(p, b.ButtonIndex));
        if (_held < 0f)
        {
            if (pad && !_was && !Busy && !GetTree().Paused) _held = 0f;
            _was = pad;
            return;
        }
        _was = pad;
        if (pad)
        {
            if ((_held += (float)delta / (float)Mathf.Max(Engine.TimeScale, 0.01)) < HoldFor) return;
            if (!Wheel.IsOpen)
            {
                Wheel.Notes = ["Let go for nothing", "A picture without the menus", Tool.IsRecording ? "Ends and saves the video" : "A tap does this too", "The moment something went wrong, in a recording", "A zip of the marked seconds, for a bug report", "Size, frames a second, quality", "Camera further, nearer, as usual", "Everything on the screen off, or on again"];
                Wheel.Open(["Close", "Photo", Tool.IsRecording ? "Stop video" : "Record video", "Mark", "Bug bundle", "Options", "Distance", "No text"], 0);
            }
            Wheel.Point(Player.Classes.LookStick);
            return;
        }
        int pick = Wheel.IsOpen ? Wheel.Index : -1;
        _held = -1f;
        if (pick < 0) { if (!Player.DungeonTools) Tool.ToggleRecording(); return; }
        Wheel.Close();
        switch (pick)
        {
            case 1: Tool.TakePhoto(); break;
            case 2: Tool.ToggleRecording(); break;
            case 3: Tool.Mark(); break;
            case 4: Tool.ExportBugBundle(); break;
            case 5: Tool.ShowOptions(); break;
            case 6: _far = (_far + 1) % Distances.Length; Player.Camera.FollowDistanceTo(Distances[_far]); break;
            case 7: Tool.HideText(); break;
        }
    }
    private bool _was;
}
