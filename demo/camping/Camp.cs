using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using ParkourClasses;

// The player's camp in the open world: choosing where a tent goes, the tent that stands, its bed, and sleeping until morning. One stands at
// a time. It is kept in the options file, section "camp", so it is still there after quitting.
public partial class Camp : Node3D
{
    public const float WagonReach = 8f, FightReach = 40f;
    private const string Section = "camp";
    private const float Gap = 1.6f, Uneven = 0.35f, Room = 0.35f;      // to the door from the player; of the ground; clear around the tent, m
    private const float Dark = 0.6f, Asleep = 0.7f;      // s

    public OpenWorld World { get; init; }
    public TentKind Pitching { get; private set; }          // being placed now
    public string Trouble { get; private set; } = "";       // why it can't go where it is shown. Empty when it can
    public TentKind Standing => _tent?.Kind;
    public bool HasBed => _tent?.HasBed ?? false;
    public bool Sleeping { get; private set; }
    public bool Busy => _work != null;                      // the player is setting it up, packing it or laying the bed
    public CampWork Work => _work;
    public TentModel Tent => _tent;
    public TentDecor Decor { get; private set; }            // what stands in it besides the bed
    public CampYard Yard { get; private set; }              // and around it
    public DecorScreen Decorating { get; private set; }
    public CampSeat Sitting { get; private set; }
    public static float LookReach = 5f;                     // m to the tent from which looking at it opens it. 0: only from inside

    private TentModel _tent, _preview;
    private CampWork _work;
    private bool _inside;
    private readonly HashSet<string> _furnished = new();    // tents whose bed goes up with them
    private readonly Dictionary<string, string> _decor = new(), _yards = new();     // what each tent had in and around it last, TentDecor.Text
    private float _looked;
    private ulong _rose;                                    // when the player got up, so the same press doesn't sit them down again
    private DemoPlayer Player => World.Player;
    private CharacterStats.Extra Rested => Player.Classes.Self.Stats.Rested;

    public override void _Ready()
    {
        Stall();
        // On the player, so nothing else is nearer while a place is being chosen
        _place = new Interactable { Name = "PitchHere", Prompt = () => Trouble == "" ? $"Pitch the {Lower(Pitching)} here" : $"Not here: {Trouble}", Act = Pitch, Enabled = () => Pitching != null, AnchorHeight = 2.1f };
        Player.AddChild(_place);
        World.Wagon.AddChild(new Interactable { Name = "Pavilion", Prompt = () => "Unload the pavilion", Act = () => Begin(TentKind.Great), AnchorHeight = 1.2f, Range = 3f, Position = new(0f, 0f, 2.6f),
            Enabled = () => Standing == null && Pitching == null && !World.Wagon.Occupied && !World.Wagon.Fallen && !TownArea.Holds(Player.GlobalPosition) });
        Restore();
    }
    private Interactable _place;

    private static string Lower(TentKind kind) => kind == null ? "" : kind.Name.ToLower();

    // ---------- where the tents come from ----------
    private void Stall()
    {
        var stall = new Node3D { Name = "CampStall", Position = new(101.6f, Land.Level(101.6f, 118.5f), 118.5f), Rotation = new(0f, -Mathf.Pi / 2f, 0f) };
        AddChild(stall);
        YardSign.Box(stall, new(0f, 0.7f, 0f), new(2.6f, 0.08f, 0.8f), YardSign.Wood);
        foreach (float side in new[] { -1.15f, 1.15f }) YardSign.Box(stall, new(side, 0.33f, 0f), new(0.1f, 0.66f, 0.7f), YardSign.WoodDark);
        YardSign.Collide(stall, new(0f, 0.37f, 0f), new BoxShape3D { Size = new(2.6f, 0.74f, 0.8f) });
        foreach (var (kind, x) in new[] { (TentKind.Small, -0.75f), (TentKind.Traveller, 0.55f) })
        {
            var pack = PackKind.Named(kind.Id);
            var roll = TentModel.Rolled(kind);
            roll.Position = new(x, 0.74f - PackKind.Around(roll).Position.Y, 0f);
            stall.AddChild(roll);
            stall.AddChild(new Interactable { Name = kind.Id, Called = kind.Name, Position = new(x, 0f, 0f), AnchorHeight = 1.5f,
                Prompt = () => Player.Has(kind.Id) ? $"Put the {Lower(kind)} back" : $"Take the {Lower(kind)}",
                Act = () => { if (Player.Has(kind.Id)) Player.Discard(kind.Id); else if (Player.Pocket(pack)) Player.Found(kind.Name); else Player.Flash("No room in the pack"); },
                Enabled = () => Player.HasPack && Pitching == null && Standing != kind });
            _rolls[kind.Id] = roll;
        }
    }
    private readonly Dictionary<string, Node3D> _rolls = new();

