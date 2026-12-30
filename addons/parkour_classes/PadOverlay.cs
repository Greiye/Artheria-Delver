using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using ParkourMovement;

namespace ParkourClasses;

// The gamepad drawn on the screen, with what each of its buttons does at this moment written beside it. What is pressed lights up.
// The class's buttons are asked of the PadPanel, so the two never disagree; the sticks, the D-pad and the rest of the host.
public partial class PadOverlay : Control
{
    public PadPanel Panel { get; init; }
    public Func<IEnumerable<(string Action, string Text)>> HostNow { get; set; } = () => [];     // actions beyond the class's slots, "" for nothing just now
    public Func<(string Action, string Text)?> Instead { get; set; } = () => null;               // takes its button over from whatever else is there

    public const float Wide = 570f, High = 190f;
    private const float Shown = 0.45f, RowHigh = 19f, Badge = 38f, Gap = 5f;
    private const int Size_ = 12;                   // of the words
    private static readonly Color Lit = new(0.56f, 0.82f, 0.86f), Faint = new(1f, 1f, 1f, 0.3f), Under = new(0.05f, 0.07f, 0.1f, 0.6f);
    private static readonly PadSlot[] Slots = Enum.GetValues<PadSlot>();
    private static readonly JoyAxis[] Triggers = [JoyAxis.TriggerLeft, JoyAxis.TriggerRight];
    private static Texture2D _art;

    private Dictionary<PadPart, string> _texts = new(), _before = new();
    private readonly Dictionary<PadPart, string> _actions = new();              // whose words they are, for its key
    private readonly Dictionary<PadPart, float> _down = new(), _wasDown = new();      // 0 to 1
    private readonly Dictionary<string, PadPart> _parts = new();
    private int _version = -1;
    private int[] _pads = [];
    private ClassKit _kit;
    private bool _fighting;
    private PadLayer _sheet;
    private Vector2 _left, _right, _wasLeft, _wasRight;
    private bool _keys, _changed;
    private float _stale;
    private Font _font;

    public PadOverlay() => Visible = false;

    public string TextOf(PadPart part) => _texts.GetValueOrDefault(part, "");

    public override void _Ready()
    {
        CustomMinimumSize = Size = new Vector2(Wide, High);
        MouseFilter = MouseFilterEnum.Ignore;
        _font = ThemeDB.FallbackFont;
        if (_art == null)
        {
            using var image = new Image();
            if (image.LoadSvgFromString(PadSheet.Art("#aab4c0", "#1b222b", "#2c3642"), 2f) == Error.Ok) _art = ImageTexture.CreateFromImage(image);
        }
        SetProcess(Visible);        // it can have been shown before it was ready
    }

    // Hidden it costs nothing
    public void SetDisplayed(bool displayed)
    {
        if (Visible == displayed) return;
        Visible = displayed;
        SetProcess(displayed);
        _changed = true;
        if (displayed) Read();
    }

    public override void _Process(double delta)
    {
        if ((_stale += (float)delta) >= 0.15f) Read();       // as quick as anyone reads
        ReadPad();
        if (!_changed) return;
        _changed = false;
        QueueRedraw();
    }

    public void Read()
    {
        _stale = 0f;
        (_texts, _before) = (_before, _texts);
        _texts.Clear();
        _actions.Clear();
        if (_version != ButtonMap.Version) { _parts.Clear(); _version = ButtonMap.Version; }
        bool keys = !Panel.UsingPad;
        _changed |= keys != _keys;
        _keys = keys;
        _pads = Input.GetConnectedJoypads().ToArray();
        foreach (var slot in Slots) Put(PartOf(slot), Panel.ActionFor(slot), Panel.TextFor(slot));
        var kit = Panel.Classes.KitListens ? Panel.Classes.Kit : null;
        // What the class's own sheet says of the parts that aren't slots, such as the Bard's D-pad
        bool fighting = Panel.Classes.Fighting;
        if (kit != _kit || fighting != _fighting) (_kit, _fighting, _sheet) = (kit, fighting, fighting ? null : kit?.Sheet is { Length: > 0 } sheet ? sheet[0] : null);
        if (_sheet != null && !_keys)
            foreach (var (part, text) in _sheet.Lines) if (TextOf(part) == "" && part != PadSheet.Nowhere) _texts[part] = text;
        int told = 0;
        if (kit != null) foreach (var part in _texts.Keys) told |= 1 << (int)part;
        foreach (var (action, text) in HostNow())
            if (PartOf(action) is { } part && (told & 1 << (int)part) == 0) Put(part, action, text);
        if (Instead() is { } now && PartOf(now.Action) is { } taken) (_texts[taken], _actions[taken]) = (now.Text, now.Action);
        _changed |= _texts.Count != _before.Count || _texts.Any(t => _before.GetValueOrDefault(t.Key) != t.Value);
    }

