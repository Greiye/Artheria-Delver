using System.Collections.Generic;
using System.Linq;
using FieldBook;
using Godot;
using ParkourMovement;

// The player's own book: map, journal, tasks, codex, pack and skills. They take it in both hands and the game waits. This is what ties the
// book to the demo; the book itself is in addons/field_book.
public partial class FieldBookMenu : Node
{
    public DemoPlayer Player { get; init; }
    public Reader Reader { get; private set; }
    public CodexWatch Seen { get; private set; }

    private readonly List<CanvasLayer> _layers = [];
    private readonly List<Node3D> _held = [];
    private CameraView _view;
    private bool _lively, _bodied;

    public static FieldBookMenu Of(DemoPlayer player)
    {
        var map = player.GetParent();
        if (map.GetNodeOrNull<FieldBookMenu>("FieldBook") is { } old) return old;
        var made = new FieldBookMenu { Name = "FieldBook", Player = player };
        map.AddChild(made);
        return made;
    }

    public static bool Open(DemoPlayer player, string tab = null) => Of(player).Open(tab);

    public override void _Ready()
    {
        PauseMenu.UsePad();
        ProcessMode = ProcessModeEnum.Always;
        ProcessPriority = 1001;     // after the book is where it is this frame
        AddChild(Seen = new CodexWatch { Name = "Codex", Player = Player, ProcessMode = ProcessModeEnum.Pausable });
        Reader = new Reader
        {
            Name = "Reader", BackActions = ["ui_cancel", "pause"], Skip = [Player.GetRid()], ButtonName = NameOf,
            Eye = () => Player.Camera.Camera.GlobalPosition, Ahead = () => Vector3.Up.Cross(Player.Camera.Camera.GlobalBasis.X),
        };
        Reader.Add(new PackPage { Player = Player });
        Reader.Add(new JournalPage { Player = Player });
        Reader.Add(new SkillsPage { Player = Player });
        Reader.Add(new MapPage { Player = Player });
        Reader.Add(new TasksPage { Player = Player });
        Reader.Add(new CodexPage { Seen = Seen });
        var options = new OptionsPage { Player = Player };
        Reader.Add(options);
        Reader.Closed += options.Shut;
        Reader.Opened += TakeUp;
        Reader.Leaving += () => { Live(true); Player.Camera.View = _view; };
        Reader.Closed += PutAway;
        Reader.Sound += Hear;
        AddChild(Reader);
    }

    public bool Open(string tab)
    {
        if (Reader.IsOpen || GetTree().Paused) return false;
        int at = tab == null ? Reader.At : Reader.Leaves.ToList().FindIndex(l => l.Tab == tab);
        Reader.Open(Mathf.Max(0, at));
        return true;
    }

    private void TakeUp()
    {
        _view = Player.Camera.View;
        Player.Camera.View = CameraView.FirstPerson;
        _bodied = Player.Visual.Visible;
        Live(true);
        _layers.Clear();
        foreach (var node in GetTree().Root.FindChildren("*", "CanvasLayer", true, false))
            if (node is CanvasLayer { Visible: true } layer) { _layers.Add(layer); layer.Visible = false; }
        // Whatever is in the hands goes out of sight for as long
        _held.Clear();
        foreach (var child in Player.Weapons.Skeleton.GetChildren())
            if (child is BoneAttachment3D { Visible: true } on && on.BoneName.ToString().EndsWith("Hand") && !on.Name.ToString().Contains("armor")) { _held.Add(on); on.Visible = false; }
    }

    private void PutAway()
    {
        Live(false);
        Player.Visual.Visible = _bodied;
        Player.Weapons.Ik.Left = Player.Weapons.Ik.Right = default;
        foreach (var layer in _layers) if (IsInstanceValid(layer)) layer.Visible = true;
        foreach (var held in _held) if (IsInstanceValid(held)) held.Visible = true;
    }

    // With the game stopped only the view and the arms move, and those only until the book is still
    private void Live(bool on)
    {
        _lively = on;
        Player.Camera.ProcessMode = Player.Weapons.Skeleton.ProcessMode = on ? ProcessModeEnum.Always : ProcessModeEnum.Inherit;
    }

    public override void _Process(double delta)
    {
        if (!Reader.IsOpen) return;
        // The view goes through the player's neck on its way in and out
        Player.Visual.Visible = _bodied && Player.Camera.Inside is (< 0.3f or > 0.999f);
        if (_lively && Reader.Settled) { Live(false); return; }
        if (!_lively) { if (Reader.Settled) return; }
        var book = Reader.Book.GlobalTransform;
        var lean = book.Basis.Orthonormalized();
        // Held nearer than an arm can bend, at a wall, there are no hands in the picture
        float weight = Reader.Near > 0.95f ? Mathf.SmoothStep(0.1f, 0.6f, Reader.Lifted) : 0f;
        foreach (int s in new[] { -1, 1 })
        {
            Vector3 wrist = book * new Vector3(s * (Book.Wide * 0.5f + 0.05f), -Book.High * 0.5f + 0.02f, -0.07f);
            var hand = new HandIK.Hand { Target = wrist, Weight = weight, Reach = 0.3f, Joint = Vector3.Down * 0.4f + lean.X * s, Aim = (lean.Y * 0.8f - lean.X * s * 0.5f - lean.Z * 0.35f).Normalized(), Up = (lean.X * s + lean.Z * 0.7f).Normalized(), AimWeight = weight };
            if (s < 0) Player.Weapons.Ik.Left = hand; else Player.Weapons.Ik.Right = hand;
        }
    }

    private void Hear(string what)
    {
        if (what == "page") Player.HitSounds.Play("card_hand", Player.GlobalPosition + Vector3.Up, -8f, 1.1f);
        else MenuSounds.Play(this, what);
    }

    private string NameOf(string what)
    {
        string P(JoyButton button) => PadButtons.Name(button);
        bool pad = Reader.Pad;
        return what switch
        {
            "accept" => pad ? P(JoyButton.A) : "Enter",
            "back" => pad ? P(JoyButton.B) : "Esc",
            "tabs" => pad ? $"{P(JoyButton.LeftShoulder)} {P(JoyButton.RightShoulder)}" : "Page up / down",
            "undo" => pad ? P(JoyButton.X) : "Z",
            "draw" => pad ? "RT" : "Left button",
            "rub" => pad ? "LT" : "Right button",
            "pages" => pad ? "D-pad" : "A / D",
            "adjust" => pad ? "D-pad left, right" : "Left / Right",
            _ => what,
        };
    }
}