    // ---------- choosing the place ----------
    // Null when it began, or what is in the way of it
    public string Begin(TentKind kind)
    {
        if (Busy) return "busy";
        if (Standing != null) return Say($"Pack up the {Lower(Standing)} first");
        if (Player.Ride != null) return Say("Not while riding");
        Cancel();
        Pitching = kind;
        AddChild(_preview = new TentModel { Name = "Preview", Kind = kind, Preview = true });
        Aim();
        return null;
    }

    private string Say(string what) { Player.Flash(what); return what; }

    public void Cancel()
    {
        Pitching = null;
        _preview?.QueueFree();
        _preview = null;
    }

    // In front of the player, its door toward them
    private void Aim()
    {
        Vector3 ahead = (-Player.GlobalBasis.Z with { Y = 0f }).Normalized();
        Vector3 at = Player.GlobalPosition + ahead * (Gap + Pitching.Out.Y);
        _preview.GlobalTransform = new(new Basis(Vector3.Up, Mathf.Atan2(-ahead.X, -ahead.Z)), at);
        Trouble = WhyNot(Pitching, ref at) ?? "";
        _preview.GlobalPosition = at;
        _preview.Tint(Trouble == "");
    }

    private string WhyNot(TentKind kind, ref Vector3 at)
    {
        if (kind.Pavilion && World.Wagon.GlobalPosition.DistanceTo(at) > WagonReach + kind.Out.Y) return "too far from the wagon";
        if (InFight()) return "a fight is near";
        var space = GetWorld3D().DirectSpaceState;
        var turn = _preview.GlobalBasis;
        float low = float.MaxValue, high = float.MinValue;
        bool ground = true;
        float x = kind.Out.X, z = kind.Out.Y;
        foreach (var corner in new Vector3[] { new(0f, 0f, 0f), new(-x, 0f, -z), new(x, 0f, -z), new(-x, 0f, z), new(x, 0f, z) })
        {
            Vector3 from = at + turn * corner;
            if (TownArea.Holds(from)) return "too close to town";
            Vector3 local = from - World.GlobalPosition;
            if (!Land.Inside(local, 4f)) return "too far out";
            var ray = PhysicsRayQueryParameters3D.Create(from + Vector3.Up * 1.2f, from + Vector3.Down * 3f, 1);
            ray.Exclude = [Player.GetRid()];
            var hit = space.IntersectRay(ray);
            if (hit.Count == 0 || !((Node)hit["collider"].AsGodotObject()).IsInGroup("ground")) { ground = false; continue; }
            float y = hit["position"].AsVector3().Y;
            (low, high) = (Mathf.Min(low, y), Mathf.Max(high, y));
        }
        if (low <= high && low - World.GlobalPosition.Y < OpenWorld.WaterAt + 0.05f) return "the ground is wet";
        if (high - low > Uneven) return "the ground is not flat";
        if (ground) at.Y = high;
        // From above the unevenness up to the ridge, with room for the ropes
        float tall = kind.Top - Uneven;
        var box = new PhysicsShapeQueryParameters3D { Shape = new BoxShape3D { Size = new((kind.Out.X + Room) * 2f, tall, (kind.Out.Y + Room) * 2f) }, Transform = new(turn, at + Vector3.Up * (Uneven + tall * 0.5f)),
            CollisionMask = 1 | Combatant.FighterLayer, Exclude = [Player.GetRid()] };
        if (!ground || space.IntersectShape(box, 1).Count > 0) return "something is in the way";
        return null;
    }

