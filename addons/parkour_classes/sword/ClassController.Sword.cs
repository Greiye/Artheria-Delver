using System.Collections.Generic;
using Godot;
using ParkourMovement;
using ParkourWeapons;

namespace ParkourClasses;

// The sword any class can draw in its combat stance. Holding LT gives the right stick, or the mouse, to the blade, and RT swings from where it is,
// harder when it is kept down. While LT is down a player has nothing else but the feet (BladeHeld). Let go of, X swings, B breaks a lock, RT
// does nothing and the class has the rest. Whoever has a Pad swings with X.
public partial class ClassController
{
    public const string SwordAction = "shared_sword", SteerAction = "sword_steer", SwingAction = "sword_swing", StrikeAction = "sword_strike", BreakAction = "sword_break";
    public const float MouseSteer = 0.006f;     // of the way from the middle to the edge, for each pixel

    [Export] public StringName LookUpAction { get; set; } = "look_up";
    [Export] public StringName LookDownAction { get; set; } = "look_down";
    [Export] public float FetchTime { get; set; } = 3f;             // seconds before a sword knocked away is back at the hip

    public Sword Sword { get; } = new();
    public Sword Off { get; } = new() { Left = true };              // the left one of a pair (SteeredWeapon.Twin), drawn with the other
    // The steered weapons this character owns, the one in Sword.Item among them. The draw button's tap brings that one out, holding it offers these
    public List<WeaponItem> Carried { get; } = [SteeredWeapon.Sword.Item()];
    public const float HoldToChoose = 0.25f;                        // seconds
    public bool Choosing { get; private set; }                      // the draw button is held: the host shows Carried, and calls Hold with the pick once this is false again
    public bool OfferMore { get; set; }                             // the host has something else to pick there
    public bool HandTaken { get; set; }                             // the host's: an orb in it. Nothing is steered, and a tap of the draw button swaps it for the weapon
    private float _drawHeld = -1f;
    public bool SwordOut { get; private set; }                      // chosen over the class's own weapons
    public float SwordGone { get; private set; }                    // seconds
    public bool Steering => BladeHeld || QuickHands || (Sword.Drawn && Sword.Steering);          // the look belongs to the blade
    public bool SwordTakes(PadSlot slot) => BladeHeld || (slot == PadSlot.RT && BladeOut) || VerbOn(slot) != null;
    private bool BladeOut => Shares && Sword.Drawn && KitHasButtons && !Kit.HandsFull;
    private static bool SteerHeld => Input.IsActionPressed(IdOf(PadSlot.LT)) || (InputMap.HasAction(SteerAction) && Input.IsActionPressed(SteerAction));
    // The player has LT down with something to steer, a weapon or the fists or feet: LT, RT and the two sticks are all there is. Not for whoever is held, or has the blades bound
    public bool BladeHeld => ((BladeOut && Bound == null) || FistsReady) && !HandTaken && Self.HeldBy == null && SteerHeld;
    public bool OnKeys { get; set; }            // mouse and keyboard: the swing stays on X's left button as well, which is free there
    // A player's LT steers whatever a mix has there
    private PadSlot? SwordOn(PadSlot verb) => Shares && verb == PadSlot.LT ? verb : Kit.SwordOn(verb);
    private PadSlot? VerbOn(PadSlot slot)
    {
        if (!Sword.Drawn || !KitHasButtons || Kit.HandsFull) return null;
        foreach (var verb in Verbs) if (SwordOn(verb) == slot && Claims(verb)) return verb;
        return null;
    }
    private static readonly PadSlot[] Verbs = [PadSlot.LT, PadSlot.B, PadSlot.X];
    private bool Claims(PadSlot verb) => verb switch
    {
        PadSlot.LT => true,
        PadSlot.X => Kit.Fences || Sword.Steering || Sword.IsBusy || !(IsHeld(Kit.ActionOn(PadSlot.RT) ?? Unused) || IsHeld(Kit.ActionOn(PadSlot.LB) ?? Unused)),
        PadSlot.B => Sword.Other != null || Off.Other != null,
        _ => false,
    };

    // What to listen to for one of them, wherever the class has it
    private string ListensTo(PadSlot verb, string action) => SwordOn(verb) is not { } slot ? Unused : slot == verb ? action : Kit.ActionOn(slot);

