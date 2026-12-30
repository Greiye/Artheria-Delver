using System;
using System.Collections.Generic;
using Godot;

namespace ParkourClasses;

// How one region of the drawing is doing. Health from 0 to 1, bleed 0 to 2, and Said is what to write beside it, "" when nothing is wrong
public readonly record struct RegionState(float Health, int Bleed, bool Broken, bool JustHit, string Said);

// A region of the drawing: a path from BodyArt, or any other on its page, and how to tell its state. A region with Of null has the
// colour of the one before it and no words of its own, as hands and feet do until they have wounds of their own.
public sealed record BodyRegion(string Name, string Path, Vector2 At, bool Right, Func<Combatant, RegionState> Of, bool OnlyHurt = false);

// A person on the screen, each part in the colour of its health, with what is wrong written beside it and what it costs them below.
// More parts, such as eyes or organs, are more lines in Regions, later ones drawn on top.
public partial class BodyOverlay : Control
{
    public Combatant Of { get; set; }

    public static readonly List<BodyRegion> Regions =
    [
        Part(BodyZone.Torso, BodyArt.Torso, new(362f, 480f), true),
        Part(BodyZone.Head, BodyArt.Head, new(362f, 200f), true),
        Part(BodyZone.LeftArm, BodyArt.LeftArm, new(190f, 500f), false), Same("left hand", BodyArt.LeftHand),
        Part(BodyZone.RightArm, BodyArt.RightArm, new(534f, 500f), true), Same("right hand", BodyArt.RightHand),
        Part(BodyZone.LeftLeg, BodyArt.LeftLeg, new(280f, 900f), false), Same("left foot", BodyArt.LeftFoot),
        Part(BodyZone.RightLeg, BodyArt.RightLeg, new(444f, 900f), true), Same("right foot", BodyArt.RightFoot),
        .. Inside(), .. Ends(),
    ];

    // The page has their left on its left: metres of a 1.8 m body to there
    private static Vector2 Page(Vector3 at) => new(362f + at.X * 640f, 1285f - at.Y * 667f);
    private static string Oval(Vector2 at, float wide, float high) => FormattableString.Invariant($"M{at.X - wide:0} {at.Y:0}a{wide:0} {high:0} 0 1 0 {wide * 2f:0} 0a{wide:0} {high:0} 0 1 0 {-wide * 2f:0} 0Z");

    // What is under the skin and the small targets show only while something is wrong with them
    private static IEnumerable<BodyRegion> Inside()
    {
        var zones = BodyPlan.Person.Zones;
        for (int n = 0; n < zones.Length; n++)
        {
            int i = n;
            var at = Page(zones[i].Middle);
            yield return new(zones[i].Name, Oval(at, zones[i].Half.X * 640f, zones[i].Half.Y * 667f), at, zones[i].Middle.X >= 0f, who =>
            {
                if (!who.HasOrgans || who.Organs.State(i) is not (> 0 and var state)) return new(1f, 0, false, false, "");
                bool bleeds = who.Organs.BleedsInside(i);
                return new(state == 2 ? 0f : 0.5f, bleeds ? 2 : 0, false, who.Organs.JustHit(i), (state == 2 ? "ruptured" : "damaged") + (bleeds ? ", bleeding" : ""));
            }, true);
        }
    }

    private static IEnumerable<BodyRegion> Ends()
    {
        foreach (var (part, path, at) in new (Small, string, Vector2)[]
        {
            (Small.LeftHand, BodyArt.LeftHand, new(130f, 700f)), (Small.RightHand, BodyArt.RightHand, new(594f, 700f)), (Small.LeftFoot, BodyArt.LeftFoot, new(290f, 1340f)), (Small.RightFoot, BodyArt.RightFoot, new(434f, 1340f)),
            (Small.LeftEye, null, new(338f, 175f)), (Small.RightEye, null, new(386f, 175f)), (Small.Jaw, null, new(362f, 235f)),
        })
            yield return new(SmallTargets.Name(part), path ?? (part == Small.Jaw ? Oval(at, 34f, 18f) : Oval(at, 15f, 11f)), at, at.X >= 362f, who => !who.HasSmall || !who.Parts.Out(part) ? new(1f, 0, false, false, "")
                : new(who.Parts.Gone(part) ? 0f : 0.5f, 0, false, who.Parts.JustHit(part), SmallTargets.Word(part, who.Parts.Gone(part))), true);
    }

