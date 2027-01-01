using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using ParkourMovement;

namespace ParkourClasses;

// The player's fighting layout: the same buttons for every class, turned into the class's own before its kit hears them. Enemies and allies, who have
// a Pad, never use it, nor does a mix of classes
public partial class ClassController
{
    public bool Fighting { get; private set; }                      // off: the class's own buttons, the specialized layout
    public bool HasFightingLayout => Pad == null && Kit is not (null or MixKit) && FightingLayout.Of(Kit.Definition.Name) != null;
    public event Action LayoutChanged;

    public const float HoldToRoll = 0.15f;                          // RB held this long goes on from the step into a roll
    private const float OnFrom = 1.6f, OnFor = 0.63f, RollSafe = 0.12f;       // that roll: metres, seconds, seconds untouchable on top of the step's

    private static readonly PadSlot[] Slots = Enum.GetValues<PadSlot>();
    private static StringName[] _slotIds;                           // a string for each query would be garbage every frame
    private readonly VirtualPad _turned = new();
    private readonly FightMove[] _sent = new FightMove[Slots.Length];       // what each button went down as. It stays that until it is let go
    private FightingLayout _layout;

    // The four buttons of a player on the shared controls. They hold skills, which is whatever of the class's is no blow: a blow is steered (ClassController.Shared.cs).
    // Each is where the class had it if that was one of the four, and the ones it had behind RT held fill what is left
    private readonly Dictionary<PadSlot, FightMove> _bar = new();
    private static readonly Dictionary<string, Dictionary<PadSlot, FightMove>> Bars = new();     // as the player left them, by class
    public IReadOnlyDictionary<PadSlot, FightMove> Bar => _bar;
    public static List<FightMove> SkillsOf(string name)
    {
        var all = new List<FightMove>();
        if (FightingLayout.Of(name) is not { } layout) return all;
        foreach (var from in new[] { layout.Plain, layout.Skills })
            foreach (var slot in FightingLayout.SkillSlots)
                if (from.GetValueOrDefault(slot) is { Own: OwnMove.None } move && !(move.Home is { } home && AlwaysStrikes(name, home)) && !all.Contains(move)) all.Add(move);
        return all;
    }
    public static Dictionary<PadSlot, FightMove> FirstBar(string name)
    {
        var bar = new Dictionary<PadSlot, FightMove>();
        if (FightingLayout.Of(name) is not { } layout) return bar;
        var skills = SkillsOf(name);
        var free = FightingLayout.SkillSlots.ToList();
        foreach (var slot in FightingLayout.SkillSlots)
            if (layout.Plain.GetValueOrDefault(slot) is { } move && skills.Remove(move)) { bar[slot] = move; free.Remove(slot); }
        foreach (var move in skills.Take(free.Count)) { bar[free[0]] = move; free.RemoveAt(0); }
        return bar;
    }
    public string SkillText(FightMove move) => (move.Pick >= 0 ? Kit.QuickText(move.Pick) : null) ?? move.Text ?? Kit.TextFor(move.Home.Value);
    // One that is on another of the four already changes places with what was here. Null empties the button
    public void PutOnBar(PadSlot slot, FightMove move)
    {
        var was = _bar.GetValueOrDefault(slot);
        if (move != null) foreach (var other in _bar.Where(b => b.Value == move && b.Key != slot).Select(b => b.Key).ToList()) { if (was != null) _bar[other] = was; else _bar.Remove(other); }
        if (move == null) _bar.Remove(slot); else _bar[slot] = move;
        Bars[Kit.Definition.Name] = new(_bar);
        LetGo();
        LayoutChanged?.Invoke();
    }
    public void FirstSkills() { Bars.Remove(Kit.Definition.Name); FillBar(); LetGo(); LayoutChanged?.Invoke(); }
    private void FillBar()
    {
        _bar.Clear();
        if (_layout == null) return;
        foreach (var (slot, move) in Bars.GetValueOrDefault(Kit.Definition.Name) ?? FirstBar(Kit.Definition.Name)) _bar[slot] = move;
    }
    private bool _powered;                                          // the class's RT is down for its skills, for as long as the player's is
    private float _shoveWaits, _stepHeld = -1f;
    private Vector3 _stepWay;

