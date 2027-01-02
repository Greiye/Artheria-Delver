using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using ParkourMovement;

namespace ParkourClasses;

// What every combat class of the player has in common. LT held steers the weapon, the fists or the feet with the right stick, and RT strikes from there,
// harder when it is kept down. A boxer who is locked on punches without LT too (QuickHands). No button strikes by itself. RB is the feet: a step or a roll toward the left stick, and with that at rest a duck,
// or kept down a jump. LB is the skills (ClassController.Skills.cs).
// Guns, bows, spells, grabs and throws keep the class's own buttons. Whoever has a Pad keeps all of theirs.
public partial class ClassController
{
    // Off, every class has the buttons it was made with, as those who have a Pad do. The suites under tests/ press those
    public static bool SharedControls { get; set; } = !OS.GetCmdlineArgs().Any(a => a.Contains("res://tests/"));
    public bool Shares => SharedControls && Pad == null && Kit is { NonCombat: false };

    public const float StillBelow = 0.15f;                          // of the left stick: RB ducks or jumps rather than steps
    public const float TapFor = 0.2f, FullAfter = 0.7f;             // seconds RB is down: up to the first it is a duck, from there a jump, by the second the highest
    public const float PowerJumpMost = 1.25f;                        // times a plain jump's speed
    private const float StrikeMemory = 0.25f;

    private bool FistsReady => Shares && KitHasButtons && !Sword.Drawn && !Kit.HandsFull && !AimsOwn && !Self.Crawling;

    // A boxer locked on with R3 doesn't need the guard up first: the right stick aims and RT punches, quicker than out of the guard. Nothing is blocked
    // meanwhile, no punch grows into a strong one, and whoever hits them in the middle of one hits harder
    public const float QuickWindUp = 0.75f, QuickOpen = 1.3f;       // times a punch's wind-up, and times the damage taken during it
    public bool QuickHands => Kit is BoxerKit && FistsReady && Fighting && !SteerHeld && !_steerLock && FacesTarget && !Throwing && !ChoosingItem && _skillHeld < 0f && !HandTaken && Self.HeldBy == null;
    private bool _quick;                                            // the punch under way is one of those

    private SteeredWeapon Bare => _kicksLow && Kit.KicksLow ? TaekwondoKit.Legs : Kit.SteersBody ?? GlovePath.Kind;
    private bool _kicksLow;                                         // the stick is in the lower half, where a class with both has its kicks
    private static bool IsLow(Vector2 spot) => spot.Y < -0.3f && spot.Length() > 0.35f;
    // The lower half of the stick as the whole of a leg's: straight down is the front kick, out to a side from there a roundhouse, higher the nearer the middle line
    private static Vector2 KickSpot(Vector2 spot) => new(spot.X, spot.Y + 0.75f);
    private bool _lent;                                             // LT brought the weapon out, in place of the class's own tool
    private float _hopHeld = -1f, _hopPower = -1f, _strikeWaits;
    private bool _leftNext, _leftLimb;
    private float _onOneLeg;

    // Before anything hears its buttons
    private void TickShared(float dt, Vector3 wishDir)
    {
        TickItems(dt);
        if (!Shares || !InCombat)
        {
            (_strikeWaits, _lent, _steerLock) = (0f, false, false);      // or the next lock would be let go of as if LT had made it
            if (LooseFeet) TickFeet(dt, wishDir); else _hopHeld = -1f;
            return;
        }
        LendSword();
        LockToSteer();
        TickFeet(dt, wishDir);
    }

    // The right stick has the weapon while LT is down, so it can't turn the view: whoever is nearest in sight is faced for that long, and the next one
    // when they fall. Locked on with R3 before, it stays so after
    [Export] public float SteerLockRange { get; set; } = 10f;
    private bool _steerLock;
    private void LockToSteer()
    {
        if (!BladeHeld)
        {
            if (_steerLock && !Sword.IsBusy && !Off.IsBusy && !LimbsBusy) (Target, _hadTarget, _steerLock) = (null, false, false);
            return;
        }
        if (Target != null) return;
        float near = SteerLockRange;
        foreach (var foe in Foes(SteerLockRange))
        {
            float far = Distance(foe) + (foe.Yielded > 0f || foe.Routed ? 100f : 0f);
            if (far < near && Striker.CanSee(foe)) (Target, near) = (foe, far);
        }
        (_hadTarget, _steerLock) = (Target != null, Target != null);
    }

