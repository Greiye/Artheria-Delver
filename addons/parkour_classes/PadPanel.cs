using System.Collections.Generic;
using Godot;
using ParkourMovement;

namespace ParkourClasses;

// Draws a gamepad in the corner with what each button does at this moment, the player's health and stamina above it,
// and a marker on whoever is locked on. Fills the screen; put it in a CanvasLayer.
public partial class PadPanel : Control
{
    public ClassController Classes { get; set; }
    public Camera3D Camera { get; set; }
    public bool UsingPad { get; set; } = true;                              // false names keys instead
    public System.Func<PadSlot, string> ActionNow { get; set; }             // the action the slot's row stands for outside combat, to name its button
    public string CameraAction { get; set; } = "camera_view";
    public Dictionary<PadSlot, string> ParkourText { get; set; } = new();   // what the slots do outside combat

    private static readonly Color Faint = new(1f, 1f, 1f, 0.3f), Back = new(0.05f, 0.07f, 0.1f, 0.72f), Lit = new(0.56f, 0.82f, 0.86f);
    public const float BarsHigh = 64f;                                      // with the list off
    private const float Wide = 500f, High = 236f;
    private Font _font;
    private Control _overlay;                                               // the class's own

    public System.Func<PadSlot, string> TextNow { get; set; }              // the same, but asked for every frame; wins when it isn't null
    public System.Func<string> JumpText { get; set; }                       // what the bottom button does outside combat
    public System.Func<string> Note { get; set; }                           // one line under the bars, without a class
    public bool AlwaysShown { get; set; } = true;                           // also without a class

    public bool ShowStatus { get; set; } = true;                            // what the class is up to, or the note. What a press came to is told either way
    public bool HideBars { get; set; }                                      // health and stamina, there otherwise whatever else is shown
    public bool Minimal { get; set; }                                       // clip UI: small bars only, no control list
    public bool UiHidden { get; set; }
    public bool ListShown { get; set; } = true;                             // off where a PadOverlay tells the buttons
    public bool FigureShown { get; set; } = true;                           // off where a BodyOverlay shows the wounds
    public float Raised { get; set; }                                       // how far up the figure goes, out of an overlay's way
    public bool HudLayerHidden { get; set; }
    public System.Func<string> Extra { get; set; }                          // at the right end of that line

    // L3 stays the host's sprint unless the class takes it
    public string TextFor(PadSlot slot) => slot == ClassController.ContextSlot && Classes.Context is { } move ? move.Name : Classes.SwordLabel(slot) ?? (Classes.KitListens ? (slot != PadSlot.L3 || Classes.Kit.ClaimsSprintToggle ? Classes.Kit.TextFor(slot) : Parkour(slot)) : TriggerActs(slot) ? Classes.Kit.TextFor(slot) : Parkour(slot));
    private string Parkour(PadSlot slot) => TextNow?.Invoke(slot) ?? ParkourText.GetValueOrDefault(slot, "");
    // The class's triggers, also from traversal and in the middle of a move. On a keyboard RT's key is parkour's until weapons are out
    private bool TriggerActs(PadSlot slot) => (slot == PadSlot.LT || (slot == PadSlot.RT && (UsingPad || Classes.InCombat))) && (Classes.DrawsAndActs(slot) || Classes is { TriggersLive: true, Kit.TriggersInMotion: true });

    public override void _Ready()
    {
        SetAnchorsAndOffsetsPreset(LayoutPreset.FullRect);
        MouseFilter = MouseFilterEnum.Ignore;
        _font = ThemeDB.FallbackFont;
        Visible = false;
    }

    public override void _Process(double delta)
    {
        _bare = Minimal || (Classes.Kit == null && !AlwaysShown);
        Visible = !HudLayerHidden && !UiHidden && (!_bare || !HideBars);
        if (Visible) QueueRedraw();
        if (Classes.Kit?.Overlay == _overlay) return;
        if (IsInstanceValid(_overlay)) RemoveChild(_overlay);
        _overlay = Classes.Kit?.Overlay;
        if (_overlay != null) AddChild(_overlay);
    }

    private bool _bare;     // only the bars