    // Where the slot's words go. An action that is on the keyboard alone, as holding to sprint is, tells of the slot's own button
    public PadPart? PartOf(PadSlot slot) => PartOf(Panel.ActionFor(slot)) ?? PartOf(PadLayout.ActionOf(slot));

    // Asking the InputMap makes garbage, so once for each until a button changes
    private PadPart? PartOf(string action)
    {
        if (_parts.TryGetValue(action, out var known)) return known;
        if (PadSheet.PartOf(action) is not { } part) return null;
        return _parts[action] = part;
    }

    private void Put(PadPart? part, string action, string text)
    {
        if (part is not { } at || string.IsNullOrEmpty(text) || (_keys && at is not (PadPart.LeftStick or PadPart.RightStick) && Key(action) == "-")) return;
        string was = TextOf(at);
        if (was == "") { (_texts[at], _actions[at]) = (text, action); return; }
        // Two on one button of the pad are often two keys
        if (_keys) text = $"{text.Replace(" (hold)", "")} ({Key(action)})";
        if (!was.Split(", ").Contains(text)) _texts[at] = $"{was}, {text}";
    }

    private static string Key(string action) => MoveList.ButtonFor(action, false) is { Length: > 0 } name && name != "(not bound)" ? Short(name.Split(" or ")[0]) : "-";
    public static string Short(string key) => key.Replace("Left mouse", "LMB").Replace("Right mouse", "RMB").Replace("Middle mouse", "MMB");

    private string NameOf(PadPart part) => !_keys ? PadSheet.Name(part).Replace("D-pad ", "D").Replace(" stick", "S")
        : part == PadPart.LeftStick ? Key("forward") + Key("left") + Key("backward") + Key("right") : part == PadPart.RightStick ? "Mouse" : _actions.TryGetValue(part, out string action) ? Key(action) : "-";

    private void ReadPad()
    {
        _down.Clear();
        (_left, _right) = (Vector2.Zero, Vector2.Zero);
        foreach (int pad in _pads)
        {
            for (var button = JoyButton.A; button <= JoyButton.DpadRight; button++)
                if (Input.IsJoyButtonPressed(pad, button) && PadSheet.PartOf(button) is { } part) _down[part] = 1f;
            foreach (var axis in Triggers)
                if (Input.GetJoyAxis(pad, axis) is > 0.05f and var pulled) _down[PadSheet.PartOf(axis).Value] = Mathf.Snapped(Mathf.Min(pulled, 1f), 0.1f);
            Vector2 left = new(Input.GetJoyAxis(pad, JoyAxis.LeftX), Input.GetJoyAxis(pad, JoyAxis.LeftY)), right = new(Input.GetJoyAxis(pad, JoyAxis.RightX), Input.GetJoyAxis(pad, JoyAxis.RightY));
            if (left.Length() > Mathf.Max(0.15f, _left.Length())) _left = left.LimitLength();
            if (right.Length() > Mathf.Max(0.15f, _right.Length())) _right = right.LimitLength();
        }
        if (_left != Vector2.Zero) _down[PadPart.LeftStick] = 1f;
        if (_right != Vector2.Zero) _down[PadPart.RightStick] = 1f;
        if (_keys) foreach (var (part, action) in _actions) if (Input.IsActionPressed(ButtonMap.Id(action))) _down[part] = 1f;

        bool same = _down.Count == _wasDown.Count && _left.IsEqualApprox(_wasLeft) && _right.IsEqualApprox(_wasRight);
        if (same) foreach (var (part, down) in _down) same &= _wasDown.TryGetValue(part, out float was) && was == down;
        if (same) return;
        _changed = true;
        (_wasLeft, _wasRight) = (_left, _right);
        _wasDown.Clear();
        foreach (var (part, down) in _down) _wasDown[part] = down;
    }

