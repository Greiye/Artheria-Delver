using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using SkillTree;

// Move selection screen: animated preview left, clustered skill tree center,
// stat panel right. No cards, no deck. Trainers teach specialized clusters;
// fundamentals are known from the start. See SkillTreeData for the rules.
public partial class SkillTreeScreen : Control
{
    private const string SavePath = "user://skill_tree.json";
    private SkillTreeState _s;
    private string _selected = "fist.move";
    private bool _planner;
    private int _filter, _slot;
    private double _time;
    private Font _font;
    private string _captureDir;
    private int _captureFrame;
    private readonly HashSet<int> _shotsDone = new();

    private static readonly Dictionary<string, Color> FamilyColors = new()
    {
        ["Delver"] = new(0.85f, 0.72f, 0.35f), ["Movement"] = new(0.35f, 0.75f, 0.85f),
        ["Unarmed"] = new(0.85f, 0.45f, 0.35f), ["Polearms"] = new(0.45f, 0.8f, 0.45f),
        ["Blades"] = new(0.75f, 0.75f, 0.85f), ["Defense"] = new(0.65f, 0.5f, 0.9f),
    };

    public override void _Ready()
    {
        _font = ThemeDB.FallbackFont;
        foreach (var arg in OS.GetCmdlineUserArgs())
            if (arg.StartsWith("--skilltree-capture=")) _captureDir = arg["--skilltree-capture=".Length..];
        _s = _captureDir != null ? new SkillTreeState()
            : SkillTreeData.Load(ProjectSettings.GlobalizePath(SavePath));
        _s.LastMessage = "Highlight a move to preview it. A trainer teaches each specialized cluster.";
        MakeButtons();
    }

    private void Save()
    {
        if (_captureDir == null) SkillTreeData.Save(_s, ProjectSettings.GlobalizePath(SavePath));
    }

    private void MakeButtons()
    {
        var bar = new HBoxContainer { AnchorLeft = 0, AnchorRight = 1, AnchorTop = 1, AnchorBottom = 1, OffsetLeft = 16, OffsetTop = -52, OffsetRight = -16, OffsetBottom = -12 };
        bar.AddThemeConstantOverride("separation", 8);
        AddChild(bar);
        void Btn(string text, Action act)
        {
            var b = new Button { Text = text, FocusMode = FocusModeEnum.None, SizeFlagsHorizontal = SizeFlags.ExpandFill };
            b.Pressed += () => { act(); Save(); QueueRedraw(); };
            bar.AddChild(b);
        }
        Btn("Train with mentor (T)", Train);
        Btn("Buy node (Enter)", Buy);
        Btn("Assign to slot (L)", Assign);
        Btn("Refund last (R)", () => SkillTreeData.RefundLast(_s));
        Btn("Planner (P)", () => _planner = !_planner);
        Btn("Filter tag (F)", () => _filter = (_filter + 1) % SkillTreeData.FilterTags.Length);
        Btn("Try in dojo", TryInDojo);
        Btn("Back (Esc)", () => GetTree().ChangeSceneToFile(StartMenu.Scene));
    }

    private NodeDef Selected => SkillTreeData.Node(_selected);
    private ClusterDef SelCluster => SkillTreeData.Cluster(Selected.ClusterId);
    private void Train() => SkillTreeData.Teach(_s, SelCluster.Id);
    private void Buy() => SkillTreeData.Buy(_s, _selected);
    private void Assign()
    {
        if (SkillTreeData.Assign(_s, SkillTreeData.Slots[_slot], SelCluster.Move.Id))
            _slot = (_slot + 1) % SkillTreeData.Slots.Length;
    }
    private void TryInDojo()
    {
        Save();
        var arena = StartMenu.Modules.First(m => m.Id == "arena");
        StartMenu.Go(GetTree(), arena);
    }

    public override void _Process(double delta)
    {
        _time += delta;
        if (_captureDir != null) CaptureStep();
        QueueRedraw();
    }