    // In or out of the hand without a word, for a class whose own weapon it is
    internal void WearSword(bool on)
    {
        if (on ? SwordGone > 0f || !InCombat || SwordOut : !SwordOut) return;
        if (!on) Sword.Cancel();
        SwordOut = on;
    }

    private Vector2 _mouseSpot;
    private bool _byMouse;

    public static void BindSword()
    {
        BindItems();
        PadLayout.Register(SwordAction, JoyButton.DpadRight, key: Key.Key4, use: ParkourMovement.ButtonUse.ClassMoving | ParkourMovement.ButtonUse.ClassFighting);
        PadLayout.Register(SteerAction, PadSlot.LT);
        PadLayout.Register(SwingAction, PadSlot.X);
        PadLayout.Register(StrikeAction, PadSlot.RT);
        PadLayout.Register(BreakAction, PadSlot.B);
    }

    private void ReadySword()
    {
        BindSword();
        Sword.Fighter = Self;
        Self.Sword = Sword;
        AddChild(Sword);
        Sword.Disarmed += won => { if (!won) (SwordOut, SwordGone) = (false, SwordBack); };
        Sword.Swung += _ => _quiet = 0f;
        Sword.Met += (_, _, _) => _quiet = 0f;
        (Off.Fighter, Off.Pair, Sword.Pair) = (Self, Sword, Off);
        AddChild(Off);
        Off.Swung += _ => _quiet = 0f;
        Off.Met += (_, _, _) => _quiet = 0f;
    }

    // Swaps the class's own weapons for the sword, or back. Drawing it begins the combat stance
    public void ToggleSword()
    {
        if (Kit == null || !Able || SwordGone > 0f || Carried.Count == 0) return;
        SwordOut = !(SwordOut && InCombat);
        if (!SwordOut) { Perform("sword_away", 0.5f); return; }
        if (!InCombat) Draw();
        Striker.Cancel();
        Weapons?.Draw(Weapon.None);
    }

    // One of Carried into the hand, or null to put whatever is out away
    public void Hold(WeaponItem item)
    {
        if (item == null) { if (SwordOut && InCombat) ToggleSword(); return; }
        if (Kit == null || !Able || SwordGone > 0f || !Carried.Contains(item)) return;
        if (Sword.Item != item)
        {
            Sword.Drawn = false;        // away, so that the next one is heard coming out
            Sword.Item = item;
        }
        if (!(SwordOut && InCombat)) ToggleSword();
    }

    // The class's own (ClassKit.OwnBlade), carried for as long as it is that class
    public WeaponItem OwnBlade { get; private set; }

    private void TakeOwnBlade(SteeredWeapon kind)
    {
        if (OwnBlade?.Id == kind?.Id) return;
        if (OwnBlade != null)
        {
            Carried.RemoveAll(i => i.Id == OwnBlade.Id);
            if (Sword.Kind.Id == OwnBlade.Id) Sword.Item = Carried.Count > 0 ? Carried[0] : SteeredWeapon.Sword.Item();
        }
        OwnBlade = kind?.Item();
        if (OwnBlade == null) return;
        Carried.Insert(0, OwnBlade);
        Sword.Item = OwnBlade;
    }

    // Only these and the class's own, the first of them in the hand
    public void Carry(params WeaponItem[] items)
    {
        if (OwnBlade != null && Lacks == null && !System.Array.Exists(items, i => i.Id == OwnBlade.Id)) items = [OwnBlade, .. items];
        if (SwordOut) { Sword.Cancel(); SwordOut = false; }
        Carried.Clear();
        Carried.AddRange(items);
        if (items.Length > 0) Sword.Item = items[0];
    }

    // A tap draws or puts away. Held, with more than one to pick from, it is for choosing
    private void ReadDraw(float dt)
    {
        var action = ButtonMap.Id(SwordAction);
        if (Pad != null || Kit.NonCombat || BladeHeld || !InputMap.HasAction(action)) { (Choosing, _drawHeld) = (false, -1f); return; }
        if (Input.IsActionJustPressed(action)) _drawHeld = 0f;
        if (_drawHeld < 0f) return;
        if (Input.IsActionPressed(action))
        {
            Choosing = (_drawHeld += dt) >= HoldToChoose && (Carried.Count > 0 || OfferMore) && Able && SwordGone <= 0f;
            return;
        }
        if (!Choosing && !AtPeace) ToggleSword();
        (Choosing, _drawHeld) = (false, -1f);
    }

