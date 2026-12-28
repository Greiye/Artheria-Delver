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

    public const float Wide = 640f, High = 268f;
    private const float Shown = 0.6f, RowHigh = 25f, Side = 186f;
    private static readonly Color Back = new(0.05f, 0.07f, 0.1f, 0.72f), Lit = new(0.56f, 0.82f, 0.86f), Faint = new(1f, 1f, 1f, 0.3f);
    private static readonly PadSlot[] Slots = Enum.GetValues<PadSlot>();
    private static Texture2D _art;

    private readonly Dictionary<PadPart, string> _texts = new();
    private readonly Dictionary<PadPart, float> _down = new();      // 0 to 1
    private Vector2 _left, _right;
    private float _stale;
    private Font _font;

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
        Visible = false;
        SetProcess(false);
    }

    // Hidden it costs nothing
    public void SetDisplayed(bool displayed)
    {
        if (Visible == displayed) return;
        Visible = displayed;
        SetProcess(displayed);
        if (displayed) Read();
    }

    public override void _Process(double delta)
    {
        if ((_stale += (float)delta) >= 0.1f) Read();       // as quick as anyone reads
        ReadPad();
        QueueRedraw();
    }

    public void Read()
    {
        _stale = 0f;
        _texts.Clear();
        var kit = Panel.Classes.KitListens ? Panel.Classes.Kit : null;
        foreach (var slot in Slots) Put(PartOf(slot), Panel.TextFor(slot));
        // What the class's own sheet says of the parts that aren't slots, such as the Bard's D-pad
        if (kit is { Sheet: { Length: > 0 } sheet })
            foreach (var part in sheet[0].Lines.GroupBy(l => l.Part))
                if (TextOf(part.Key) == "") _texts[part.Key] = part.First().Text;
        var told = kit == null ? [] : _texts.Where(t => t.Value != "").Select(t => t.Key).ToHashSet();
        foreach (var (action, text) in HostNow())
            if (PadSheet.PartOf(action) is { } part && !told.Contains(part)) Put(part, text);
        if (Instead() is { } now && PadSheet.PartOf(now.Action) is { } taken) _texts[taken] = now.Text;
    }

    // Where the slot's words go. An action that is on the keyboard alone, as holding to sprint is, tells of the slot's own button
    public PadPart? PartOf(PadSlot slot) => PadSheet.PartOf(Panel.ActionFor(slot)) ?? PadSheet.PartOf(PadLayout.ActionOf(slot));

    private void Put(PadPart? part, string text)
    {
        if (part is not { } at || string.IsNullOrEmpty(text)) return;
        string was = TextOf(at);
        if (!was.Split(", ").Contains(text)) _texts[at] = was == "" ? text : $"{was}, {text}";
    }

    private void ReadPad()
    {
        _down.Clear();
        (_left, _right) = (Vector2.Zero, Vector2.Zero);
        foreach (int pad in Input.GetConnectedJoypads())
        {
            for (var button = JoyButton.A; button <= JoyButton.DpadRight; button++)
                if (PadSheet.PartOf(button) is { } part && Input.IsJoyButtonPressed(pad, button)) _down[part] = 1f;
            foreach (var axis in new[] { JoyAxis.TriggerLeft, JoyAxis.TriggerRight })
                if (Input.GetJoyAxis(pad, axis) is > 0.05f and var pulled) _down[PadSheet.PartOf(axis).Value] = Mathf.Min(pulled, 1f);
            Vector2 left = new(Input.GetJoyAxis(pad, JoyAxis.LeftX), Input.GetJoyAxis(pad, JoyAxis.LeftY)), right = new(Input.GetJoyAxis(pad, JoyAxis.RightX), Input.GetJoyAxis(pad, JoyAxis.RightY));
            if (left.Length() > _left.Length()) _left = left.LimitLength();
            if (right.Length() > _right.Length()) _right = right.LimitLength();
        }
        if (_left.Length() > 0.2f) _down[PadPart.LeftStick] = 1f;
        if (_right.Length() > 0.2f) _down[PadPart.RightStick] = 1f;
    }

    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), Back);
        for (int i = 0; i < PadSheet.LeftSide.Length; i++) Row(PadSheet.LeftSide[i], i, false);
        for (int i = 0; i < PadSheet.RightSide.Length; i++) Row(PadSheet.RightSide[i], i, true);

        Vector2 o = new((Wide - PadSheet.ArtSize.X * Shown) * 0.5f, 34f);
        if (_art != null) DrawTextureRect(_art, new Rect2(o, PadSheet.ArtSize * Shown), false);
        foreach (var (part, spot) in PadSheet.Spots)
        {
            bool face = part is PadPart.FaceTop or PadPart.FaceRight or PadPart.FaceBottom or PadPart.FaceLeft, stick = part is PadPart.L3 or PadPart.R3;
            Vector2 at = o + spot * Shown;
            if (stick)
            {
                Vector2 tilt = part == PadPart.L3 ? _left : _right;
                bool clicked = _down.ContainsKey(part);
                DrawCircle(at + tilt * 9f, 10f, clicked ? Colors.White : tilt.Length() > 0.2f ? Lit : Faint);
                continue;
            }
            float down = _down.GetValueOrDefault(part);
            if (down > 0f && face) DrawArc(at, 12f, 0f, Mathf.Tau, 32, Colors.White, 3f, true);
            else if (down > 0f) DrawRect(new Rect2(at - new Vector2(17f, 7f), new Vector2(34f * down, 14f)), Lit);
            int size = face ? 13 : part is PadPart.Back or PadPart.Start ? 7 : 10;
            DrawString(_font, at + new Vector2(-30f, size * 0.36f), PadSheet.Name(part), HorizontalAlignment.Center, 60f, size, face || down > 0f ? Colors.Black : Colors.White);
        }
        Vector2 cross = o + new Vector2(158f, 186f) * Shown;        // the middle of the D-pad
        foreach (var (part, way) in new[] { (PadPart.Up, Vector2.Up), (PadPart.Down, Vector2.Down), (PadPart.Left, Vector2.Left), (PadPart.Right, Vector2.Right) })
            DrawCircle(cross + way * 11f, 4f, _down.ContainsKey(part) ? Lit : TextOf(part) != "" ? Colors.White with { A = 0.6f } : Faint with { A = 0.15f });
        DrawString(_font, new Vector2(0f, High - 12f), Input.GetConnectedJoypads().Count == 0 ? "No gamepad connected" : Panel.Classes.Kit == null ? "No class" : $"{Panel.Classes.Kit.Title}{(Panel.Classes.InCombat ? "" : ", weapons away")}", HorizontalAlignment.Center, Wide, 12, Lit);
    }

    // The badges are on the pad's side of the words
    private void Row(PadPart part, int row, bool right)
    {
        string name = PadSheet.Name(part).Replace("D-pad ", "D").Replace(" stick", "S"), text = TextOf(part);
        bool down = _down.ContainsKey(part), off = text == "";
        Color color = PadSheet.ColorOf(name);
        if (off) color.A = 0.3f;
        const float badge = 36f;
        float y = 12f + row * RowHigh;
        var box = new Rect2(right ? Wide - 8f - Side : 8f + Side - badge, y, badge, 20f);
        DrawRect(box, down ? color : color with { A = color.A * 0.25f });
        DrawRect(box, color, false, 1.5f);
        DrawString(_font, box.Position + new Vector2(0f, 15f), name, HorizontalAlignment.Center, badge, 12, down ? Colors.Black : off ? Faint : Colors.White);
        float room = Side - badge - 6f;
        if (!off) DrawString(_font, new Vector2(right ? box.End.X + 6f : 8f, y + 15f), Fitted(text, room), right ? HorizontalAlignment.Left : HorizontalAlignment.Right, room, 13, Colors.White);
    }

    // The first sentence, and no more of it than there is room for
    private readonly Dictionary<string, string> _fitted = new();
    private string Fitted(string text, float room)
    {
        if (_fitted.TryGetValue(text, out string fits)) return fits;
        if (_fitted.Count > 400) _fitted.Clear();       // some have numbers in them
        fits = text.Split(". ")[0].Split("; ")[0];
        bool Fits(string t) => _font.GetStringSize(t, HorizontalAlignment.Left, -1f, 13).X <= room;
        if (!Fits(fits))
        {
            while (fits.Length > 1 && !Fits(fits + "…")) fits = fits[..^1];
            fits = fits.TrimEnd(' ', ',') + "…";
        }
        return _fitted[text] = fits;
    }
}