    public bool InFight() => World.Fights().Any(at => at.DistanceTo(Player.GlobalPosition) < FightReach);

    public void Pitch()
    {
        if (Pitching == null || Busy) return;
        Aim();
        if (Trouble != "") { Player.Flash($"Not here: {Trouble}"); return; }
        var (kind, at) = (Pitching, _preview.Transform);
        Cancel();
        if (!kind.Pavilion) Player.Discard(kind.Id);
        Stand(kind, at, false);
        Player.HitSounds.Play("seize", _tent.GlobalPosition, 0f, 0.7f);
        Keep();
        Do(CampWork.Job.Pitch);
    }

    // The player does it by hand, step by step. With a fight near there is no time for that, and it is done at once
    private void Do(CampWork.Job job, Action then = null)
    {
        void Over() { _work = null; then?.Invoke(); }
        AddChild(_work = new CampWork { Name = "Work", Player = Player, Tent = _tent, Decor = Decor, Yard = Yard, Doing = job, Then = Over, Hurry = InFight, Wagon = World.Wagon });
        if (InFight()) _work.Skip();
    }

    // ---------- the tent ----------
    // Known: as it was saved, so the yard is where it was
    private void Stand(TentKind kind, Transform3D at, bool known)
    {
        AddChild(_tent = new TentModel { Name = "Tent", Kind = kind, Transform = at });
        _tent.HasBed = _furnished.Contains(kind.Id);
        _inside = false;
        _tent.AddChild(Decor = new TentDecor { Name = "Decor", Tent = kind });
        Decor.Read(_decor.GetValueOrDefault(kind.Id, ""));
        _tent.AddChild(Yard = new CampYard { Name = "Yard", Tent = kind, Player = Player });
        Yard.Read(_yards.GetValueOrDefault(kind.Id, ""), known);
        Seats();
        _tent.AddChild(new Interactable { Name = "Decorate", Position = new(-kind.Out.X + kind.Bevel * 0.5f, 0f, kind.Out.Y - kind.Bevel * 0.5f), AnchorHeight = 1.3f, Range = 1.5f, Prompt = () => "Decorate the camp", Act = Decorate,
            Enabled = () => !_inside && Free && Pitching == null });
        _tent.AddChild(new Interactable { Name = "Furnish", Position = new(kind.Floor.X * 0.5f - 0.25f, 0f, kind.Floor.Y * 0.5f - 0.3f), AnchorHeight = 1.3f, Range = 1f, Prompt = () => "Furnish the tent", Act = Furnish,
            Enabled = () => _inside && !Busy && !Sleeping && Decorating == null });
        _tent.AddChild(new Interactable { Name = "BedUse", Position = kind.BedAt, AnchorHeight = 0.9f, Range = 2f, Enabled = () => _inside && !Sleeping && !Busy, Act = UseBed,
            Prompt = () => !HasBed ? $"Lay out the {kind.BedName} to sleep here" : InFight() ? "Can't sleep: a fight is near" : "Sleep until morning" });
        _tent.AddChild(new Interactable { Name = "PackUp", Position = new(kind.Out.X - kind.Bevel * 0.5f, 0f, kind.Out.Y - kind.Bevel * 0.5f), Range = 1.5f, Enabled = () => !_inside && Pitching == null && Free, Act = () => PackUp(),
            Prompt = () => $"Pack up the {Lower(kind)}" });
    }

    // ---------- furnishing it ----------
    public void Furnish() => Open(Decor);
    public void Decorate() => Open(Yard);
    private bool Free => !Busy && !Sleeping && Decorating == null && Sitting == null;

    private void Open(TentDecor what)
    {
        if (_tent == null || !Free) return;
        if (InFight()) { Player.Flash("Not now: a fight is near"); return; }
        AddChild(Decorating = new DecorScreen { Name = "DecorScreen", Camp = this, Player = Player, Decor = what });
    }