    public override void _UnhandledInput(InputEvent e)
    {
        if (e is InputEventMouseButton { Pressed: true, ButtonIndex: MouseButton.Left } mb)
        {
            var hit = NodeAt(mb.Position);
            if (hit != null) { _selected = hit; QueueRedraw(); }
        }
        if (e is InputEventJoypadButton { Pressed: true } pad)
        {
            switch (pad.ButtonIndex)
            {
                case JoyButton.B: GetTree().ChangeSceneToFile(StartMenu.Scene); break;
                case JoyButton.A: Buy(); break;
                case JoyButton.X: Train(); break;
                case JoyButton.Y: Assign(); break;
                case JoyButton.DpadRight: Cycle(1); break;
                case JoyButton.DpadLeft: Cycle(-1); break;
                case JoyButton.Start: _planner = !_planner; break;
            }
            Save(); QueueRedraw(); return;
        }
        if (e is not InputEventKey { Pressed: true } k) return;
        switch (k.Keycode)
        {
            case Key.Escape: GetTree().ChangeSceneToFile(StartMenu.Scene); break;
            case Key.T: Train(); break;
            case Key.Enter: case Key.KpEnter: Buy(); break;
            case Key.L: Assign(); break;
            case Key.R: SkillTreeData.RefundLast(_s); break;
            case Key.P: _planner = !_planner; break;
            case Key.F: _filter = (_filter + 1) % SkillTreeData.FilterTags.Length; break;
            case Key.Tab: case Key.Right: Cycle(1); break;
            case Key.Left: Cycle(-1); break;
        }
        Save(); QueueRedraw();
    }

    private void Cycle(int dir)
    {
        var visible = SkillTreeData.Nodes
            .Where(n => n.Kind == NodeKind.Move || n.ClusterId == SelCluster.Id)
            .Select(n => n.Id).ToList();
        int i = visible.IndexOf(_selected);
        _selected = visible[(i + dir + visible.Count) % visible.Count];
    }

    // Tree coords (cluster X/Y) -> screen, inside the center panel.
    private Rect2 CenterRect => new(Size.X * 0.255f, 64, Size.X * 0.485f, Size.Y - 140);
    private Vector2 TreePos(float x, float y)
    {
        var r = CenterRect;
        return new Vector2(r.Position.X + (x - 60) / 880f * r.Size.X,
                           r.Position.Y + (y - 120) / 700f * r.Size.Y);
    }
    private Vector2 NodePos(NodeDef n)
    {
        var c = SkillTreeData.Cluster(n.ClusterId);
        return TreePos(c.X + n.DX, c.Y + n.DY);
    }
    private string NodeAt(Vector2 p)
    {
        string best = null; float bestD = 30;
        foreach (var n in SkillTreeData.Nodes)
        {
            if (n.Kind != NodeKind.Move && n.ClusterId != SelCluster.Id) continue;
            float d = NodePos(n).DistanceTo(p);
            if (d < bestD) { bestD = d; best = n.Id; }
        }
        return best;
    }

    private void Text(string t, Vector2 p, int size, Color c, HorizontalAlignment align = HorizontalAlignment.Left, float width = -1) =>
        DrawString(_font, p, t, align, width, size, c);

    private void Wrap(string t, Vector2 p, float width, int size, Color c, float lineH = 20)
    {
        var words = t.Split(' '); string line = ""; float y = p.Y;
        foreach (var w in words)
        {
            if ((line + " " + w).Length * size * 0.52f > width && line != "")
            { Text(line, new Vector2(p.X, y), size, c); y += lineH; line = w; }
            else line = line == "" ? w : line + " " + w;
        }
        if (line != "") Text(line, new Vector2(p.X, y), size, c);
    }

    public override void _Draw()
    {
        float w = Size.X, h = Size.Y;
        DrawRect(new Rect2(0, 0, w, h), new Color(0.07f, 0.08f, 0.11f));
        Text("Move Selection — Skill Tree", new Vector2(20, 38), 30, new Color(0.92f, 0.85f, 0.6f));
        Text($"Skill points: {_s.Points}    Planner: {(_planner ? "ON (all revealed)" : "off")}    Filter: {SkillTreeData.FilterTags[_filter]}    Slot: {SkillTreeData.Slots[_slot]}",
            new Vector2(w * 0.42f, 38), 19, Colors.White);
        DrawPreview(new Rect2(12, 64, w * 0.235f, h - 140));
        DrawTree();
        DrawStats(new Rect2(w * 0.755f, 64, w * 0.235f, h - 140));
        Text(_s.LastMessage, new Vector2(20, h - 62), 18, new Color(0.8f, 0.9f, 0.8f));
    }

