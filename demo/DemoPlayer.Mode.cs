using System;
using System.Linq;
using Godot;
using ParkourClasses;
using ParkourMovement;

// Debug and normal play, and the health kits.
public partial class DemoPlayer
{
    public HealthKits Kits { get; private set; }
    public const string HealAction = "heal";
    private static readonly Stat[] AllStats = Enum.GetValues<Stat>();
    private static readonly Vector3[] KitSpots = [Arena + new Vector3(8f, -0.1f, 2f), SwordYard + new Vector3(4.5f, -0.1f, 1f)];

    private int[] _own;       // what they were before debug mode
    public PerfStrip Strip { get; private set; }     // the counter at the top left, with the DEBUG mark at its end
    public bool TestNumbers { get; set; }            // agility, speed and the move limits in small print under it

    private void SetUpMode()
    {
        GameMode.StartIn(GetTree().CurrentScene);
        if (GameMode.Debug) _lineUp = EveryWeapon;
        if (!InputMap.HasAction(ButtonMap.Id(HealAction)))
        {
            InputMap.AddAction(HealAction, 0.5f);
            InputMap.ActionAddEvent(HealAction, new InputEventKey { PhysicalKeycode = Key.J, Device = -1 });
            InputMap.ActionAddEvent(HealAction, new InputEventJoypadButton { ButtonIndex = JoyButton.DpadUp, Device = -1 });
        }
        AddChild(Kits = new HealthKits { Classes = Classes, Action = "" });     // ReadHeal asks for it
        Kits.Started += () => { Flash("Patching up"); HitSounds.Play("seize", GlobalPosition + Vector3.Up, -8f, 1.3f); };
        Kits.Finished += () => Flash("Patched up");
        Kits.Refused += why => { Flash(why); Classes.Say(why); };
        Kits.Stopped += why => Flash($"Kit put away: {why.ToLower()}");
        AddChild(new KitInHand { Kits = Kits, Ik = Weapons.Ik, Skeleton = Weapons.Skeleton });
        foreach (var at in KitSpots) GetParent().CallDeferred(Node.MethodName.AddChild, new HealthKitPickup { Position = at, Player = this });

        AddChild(Strip = new PerfStrip { Name = "PerfStrip" });
        SceneTuning.GraphicsDirector.Ensure(this);
        Hud.OffsetTop += PerfStrip.Height;      // the counter has the first line

        GameMode.Changed += ApplyMode;
        TreeExiting += () => GameMode.Changed -= ApplyMode;
        ApplyMode();
    }

    public bool ShowsDebug => Strip.Debug && Strip.Allowed;

    private void ApplyMode()
    {
        bool debug = GameMode.Debug;
        var self = Classes.Self;
        if (debug)
        {
            _own ??= AllStats.Select(s => self.Stats[s] - self.Stats.Rested[s]).ToArray();      // a night's rest can run out meanwhile
            self.Wounds.Reset();
            self.HealInside();
            foreach (var stat in AllStats) self.Stats[stat] = CharacterStats.Max;
        }
        else if (_own is { } own)
        {
            for (int i = 0; i < AllStats.Length; i++) self.Stats[AllStats[i]] = own[i] + self.Stats.Rested[AllStats[i]];
            _own = null;
        }
        self.Endless = Kits.Infinite = Classes.Items.Infinite = Weapons.InfiniteAmmo = Weapons.InfiniteKnives = RangerKit.EndlessArrows = debug;
        if (!debug) Weapons.Restock();
        Pad.ShowStatus = Strip.Debug = debug;
    }

    private const float HoldToHeal = 0.35f;
    private bool _healShared, _healTapped;      // on one button with the mode and the button layout, as the pad's D-pad up comes; let go early this frame
    private bool _healWas, _otherWas;           // down last frame
    private float _healHeld;

    // By itself the health kit's button works at once. Sharing one, a tap is left to the other action and holding it heals
    private void ReadHeal(float dt)
    {
        _healTapped = false;
        bool heal = Input.IsActionPressed(ButtonMap.Id(HealAction)), other = Input.IsActionPressed(ButtonMap.Id("freerun"));
        bool pressed = heal && !_healWas, together = other && !_otherWas;
        (_healWas, _otherWas) = (heal, other);
        if (Classes.BladeHeld) { _healShared = false; return; }
        if (pressed)
        {
            _healShared = together;
            _healHeld = 0f;
            // In the story a wound is seen to by hand, on its own screen; elsewhere the kit does it all
            if (_healShared) { }
            else if (Story && Classes.Self.IsAlive) WoundCareScreen.Open(this);
            else Kits.TryUse();
        }
        if (!_healShared) return;
        if (!heal) (_healShared, _healTapped) = (false, _healHeld < HoldToHeal);
        else if (_healHeld < HoldToHeal && (_healHeld += dt) >= HoldToHeal && Classes.Kit is not BardKit { Playing: true }) Kits.TryUse();
    }

    private void HoldMode()
    {
        if (GameMode.Debug) Motor.RestoreStamina();
        Pad.HideBars = GameMode.InCity;
        Animator.Meter.Always = !GameMode.InCity;
        Animator.Meter.Hidden = GameMode.InCity;
    }
}