    public override void _Draw()
    {
        if (Minimal)
        {
            // Essential indicators only, scaled down: health/stamina bars.
            Vector2 mo = Size - new Vector2(276f, 52f);
            DrawRect(new Rect2(mo, 260f, 36f), Back with { A = 0.45f });
            if (!HideBars)
            {
                var me = Classes.Self;
                Bar(mo + new Vector2(8f, 22f), 118f, me.Health / me.MaxHealth, new Color(0.85f, 0.35f, 0.3f), $"HP {me.Health:0}");
                Bar(mo + new Vector2(134f, 22f), 118f, me.Stamina / me.MostStamina, new Color(0.45f, 0.75f, 0.4f), $"ST {me.Stamina:0}");
            }
            if (IsInstanceValid(Classes.Target) && Classes.Target.IsInsideTree() && Camera != null) Marker(Classes.Target);
            return;
        }
        float high = _bare ? 40f : ListShown ? High : BarsHigh;
        Vector2 o = Size - new Vector2(Wide + 16f, high + 16f);
        DrawRect(new Rect2(o, Wide, high), Back);
        var self = Classes.Self;
        if (!HideBars) Bars(o, self);
        if (_bare) return;
        if (Wounds.Enabled && FigureShown)
        {
            Vector2 box = o + new Vector2(Wide - 78f, -152f - Raised);      // over the panel's right end, out of the player's way
            DrawRect(new Rect2(box, 78f, 146f), Back);
            Figure(box + new Vector2(39f, 8f), 0.7f, self.Wounds, false);
            string[] lines = self.Summary().Split(", ", System.StringSplitOptions.RemoveEmptyEntries);
            for (int i = 0; i < lines.Length; i++)
            {
                Vector2 at = box + new Vector2(-196f, 138f - 18f * (lines.Length - 1 - i));
                DrawStringOutline(_font, at, lines[i], HorizontalAlignment.Right, 188f, 14, 5, Colors.Black);
                DrawString(_font, at, lines[i], HorizontalAlignment.Right, 188f, 14, Bad);
            }
        }
        Write(o + new Vector2(12f, 54f), Classes.Kit == null ? ShowStatus ? $"No class   {Note?.Invoke()}" : Classes.Notice : $"{Classes.Kit.Title}: {(Classes.Notice != "" ? Classes.Notice : !ShowStatus ? "" : Classes.InCombat || Classes.Kit.NonCombat ? Classes.SwordStatus ?? Classes.Kit.Status : "weapons away")}", 13, Classes.Notice != "" ? Colors.White : Lit);

        if (Extra?.Invoke() is { Length: > 0 } extra) DrawString(_font, o + new Vector2(258f, 54f), extra, HorizontalAlignment.Right, 230f, 13, Colors.White);

        if (ListShown) List(o);

        if (Classes.Broken is { } broken && IsInstanceValid(broken) && Camera != null && !Camera.IsPositionBehind(broken.GlobalPosition))
        {
            Vector2 over = Camera.UnprojectPosition(broken.Body.GlobalPosition + Vector3.Up * 2.35f) - new Vector2(150f, 0f);
            string tell = $"{PadLayout.Name(ClassController.ContextSlot, UsingPad)}: {Classes.Context.Name}";
            DrawStringOutline(_font, over, tell, HorizontalAlignment.Center, 300f, 17, 6, Colors.Black);
            DrawString(_font, over, tell, HorizontalAlignment.Center, 300f, 17, Hurt);
        }
        if (Camera != null) foreach (var foe in Combatant.All) if (foe.Downed && foe.Team != self.Team && foe.IsInsideTree()) EndPrompt(foe);
        if (IsInstanceValid(Classes.Target) && Classes.Target.IsInsideTree() && Camera != null) Marker(Classes.Target);
    }

    private const float EndSeen = 14f, EndRing = 17f;

    // Over whoever is on their knees, for as long as they are: what ends it for them, with a ring that fills while the button is held.
    // Faint until you are near enough and face them
    private void EndPrompt(Combatant foe)
    {
        Vector3 head = foe.Body.GlobalPosition + Vector3.Up * 1.65f * foe.Size;
        float far = foe.Body.GlobalPosition.DistanceTo(Classes.Self.Body.GlobalPosition);
        if (far > EndSeen || Camera.IsPositionBehind(head)) return;
        bool here = Classes.Fallen == foe;
        float shown = here ? 1f : 0.45f;
        Vector2 at = Camera.UnprojectPosition(head);
        Choice(at + new Vector2(-62f, -26f), ClassController.KillSlot, "Kill", Gone);
        Choice(at + new Vector2(62f, -26f), ClassController.KnockOutSlot, "Knock out", Lit);

        void Choice(Vector2 middle, PadSlot slot, string what, Color ink)
        {
            string key = PadLayout.Name(slot, UsingPad);
            DrawCircle(middle, EndRing, new Color(0f, 0f, 0f, 0.6f * shown));
            DrawArc(middle, EndRing, 0f, Mathf.Tau, 40, new Color(1f, 1f, 1f, 0.35f * shown), 3f, true);
            if (here && Classes.Ending == slot) DrawArc(middle, EndRing, -Mathf.Pi * 0.5f, -Mathf.Pi * 0.5f + Mathf.Tau * Classes.EndingDone, 40, ink, 5f, true);
            int size = key.Length < 3 ? 17 : 10;
            Text(middle + new Vector2(-60f, size * 0.36f), key, size);
            Text(middle + new Vector2(-60f, EndRing + 17f), here ? $"Hold: {what.ToLower()}" : what, 14);
        }
        void Text(Vector2 from, string text, int size)
        {
            DrawStringOutline(_font, from, text, HorizontalAlignment.Center, 120f, size, 5, new Color(0f, 0f, 0f, shown));
            DrawString(_font, from, text, HorizontalAlignment.Center, 120f, size, new Color(1f, 1f, 1f, shown));
        }
    }