    public override void _Draw()
    {
        for (int i = 0; i < PadSheet.LeftSide.Length; i++) Row(PadSheet.LeftSide[i], i, false);
        for (int i = 0; i < PadSheet.RightSide.Length; i++) Row(PadSheet.RightSide[i], i, true);

        Vector2 o = new((Wide - PadSheet.ArtSize.X * Shown) * 0.5f, (High - PadSheet.ArtSize.Y * Shown) * 0.5f);
        if (_art != null) DrawTextureRect(_art, new Rect2(o, PadSheet.ArtSize * Shown), false, Colors.White with { A = 0.85f });
        foreach (var (part, spot) in PadSheet.Spots)
        {
            Vector2 at = o + spot * Shown;
            float down = _down.GetValueOrDefault(part);
            if (part is PadPart.L3 or PadPart.R3)
            {
                Vector2 tilt = part == PadPart.L3 ? _left : _right;
                DrawCircle(at + tilt * 7f, 7f, down > 0f ? Colors.White : tilt != Vector2.Zero ? Lit : Faint);
                continue;
            }
            bool face = part is PadPart.FaceTop or PadPart.FaceRight or PadPart.FaceBottom or PadPart.FaceLeft;
            if (down > 0f && face) DrawArc(at, 9f, 0f, Mathf.Tau, 32, Colors.White, 2.5f, true);
            else if (down > 0f) DrawRect(new Rect2(at - new Vector2(13f, 5f), new Vector2(26f * down, 10f)), Lit);
            if (part is PadPart.Back or PadPart.Start) continue;        // too small to write in
            int size = face ? 11 : 8;
            DrawString(_font, at + new Vector2(-30f, size * 0.36f), PadSheet.Name(part), HorizontalAlignment.Center, 60f, size, face || down > 0f ? Colors.Black : Colors.White);
        }
        Vector2 cross = o + new Vector2(158f, 186f) * Shown;        // the middle of the D-pad
        for (var part = PadPart.Up; part <= PadPart.Down; part++)
        {
            Vector2 way = part switch { PadPart.Up => Vector2.Up, PadPart.Down => Vector2.Down, PadPart.Left => Vector2.Left, _ => Vector2.Right };
            if (_down.ContainsKey(part)) DrawCircle(cross + way * 8f, 4f, Lit);
        }
    }

    // The badges are on the pad's side of the words. A button with nothing to do just now is left out
    private void Row(PadPart part, int row, bool right)
    {
        string text = TextOf(part);
        bool down = _down.ContainsKey(part);
        if (text == "") return;
        string name = NameOf(part);
        Color color = PadSheet.ColorOf(name);
        float side = (Wide - PadSheet.ArtSize.X * Shown) * 0.5f - Gap, y = 10f + row * RowHigh, room = side - Badge - Gap;
        var box = new Rect2(right ? Wide - side : side - Badge, y, Badge, 16f);
        DrawRect(box, down ? color : Under);
        DrawRect(box, color, false, 1.5f);
        int size = Size_;
        while (size > 7 && _font.GetStringSize(name, HorizontalAlignment.Left, -1f, size).X > Badge - 4f) size--;
        DrawString(_font, box.Position + new Vector2(0f, 8f + size * 0.36f), name, HorizontalAlignment.Center, Badge, size, down ? Colors.Black : Colors.White);
        Vector2 at = new(right ? box.End.X + Gap : 0f, y + 12.5f);
        var align = right ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        // Outlined, as there is nothing behind it but the game
        DrawStringOutline(_font, at, Fitted(text, room), align, room, Size_, 4, Colors.Black);
        DrawString(_font, at, Fitted(text, room), align, room, Size_, down ? Lit : Colors.White);
    }

    // The first sentence, and no more of it than there is room for
    private readonly Dictionary<string, string> _fitted = new();
    private string Fitted(string text, float room)
    {
        if (_fitted.TryGetValue(text, out string fits)) return fits;
        if (_fitted.Count > 400) _fitted.Clear();       // some have numbers in them
        fits = text.Split(". ")[0].Split("; ")[0];
        bool Fits(string t) => _font.GetStringSize(t, HorizontalAlignment.Left, -1f, Size_).X <= room;
        if (!Fits(fits))
        {
            while (fits.Length > 1 && !Fits(fits + "…")) fits = fits[..^1];
            fits = fits.TrimEnd(' ', ',') + "…";
        }
        return _fitted[text] = fits;
    }
}