    // Who presses the class's buttons, when it isn't the player directly
    private VirtualPad Buttons => Pad ?? (Fighting ? _turned : null);
    public bool SteersByStick => Kit is { SteersLimbs: true } && !Fighting && !Shares;    // the right stick is this class's limbs, never the camera or the target

    public void UseFighting(bool on)
    {
        on &= HasFightingLayout;
        if (Fighting == on) return;
        LetGo();
        Fighting = on;
        _layout = on ? FightingLayout.Of(Kit.Definition.Name) : null;
        FillBar();
        Kit?.ForgetPresses();
        if (Pad == null) Self.Guarding = false;
        LayoutChanged?.Invoke();
    }

    private void LetGo()
    {
        _turned.UpAll();
        _turned.EndFrame();
        Array.Clear(_sent);
        (_powered, _shoveWaits, _stepHeld) = (false, 0f, -1f);
    }

    private static StringName IdOf(PadSlot slot) => (_slotIds ??= Array.ConvertAll(Slots, s => new StringName(PadLayout.ActionOf(s))))[(int)slot];
    private static bool Down(PadSlot slot) => Input.IsActionPressed(IdOf(slot));
    // RT with LT held is a shooter's trigger
    private bool Triggered => _layout.Shoots && Down(PadSlot.LT);
    private bool SkillsHeld => Fighting && !Shares && KitHasButtons && Down(PadSlot.RT) && !BladeOut && !Triggered && Sword.Other == null && !Kit.TakesOver(PadSlot.RT);

    private void ReadFighting()
    {
        if (!Fighting) return;
        if (!InCombat) { LetGo(); return; }
        _turned.EndFrame();
        // Skills that are the class's own with its RT held build up from the moment the player's goes down
        bool power = _layout.Powers && SkillsHeld;
        if (power && !_powered) _turned.Down(PadSlot.RT); else if (_powered && !power) _turned.Up(PadSlot.RT);
        _powered = power;
        foreach (var slot in Slots)
        {
            bool pressed = Input.IsActionJustPressed(IdOf(slot)), closed = Muted(slot) || BladeHeld || (slot == PadSlot.RB && FeetTake) || (slot == ContextSlot && ContextTakes);
            if (_sent[(int)slot] is { } was && (pressed || closed || !Down(slot))) { _sent[(int)slot] = null; LetGoOf(was); }
            if (pressed && !closed) Send(slot);
        }
    }

    private void LetGoOf(FightMove move)
    {
        if (move.Power && !_powered) _turned.Up(PadSlot.RT);
        if (move.Home is not { } home || (home == PadSlot.RT && _powered)) return;
        foreach (var other in _sent) if (other?.Home == home) return;
        _turned.Up(home);
    }

    private void Send(PadSlot slot)
    {
        if (On(slot, SkillsHeld) is not { } move) return;
        if (IsLocked(slot, move)) { Say($"Not learned: {move.Text ?? Kit.QuickText(move.Pick) ?? Kit.TextFor(HomeOf(move).Value)}"); return; }
        // One thing in the hands: a skill of a class that has its own tool there puts a steered weapon away first
        if (Shares && SwordOut && !ReferenceEquals(move, Same[(int)slot]) && (Kit.Prop != KitProp.None || Kit.OwnTrigger || move.Home == PadSlot.LT)) ToggleSword();
        if (move.Pick >= 0 && !Kit.QuickPick(move.Pick)) return;
        _sent[(int)slot] = move;
        if (move.Own == OwnMove.Shove) _shoveWaits = ClassKit.PressMemory;
        if (move.Home is not { } home) return;
        if (move.Power && !_powered) _turned.Down(PadSlot.RT);      // the class's own with its RT held
        _turned.Up(home);
        _turned.Down(home);
    }

    private static readonly FightMove[] Same = Array.ConvertAll(Slots, s => new FightMove(s));