    // Left column reads left to right, right column mirrors it, as on the pad
    private void List(Vector2 o)
    {
        Row(o, 0, false, PadSlot.LT); Row(o, 0, true, PadSlot.RT);
        Row(o, 1, false, PadSlot.LB); Row(o, 1, true, PadSlot.RB);
        Row(o, 2, false, PadSlot.L3); Row(o, 2, true, PadSlot.Y);
        Row(o, 3, true, PadSlot.X);
        Row(o, 4, true, PadSlot.B);
        string left = Classes.Kit == null ? CameraAction : ClassController.LockAction;
        Row(o, 3, false, left, Classes.Kit == null ? "Camera" : Classes.LockPutsAway ? "Weapons away" : "Lock on");
        Row(o, 4, false, PadSlot.A);
    }

    private void Row(Vector2 o, int row, bool right, PadSlot slot) => Row(o, row, right, ActionFor(slot), TextFor(slot));

    // The action TextFor speaks of
    public string ActionFor(PadSlot slot) => (slot == ClassController.ContextSlot && Classes.Context != null) || Classes.SwordLabel(slot) != null || (Classes.KitHasButtons ? slot != PadSlot.L3 || Classes.Kit.ClaimsSprintToggle : TriggerActs(slot)) ? PadLayout.ActionOf(slot) : ActionNow?.Invoke(slot) ?? PadLayout.ActionOf(slot);

    private void Row(Vector2 o, int row, bool right, string action, string text)
    {
        string name = MoveList.ButtonFor(action, UsingPad);
        // Short enough for the badge
        if (UsingPad) name = name == "(not bound)" ? "-" : name.Replace("D-pad ", "D").Replace(" stick ", "").Replace("up", "↑").Replace("down", "↓").Replace("left", "←").Replace("right", "→");
        else if (name == "(not bound)") name = "-";
        Row(o, row, right, name, text, InputMap.HasAction(ButtonMap.Id(action)) && Input.IsActionPressed(ButtonMap.Id(action)));
    }

    private void Row(Vector2 o, int row, bool right, string name, string text, bool down)
    {
        float wide = UsingPad ? 34f : 86f;
        Vector2 at = o + new Vector2(right ? 258f : 12f, 70f + row * 32f);
        Color color = UsingPad ? PadSheet.ColorOf(name) : PadSheet.ColorOf("");
        if (text == "") color.A = 0.35f;
        if (UsingPad && name is "A" or "B" or "X" or "Y")
        {
            // A face button, as it looks on the pad
            Vector2 centre = at + new Vector2(wide * 0.5f, 13f);
            DrawCircle(centre, 13f, down ? color : color with { A = color.A * 0.25f });
            DrawArc(centre, 12.5f, 0f, Mathf.Tau, 32, color, 2f, true);
        }
        else
        {
            DrawRect(new Rect2(at, wide, 26f), down ? color : color with { A = color.A * 0.25f });
            DrawRect(new Rect2(at, wide, 26f), color, false, 1.5f);
        }
        DrawString(_font, at + new Vector2(0f, 18f), name, HorizontalAlignment.Center, wide, 13, down ? Colors.Black : Colors.White);
        Write(at + new Vector2(wide + 8f, 18f), text == "" ? "-" : text, 14, text == "" ? Faint : Colors.White);
    }