    // The host sends mouse movement here while Steering, instead of turning the camera
    public void SteerBy(Vector2 pixels)
    {
        _byMouse = true;
        _mouseSpot = (_mouseSpot + new Vector2(pixels.X, -pixels.Y) * MouseSteer).LimitLength(1f);
    }

    private void TickSword(float dt)
    {
        if (Kit.Fences && Pad != null) Wear();
        if (SwordGone > 0f && !Self.MissesWeapon && (SwordGone = Mathf.Max(0f, SwordGone - dt)) <= 0f && (Kit.Fences || Sword.Kind.Tied) && InCombat && Lacks == null) SwordOut = true;
        ReadDraw(dt);
        // A broken sword arm, or crawling, puts it away
        if (SwordOut && (Self.Limp(BodyZone.RightArm) || Self.Crawling || (Self.HasSmall && Self.Parts.Gone(Small.RightHand))))
        {
            SwordOut = false;
            if (_worn) (_worn, Self.Armed, Self.Holding) = (false, false, null);
        }
        Sword.Drawn = SwordOut && InCombat && Self.IsAlive;
        if (!Sword.Drawn) { Sword.Steering = Off.Steering = Off.Drawn = false; return; }
        if (Weapons is { IsRaised: false } && Weapons.Current != Weapon.None) Weapons.Draw(Weapon.None);

        Sword.Able = KitHasButtons && (Motor.FreeToAct || (Kit.Fences && Motor.IsDashing)) && !Striker.IsBusy && _recover <= 0f && !Kit.HandsFull && Shover is not { IsShoving: true };
        bool was = Sword.Steering;
        Sword.Steering = Sword.Able && (Shares ? SteerHeld : Buttons?.IsHeld(PadSlot.LT) ?? Input.IsActionPressed(ListensTo(PadSlot.LT, SteerAction)));
        if (Sword.Steering)
        {
            StayInCombat();
            if (!was) _mouseSpot = Sword.Spot;
            Vector2 stick = Pad != null ? Pad.Look : InputMap.HasAction(LookUpAction) && InputMap.HasAction(LookLeftAction) ? Input.GetVector(LookLeftAction, LookRightAction, LookDownAction, LookUpAction) : Vector2.Zero;
            if (Pad != null || stick.Length() > 0.15f) _byMouse = false;
            Sword.Steer = Throwing ? Vector2.Zero : _byMouse ? _mouseSpot : stick;
        }
        var swings = Twins(dt);
        Sword.Readied = Off.Readied = Throwing ? new(-0.42f, 1.62f, 0.12f) : Threw > 0f ? new(-0.16f, 1.42f, -0.6f) : null;
        Sword.Pressing = Off.Pressing = Sword.Steering && Shares && !Throwing && (Input.IsActionPressed(StrikeAction) || (OnKeys && Input.IsActionPressed(ListensTo(PadSlot.X, SwingAction))));
        bool swing = (Shares && (Sword.Steering || Bound != null) && (Input.IsActionJustPressed(StrikeAction) || (OnKeys && Input.IsActionJustPressed(ListensTo(PadSlot.X, SwingAction)))))
            || (!BladeHeld && (!Shares || Bound != null) && Claims(PadSlot.X) && (Buttons?.IsPressed(PadSlot.X) ?? Input.IsActionJustPressed(ListensTo(PadSlot.X, SwingAction))));
        if (Sword.Able && swing && !Throwing) { StayInCombat(); swings.Swing(); _offNext = swings != Off; }
        if (Sword.Able && Claims(PadSlot.B) && (Buttons?.IsPressed(PadSlot.B) ?? Input.IsActionJustPressed(ListensTo(PadSlot.B, BreakAction)))) (Sword.Other == null && Off.Other != null ? Off : Sword).Break();
        if (Sword.Other != null || Off.Other != null) StayInCombat();
        Self.Guarding = false;
        Sword.Tick(dt);
        Off.Tick(dt);
    }

    public static readonly Vector2 TwinGuard = new(0.25f, 0.2f);    // where the knife that isn't steered waits, on its own side
    private bool _offSteered, _offNext;