    private void DrawTree()
    {
        var r = CenterRect;
        DrawRect(r, new Color(0.10f, 0.11f, 0.15f));
        string tag = SkillTreeData.FilterTags[_filter];
        // Links between adjacent clusters.
        var drawn = new HashSet<string>();
        foreach (var c in SkillTreeData.Clusters)
            foreach (var a in c.Adjacent)
            {
                if (!drawn.Add(string.Join("-", new[] { c.Id, a }.OrderBy(x => x)))) continue;
                var o = SkillTreeData.Cluster(a);
                bool hot = tag != "all" && (SkillTreeData.MatchesFilter(c, tag) || SkillTreeData.MatchesFilter(o, tag));
                DrawLine(TreePos(c.X, c.Y), TreePos(o.X, o.Y),
                    hot ? new Color(0.95f, 0.8f, 0.3f) : new Color(0.35f, 0.38f, 0.45f), hot ? 3 : 1.5f);
            }
        foreach (var c in SkillTreeData.Clusters)
        {
            bool revealed = SkillTreeData.IsRevealed(_s, c, _planner);
            var col = FamilyColors[c.Family];
            var center = TreePos(c.X, c.Y);
            if (!revealed)
            {
                // Silhouette only: family color, no name, no move.
                DrawCircle(center, 26, new Color(col.R, col.G, col.B, 0.18f));
                DrawArc(center, 26, 0, Mathf.Tau, 32, new Color(col.R, col.G, col.B, 0.45f), 2);
                if (SelCluster.Id == c.Id) DrawArc(center, 32, 0, Mathf.Tau, 32, Colors.White, 2);
                continue;
            }
            DrawCircle(center, 40, new Color(col.R, col.G, col.B, 0.10f));
            bool expanded = SelCluster.Id == c.Id;
            foreach (var n in SkillTreeData.Nodes.Where(n => n.ClusterId == c.Id))
            {
                var p = NodePos(n);
                if (n.Kind != NodeKind.Move && !expanded)
                { DrawCircle(p, 4, new Color(col.R, col.G, col.B, 0.5f)); continue; } // minors as dots
                if (n.Kind != NodeKind.Move) DrawLine(center, p, new Color(0.4f, 0.42f, 0.5f), 1.5f);
                float radius = n.Kind switch { NodeKind.Move => 17, NodeKind.Keystone => 15, _ => 11 };
                bool owned = _s.Owned.Contains(n.Id);
                DrawCircle(p, radius, owned ? col : new Color(0.16f, 0.17f, 0.22f));
                DrawArc(p, radius, 0, Mathf.Tau, 32, col, 2.5f);
                if (n.Kind == NodeKind.Keystone)
                    DrawArc(p, radius + 5, 0, Mathf.Tau, 32, new Color(0.95f, 0.8f, 0.3f), 2);
                if (tag != "all" && n.Kind == NodeKind.Move && SkillTreeData.MatchesFilter(c, tag))
                    DrawArc(p, radius + 9, 0, Mathf.Tau, 32, new Color(0.95f, 0.8f, 0.3f), 3);
                if (_selected == n.Id) DrawArc(p, radius + 4, 0, Mathf.Tau, 32, Colors.White, 2.5f);
                Text(n.Kind == NodeKind.Move ? c.Move.Name[..1] : n.Kind == NodeKind.Keystone ? "K" : "+",
                    p + new Vector2(-5, 6), 16, owned ? Colors.Black : Colors.White);
            }
            Text(c.Name, center + new Vector2(-110, -48), 14, col, HorizontalAlignment.Center, 220);
            if (!c.Fundamental && !_s.Taught.Contains(c.Id))
                Text("trainer", center + new Vector2(-110, 62), 13, new Color(0.75f, 0.65f, 0.45f), HorizontalAlignment.Center, 220);
        }
    }

