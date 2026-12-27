using System;
using System.Collections.Generic;
using Godot;

// Floating text, managed (Michael, 2026-12-26): signs carry permanent /
// detailed info (controls, station instructions, dojo rules); floating
// labels are short and contextual only (name, [X] prompt, status like
// "Crippled head", summon state) and never repeat what a sign says.
// Screen-space de-overlap: anchors are projected, rect collisions are
// resolved by vertical displacement with a leader line/dot back to the
// anchor, priority order prompt > locked status > interactable > NPC
// name > station, visible labels capped, distance fade + scale clamp,
// throttled occlusion fade. UI modes apply: Minimal keeps prompt +
// locked-target status only, Hidden hides all, Full shows the capped set.
public enum FloatPriority { Prompt = 0, LockedStatus = 1, Interactable = 2, NpcName = 3, Station = 4 }

public sealed class FloatItem
{
    public Func<Vector3> Anchor;
    public Func<string> Text;
    public Func<FloatPriority> Priority;
    public Color Color = Colors.White;
    public bool Dead;
}

public static class FloatLayout
{
    public const int DefaultCap = 6;

    // Pure layout: items in, placed rects out (null = hidden). Order of
    // placement is priority, then nearest; beyond the cap the lowest
    // priority hides. Placed rects never overlap each other.
    public static Rect2?[] Place(IReadOnlyList<(Vector2 Anchor, Vector2 Size, int Priority, float Distance)> items,
        Vector2 screen, int cap = DefaultCap)
    {
        var placed = new Rect2?[items.Count];
        var order = new List<int>();
        for (int i = 0; i < items.Count; i++) order.Add(i);
        order.Sort((a, b) => items[a].Priority != items[b].Priority
            ? items[a].Priority.CompareTo(items[b].Priority)
            : items[a].Distance.CompareTo(items[b].Distance));
        var taken = new List<Rect2>();
        int shown = 0;
        foreach (int i in order)
        {
            if (shown >= cap) break;
            var (anchor, size, _, _) = items[i];
            float x = Mathf.Clamp(anchor.X - size.X * 0.5f, 4f, Mathf.Max(4f, screen.X - size.X - 4f));
            float y = anchor.Y - size.Y - 6f;
            // Push up past whatever it hits; if that runs off the top,
            // drop below everything placed and push down instead.
            for (int iter = 0; iter < 64; iter++)
            {
                var rect = new Rect2(x, y, size.X, size.Y);
                Rect2? hit = null;
                foreach (var other in taken) if (rect.Intersects(other.Grow(2f))) { hit = other; break; }
                if (hit == null) break;
                y = hit.Value.Position.Y - size.Y - 4f;
                if (y < 4f)
                {
                    y = 4f;
                    foreach (var other in taken) y = Mathf.Max(y, other.End.Y + 4f);
                    for (int down = 0; down < 64; down++)
                    {
                        var r2 = new Rect2(x, y, size.X, size.Y);
                        Rect2? hit2 = null;
                        foreach (var other in taken) if (r2.Intersects(other.Grow(2f))) { hit2 = other; break; }
                        if (hit2 == null) break;
                        y = hit2.Value.End.Y + 4f;
                    }
                    break;
                }
            }
            y = Mathf.Clamp(y, 4f, Mathf.Max(4f, screen.Y - size.Y - 4f));
            var final = new Rect2(x, y, size.X, size.Y);
            placed[i] = final;
            taken.Add(final);
            shown++;
        }
        return placed;
    }
}

public partial class FloatingLabels : CanvasLayer
{
    public static FloatingLabels Instance { get; private set; }
    public static int Cap = FloatLayout.DefaultCap;
    public UiMode Mode = UiMode.Full;
    public float Opacity = ClipUiState.DefaultOpacity;
    public Func<GodotObject> LockedBody;   // whose status label outranks the rest

    private static readonly List<FloatItem> Items = new();
    private Draw _draw;
    private readonly Dictionary<FloatItem, float> _occluded = new();
    private float _occTimer;

    public static FloatItem Register(Func<Vector3> anchor, Func<string> text, Func<FloatPriority> priority, Color color = default)
    {
        var item = new FloatItem { Anchor = anchor, Text = text, Priority = priority, Color = color == default ? Colors.White : color };
        Items.Add(item);
        return item;
    }

    public static void Unregister(FloatItem item) { if (item != null) item.Dead = true; }

    public static FloatingLabels Ensure(Node host)
    {
        if (Instance != null && IsInstanceValid(Instance)) return Instance;
        Instance = new FloatingLabels { Layer = 30 };
        host.GetTree().Root.CallDeferred(Node.MethodName.AddChild, Instance);
        return Instance;
    }