    private void Bars(Vector2 o, Combatant self)
    {
        Bar(o + new Vector2(12f, 26f), 230f, self.Health / self.MaxHealth, new Color(0.85f, 0.35f, 0.3f), $"Health {self.Health:0}");
        Bar(o + new Vector2(258f, 26f), 230f, self.Stamina / self.MostStamina, new Color(0.45f, 0.75f, 0.4f), $"Stamina {self.Stamina:0}");
        // Balance: thin, along the top edge. At nothing it is a stagger
        DrawRect(new Rect2(o.X + 12f, o.Y + 3f, 476f, 5f), new Color(1f, 1f, 1f, 0.12f));
        DrawRect(new Rect2(o.X + 12f, o.Y + 3f, 476f * Mathf.Clamp(self.Poise / self.MostPoise, 0f, 1f), 5f), new Color(0.95f, 0.8f, 0.3f, 0.85f));
    }

    private void Bar(Vector2 at, float wide, float full, Color color, string text)
    {
        DrawRect(new Rect2(at.X, at.Y - 16f, wide, 18f), new Color(1f, 1f, 1f, 0.12f));
        DrawRect(new Rect2(at.X, at.Y - 16f, wide * Mathf.Clamp(full, 0f, 1f), 18f), color with { A = 0.75f });
        Write(at + new Vector2(6f, -2f), text, 13, Colors.White);
    }

    private void Marker(Combatant target)
    {
        Vector3 chest = target.Body.GlobalPosition + Vector3.Up * 1.1f;
        if (Camera.IsPositionBehind(chest)) return;
        Vector2 at = Camera.UnprojectPosition(chest);
        DrawArc(at, 16f, 0f, Mathf.Tau, 32, Lit, 2.5f, true);
        DrawCircle(at, 3f, Lit);
        Vector2 top = Camera.UnprojectPosition(target.Body.GlobalPosition + Vector3.Up * 2.15f);
        DrawRect(new Rect2(top.X - 40f, top.Y, 80f, 7f), Back);
        DrawRect(new Rect2(top.X - 40f, top.Y, 80f * target.Health / target.MaxHealth, 7f), new Color(0.85f, 0.35f, 0.3f));
        // Seen from the front, their left is on the right
        if (Wounds.Enabled) Figure(top + new Vector2(62f, -32f), 0.36f, target.Wounds, target.Facing.Dot(Camera.GlobalBasis.Z) > 0f);
    }

    private static readonly Color Well = new(0.45f, 0.75f, 0.4f), Hurt = new(0.95f, 0.8f, 0.3f), Bad = new(0.95f, 0.5f, 0.25f), Gone = new(0.8f, 0.15f, 0.12f), Blood = new(1f, 0.2f, 0.2f);

    // A body with each part in the colour of its health. Red round it bleeds, a white bar across it is broken, white all over was just hit.
    private void Figure(Vector2 at, float size, Wounds wounds, bool mirrored)
    {
        float beat = Mathf.Sin(Time.GetTicksMsec() * 0.008f) * 0.5f + 0.5f;
        foreach (var zone in Wounds.All)
        {
            Rect2 r = zone switch
            {
                BodyZone.Head => new(-13f, 0f, 26f, 28f), BodyZone.Torso => new(-20f, 32f, 40f, 66f),
                BodyZone.LeftArm => new(-38f, 34f, 14f, 68f), BodyZone.RightArm => new(24f, 34f, 14f, 68f),
                BodyZone.LeftLeg => new(-20f, 102f, 18f, 84f), _ => new(2f, 102f, 18f, 84f),
            };
            if (mirrored) r.Position = new Vector2(-r.Position.X - r.Size.X, r.Position.Y);
            r = new Rect2(at + r.Position * size, r.Size * size);
            float full = wounds.Health(zone);
            Color color = full <= 0f ? Gone.Lerp(Colors.Black, beat * 0.5f) : full < 0.35f ? Bad : full < 0.7f ? Hurt : Well;
            DrawRect(r, wounds.JustHit(zone) ? Colors.White : color);
            if (wounds.Bleed(zone) is > 0 and var bleed) DrawRect(r.Grow(2f * size + 1f), Blood with { A = bleed == 2 ? 0.4f + 0.6f * beat : 0.8f }, false, bleed == 2 ? 3f : 2f);
            if (wounds.Broken(zone)) DrawLine(r.Position + new Vector2(-3f, r.Size.Y * 0.6f), r.Position + new Vector2(r.Size.X + 3f, r.Size.Y * 0.4f), Colors.White, Mathf.Max(2f, 4f * size));
        }
    }

    private void Write(Vector2 at, string text, int size, Color color) => DrawString(_font, at, text, HorizontalAlignment.Left, -1f, size, color);
}