    private void DrawStats(Rect2 r)
    {
        DrawRect(r, new Color(0.10f, 0.11f, 0.15f));
        var c = SelCluster; var n = Selected;
        bool revealed = SkillTreeData.IsRevealed(_s, c, _planner);
        float x = r.Position.X + 16, y = r.Position.Y + 34;
        if (!revealed)
        {
            Text("???", new Vector2(x, y), 30, Colors.White);
            Wrap("An unrevealed discipline. Learn a neighboring cluster, find its trainer, or turn on Planner to see the whole tree.",
                new Vector2(x, y + 36), r.Size.X - 32, 16, new Color(0.75f, 0.78f, 0.85f));
            DrawLoadout(r);
            return;
        }
        Text(n.Name, new Vector2(x, y), 26, new Color(0.92f, 0.85f, 0.6f));
        Text($"{c.Name} · {c.Family}" + (c.Fundamental ? " · known from start" : $" · trainer: {c.Trainer}"),
            new Vector2(x, y + 26), 15, new Color(0.75f, 0.78f, 0.85f));
        Wrap(n.Blurb, new Vector2(x, y + 56), r.Size.X - 32, 16, Colors.White);
        y += 128;
        var m = SkillTreeData.EffectiveStats(_s, c.Move.Id);
        string slot = SkillTreeData.Slots[_slot];
        MoveDef cur = _s.Loadout.TryGetValue(slot, out var curId) ? SkillTreeData.EffectiveStats(_s, curId) : null;
        Text($"vs {slot}: {(cur?.Name ?? "(empty)")}", new Vector2(x, y), 16, new Color(0.8f, 0.85f, 0.95f)); y += 28;
        void Row(string label, float val, float? curVal, bool lowerBetter, string fmt = "0.#")
        {
            Text(label, new Vector2(x, y), 17, new Color(0.8f, 0.82f, 0.88f));
            Text(val.ToString(fmt), new Vector2(x + 170, y), 17, Colors.White);
            if (curVal is { } cv && Math.Abs(cv - val) > 0.001f)
            {
                bool better = lowerBetter ? val < cv : val > cv;
                Text($"{(val > cv ? "+" : "")}{(val - cv).ToString(fmt)}", new Vector2(x + 230, y), 17,
                    better ? new Color(0.4f, 0.95f, 0.45f) : new Color(0.95f, 0.4f, 0.4f));
            }
            y += 26;
        }
        Row("Startup (frames)", m.Startup, cur?.Startup, true, "0");
        Row("Stamina cost", m.Stamina, cur?.Stamina, true);
        Row("Range (m)", m.Range, cur?.Range, false);
        Row("Guard impact", m.GuardImpact, cur?.GuardImpact, false);
        Row("Advantage on hit", m.AdvHit, cur?.AdvHit, false, "0");
        Row("Advantage on guard", m.AdvGuard, cur?.AdvGuard, false, "0");
        Text($"Target height: {m.Height}", new Vector2(x, y + 4), 17, Colors.White); y += 34;
        // Property icons as labeled chips.
        float cx = x;
        foreach (var icon in m.Icons.Concat(m.Tags).Distinct())
        {
            float chipW = icon.Length * 9 + 18;
            DrawRect(new Rect2(cx, y, chipW, 26), new Color(0.2f, 0.23f, 0.32f));
            DrawRect(new Rect2(cx, y, chipW, 26), new Color(0.85f, 0.72f, 0.35f), false, 1.5f);
            Text(icon, new Vector2(cx + 9, y + 18), 15, Colors.White);
            cx += chipW + 8;
            if (cx > r.Position.X + r.Size.X - 90) { cx = x; y += 34; }
        }
        y += 44;
        bool owned = _s.Owned.Contains(n.Id);
        bool can = SkillTreeData.CanBuy(_s, n, out var why);
        Text(owned ? "Known." : can ? $"Buy for {n.Cost} point(s) — Enter." : why,
            new Vector2(x, y), 16, owned ? new Color(0.4f, 0.95f, 0.45f) : new Color(0.95f, 0.8f, 0.5f));
        DrawLoadout(r);
    }

    private void DrawLoadout(Rect2 r)
    {
        float x = r.Position.X + 16, y = r.Position.Y + r.Size.Y - 128;
        Text("Loadout (simplified)", new Vector2(x, y), 18, new Color(0.92f, 0.85f, 0.6f)); y += 26;
        foreach (var slot in SkillTreeData.Slots)
        {
            string move = _s.Loadout.TryGetValue(slot, out var id) ? SkillTreeData.Move(id).Name : "—";
            Text($"{slot}: {move}", new Vector2(x, y), 16,
                slot == SkillTreeData.Slots[_slot] ? Colors.White : new Color(0.7f, 0.73f, 0.8f));
            y += 22;
        }
    }