    // With organs and the rest: the breath left and what the eyes and jaw cost
    public static string Costs(Combatant who)
    {
        string all = Costs(who.Wounds);
        void Add(string bit) => all += all == "" ? char.ToUpper(bit[0]) + bit[1..] : ", " + bit;
        if (!Wounds.Enabled) return "";
        if (who.HasOrgans && who.Organs.StaminaCap < 0.995f) Add($"stamina {who.Organs.StaminaCap * 100f:0}% at most");
        if (who.HasOrgans && who.Organs.Pace < 0.995f) Add($"slowed {(1f - who.Organs.Pace) * 100f:0}% by the gut");
        if (who.Silenced) Add("can't speak");
        if (who.HasOrgans && who.Organs.Bleeding) Add("bleeding inside");
        return all;
    }

    public const float Wide = 290f, High = 216f;
    private const float Tall = 176f, Scale_ = Tall / BodyArt.High, Sharp = 2f;
    private static readonly Color Well = new(0.45f, 0.75f, 0.4f), Hurt = new(0.95f, 0.8f, 0.3f), Bad = new(0.95f, 0.5f, 0.25f), Gone = new(0.8f, 0.15f, 0.12f), Blood = new(1f, 0.2f, 0.2f);
    private static readonly Dictionary<string, Texture2D> _art = new();
    private Font _font;

    private static BodyRegion Same(string name, string path) => new(name, path, default, false, null);
    private static BodyRegion Part(BodyZone zone, string path, Vector2 at, bool right) => new(Wounds.Name(zone), path, at, right, who => Read(who, zone));

    private static RegionState Read(Combatant who, BodyZone zone)
    {
        if (!Wounds.Enabled) return new(who.Health / who.MaxHealth, 0, false, false, "");      // one health for all of it
        var w = who.Wounds;
        float health = w.Health(zone);
        int bleed = w.Bleed(zone);
        bool broken = w.Broken(zone);
        string said = broken ? "broken" : w.Crippled(zone) ? "crippled" : health < 0.995f ? $"{Mathf.Max(1f, health * 100f):0}%" : "";
        if (bleed > 0) said += $"{(said == "" ? "" : ", ")}{(bleed == 2 ? "heavy bleed" : "light bleed")}";
        return new(health, bleed, broken, w.JustHit(zone), said);
    }

    // What the wounds do to them, as the game reckons it: "Speed -30%, blows -20%". "" when nothing
    public static string Costs(Wounds w)
    {
        if (!Wounds.Enabled) return "";
        var bits = new List<string>();
        if (w.Pace < 0.995f) bits.Add($"Speed -{(1f - w.Pace) * 100f:0}%");
        if (w.LegsHurt > 0) bits.Add("no sprint");
        if (w.Force < 0.995f) bits.Add($"blows -{(1f - w.Force) * 100f:0}%");
        if (w.Unsteady > 1.005f) bits.Add($"spread x{w.Unsteady:0.0}");
        if (w.Dazed) bits.Add("dazed");
        string all = string.Join(", ", bits);
        return all == "" ? "" : char.ToUpper(all[0]) + all[1..];
    }

    public BodyOverlay() => Visible = false;

    // The words beside the body, for the host and for tests
    public IEnumerable<(string Name, string Said)> Told()
    {
        foreach (var region in Regions) if (region.Of?.Invoke(Of) is { Said: not "" } state) yield return (region.Name, state.Said);
    }

    public override void _Ready()
    {
        CustomMinimumSize = Size = new Vector2(Wide, High);
        MouseFilter = MouseFilterEnum.Ignore;
        _font = ThemeDB.FallbackFont;
        SetProcess(Visible);        // it can have been shown before it was ready
    }

    // Hidden it costs nothing
    public void SetDisplayed(bool displayed)
    {
        if (Visible == displayed) return;
        Visible = displayed;
        SetProcess(displayed);
    }

    public override void _Process(double delta) => QueueRedraw();