    // A class that fights with weapons has the one it carries in hand from the moment LT goes down
    private void LendSword()
    {
        if (_lent && SwordOut && !SteerHeld && !Sword.IsBusy && !Off.IsBusy && Kit.Prop != KitProp.None) SwordOut = _lent = Sword.Drawn = false;
        if (SwordOut || Carried.Count == 0 || SwordGone > 0f || !FistsReady || Kit.SteersBody != null || !SteerHeld || !Able || Self.Limp(BodyZone.RightArm) || _disarmed > 0f) return;
        if (Kit.SteersWith is { } own && Carried.Find(i => SteeredWeapon.Of(i).Id == own) is { } fits) Sword.Item = fits;
        else if (!Carried.Contains(Sword.Item)) Sword.Item = Carried[0];
        Striker.Cancel();
        Weapons?.Draw(ParkourWeapons.Weapon.None);
        SwordOut = _lent = Sword.Drawn = true;
    }

    // --- RB

    public bool FeetTake => LooseFeet || (Shares && KitHasButtons && !Kit.TakesOver(PadSlot.RB));
    // Weapons away it ducks and charges a jump all the same, for those to whom the pad's button is no flip. On the keyboard that key crouches
    private bool LooseFeet => OnlyTrained && !Trained && !InCombat && Shares && !OnKeys && !Kit.NonCombat && Upright;
    public float HopCharge => _hopHeld <= TapFor ? 0f : Mathf.Clamp((_hopHeld - TapFor) / (FullAfter - TapFor), 0f, 1f);
    public const string HopText = "Duck. Hold: charge a jump";

    private void TickFeet(float dt, Vector3 wishDir)
    {
        var button = IdOf(PadSlot.RB);
        if (!FeetTake || !Able || !Motor.FreeToAct || !Self.Body.IsOnFloor() || Self.Crawling || Self.Rooted > 0f) { _hopHeld = -1f; return; }
        bool still = StickPush < StillBelow || wishDir.LengthSquared() < 0.01f;
        if (Input.IsActionJustPressed(button) && !Muted(PadSlot.RB))
        {
            if (!still) { _hopHeld = -1f; if (InCombat) Kit.StepAside(wishDir); return; }
            _hopHeld = 0f;
        }
        if (_hopHeld < 0f) return;
        if (Input.IsActionPressed(button)) { _hopHeld += dt; StayInCombat(); return; }
        bool tap = _hopHeld < TapFor;
        _hopPower = tap ? -1f : HopCharge;
        _hopHeld = -1f;
        if (tap) { if (CanDodge && Avoiding == Avoid.None) Kit.TryDuck(); return; }
        if (Self.Wounds.LegsHurt == 2 || LimbsBusy || Sword.IsBusy || Off.IsBusy) _hopPower = -1f;
    }

    // The host asks once a frame, and leaves the ground with this many times its own jump
    public bool TakeHop(out float speed)
    {
        speed = Mathf.Lerp(1f, PowerJumpMost, Mathf.Max(_hopPower, 0f));
        bool now = _hopPower >= 0f && (InCombat || LooseFeet) && Self.Body.IsOnFloor();
        _hopPower = -1f;
        return now;
    }

    // --- RT with a fist or a foot

    private static bool SteerPressed => Input.IsActionJustPressed(IdOf(PadSlot.LT)) || (InputMap.HasAction(SteerAction) && Input.IsActionJustPressed(SteerAction));
    private bool StrikeDown => !Throwing && (Input.IsActionPressed(StrikeAction) || (OnKeys && Input.IsActionPressed(SwingAction)));
    private bool StrikePressed => !Throwing && (Input.IsActionJustPressed(StrikeAction) || (OnKeys && Input.IsActionJustPressed(SwingAction)));

    private static Vector2 Aside(Vector2 spot) => spot with { X = Mathf.Abs(spot.X) };

    // Which punch or kick RT is from this spot of the stick, (1, 0) the player's right
    public static PunchKind PunchFrom(Vector2 spot) => spot.Length() <= 0.35f ? PunchKind.Jab : Mathf.Abs(spot.X) >= 0.5f ? PunchKind.Hook : spot.Y > 0f ? PunchKind.Overhand : PunchKind.Uppercut;