    // What a button is just now. Its own self in the middle of a parkour move, in a hold or a list to pick from, with the blades bound, and for a drawn sword
    private FightMove On(PadSlot slot, bool skills) => Meant(slot, skills) is { } move && !(Shares && !Kit.TakesOver(slot) && (move.Own == OwnMove.Shove || (move.Own == OwnMove.Guard && !Kit.OwnTrigger) || ((!ReferenceEquals(move, Same[(int)slot]) || !KitHasButtons) && move.Home is { } home && Shut(Kit, home)))) ? move : null;
    private FightMove Meant(PadSlot slot, bool skills)
    {
        var same = Same[(int)slot];
        if (BladeHeld && SwordLabel(slot) is "" or null) return null;
        if (!KitHasButtons || Sword.Other != null || Kit.TakesOver(slot)) return same;
        if (skills && Array.IndexOf(FightingLayout.SkillSlots, slot) >= 0) return _layout.Skills.TryGetValue(slot, out var skill) ? skill : null;
        if (slot == PadSlot.RB && FeetTake) return null;
        if (slot == PadSlot.RB || SwordTakes(slot)) return same;
        if (slot == PadSlot.RT) return Triggered ? same : null;
        if (Shares && Array.IndexOf(FightingLayout.SkillSlots, slot) >= 0) return _bar.GetValueOrDefault(slot);
        return _layout.Plain.TryGetValue(slot, out var plain) ? plain : null;
    }

    // What the class calls the button the player's stands for, for forgetting a press of it
    private void ForgetButton(PadSlot slot) => Kit.Forget(Fighting && _sent[(int)slot]?.Home is { } home ? home : slot);

    // What a button does at this moment, for the screen
    public string FightText(PadSlot slot)
    {
        if (FeetTake && slot == PadSlot.RB) return SwordLabel(slot);
        // LT steers for everyone whose own trigger it isn't, whatever the class had there
        if (Shares && slot == PadSlot.LT && !Kit.OwnTrigger && !Kit.TakesOver(slot) && KitHasButtons) return SwordLabel(slot) ?? "";
        if (On(slot, SkillsHeld) is { } move)
        {
            if (IsLocked(slot, move)) return Unlearned;
            if (ReferenceEquals(move, Same[(int)slot]) && SwordLabel(slot) is { } blade) return blade;
            if (slot == PadSlot.RB && !Kit.TakesOver(slot) && Kit is not BoxerKit) return FightingLayout.StepText;
            return SkillText(move);
        }
        return slot switch { PadSlot.A => "Duck", PadSlot.RT when !Shares && Array.Exists(FightingLayout.SkillSlots, s => On(s, true) != null) => "Skills (hold)", _ => "" };
    }

    // The moves some classes have none of their own for, after the class has had its turn
    private void TickOwnMoves(float dt)
    {
        if (!InCombat || (!Fighting && !Shares)) return;
        if (Fighting && _layout.Plain[PadSlot.LT].Own == OwnMove.Guard) Self.Guarding = _sent[(int)PadSlot.LT]?.Own == OwnMove.Guard && CanAct;
        if (_shoveWaits > 0f)
        {
            _shoveWaits -= dt;
            if (CanAct) { _shoveWaits = 0f; StayInCombat(); Self.Guarding = false; Self.Using = null; Striker.Begin(FighterKit.Shove); }
        }
        if (_stepHeld < 0f) return;
        if (!Down(PadSlot.RB) || !Motor.IsDashing || Self.Stunned > 0f) { _stepHeld = -1f; return; }
        if ((_stepHeld += dt) < HoldToRoll) return;
        _stepHeld = -1f;
        if (!Motor.TryRollOutOfStep(_stepWay, OnFrom * (Self.Tired ? DodgeRules.TiredReach : 1f), OnFor)) return;
        Self.Invulnerable = Mathf.Max(Self.Invulnerable, 0f) + RollSafe;
    }

    // A step has begun, which goes on into a roll if the button stays down
    internal void Stepped(Vector3 way) { if (Fighting || Shares) (_stepHeld, _stepWay) = (0f, way); }
}