    // Every log has its own button
    private void Seats()
    {
        foreach (var placed in Yard.All.Where(p => p.Kind.Sits))
        {
            var log = Yard.NodeOf(placed);
            if (!log.HasNode("Sit")) log.AddChild(new Interactable { Name = "Sit", Called = "Log seat", AnchorHeight = 0.8f, Range = 1.5f, Prompt = () => "Sit down", Act = () => Sit(log), Enabled = () => Free && Pitching == null && Engine.GetPhysicsFrames() - _rose > 15 });
        }
    }

    public void Sit(Node3D seat)
    {
        if (!Free) return;
        if (InFight()) { Player.Flash("Not now: a fight is near"); return; }
        Player.Eat();
        Player.Mend();
        AddChild(Sitting = new CampSeat { Name = "CampSeat", Player = Player, Seat = seat, High = DecorKind.SeatAt, Hurry = InFight, Then = () => { Sitting = null; _rose = Engine.GetPhysicsFrames(); } });
    }

    public void AddGhost(Node3D ghost) => _tent.AddChild(ghost);
    public void Furnished() { Seats(); Keep(); }
    public void DecorClosed()
    {
        Decorating = null;
        if (_tent == null || !IsInstanceValid(Player)) return;
        // Something may have been put where the player stood
        Vector3 at = _tent.ToLocal(Player.GlobalPosition);
        if (Yard.Blocks(new(at.X, at.Z))) Player.GlobalPosition = _tent.ToGlobal(new(0f, at.Y + 0.1f, Standing.Out.Y + 0.7f));
        if (Holds(Player.GlobalPosition) && !Decor.Free(new(at.X, at.Z))) Player.GlobalPosition = _tent.ToGlobal(new(Decor.ByTheDoor.X, at.Y, Decor.ByTheDoor.Y));
    }

    public static string Told(Dictionary<Stat, int> worth) => string.Join(", ", worth.OrderBy(w => w.Key).Select(w => $"{w.Key} +{w.Value}"));

    // ---------- the day after ----------
    private void Rest(Dictionary<Stat, int> worth) { foreach (var stat in Enum.GetValues<Stat>()) Rested[stat] = worth.GetValueOrDefault(stat); }

    // A morning comes, slept or not: what the last night gave is over
    public void NewDay() { Rest(new()); Keep(); }

    private void UseBed()
    {
        if (Busy) return;
        if (HasBed) { Sleep(); return; }
        _tent.HasBed = true;
        _furnished.Add(Standing.Id);
        Player.HitSounds.Play("card_hand", _tent.GlobalPosition, -4f, 0.8f);
        Keep();
        Do(CampWork.Job.Bed);
    }

    public bool PackUp()
    {
        if (!Free || Standing is not { } kind) return false;
        if (kind.Pavilion ? World.Wagon.GlobalPosition.DistanceTo(_tent.GlobalPosition) > WagonReach + kind.Out.Y : !Player.Pocket(PackKind.Named(kind.Id)))
        {
            Player.Flash(kind.Pavilion ? "Bring the wagon closer" : "No room in the pack");
            return false;
        }
        Unveil(false);
        Player.HitSounds.Play("card_hand", _tent.GlobalPosition, 0f, 0.6f);
        Do(CampWork.Job.Pack, () => { (_decor[_tent.Kind.Id], _yards[_tent.Kind.Id]) = (Decor.Text, Yard.Text); _tent.QueueFree(); _tent = null; (Decor, Yard) = (null, null); Player.Found($"{kind.Name} packed up"); Keep(); });
        return true;
    }

    private bool Holds(Vector3 global)
    {
        Vector3 at = _tent.ToLocal(global);
        return Standing.Covers(new(at.X, at.Z)) && at.Y > -0.5f && at.Y < Standing.Wall;
    }

    private static bool CutsAway => SystemRegistry.IsOn("tent-cutaway");