    // White, for the state to colour
    private static Texture2D Art(string path, bool line)
    {
        if (_art.TryGetValue(path, out var made)) return made;
        string look = line ? "fill='#10161d' stroke='#aab4c0' stroke-width='8'" : "fill='#fff'";
        using var image = new Image();
        var error = image.LoadSvgFromString($"<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 {BodyArt.Wide} {BodyArt.High}' width='{BodyArt.Wide}' height='{BodyArt.High}'><path {look} d='{path}'/></svg>", Scale_ * Sharp);
        return _art[path] = error == Error.Ok ? ImageTexture.CreateFromImage(image) : null;
    }

    public override void _Draw()
    {
        float beat = Mathf.Sin(Time.GetTicksMsec() * 0.008f) * 0.5f + 0.5f;
        var body = new Rect2((Wide - BodyArt.Wide * Scale_) * 0.5f, 10f, BodyArt.Wide * Scale_, Tall);
        void Paint(string path, bool line, Color color) { if (Art(path, line) is { } art) DrawTextureRect(art, body, false, color); }

        Paint(BodyArt.Outline, true, Colors.White);
        Color shade = Well;
        foreach (var region in Regions)
        {
            if (region.Of?.Invoke(Of) is { } state)
            {
                shade = state.Health <= 0f ? Gone.Lerp(Colors.Black, beat * 0.4f) : state.Health < 0.35f ? Bad : state.Health < 0.7f ? Hurt : Well.Lerp(Hurt, (1f - state.Health) / 0.3f * 0.6f);
                if (state.Bleed > 0) shade = shade.Lerp(Blood, beat * (state.Bleed == 2 ? 0.9f : 0.5f));
                if (state.JustHit) shade = Colors.White;
            }
            if (!region.OnlyHurt || region.Of(Of).Said != "") Paint(region.Path, false, shade);
        }
        // Down each side from the top, below one another where two parts are level
        _told.Clear();
        foreach (var region in Regions) if (region.Of?.Invoke(Of) is { Said: not "" } state) _told.Add((region, state));
        _told.Sort((a, b) => a.Region.At.Y.CompareTo(b.Region.At.Y));
        float left = 0f, right = 0f;
        foreach (var (region, state) in _told)
        {
            Vector2 at = body.Position + region.At * Scale_;
            float edge = region.Right ? body.End.X + 6f : body.Position.X - 6f, room = body.Position.X - 6f, x = region.Right ? edge : 0f;
            var side = region.Right ? HorizontalAlignment.Left : HorizontalAlignment.Right;
            float y = Mathf.Max(at.Y, (region.Right ? right : left) + 13f), high = _font.GetMultilineStringSize(state.Said, side, room, 12, 2).Y;
            if (region.Right) right = y + high; else left = y + high;
            Color ink = state.Bleed == 2 || state.Broken || state.Health <= 0f ? Bad : Hurt;
            DrawLine(at, new Vector2(edge, y - 4f), Colors.Black with { A = 0.6f }, 3f, true);
            DrawLine(at, new Vector2(edge, y - 4f), ink, 1.5f, true);
            if (state.Broken) Crack(at); else DrawCircle(at, 2.5f, ink);
            Write(new Vector2(x, y), char.ToUpper(region.Name[0]) + region.Name[1..], side, room, 13, Colors.White);
            Write(new Vector2(x, y + 13f), state.Said, side, room, 12, ink);
        }
        string costs = Costs(Of);
        string below = !Wounds.Enabled ? $"Health {Of.Health:0}. Body part health is off" : costs != "" ? costs : Of.Bleeding ? "Losing blood" : "";
        Write(new Vector2(0f, Mathf.Max(Tall + 24f, Mathf.Max(left, right) + 14f)), below, HorizontalAlignment.Center, Wide, 12, Colors.White);
    }

    private readonly List<(BodyRegion Region, RegionState State)> _told = new();

    // Outlined, as there is nothing behind it but the game
    private void Write(Vector2 at, string text, HorizontalAlignment side, float room, int size, Color color)
    {
        DrawMultilineStringOutline(_font, at, text, side, room, size, 2, 5, Colors.Black);
        DrawMultilineString(_font, at, text, side, room, size, 2, color);
    }

    private void Crack(Vector2 at)
    {
        Vector2[] line = [at + new Vector2(-8f, 2f), at + new Vector2(-3f, -3f), at + new Vector2(2f, 3f), at + new Vector2(8f, -2f)];
        DrawPolyline(line, Colors.Black, 4.5f, true);
        DrawPolyline(line, Colors.White, 2f, true);
    }
}