    public override void _Ready()
    {
        Instance = this;
        AddChild(_draw = new Draw { Owner = this });
        _draw.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        _draw.MouseFilter = Control.MouseFilterEnum.Ignore;
    }

    public override void _ExitTree() { if (Instance == this) Instance = null; }

    private sealed partial class Draw : Control
    {
        public FloatingLabels Owner;
        public override void _Process(double delta) => QueueRedraw();
        public override void _Draw() => Owner.Paint(this);
    }

    private void Paint(Control canvas)
    {
        if (Mode == UiMode.Hidden) return;
        var camera = GetViewport()?.GetCamera3D();
        if (camera == null) return;
        Items.RemoveAll(i => i.Dead);
        var font = ThemeDB.FallbackFont;
        Vector2 screen = canvas.Size;
        var live = new List<(FloatItem Item, string Text, Vector2 Anchor, Vector2 Size, int Priority, float Distance, int FontSize)>();
        foreach (var item in Items)
        {
            string text = item.Text?.Invoke() ?? "";
            if (text == "") continue;
            var priority = item.Priority?.Invoke() ?? FloatPriority.NpcName;
            if (Mode == UiMode.Minimal && priority > FloatPriority.LockedStatus) continue;
            Vector3 at = item.Anchor();
            if (camera.IsPositionBehind(at)) continue;
            float distance = camera.GlobalPosition.DistanceTo(at);
            if (distance > 42f) continue;
            int fontSize = (int)Mathf.Clamp(340f / Mathf.Max(distance, 4f), 13f, 20f);   // scale clamp
            Vector2 size = Vector2.Zero;
            foreach (string line in text.Split('\n'))
            {
                Vector2 s = font.GetStringSize(line, HorizontalAlignment.Left, -1f, fontSize);
                size = new Vector2(Mathf.Max(size.X, s.X), size.Y + fontSize * 1.18f);
            }
            live.Add((item, text, camera.UnprojectPosition(at), size + new Vector2(10f, 4f), (int)priority, distance, fontSize));
        }
        var inputs = new List<(Vector2, Vector2, int, float)>();
        foreach (var l in live) inputs.Add((l.Anchor, l.Size, l.Priority, l.Distance));
        Rect2?[] placed = FloatLayout.Place(inputs, screen, Cap);
        for (int i = 0; i < live.Count; i++)
        {
            if (placed[i] is not { } rect) continue;
            var l = live[i];
            float fade = Mathf.Clamp(1.15f - l.Distance / 42f, 0.25f, 1f);                 // distance fade
            if (_occluded.TryGetValue(l.Item, out float occ)) fade *= occ;
            if (Mode == UiMode.Minimal) fade *= Mathf.Clamp(Opacity * 2.2f, 0.6f, 1f);      // essential labels stay legible
            Color color = l.Item.Color with { A = fade };
            Vector2 anchor = l.Anchor;
            if (Mathf.Abs(rect.End.Y - anchor.Y) > 18f || Mathf.Abs(rect.GetCenter().X - anchor.X) > 40f)
            {
                Vector2 from = new(rect.GetCenter().X, rect.End.Y);
                canvas.DrawLine(from, anchor, color with { A = fade * 0.55f }, 1.5f, true); // leader line
                canvas.DrawCircle(anchor, 3f, color with { A = fade * 0.8f });              // ...and dot
            }
            float y = rect.Position.Y + l.FontSize;
            foreach (string line in l.Text.Split('\n'))
            {
                canvas.DrawStringOutline(font, new Vector2(rect.Position.X + 5f, y), line, HorizontalAlignment.Left, -1f, l.FontSize, 6, new Color(0f, 0f, 0f, fade * 0.85f));
                canvas.DrawString(font, new Vector2(rect.Position.X + 5f, y), line, HorizontalAlignment.Left, -1f, l.FontSize, color);
                y += l.FontSize * 1.18f;
            }
        }
    }

    // Occlusion fade, throttled: a label behind a wall dims instead of
    // shouting through it.
    public override void _PhysicsProcess(double delta)
    {
        if ((_occTimer -= (float)delta) > 0f) return;
        _occTimer = 0.2f;
        var camera = GetViewport()?.GetCamera3D();
        if (camera == null) return;
        var space = camera.GetWorld3D().DirectSpaceState;
        foreach (var item in Items)
        {
            if (item.Dead || (item.Text?.Invoke() ?? "") == "") continue;
            Vector3 at = item.Anchor();
            var query = PhysicsRayQueryParameters3D.Create(camera.GlobalPosition, at);
            var hit = space.IntersectRay(query);
            float blocked = hit.Count > 0 && camera.GlobalPosition.DistanceTo((Vector3)hit["position"]) < camera.GlobalPosition.DistanceTo(at) - 0.6f ? 0.22f : 1f;
            _occluded[item] = blocked;
        }
    }
}