    // Whether the player has looked at the tent from close by, for a moment. It closes as slowly
    private bool LookedAt(float dt)
    {
        Vector3 at = _tent.ToLocal(Player.GlobalPosition);
        var camera = Player.Camera.Camera;
        var (most, kind) = (LookReach, Standing);
        Vector3 eye = _tent.ToLocal(camera.GlobalPosition), far = _tent.ToLocal(camera.GlobalPosition - camera.GlobalBasis.Z * 30f);
        bool looks = most > 0f && (new Vector2(Mathf.Abs(at.X), Mathf.Abs(at.Z)) - kind.Out).Max(Vector2.Zero).Length() < most
            && new Aabb(new(-kind.Out.X, 0f, -kind.Out.Y), new(kind.Out.X * 2f, kind.Top, kind.Out.Y * 2f)).IntersectsSegment(eye, far);
        _looked = Mathf.Clamp(_looked + (looks ? dt : -dt), 0f, 0.4f);
        return _tent.Open && !_inside ? _looked > 0f : _looked >= 0.4f;
    }

    private bool _past;
    // Inside or not. The camera passes through the canvas only while that is cut away
    private void Unveil(bool inside)
    {
        _inside = inside;
        bool on = inside && CutsAway;
        if (_past == on) return;
        _past = on;
        if (on) Player.Camera.Arm.AddExcludedObject(_tent.Body.GetRid()); else Player.Camera.Arm.RemoveExcludedObject(_tent.Body.GetRid());
    }

    public override void _PhysicsProcess(double delta)
    {
        foreach (var (id, roll) in _rolls) roll.Visible = !Player.Has(id) && Standing?.Id != id;
        if (_tent != null && !Busy && Decorating == null)
        {
            Unveil(Holds(Player.GlobalPosition));
            bool looked = LookedAt((float)delta);
            _tent.CutAway(CutsAway && (_inside || looked));
        }
        if (Pitching == null) return;
        if (Player.Ride != null || !Player.Classes.Self.IsAlive || (!Pitching.Pavilion && !Player.Has(Pitching.Id))) Cancel(); else Aim();
    }

    public override void _Input(InputEvent e)
    {
        if (Pitching == null || GetTree().Paused || !e.IsActionPressed("ui_cancel")) return;
        Cancel();
        GetViewport().SetInputAsHandled();
    }

