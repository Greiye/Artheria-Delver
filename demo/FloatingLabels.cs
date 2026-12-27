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
    // Scratch buffers are reused: this runs every render frame, and the
    // fresh lists + sort closure were part of the idle alloc overrun
    // (perf hunt 2026-12-26). The returned array is caller-owned.
    private static readonly List<int> Order = new();
    private static readonly List<Rect2> Taken = new();

    public static Rect2?[] Place(IReadOnlyList<(Vector2 Anchor, Vector2 Size, int Priority, float Distance)> items,
        Vector2 screen, int cap = DefaultCap)
    {
        var placed = new Rect2?[items.Count];
        Order.Clear();
        for (int i = 0; i < items.Count; i++) Order.Add(i);
        // Insertion sort (n is small): priority, then nearest; stable, so
        // exact ties keep registration order.
        for (int i = 1; i < Order.Count; i++)
        {
            int v = Order[i], j = i - 1;
            while (j >= 0 && (items[Order[j]].Priority > items[v].Priority
                || (items[Order[j]].Priority == items[v].Priority && items[Order[j]].Distance > items[v].Distance)))
            { Order[j + 1] = Order[j]; j--; }
            Order[j + 1] = v;
        }
        Taken.Clear();
        int shown = 0;
        foreach (int i in Order)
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
                foreach (var other in Taken) if (rect.Intersects(other.Grow(2f))) { hit = other; break; }
                if (hit == null) break;
                y = hit.Value.Position.Y - size.Y - 4f;
                if (y < 4f)
                {
                    y = 4f;
                    foreach (var other in Taken) y = Mathf.Max(y, other.End.Y + 4f);
                    for (int down = 0; down < 64; down++)
                    {
                        var r2 = new Rect2(x, y, size.X, size.Y);
                        Rect2? hit2 = null;
                        foreach (var other in Taken) if (r2.Intersects(other.Grow(2f))) { hit2 = other; break; }
                        if (hit2 == null) break;
                        y = hit2.Value.End.Y + 4f;
                    }
                    break;
                }
            }
            y = Mathf.Clamp(y, 4f, Mathf.Max(4f, screen.Y - size.Y - 4f));
            var final = new Rect2(x, y, size.X, size.Y);
            placed[i] = final;
            Taken.Add(final);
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
    // Reused per-frame buffers (perf hunt 2026-12-26): Paint runs every
    // render frame; fresh lists, Split arrays and a RemoveAll closure
    // each time were ~1.3 KB/frame at idle.
    private readonly List<(FloatItem Item, string Text, Vector2 Anchor, Vector2 Size, int Priority, float Distance, int FontSize)> _live = new();
    private readonly List<(Vector2, Vector2, int, float)> _inputs = new();
    private readonly Dictionary<(string, int), Vector2> _sizes = new();
    private PhysicsRayQueryParameters3D _ray;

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
        for (int i = Items.Count - 1; i >= 0; i--) if (Items[i].Dead) Items.RemoveAt(i);
        var font = ThemeDB.FallbackFont;
        Vector2 screen = canvas.Size;
        _live.Clear();
        foreach (var item in Items)
        {
            // Text first: most registered labels are empty most of the
            // time, and anchoring every one (a GlobalPosition marshal
            // each) cost more than the strings it saved (measured).
            string text = item.Text?.Invoke() ?? "";
            if (text == "") continue;
            var priority = item.Priority?.Invoke() ?? FloatPriority.NpcName;
            if (Mode == UiMode.Minimal && priority > FloatPriority.LockedStatus) continue;
            Vector3 at = item.Anchor();
            if (camera.IsPositionBehind(at)) continue;
            float distance = camera.GlobalPosition.DistanceTo(at);
            if (distance > 42f) continue;
            int fontSize = (int)Mathf.Clamp(340f / Mathf.Max(distance, 4f), 13f, 20f);   // scale clamp
            if (!_sizes.TryGetValue((text, fontSize), out Vector2 size))
            {
                size = Vector2.Zero;
                int start = 0;
                while (true)
                {
                    int nl = text.IndexOf('\n', start);
                    string line = nl < 0 ? (start == 0 ? text : text[start..]) : text[start..nl];
                    Vector2 s = font.GetStringSize(line, HorizontalAlignment.Left, -1f, fontSize);
                    size = new Vector2(Mathf.Max(size.X, s.X), size.Y + fontSize * 1.18f);
                    if (nl < 0) break;
                    start = nl + 1;
                }
                if (_sizes.Count > 256) _sizes.Clear();
                _sizes[(text, fontSize)] = size;
            }
            _live.Add((item, text, camera.UnprojectPosition(at), size + new Vector2(10f, 4f), (int)priority, distance, fontSize));
        }
        _inputs.Clear();
        foreach (var l in _live) _inputs.Add((l.Anchor, l.Size, l.Priority, l.Distance));
        Rect2?[] placed = FloatLayout.Place(_inputs, screen, Cap);
        for (int i = 0; i < _live.Count; i++)
        {
            if (placed[i] is not { } rect) continue;
            var l = _live[i];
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
            int start = 0;
            while (true)
            {
                int nl = l.Text.IndexOf('\n', start);
                string line = nl < 0 ? (start == 0 ? l.Text : l.Text[start..]) : l.Text[start..nl];
                canvas.DrawStringOutline(font, new Vector2(rect.Position.X + 5f, y), line, HorizontalAlignment.Left, -1f, l.FontSize, 6, new Color(0f, 0f, 0f, fade * 0.85f));
                canvas.DrawString(font, new Vector2(rect.Position.X + 5f, y), line, HorizontalAlignment.Left, -1f, l.FontSize, color);
                y += l.FontSize * 1.18f;
                if (nl < 0) break;
                start = nl + 1;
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
        _ray ??= PhysicsRayQueryParameters3D.Create(Vector3.Zero, Vector3.Zero);
        foreach (var item in Items)
        {
            if (item.Dead || (item.Text?.Invoke() ?? "") == "") continue;
            Vector3 at = item.Anchor();
            float distance = camera.GlobalPosition.DistanceTo(at);
            if (distance > 42f) continue;
            _ray.From = camera.GlobalPosition;
            _ray.To = at;
            var hit = space.IntersectRay(_ray);
            float blocked = hit.Count > 0 && camera.GlobalPosition.DistanceTo((Vector3)hit["position"]) < distance - 0.6f ? 0.22f : 1f;
            _occluded[item] = blocked;
        }
    }
}
