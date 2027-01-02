using System.Collections.Generic;
using System.Linq;
using Godot;
using ParkourMovement;

namespace ParkourClasses;

// How to fight with steered fists or feet, on the screen while a class that has them is fighting: the right stick's face with the punch or kick that
// each place on it makes, the stick itself on it, LT and RT beside it, and a tick on what has been thrown. It asks the class for the names
// (ClassController.LimbStrike), so it can't say anything else than what happens.
public partial class SteerGuide : Control
{
    public ClassController Classes { get; init; }
    public System.Func<bool> UsingPad { get; init; } = () => true;
    public bool On { get; set; } = true;            // the player's choice
    public bool May { get; set; } = true;           // the host's: no other reason to keep the screen clear

    public const float Wide = 400f, High = 268f;
    private const float Face = 84f, Middle = 0.35f;
    private static readonly Vector2 Center = new(200f, 140f);
    private static readonly Color Lit = new(0.56f, 0.82f, 0.86f), Strong = new(1f, 0.62f, 0.25f), Done = new(0.55f, 0.85f, 0.5f), Under = new(0.05f, 0.07f, 0.1f, 0.6f), Line = new(1f, 1f, 1f, 0.28f);
    private readonly HashSet<string> _thrown = [];
    private ClassKit _kit;
    private Font _font;
    private float _seen;

    public IReadOnlyCollection<string> Thrown => _thrown;
    public bool Shows => On && May && Classes is { Shares: true, InCombat: true, Kit.HandsFull: false, Sword.Drawn: false } && Steers != null;

    public override void _Ready()
    {
        Size = CustomMinimumSize = new(Wide, High);
        MouseFilter = MouseFilterEnum.Ignore;
        _font = ThemeDB.FallbackFont;
        Classes.LimbStruck += what => _thrown.Add(what);
    }

    public override void _Process(double delta)
    {
        if (_kit != Classes.Kit) { _kit = Classes.Kit; _thrown.Clear(); }
        _seen = Mathf.MoveToward(_seen, Shows ? 1f : 0f, (float)delta * 6f);
        Visible = _seen > 0f;
        if (!Visible) return;
        Modulate = Colors.White with { A = _seen };
        QueueRedraw();
    }

    // The place on the stick in the middle of this eighth, from the right and on round upward
    private static Vector2 Eighth(int i) => Vector2.FromAngle(Mathf.Tau * i / 8f);
    private string Name(Vector2 spot) => spot == Vector2.Zero && Steers.Path is GlovePath ? "Jab, cross" : Classes.LimbStrike(spot);
    private bool HasThrown(string name) => name == "Jab, cross" ? _thrown.Contains("Jab") && _thrown.Contains("Cross") : _thrown.Contains(name);

    // Karate and the Monk have both: fists above, kicks below
    private SteeredWeapon Steers => Classes.Kit?.SteersBody ?? (Classes.Kit is { KicksLow: true } ? GlovePath.Kind : null);