    public string LimbStrike(Vector2 spot)
    {
        string side = spot.X < 0f ? "Left" : "Right";
        if (Kit.KicksLow) { if (IsLow(spot)) spot = KickSpot(spot); else return Fist(); }
        else if (Bare.Path is not KickPath) return Fist();
        return KickPath.KindFrom(Aside(spot)) == LegKick.Round ? $"{side} {KickPath.Name(Aside(spot)).ToLower()}" : KickPath.Name(Aside(spot));
        string Fist() => PunchFrom(spot) switch { PunchKind.Hook => spot.Y < -0.35f ? $"{side} body hook" : $"{side} hook", PunchKind.Overhand => "Overhand", PunchKind.Uppercut => "Uppercut", _ => _leftNext ? "Jab" : "Cross" };
    }
    public event Action<string> LimbStruck;                         // LimbStrike of what has just been thrown
    // How far the one under way is toward being a strong one, 0 to 1
    public float LimbPower => LimbsBusy && (Limb.IsBusy ? Limb : OffLimb) is var limb ? limb.Work.Strong ? 1f : limb.Waiting : 0f;
    public Vector2 LimbSpot { get; private set; }                   // where the stick has them
    public bool SteersFists => (BladeHeld || QuickHands) && !Sword.Drawn && Bare.Path is GlovePath;
    public bool SteersFeet => BladeHeld && !Sword.Drawn && Bare.Path is KickPath;

    private SteeredWeapon SharedLimb => FistsReady && (SteerHeld || QuickHands || LimbsBusy || _strikeWaits > 0f) ? Bare : null;

    private void SteerLimbs(float dt)
    {
        bool held = SteerHeld, quick = QuickHands, fists = Limb.Kind.Path is GlovePath;
        Limb.Pressing = OffLimb.Pressing = held && StrikeDown;
        if (held || quick)
        {
            if (held) { StayInCombat(); Self.Guarding = false; }
            Vector2 stick = Throwing ? Vector2.Zero : LookStick * new Vector2(1f, -1f);
            if (stick.Length() > 0.15f || quick) _byMouse = false;
            LimbSpot = _byMouse ? _mouseSpot : stick.Length() > 0.15f ? stick.LimitLength(1f) : Vector2.Zero;
            if (Kit.KicksLow && !LimbsBusy && IsLow(LimbSpot) != _kicksLow)
            {
                _kicksLow = !_kicksLow;
                fists = !_kicksLow;
                Limb.Become(Bare); OffLimb.Become(Bare);
            }
            if (Mathf.Abs(LimbSpot.X) > 0.15f && !LimbsBusy) _leftLimb = LimbSpot.X < 0f;
        }
        else (LimbSpot, _mouseSpot) = (Vector2.Zero, Vector2.Zero);
        if (fists)
        {
            // Both hands in the way of that side and height: the one on that side goes out to it, the other comes part of the way
            Vector2 s = LimbSpot;
            (Limb.Steer, OffLimb.Steer) = (new(s.X > 0f ? s.X : s.X * 0.4f, s.Y), new(s.X < 0f ? -s.X : -s.X * 0.4f, s.Y));
            Limb.Steering = OffLimb.Steering = held || s != Vector2.Zero;      // at rest the hands are where the stance has them
        }
        else foreach (bool left in new[] { false, true })
        {
            var leg = LimbOn(left);
            bool this_ = left == _leftLimb && LimbSpot != Vector2.Zero;
            leg.Steer = this_ ? LegSpot : Vector2.Zero;
            leg.Steering = this_ || leg.Spot.Length() > 0.1f;       // still on its way down
        }
        Limb.Parries = OffLimb.Parries = Limb.Blocks = OffLimb.Blocks = held;
        if (!LimbsBusy) _quick = false;
        Self.Opened = _quick ? QuickOpen : 1f;
        // Nobody stands on one leg for long
        _onOneLeg = !fists && LimbSpot.Length() > 0.3f ? _onOneLeg + dt : 0f;
        if (_onOneLeg > TaekwondoKit.FreeOnOneLeg && !LimbsBusy) Self.Unbalance(TaekwondoKit.OneLegCosts * dt, 0f);

        _strikeWaits = (held || quick) && StrikePressed ? StrikeMemory : _strikeWaits - dt;
        if (_strikeWaits <= 0f || !Limb.Able) return;
        bool aimed = Mathf.Abs(LimbSpot.X) > 0.15f, hand = aimed ? LimbSpot.X < 0f : fists ? _leftNext : _leftLimb;
        if (!LimbOn(hand).CanCut || LimbOn(!hand).State is SwordState.WindUp or SwordState.Swing) return;
        _strikeWaits = 0f;
        LimbStruck?.Invoke(LimbStrike(LimbSpot));
        if (fists) { Punch(hand, LimbSpot); _leftNext = !hand; }
        else Kick(hand, LegSpot.Length() <= 0.35f ? Vector2.Zero : LegSpot);
    }
    private Vector2 LegSpot => Aside(Kit.KicksLow ? KickSpot(LimbSpot) : LimbSpot);

