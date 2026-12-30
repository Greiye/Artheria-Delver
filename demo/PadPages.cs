using System.Collections.Generic;
using System.Linq;
using Godot;
using ParkourClasses;
using ParkourMovement;

// The demo's gamepad sheet: moving about, climbing and going limp, the sword, crafted staffs and bows, and each class. In the pause menu, and printed as docs/gamepad-sheet.html.
public static class PadPages
{
    public const string PrintedAt = "res://docs/gamepad-sheet.html";

    public static PadPage[] All() => [OnFoot(), Climbing(), FightingButtons(), Swordplay(), Crafted(), Delve(), Described(new ParkourSports.BasketballKit()), .. DemoPlayer.ClassNames.Select(DemoPlayer.KitNamed).Where(k => k != null).Select(Described)];

    public static string Printed()
    {
        var slowMotion = PauseMenu.SlowMove with { How = "Keyboard X on and off" };
        return PadSheetHtml.Write("Gamepad reference", All(), MoveList.All.Append(slowMotion).Concat(ParkourWeapons.ParkourWeapons.Moves));
    }

    // The kit is only asked, not used, so it goes again
    private static PadPage Described(ClassKit kit)
    {
        var page = PadSheet.ForClass(kit);
        kit.Discard();
        return page;
    }

    private static PadPage OnFoot()
    {
        var plain = PadLayer.Bound("", "Standing, running or in the air",
            ("forward", "Move: tilt to walk or run"), ("look_up", "Look"), ("jump", "Jump, vault, climb"), ("slide", "Crouch, slide at a run. Hold: prone"),
            ("camera_mod", "Hold D-pad down and move the right stick vertically to zoom"),
            ("hud_controller", "F1: show or hide the gamepad overlay"),
            ("hud_all", "T: show or hide HUD layers"),
            ("dash", "Dash when nothing to use is near. Hold: lunge"), (DemoPlayer.InteractAction, "Context, every class: pick up items, pull levers, press buttons (dojo summons)"), ("freerun", "Tap: next mode, default, parkour or free-running. With weapons out: fighting or specialized buttons"), ("flip", "Flip: back, round-off, cartwheel or aerial. Crouched: handstand"),
            ("ragdoll", "D-pad left: hold to go limp"),
            ("sprint_toggle", "Sprint"), ("camera_view", "Camera view"), ("aim", "Aim. Tap: put a prop down"), ("attack", "RT: shoot, slash, throw. Empty-handed near a prop: pick it up, then swing it"),
            ("weapon_next", "Pistol, knives, hammer, crafted ones, none. Hold: weapon wheel, the right stick picks"), ("slowmo", "Slow motion (keyboard X)"), ("reset", ButtonMap.Of("reset", true).Any(e => e.IsAction("camera_view")) ? "Hold: start over" : "Start over"), ("pause", "Pause menu"),
            (ClassController.LockAction, "With a class: lock on, draw or put away weapons"), (DemoPlayer.HealAction, "Hold: use a health kit"), ("grapple_throw", "Throw down the foe you are close to"), (DemoPlayer.ReloadAction, "Pistol out: reload. Hold: check the magazine"), (CaptureTool.CaptureTool.RecordAction, "Record"));
        return new("On foot", $"Without a class, or with one before weapons are drawn. A class has no pistol. Its {PadLayout.Name(PadSlot.LT, true)} draws its weapons and acts at once, and {MoveList.ButtonFor(ClassController.LockAction, true)} draws them or puts them away. Ragdoll is disabled while the Bard owns the D-pad.",
        [
            plain,
            PadLayer.Bound("Class", "with a class, weapons away", ("prime_stance", "Hold into an obstacle: vault. Hold longer for jump power, aim with the left stick, let go to jump"), ("roll", "Recovery roll. With {prime_stance} at a drop: dive roll"), ("spin_modifier", "Hold in the air: the right stick turns the body")),
            PadLayer.Bound("Prone", "lying down", ("jump", "Stand up"), ("slide", "Rise to a crouch"), ("dash", "Roll over, face up or down")),
            PadLayer.Bound("Free", "free-running on", ("jump", "Front flip, webster, wallspin"), ("flip", "Handspring at a run")),
        ]);
    }