    public override void _Draw()
    {
        if (Steers == null) return;
        bool pad = UsingPad(), quick = Classes.QuickHands, held = Classes.BladeHeld || quick, straight = Classes.LimbSpot.Length() <= Middle;
        Vector2 spot = Classes.LimbSpot;
        float power = Classes.LimbPower;
        string now = held ? Name(straight ? Vector2.Zero : spot) : "", lt = PadOverlay.Short(Key(ClassController.SteerAction, pad)), rt = PadOverlay.Short(Key(pad ? ClassController.StrikeAction : ClassController.SwingAction, pad)), rb = PadOverlay.Short(Key(PadLayout.ActionOf(PadSlot.RB), pad));
        string stick = pad ? "right stick" : "mouse";
        bool feet = Steers.Path is KickPath;
        DrawRect(new(0f, 0f, Wide, High), Under);
        string head = quick ? $"{(straight ? "Jab or cross" : now)}: {rt}. Quick, but nothing is blocked. {lt}: fists up" : !held ? $"1. Hold {lt} to raise your {(feet ? "leg" : "fists")}" : power >= 1f ? $"Power {now.ToLower()}!" : straight ? $"2. Aim with the {stick}, or press {rt} for a {(feet ? "front kick" : "jab or cross")}" : $"3. {rt}: {now.ToLower()}. Keep it down for power";
        Text(new(0f, 20f), head, Wide, 14, power >= 1f ? Strong : Colors.White);

        var names = Enumerable.Range(0, 8).Select(i => Name(Eighth(i))).ToArray();
        for (int i = 0; i < 8; i++)
        {
            bool this_ = held && !straight && names[i] == now;
            float a = -Mathf.Tau * (i + 0.5f) / 8f, b = -Mathf.Tau * (i - 0.5f) / 8f;
            if (this_) Wedge(a, b, (power >= 1f ? Strong : Lit) with { A = 0.45f });
            if (names[i] != names[(i + 1) % 8]) DrawLine(Center + Vector2.FromAngle(a) * Face * Middle, Center + Vector2.FromAngle(a) * Face, Line, 1.5f, true);
        }
        DrawArc(Center, Face, 0f, Mathf.Tau, 64, Line, 2f, true);
        if (held && straight) DrawCircle(Center, Face * Middle, (power > 0f ? Strong : Lit) with { A = 0.45f });
        DrawArc(Center, Face * Middle, 0f, Mathf.Tau, 32, Line, 1.5f, true);

        // Each name once, outside its own part of the face: in the middle of it where several eighths are the same
        for (int i = 0; i < 8; i++)
        {
            int first = i;
            if (names[(i + 7) % 8] == names[i]) continue;
            int last = i;
            while (names[(last + 1) % 8] == names[i] && last - first < 7) last++;
            Vector2 way = Vector2.FromAngle(-Mathf.Tau * (first + last) * 0.5f / 8f);
            Label(Center + way * (Face + 9f), way, names[i], held && !straight && names[i] == now);
        }
        string middle = Name(Vector2.Zero);
        foreach (var (word, line) in middle.Split(' ').Select((w, l) => (w, l))) Text(Center + new Vector2(-40f, -2f + 13f * line), word, 80f, 11, HasThrown(middle) ? Done : Colors.White);
        if (held) { DrawCircle(Center + spot * new Vector2(1f, -1f) * Face, 7f, Colors.Black with { A = 0.6f }); DrawCircle(Center + spot * new Vector2(1f, -1f) * Face, 5f, Colors.White); }

        Key_(new(30f, 46f), lt, "Hold: aim", held && !quick, 0f);
        Key_(new(Wide - 30f, 46f), rt, "Strike", Classes.LimbsBusy, power);
        Text(new(0f, High - 7f), $"{rb} + left stick: sidestep, held: roll.  {rb} standing still: duck, held: jump", Wide, 11, Colors.White with { A = 0.75f });

        void Label(Vector2 from, Vector2 way, string name, bool lit)
        {
            var ink = lit ? power >= 1f ? Strong : Lit : HasThrown(name) ? Done : Colors.White;
            string[] words = name.Length > 12 ? [name[..name.LastIndexOf(' ')], name[(name.LastIndexOf(' ') + 1)..]] : [name];
            bool level = Mathf.Abs(way.X) < 0.3f;
            if (level) words = [name];
            float x = level ? from.X - 70f : way.X > 0f ? from.X : from.X - 140f, y = from.Y + (level ? way.Y < 0f ? -1f : 11f : 4f - 6.5f * (words.Length - 1));
            foreach (string word in words) { Text(new(x, y), word, 140f, 12, ink, level ? HorizontalAlignment.Center : way.X > 0f ? HorizontalAlignment.Left : HorizontalAlignment.Right); y += 13f; }
        }
        // A button, and how near it is to a strong blow
        void Key_(Vector2 middle_, string key, string what, bool down, float full)
        {
            DrawCircle(middle_, 17f, down ? Lit with { A = 0.55f } : Colors.Black with { A = 0.45f });
            DrawArc(middle_, 17f, 0f, Mathf.Tau, 40, Line, 2.5f, true);
            if (full > 0f) DrawArc(middle_, 17f, -Mathf.Pi * 0.5f, -Mathf.Pi * 0.5f + Mathf.Tau * full, 40, Strong, 4f, true);
            Text(middle_ + new Vector2(-30f, 5f), key, 60f, key.Length < 4 ? 14 : 11, Colors.White);
            Text(middle_ + new Vector2(-29f, 30f), what, 60f, 11, Colors.White with { A = 0.8f });
        }
    }

    private static string Key(string action, bool pad) => MoveList.ButtonFor(action, pad);

    private void Wedge(float a, float b, Color color)
    {
        var points = new Vector2[18];
        for (int i = 0; i < 9; i++)
        {
            Vector2 way = Vector2.FromAngle(Mathf.Lerp(a, b, i / 8f));
            (points[i], points[17 - i]) = (Center + way * Face, Center + way * Face * Middle);
        }
        DrawColoredPolygon(points, color);
    }

    private void Text(Vector2 at, string text, float wide, int size, Color ink, HorizontalAlignment align = HorizontalAlignment.Center)
    {
        DrawStringOutline(_font, at, text, align, wide, size, 4, Colors.Black with { A = ink.A });
        DrawString(_font, at, text, align, wide, size, ink);
    }
}