    // Animated preview: a jointed figure loops the highlighted move against a
    // training dummy. Poses are parametric per move kind; envelope e is the
    // strike (0 = guard, 1 = full extension).
    private void DrawPreview(Rect2 r)
    {
        DrawRect(r, new Color(0.10f, 0.12f, 0.16f));
        var c = SelCluster;
        bool revealed = SkillTreeData.IsRevealed(_s, c, _planner);
        Text(revealed ? c.Move.Name : "???", new Vector2(r.Position.X + 16, r.Position.Y + 32), 24,
            new Color(0.92f, 0.85f, 0.6f));
        if (!revealed)
        {
            Wrap("Unrevealed. The preview plays once this discipline is known of.",
                new Vector2(r.Position.X + 16, r.Position.Y + 64), r.Size.X - 32, 16, new Color(0.75f, 0.78f, 0.85f));
            return;
        }
        float groundY = r.Position.Y + r.Size.Y * 0.82f;
        DrawLine(new Vector2(r.Position.X + 10, groundY), new Vector2(r.Position.X + r.Size.X - 10, groundY),
            new Color(0.4f, 0.43f, 0.5f), 2);
        double phase = _time % 1.4 / 1.4;
        float e = (float)Math.Sin(Math.PI * Math.Min(1, phase * 1.35));
        e = e * e * (3 - 2 * e);
        var m = SkillTreeData.EffectiveStats(_s, c.Move.Id);
        float scale = r.Size.Y / 620f;
        var hip = new Vector2(r.Position.X + r.Size.X * 0.34f, groundY - 150 * scale);
        // Range arc + target-height marker.
        if (m.Range > 0)
            DrawArc(hip, m.Range * 62 * scale, -0.9f, 0.5f, 24, new Color(0.95f, 0.8f, 0.3f, 0.5f), 2);
        // Dummy.
        float dummyX = r.Position.X + r.Size.X * 0.82f;
        var dummyCol = e > 0.88f && m.GuardImpact > 0 ? new Color(0.95f, 0.45f, 0.35f) : new Color(0.55f, 0.45f, 0.35f);
        DrawLine(new Vector2(dummyX, groundY), new Vector2(dummyX, groundY - 190 * scale), dummyCol, 10);
        DrawCircle(new Vector2(dummyX, groundY - 215 * scale), 20 * scale, dummyCol);
        DrawLine(new Vector2(dummyX - 34 * scale, groundY - 150 * scale), new Vector2(dummyX + 34 * scale, groundY - 150 * scale), dummyCol, 8);
        float heightY = m.Height switch { "High" => groundY - 215 * scale, "Low" => groundY - 45 * scale, _ => groundY - 140 * scale };
        DrawLine(new Vector2(dummyX - 44 * scale, heightY), new Vector2(dummyX + 44 * scale, heightY),
            new Color(0.95f, 0.4f, 0.4f, 0.8f), 2);
        Text(m.Height, new Vector2(dummyX - 78 * scale, heightY + 5), 14, new Color(0.95f, 0.55f, 0.5f));

        // Pose parameters per move kind: lean, lead/rear arm reach, kick, crouch, weapon.
        float lean = 0.12f, armL = 0.3f, armR = 0.3f, armLift = 0, kick = 0, kickLift = 0, crouch = 0, shift = 0, weapon = 0, spin = 0;
        switch (c.Move.Anim)
        {
            case AnimKind.Jab: armL = 0.3f + e * 1.5f; shift = e * 14; break;
            case AnimKind.Cross: armR = 0.3f + e * 1.7f; lean += e * 0.25f; shift = e * 20; break;
            case AnimKind.Hook: armL = 0.3f + e * 1.1f; armLift = e * 40; lean += e * 0.15f; break;
            case AnimKind.Uppercut: armR = 0.3f + e * 1.0f; armLift = e * 85; crouch = (1 - e) * 26; break;
            case AnimKind.FrontKick: kick = e * 1.5f; kickLift = e * 70; lean -= e * 0.12f; break;
            case AnimKind.Roundhouse: kick = e * 1.6f; kickLift = e * 40; spin = e * 0.5f; break;
            case AnimKind.ClinchThrow: armL = armR = 0.3f + e * 1.2f; shift = e * 34; lean += e * 0.3f; break;
            case AnimKind.SpearThrust: armL = armR = 0.3f + e * 1.4f; weapon = 190; shift = e * 26; break;
            case AnimKind.StaffSweep: armL = armR = 0.3f + e * 1.0f; weapon = 210; crouch = e * 30; spin = e * 0.7f; break;
            case AnimKind.SwordSlash: armR = 0.3f + e * 1.5f; armLift = 70 - e * 90; weapon = 130; lean += e * 0.2f; break;
            case AnimKind.Vault: hip.Y -= e * 95 * scale; shift = e * 70; armL = armR = 0.3f + e * 0.9f; kick = e * 0.9f; break;
            case AnimKind.WallRun: hip.Y -= e * 120 * scale; shift = e * 55; lean = 0.55f; kick = 0.6f + e * 0.7f; break;
            case AnimKind.Block: armL = armR = 0.55f; crouch = 8; break;
            case AnimKind.Parry: armL = 0.55f + e * 0.75f; armLift = e * 34; shift = e * 8; break;
            case AnimKind.Avoid: shift = -e * 42; lean = -e * 0.35f; crouch = e * 18; break;
        }
        hip.X += shift * scale; hip.Y += crouch * scale;
        var shoulder = hip + new Vector2((float)Math.Sin(lean) * 105, -105 * (float)Math.Cos(lean)) * scale;
        var head = shoulder + new Vector2((float)Math.Sin(lean) * 34, -38) * scale;
        var ink = new Color(0.93f, 0.94f, 0.97f);
        Vector2 Limb(Vector2 from, float angle, float len) =>
            from + new Vector2((float)Math.Sin(angle), (float)Math.Cos(angle)) * len * scale;
        // Legs (rear leg kicks).
        var kneeF = Limb(hip, 0.35f - spin * 0.4f, 78); var footF = new Vector2(hip.X + 42 * scale, groundY);
        if (c.Move.Anim is AnimKind.Vault or AnimKind.WallRun) footF = Limb(kneeF, 0.9f, 78);
        var kneeR = Limb(hip, -0.3f + kick * 0.8f, 78);
        var footR = kick > 0.05f
            ? hip + new Vector2((46 + kick * 95) * scale, (-kickLift + 60 - kick * 55) * scale)
            : new Vector2(hip.X - 46 * scale, groundY);
        DrawLine(hip, kneeF, ink, 9); DrawLine(kneeF, footF, ink, 8);
        DrawLine(hip, kneeR, ink, 9); DrawLine(kneeR, footR, ink, 8);
        DrawLine(hip, shoulder, ink, 11);
        DrawCircle(head, 21 * scale, ink);
        // Arms: angle measured from straight down; reach rotates toward horizontal.
        var elbowL = Limb(shoulder, 0.5f + armL * 0.55f, 62);
        var handL = elbowL + new Vector2(armL * 44, -armLift - armL * 26) * scale;
        var elbowR = Limb(shoulder, 0.2f + armR * 0.55f, 62);
        var handR = elbowR + new Vector2(armR * 44, -armLift * 0.7f - armR * 26) * scale;
        DrawLine(shoulder, elbowL, ink, 8); DrawLine(elbowL, handL, ink, 7);
        DrawLine(shoulder, elbowR, ink, 8); DrawLine(elbowR, handR, ink, 7);
        if (weapon > 0)
        {
            var grip = c.Move.Anim == AnimKind.SwordSlash ? handR : handL;
            var tip = grip + new Vector2(weapon * (0.55f + e * 0.45f), c.Move.Anim == AnimKind.StaffSweep ? 46 : -14) * scale;
            DrawLine(grip - new Vector2(weapon * 0.25f, 0) * scale, tip, new Color(0.85f, 0.72f, 0.35f), 5);
        }
        Text("Preview loops the highlighted move", new Vector2(r.Position.X + 16, r.Position.Y + r.Size.Y - 16),
            14, new Color(0.65f, 0.68f, 0.75f));
    }