    // With one in each hand, the stick's left half is the left one's and the right half the right one's. The other keeps its guard.
    // Which of them the swing button is for: the one steered, or each in turn while the stick is in the middle
    private Sword Twins(float dt)
    {
        Off.Drawn = Sword.Kind.Twin;
        if (!Off.Drawn) { Off.Steering = false; return Sword; }
        if (Off.Item != Sword.Item) Off.Item = Sword.Item;
        (Off.Familiarity, Off.Able, Off.Steering, Off.Called) = (Sword.Familiarity, Sword.Able, Sword.Steering, Sword.Called is { } called ? (new(-called.From.X, called.From.Y), called.Part, called.Spot) : null);
        if (!Sword.Steering) return Bound ?? (_offNext ? Off : Sword);
        Vector2 stick = Sword.Steer;
        if (Mathf.Abs(stick.X) > 0.15f) _offSteered = stick.X < 0f;
        (Sword.Steer, Off.Steer) = _offSteered ? (TwinGuard, new Vector2(-stick.X, stick.Y)) : (stick, TwinGuard);
        return Bound ?? (stick.Length() <= 0.35f ? _offNext ? Off : Sword : _offSteered ? Off : Sword);
    }
    private Sword Bound => Sword.Other != null ? Sword : Off.Other != null ? Off : null;

    // An enemy's sword can be taken from its hand like any other. It has another at the hip
    private void Wear()
    {
        if (Self.Holding != null && Self.Holding == Sword.Item && Self.Armed && Self.IsAlive) return;
        if (_worn && Sword.Drawn && Self.IsAlive)
        {
            if (Sword.Kind.Tied) { (SwordOut, SwordGone) = (false, ReelTime); Sword.Yank(); }
            else (SwordOut, SwordGone, Sword.Item) = (false, FetchTime, Sword.Item.Another(true));
        }
        _worn = SwordOut && InCombat && Self.IsAlive;
        (Self.Armed, Self.Holding) = _worn ? (true, Sword.Item) : (false, null);
    }
    private bool _worn;

    private float SwordPace => !Sword.Drawn ? 1f : Sword.Other != null ? 0.15f : Sword.IsBusy ? CombatControls.RootScale : Sword.Steering ? 0.35f : 1f;

    // What the sword has a button for, or null when it hasn't
    public string SwordLabel(PadSlot slot) => slot == PadSlot.LB && BladeHeld && Items is { HasAny: true } ? Throwing ? "Let go: throw" : $"Hold: throw a {Items.Now.Name.ToLower()}" : FeetTake && slot == PadSlot.RB ? StickPush < StillBelow ? HopText : InCombat ? FightingLayout.StepText : "" : BladeHeld && !Sword.Drawn ? slot == PadSlot.LT ? null : slot == PadSlot.RT || (OnKeys && slot == PadSlot.X) ? LimbStrike(LimbSpot) + (LimbSpot.Length() > 0.35f ? ". Hold: power" : "") : ""
        : QuickHands && (slot == PadSlot.RT || (OnKeys && slot == PadSlot.X)) ? LimbStrike(LimbSpot)
        : HandTaken && slot is PadSlot.LT or PadSlot.RT or PadSlot.X ? ""
        : FistsReady && slot == PadSlot.LT ? Bare.Path is KickPath ? "Hold: steer your kicks" : "Hold: steer your fists" : BladeHeld && (slot == PadSlot.RT || (OnKeys && slot == PadSlot.X)) ? Sword.Steer.Length() > 0.35f ? "Swing. Hold: power swing" : "Thrust"
        : BladeOut && slot == PadSlot.RT ? Bound != null ? SwordLabel(PadSlot.X) : "" : BladeHeld && slot != PadSlot.LT ? "" : VerbOn(slot) switch
    {
        null => null,
        PadSlot.LT => Sword.Kind == SteeredWeapon.Sword ? "Hold: steer the Spectrum Blade" : $"Hold: steer the {Sword.Kind.Name.ToLower()}",
        PadSlot.B => Sword.IsCaught ? "" : Sword.HasCaught ? "Disarm" : "Shove free",
        _ => Sword.IsLocked ? "Mash: push" : Sword.IsCaught ? "Mash: pull free" : Shares ? "" : Sword.Steering ? "Swing from there" : "Swing",
    };

    public string SwordStatus => Sword.IsLocked ? $"Blades locked, {(Sword.Lean >= 0f ? "winning" : "losing")}" : Sword.IsCaught ? "Your blade is caught" : Sword.HasCaught ? "Their blade is caught" : null;
}