    private void Punch(bool left, Vector2 spot)
    {
        var kind = PunchFrom(spot);
        if (kind == PunchKind.Jab && !left) kind = PunchKind.Cross;
        var strike = BoxingFullSpectrum.StrikeFor(kind, left, new(kind == PunchKind.Hook && spot.Y < -0.35f, false, false, 0f, false));
        if (!Self.Spend(BoxingFullSpectrum.Table(kind).Stamina * 0.5f, true)) return;
        _limbReach = LimbReach;
        _quick = QuickHands;
        ThrowGlove(strike, kind);
    }

    private void Kick(bool left, Vector2 from)
    {
        var leg = LimbOn(left);
        if (!leg.Do(from, KickPath.Work(from, left, leg.Spot.Length() > 0.3f))) return;
        _limbReach = KickPath.Best(from);
        Sound("swing", Chest, -12f, 1.1f);
    }

    // --- what no button does by itself

    // The classes' own buttons that strike with the body or what is in the hand. In a hold, or with a prop in the hands, they are needed
    private static readonly Dictionary<string, PadSlot[]> Strikes = new()
    {
        ["Bard"] = [PadSlot.X], ["Boxer"] = [PadSlot.X, PadSlot.Y, PadSlot.B, PadSlot.RT], ["Brawler"] = [PadSlot.X, PadSlot.Y, PadSlot.B, PadSlot.RT],
        ["Capoeirista"] = [PadSlot.X, PadSlot.Y, PadSlot.B, PadSlot.RT, PadSlot.A], ["Cartomancer"] = [PadSlot.X], ["Duelist"] = [PadSlot.X, PadSlot.Y, PadSlot.B, PadSlot.RT],
        ["Fighter"] = [PadSlot.X, PadSlot.Y, PadSlot.B], ["Generalist"] = [PadSlot.B], ["Grappler"] = [PadSlot.X, PadSlot.Y], ["Gunslinger"] = [PadSlot.X],
        ["Jiu-Jitsu Fighter"] = [PadSlot.X, PadSlot.LB], ["Karate"] = [PadSlot.X, PadSlot.Y, PadSlot.B, PadSlot.RT], ["Luchador"] = [PadSlot.X, PadSlot.B, PadSlot.RT, PadSlot.LT],
        ["Monk"] = [PadSlot.X, PadSlot.Y, PadSlot.B, PadSlot.RT], ["Ranger"] = [PadSlot.X, PadSlot.Y], ["Rogue"] = [PadSlot.X, PadSlot.Y, PadSlot.B], ["Shieldbearer"] = [PadSlot.X, PadSlot.Y, PadSlot.LB, PadSlot.B],
        ["Staff Fighter"] = [PadSlot.X, PadSlot.Y, PadSlot.B, PadSlot.LB, PadSlot.A], ["Stick Fighter"] = [PadSlot.X, PadSlot.Y, PadSlot.B, PadSlot.LB, PadSlot.RT],
        ["Taekwondo"] = [PadSlot.X, PadSlot.Y, PadSlot.B, PadSlot.RT], ["Tinkerer"] = [PadSlot.X], ["Trapper"] = [PadSlot.X],
    };