    private static PadPage FightingButtons()
    {
        string rt = PadLayout.Name(PadSlot.RT, true);
        return new("Fighting layout", $"The same buttons for every fighting class, once weapons are out. {MoveList.ButtonFor("freerun", true)} tapped changes to the class's own specialized buttons and back, and each class remembers. A class's page says what they do in it.",
        [
            PadLayer.Of("", "Weapons out", (PadSlot.X, "Light attack"), (PadSlot.Y, "Heavy attack"), (PadSlot.B, "Shove or kick: makes space"), (PadSlot.A, "Duck"), (PadSlot.LT, "Guard (hold). Aim or draw, for whoever shoots"),
                (PadSlot.RT, "Skills (hold). While aiming: shoot"), (PadSlot.LB, "The class's own tool or stance"), (PadSlot.RB, FightingLayout.StepText)).With(PadPart.LeftStick, "Move, aim dodges and throws").With(PadPart.RightStick, "Look. Nudge: body part, flick: target").With(PadSheet.PartOf("freerun") ?? PadSheet.Nowhere, "Tap: specialized buttons. Hold: health kit"),
            PadLayer.Of($"+{rt}", $"while {rt} is held", (PadSlot.X, "Skill 1"), (PadSlot.Y, "Skill 2"), (PadSlot.B, "Skill 3"), (PadSlot.LB, "Skill 4")),
        ]);
    }

    private static PadPage Swordplay()
    {
        ClassController.BindSword();
        return new("Sword", $"For any class. While it is out it has {PadLayout.Name(PadSlot.LT, true)} and {PadLayout.Name(PadSlot.X, true)}, and the class keeps the rest.",
        [
            PadLayer.Bound("", "Sword drawn", ("forward", "Move"), ("look_up", "Look"), (ClassController.SwordAction, "Draw the sword, or go back to the class's own weapons"),
                (ClassController.SteerAction, "Hold: steer the blade"), (ClassController.SwingAction, "Swing down from the right")),
            PadLayer.Bound("Steer", "holding {sword_steer}", ("look_up", "Put the blade anywhere. In the way it blocks, moving into a cut it parries, near the hilt it catches"), (ClassController.SwingAction, "Swing from there. In the middle: thrust")),
            PadLayer.Bound("Bound", "blades locked or caught", (ClassController.SwingAction, "Mash: push, or pull free"), (ClassController.BreakAction, "Shove free, or disarm a caught blade")),
        ]);
    }

    private static PadPage Delve()
    {
        Chapter1.BindTools();
        string kill = PadLayout.ActionOf(ClassController.KillSlot), knockOut = PadLayout.ActionOf(ClassController.KnockOutSlot);
        return new("Campaign", "What the campaign adds. The night starts with nothing learned: moving, looking and one button to use things, until the merchant's weapon gives you its class.",
        [
            PadLayer.Bound("", "Before you own a weapon", ("forward", "Move"), ("look_up", "Look"), ("sprint_toggle", "Sprint"), (DemoPlayer.InteractAction, "Talk, take, open, use")),
            PadLayer.Bound("Down", "a beaten enemy on their knees, any class", (kill, "Hold: kill"), (knockOut, "Hold: knock out")),
            PadLayer.Bound("Temple", "in the dungeon", (Chapter1.PitonAction, "Piton: a step to stand on, three of them"), (Chapter1.FlareAction, "Flare: a red light that marks the way back"), (DemoPlayer.InteractAction, "Use a rope or a brazier. Hold at a core in the guardian: drain it")),
        ]);
    }

    private static PadPage Crafted()
    {
        DemoPlayer.BindBow();
        return new("Staff and bow", "Made at the crafting bench, for fighting without a class. They go on the back while the hands climb, hang or roll.",
        [
            PadLayer.Bound("Staff", "or a long club, in both hands", ("weapon_next", "Next weapon"), ("attack", "The next of its moves: spin, thrust, sweep"), ("aim", "Hold, then attack: thrust, or swing the hardest"), ("slide", "Crouched, attack sweeps the legs")),
            PadLayer.Bound("Bow", "in hand", ("aim", "Hold: draw. Let go: ease the string back"), ("attack", "Loose. Without drawing first: a quick shot, or hold to draw"), ("weapon_next", "While drawing: the other arrow, broadhead or blunt"),
                ("slide", "Crouched, only a short bow draws all the way")),
        ]);
    }

    private static PadPage Climbing()
    {
        (string, string)[] limbs = [("limb_left_hand", "Left hand"), ("limb_right_hand", "Right hand"), ("limb_left_leg", "Left leg"), ("limb_right_leg", "Right leg")];
        return new("Climbing and limp", "The same for every class. Limb climbing is a switch in the pause menu. D-pad left goes limp, except while the Bard is playing.",
        [
            PadLayer.Bound("Hang", "on a ledge, bar, pole, pipe or zip line", ("forward", "Shimmy, climb, swing"), ("jump", "Climb up or leap off"), ("slide", "Let go. On a line: slide down, then let go")),
            PadLayer.Bound("Limb", "limb climbing. Hold a limb's button to place it", [("forward", "Climb, or steer the limb"), ("jump", "Spring up"), ("slide", "Let go"), .. limbs]),
            PadLayer.Bound("Limp", "while {ragdoll} is held. Hands grab what they touch", [("forward", "Steer, reach out"), ("jump", "Spread out"), ("slide", "Tuck, or pull up"), ("ragdoll", "Let go to recover"), .. limbs]),
        ]);
    }
}
