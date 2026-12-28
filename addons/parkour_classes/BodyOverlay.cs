using System;
using System.Collections.Generic;
using Godot;

namespace ParkourClasses;

// How one region of the drawing is doing. Health from 0 to 1, bleed 0 to 2, and Said is what to write beside it, "" when nothing is wrong
public readonly record struct RegionState(float Health, int Bleed, bool Broken, bool JustHit, string Said);

// A region of the drawing: a path from BodyArt, or any other on its page, and how to tell its state. A region with Of null has the
// colour of the one before it and no words of its own, as hands and feet do until they have wounds of their own.
public sealed record BodyRegion(string Name, string Path, Vector2 At, bool Right, Func<Combatant, RegionState> Of);

// A person on the screen, each part in the colour of its health, with what is wrong written beside it and what it costs them below.
// More parts, such as eyes or organs, are more lines in Regions, later ones drawn on top.
public partial class BodyOverlay : Control
{
    public Combatant Of { get; init; }

    public static readonly List<BodyRegion> Regions =
    [
        Part(BodyZone.Torso, BodyArt.Torso, new(362f, 480f), true),
        Part(BodyZone.Head, BodyArt.Head, new(362f, 200f), true),
        Part(BodyZone.LeftArm, BodyArt.LeftArm, new(190f, 500f), false), Same("left hand", BodyArt.LeftHand),
        Part(BodyZone.RightArm, BodyArt.RightArm, new(534f, 500f), true), Same("right hand", BodyArt.RightHand),
        Part(BodyZone.LeftLeg, BodyArt.LeftLeg, new(280f, 900f), false), Same("left foot", BodyArt.LeftFoot),
        Part(BodyZone.RightLeg, BodyArt.RightLeg, new(444f, 900f), true), Same("right foot", BodyArt.RightFoot),
    ];

    public const float Wide = 360f, High = 340f;
    private const float Tall = 286f, Scale_ = Tall / BodyArt.High, Sharp = 2f;
    private static readonly Color Back = new(0.05f, 0.07f, 0.1f, 0.72f);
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
        if (w.Unsteady > 1.005f) bits.Add($"shots spread x{w.Unsteady:0.0}");
        if (w.Dazed) bits.Add("dazed");
        string all = string.Join(", ", bits);
        return all == "" ? "" : char.ToUpper(all[0]) + all[1..];
    }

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
        Visible = false;
        SetProcess(false);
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
        string look = line ? "fill='#10161d' stroke='#aab4c0' stroke-width='6'" : "fill='#fff'";
        using var image = new Image();
        var error = image.LoadSvgFromString($"<svg xmlns='http://www.w3.org/2000/svg' viewBox='0 0 {BodyArt.Wide} {BodyArt.High}' width='{BodyArt.Wide}' height='{BodyArt.High}'><path {look} d='{path}'/></svg>", Scale_ * Sharp);
        return _art[path] = error == Error.Ok ? ImageTexture.CreateFromImage(image) : null;
    }

    public override void _Draw()
    {
        DrawRect(new Rect2(Vector2.Zero, Size), Back);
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
            Paint(region.Path, false, shade);
        }
        foreach (var region in Regions)
        {
            if (region.Of?.Invoke(Of) is not { Said: not "" } state) continue;
            Vector2 at = body.Position + region.At * Scale_;
            float edge = region.Right ? body.End.X + 4f : body.Position.X - 4f, end = region.Right ? Wide - 8f : 8f, room = Mathf.Abs(end - edge);
            Color ink = state.Bleed == 2 || state.Broken || state.Health <= 0f ? Bad : Hurt;
            DrawLine(at, new Vector2(edge, at.Y), ink with { A = 0.8f }, 1.5f, true);
            DrawCircle(at, 3f, ink);
            if (state.Broken) Crack(at);
            var side = region.Right ? HorizontalAlignment.Left : HorizontalAlignment.Right;
            float x = Mathf.Min(edge, end);
            DrawString(_font, new Vector2(x, at.Y - 1f), char.ToUpper(region.Name[0]) + region.Name[1..], side, room, 14, Colors.White);
            DrawMultilineString(_font, new Vector2(x, at.Y + 14f), state.Said, side, room, 13, 2, ink);
        }
        string costs = Costs(Of.Wounds);
        string below = !Wounds.Enabled ? $"Health {Of.Health:0}. Body part health is off" : costs != "" ? costs : Of.Wounds.Bleeding ? "Losing blood" : "";
        DrawString(_font, new Vector2(8f, 18f), "Left", HorizontalAlignment.Left, -1f, 11, Colors.White with { A = 0.45f });
        DrawString(_font, new Vector2(8f, 18f), "Right", HorizontalAlignment.Right, Wide - 16f, 11, Colors.White with { A = 0.45f });
        DrawMultilineString(_font, new Vector2(8f, High - 24f), below, HorizontalAlignment.Center, Wide - 16f, 13, 2, Colors.White);
    }

    private void Crack(Vector2 at)
    {
        Vector2[] line = [at + new Vector2(-12f, 3f), at + new Vector2(-4f, -4f), at + new Vector2(2f, 4f), at + new Vector2(12f, -3f)];
        DrawPolyline(line, Colors.Black, 6f, true);
        DrawPolyline(line, Colors.White, 3f, true);
    }
}