    // ---------- sleeping ----------
    // Health, stamina and wounds are made good, and it is morning. False when it can't be done here
    public bool Sleep()
    {
        if (!Free || !HasBed) return false;
        if (InFight()) { Player.Flash("Can't sleep: a fight is near"); return false; }
        Sleeping = true;
        Player.Eat();       // supper before bed, and the gear seen to
        Player.Mend();
        GetTree().Paused = true;
        var night = new CanvasLayer { Name = "Night", Layer = 70, ProcessMode = ProcessModeEnum.Always };
        var black = new ColorRect { Color = Colors.Black, Modulate = Colors.Transparent };
        AddChild(night);
        night.AddChild(black);
        black.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.FullRect);
        var tween = night.CreateTween();
        tween.TweenProperty(black, "modulate", Colors.White, Dark);
        tween.TweenCallback(Callable.From(() => { Player.Classes.Self.Restore(); World.WakeTo(Segment.Morning); Rest(Decor.Worth); Keep(); }));
        tween.TweenInterval(Asleep);
        tween.TweenProperty(black, "modulate", Colors.Transparent, Dark);
        tween.TweenCallback(Callable.From(() => { night.QueueFree(); GetTree().Paused = Sleeping = false; if (Decor.Worth is { Count: > 0 } worth) Card(worth); else Player.Flash("Morning. Rested and healed"); }));
        return true;
    }

    // What the night gave, for long enough to read
    private void Card(Dictionary<Stat, int> worth)
    {
        GetNodeOrNull("MorningCard")?.Free();
        var layer = new CanvasLayer { Name = "MorningCard", Layer = 40 };
        var panel = new PanelContainer { Modulate = Colors.Transparent, MouseFilter = Control.MouseFilterEnum.Ignore };
        var margin = new MarginContainer();
        foreach (string side in new[] { "left", "right", "top", "bottom" }) margin.AddThemeConstantOverride("margin_" + side, 18);
        var lines = new VBoxContainer();
        AddChild(layer);
        layer.AddChild(panel);
        panel.AddChild(margin);
        margin.AddChild(lines);
        void Line(string text, int size, Color color)
        {
            var label = new Label { Text = text, HorizontalAlignment = HorizontalAlignment.Center };
            label.AddThemeFontSizeOverride("font_size", size);
            label.AddThemeColorOverride("font_color", color);
            lines.AddChild(label);
        }
        Line("Morning. Rested and healed", 24, Colors.White);
        foreach (var (stat, by) in worth.OrderBy(w => w.Key))
            Line($"{stat} +{by}   {string.Join(", ", Decor.All.Where(p => p.Kind.Stat == stat).Select(p => p.Kind.Name.ToLower()).Distinct())}", 20, new(1f, 0.85f, 0.45f));
        Line("Until tomorrow morning", 15, new(0.75f, 0.78f, 0.82f));
        panel.SetAnchorsAndOffsetsPreset(Control.LayoutPreset.CenterTop, Control.LayoutPresetMode.Minsize, 90);
        panel.GrowHorizontal = Control.GrowDirection.Both;
        var tween = layer.CreateTween();
        tween.TweenProperty(panel, "modulate", Colors.White, 0.3f);
        tween.TweenInterval(6f);
        tween.TweenProperty(panel, "modulate", Colors.Transparent, 0.6f);
        tween.TweenCallback(Callable.From(layer.QueueFree));
    }

    // ---------- kept ----------
    private void Keep()
    {
        if (Decor != null && _tent != null) (_decor[Standing.Id], _yards[Standing.Id]) = (Decor.Text, Yard.Text);
        OptionsStore.WriteSection(Section, new()
        {
            ["decor"] = string.Join("|", _decor.Select(d => $"{d.Key}={d.Value}")),
            ["yard"] = string.Join("|", _yards.Select(d => $"{d.Key}={d.Value}")),
            ["rested"] = string.Join(",", Enum.GetValues<Stat>().Where(s => Rested[s] != 0).Select(s => $"{s}:{Rested[s]}")),
            ["tent"] = Standing?.Id ?? "", ["at"] = _tent?.Position ?? Vector3.Zero, ["yaw"] = _tent?.Rotation.Y ?? 0f, ["beds"] = string.Join(",", _furnished),
        });
    }

    private void Restore()
    {
        var saved = OptionsStore.ReadSection(Section);
        if (saved.TryGetValue("beds", out var beds)) _furnished.UnionWith(beds.AsString().Split(',').Where(id => TentKind.Named(id) != null));
        foreach (var (key, into) in new[] { ("decor", _decor), ("yard", _yards) })
            if (saved.TryGetValue(key, out var all))
                foreach (string one in all.AsString().Split('|'))
                    if (one.Split('=') is [var id, var text] && TentKind.Named(id) != null) into[id] = text;
        if (saved.TryGetValue("rested", out var rested))
            Rest(rested.AsString().Split(',').Select(one => one.Split(':')).Where(b => b.Length == 2 && Enum.TryParse<Stat>(b[0], out _)).ToDictionary(b => Enum.Parse<Stat>(b[0]), b => Mathf.Clamp(b[1].ToInt(), 0, DecorKind.Most)));
        if (!saved.TryGetValue("tent", out var tent) || TentKind.Named(tent.AsString()) is not { } kind || !saved.TryGetValue("at", out var at) || !saved.TryGetValue("yaw", out var yaw)) return;
        Stand(kind, new(new Basis(Vector3.Up, yaw.AsSingle()), at.AsVector3()), true);
        // Never both in the pack and standing
        Callable.From(() => { if (IsInsideTree() && Standing == kind && Player.Has(kind.Id)) Player.Discard(kind.Id); }).CallDeferred();
    }

    public override void _ExitTree()
    {
        if (Sleeping) GetTree().Paused = false;
        if (!IsInstanceValid(Player)) return;
        Rest(new());        // it counts only here, and is kept for the next visit
        if (_past && _tent != null) Player.Camera.Arm.RemoveExcludedObject(_tent.Body.GetRid());
        _place?.QueueFree();
    }
}