    // A skill tree's skills for those buttons are of the steered blow instead: in this order, and any more of them of every blow
    public enum Blow { Swing, Power, Thrust, Every }
    public static Blow? BlowOf(string name, PadSlot home) => Strikes.TryGetValue(name, out var own) && Array.IndexOf(own, home) is >= 0 and var i ? (Blow)Mathf.Min(i, 3) : null;
    public const float BlowLearned = 0.05f;                         // more damage from that blow, for having learned it
    private float SteerSkill(Blow blow, Gain gain)
    {
        if (!Shares || !Strikes.TryGetValue(Kit.Definition.Name, out var own)) return 0f;
        float all = 0f;
        for (int i = 0; i < own.Length; i++)
            if ((i >= 3 || i == (int)blow) && HasLearned(Kit.Definition.Name, own[i]))
                all += (Self.Gains?.Invoke((Kit.Definition.Name, own[i]), gain) ?? 0f) + (gain == Gain.Damage && Learned != null ? BlowLearned : 0f);
        return all;
    }
    // Where the player has what the class keeps on this button of its own
    public static string SharedButton(string name, PadSlot home, bool pad)
    {
        if (SharedControls && SkillsOf(name).Exists(m => m.Home == home && m.Pick < 0)) return $"{PadLayout.Name(PadSlot.LB, pad)} held, from the wheel";
        return PadLayout.Name(home, pad);
    }
    public static bool AlwaysStrikes(string name, PadSlot home) => Strikes.TryGetValue(name, out var own) && Array.IndexOf(own, home) >= 0;
    public bool Shut(ClassKit kit, PadSlot home) => kit is MixKit mix ? mix.OwnerOf(home) is { } owner && Shut(owner.Kit, owner.Home) : Shares && !Kit.HandsFull && ((home == PadSlot.LT && !Fighting && !kit.OwnTrigger) || AlwaysStrikes(kit.Definition.Name, home) || kit.Strikes(home));

    // For the pages of the gamepad sheet: what every class has, and what this one keeps besides
    public const string FeetText = "With the left stick: sidestep, held: dodge roll. Standing still: duck, held: charge a jump";
    internal static PadLayer[] Sheet(ClassKit kit)
    {
        string name = kit.Definition.Name, what = kit.SteersBody?.Path switch { KickPath => "kicks", GlovePath => "fists", _ => "weapon" };
        string aim = what switch
        {
            "kicks" => "Sides: roundhouse, high, middle or low. Up: axe kick. Down: low front kick. Held there, the shin blocks",
            "fists" when kit.KicksLow => "Upper half punches. Sides: hook. Up: overhand. Lower half kicks. Down: front kick. Out to a side: roundhouse",
            "fists" => "Sides: hook, low for the body. Up: overhand. Down: uppercut. Held there, the fists block",
            _ => "Where the cut starts. Held there, the blade blocks",
        };
        string strike = what switch { "kicks" => "Kick from there. In the middle: front kick", "fists" => "Punch from there. In the middle: jab, then cross", _ => "Swing from there. In the middle: thrust" } + ". Held: slower and harder";
        var layout = FightingLayout.Of(name);
        var own = kit.Sheet.Length > 0 ? kit.Sheet[0] : null;
        var skills = SkillsOf(name);
        string Plain(PadSlot slot) => slot == PadSlot.A ? "At a sprint: slide" : layout == null ? AlwaysStrikes(name, slot) ? "" : own?.TextOf(slot) ?? ""
            : slot == PadSlot.RT ? layout.Shoots ? own?.TextOf(slot) ?? "" : ""
            : slot == PadSlot.LB ? skills.Count == 0 ? "" : "Hold: skills wheel. Tap: the last one again. " + string.Join(", ", skills.Select(m => m.Text ?? (m.Pick >= 0 ? kit.QuickText(m.Pick) : null) ?? own?.TextOf(m.Home.Value) ?? "").Where(t => t != ""))
            : slot == PadSlot.LT && kit.OwnTrigger && layout.Plain.GetValueOrDefault(slot) is { } trigger ? trigger.Text ?? own?.TextOf(trigger.Home.Value) ?? "" : "";
        string steer = PadLayout.Name(PadSlot.LT, true), rt = PadLayout.Name(PadSlot.RT, true);
        var lines = new[] { PadSlot.X, PadSlot.Y, PadSlot.B, PadSlot.A, PadSlot.LB, PadSlot.RT }.Select(s => (s, Plain(s))).Where(l => l.Item2 != "").ToList();
        lines.Insert(0, (PadSlot.RB, FeetText));
        lines.Insert(0, (PadSlot.LT, kit.OwnTrigger ? $"{Plain(PadSlot.LT)}. With a weapon drawn: steer it" : $"Hold: steer your {what}"));
        var all = new List<PadLayer>
        {
            PadLayer.Of("", "In combat", [.. lines]),
            PadLayer.Of(kit.OwnTrigger ? $"Weapon +{steer}" : $"+{steer}", kit.OwnTrigger ? $"weapon drawn, {steer} held. Nothing else but the feet" : $"{steer} held. Nothing else but the feet", (PadSlot.RT, strike), (PadSlot.RB, FeetText)).With(PadPart.RightStick, aim),
        };
        return [.. all];
    }
}