    // Scripted capture for screenshots + clip frames:
    // godot --resolution 1600x900 --path . res://demo/skilltree/skill_tree.tscn -- --skilltree-capture=<dir>
    private async void CaptureStep()
    {
        _captureFrame++;
        int f = _captureFrame;
        void Shot(string name)
        {
            if (!_shotsDone.Add(f)) return;
            var img = GetViewport().GetTexture().GetImage();
            img.SavePng($"{_captureDir}/{name}.png");
        }
        switch (f)
        {
            case 30: Shot("01-hidden-tree"); break;
            case 70: _selected = "fist.move"; Train(); break;
            case 110: Shot("02-trainer-taught"); Buy(); Assign(); break;
            case 150: Shot("03-bought-and-assigned"); _selected = "fist.minor0"; break;
            case 190: Shot("04-expanded-cluster"); _planner = true; _selected = "parry.keystone"; break;
            case 230: Shot("05-planner-parry-keystone"); _planner = false; _filter = 1; _selected = "roundhouse.move"; break;
            case 270: Shot("06-filter-low-roundhouse"); break;
        }
        if (f <= 300 && f % 2 == 0)
        {
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            System.IO.Directory.CreateDirectory($"{_captureDir}/frames");
            GetViewport().GetTexture().GetImage().SavePng($"{_captureDir}/frames/{f / 2:D4}.png");
        }
        if (f == 310) GetTree().Quit(0);
    }
}
