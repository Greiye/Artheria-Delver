using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;

// The starting class screen: four archetypes over existing kits, reference
// layout, and the way through it to the arena (highlight, select, back).
public partial class ClassSelectTest : Node
{
    private int _bad;
    private void Check(string what, bool ok, string saw = "") { if (!ok) _bad++; GD.Print($"{(ok ? "PASS" : "FAIL")}  {what}{(saw == "" ? "" : "  (" + saw + ")")}"); }
    private async Task Wait(int frames) { for (int i = 0; i < frames; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }
    private async Task<bool> Until(Func<bool> done, int frames = 300) { for (int i = 0; i < frames && !done(); i++) await Wait(1); return done(); }
    private static void Send(InputEvent e) => Input.ParseInputEvent(e);
    private async Task Pad(JoyButton b)
    {
        Send(new InputEventJoypadButton { ButtonIndex = b, Pressed = true }); await Wait(2);
        Send(new InputEventJoypadButton { ButtonIndex = b, Pressed = false }); await Wait(2);
    }

    public override async void _Ready()
    {
        PauseMenu.OpensBook = false;    // this is about the menu the book keeps its options in
        GetWindow().ContentScaleSize = new(1152, 648);
        GetWindow().ContentScaleMode = Window.ContentScaleModeEnum.CanvasItems;
        try { await Play(); } catch (Exception e) { _bad++; GD.Print("FAIL  " + e); }
        GD.Print(_bad == 0 ? "ALL PASSED" : _bad + " FAILED");
        GetTree().Quit(_bad == 0 ? 0 : 1);
    }

    private async Task Play()
    {
        var a = ClassSelectScreen.Archetypes;
        Check("Four archetypes over existing kits",
            a.Select(x => x.Name + ">" + x.Kit).SequenceEqual(["Warrior>Fighter", "Hunter>Ranger", "Assassin>Rogue", "Mage>Sorcerer"]));
        Check("Every kit exists", a.All(x => DemoPlayer.KitNamed(x.Kit) != null));
        Check("Starting ability + three loadout entries each", a.All(x => x.Loadout.Length == 3 && x.All.Length == 4));
        Check("And a row for the other twenty of the skill tree's combat classes, each with what it steers and its skills", ClassSelectScreen.Others.Length == 20
            && ClassSelectScreen.Others.All(o => ClassSelectScreen.Made(o) is { } made && made.Kit == o && made.Starting.Text.Contains("LT steers") && made.Loadout.Length <= 4),
            string.Join(", ", ClassSelectScreen.Others.Select(o => $"{o} {ClassSelectScreen.Made(o).Loadout.Length}")));
        Check("Spec content", a[0].Starting.Name == "Dodge Roll" && a[0].Loadout.Select(x => x.Name).SequenceEqual(["Guard", "Focus", "Skills"])
            && a[1].Loadout.Select(x => x.Name).SequenceEqual(["Snap Shot", "Read the Ground", "Piton & Line Arrows"])
            && a[2].Starting.Name == "Sidestep" && a[2].Loadout.Select(x => x.Name).SequenceEqual(["Flow", "Takedown", "Wall Knives"])
            && a[3].Starting.Name == "Blink" && a[3].Loadout.Select(x => x.Name).SequenceEqual(["Spell Ring", "Set Alight", "Quick Bolt"]));
        Check("Portraits and icons exist", a.All(x => ResourceLoader.Exists(x.Portrait) && ResourceLoader.Exists(x.Icon)
            && x.All.All(ab => ResourceLoader.Exists(ab.Icon))));

        var tree = GetTree();
        await Wait(2);
        tree.CurrentScene = null;   // outlive the scenes this opens
        tree.ChangeSceneToFile(StartMenu.Map);
        await Until(() => tree.CurrentScene is not null && tree.CurrentScene.GetNodeOrNull("PauseMenu") != null);
        await Wait(10);
        var player = tree.CurrentScene.GetNode<DemoPlayer>("Player");
        var menu = tree.CurrentScene.GetNode<PauseMenu>("PauseMenu");
        var screen = menu.GetNode<ClassSelectScreen>("ClassSelect");
        Check("Hidden until it is picked", !screen.Visible);
        await Pad(JoyButton.Start);
        var entry = menu.FindChildren("*", "Button", true, false).Cast<Button>().First(b => b.Text == "Compare classes");
        entry.GrabFocus();
        await Pad(JoyButton.A);
        Check("The pause menu opens it", await Until(() => screen.Visible));
        var labels = screen.FindChildren("*", "Label", true, false).Cast<Label>().Select(l => l.Text).ToArray();
        Check("Title and bundle line", labels.Contains("Choose Your Class")
            && labels.Contains("These are starting skill bundles. Mix abilities and moves as you build your character."));
        Check("No System or Party tabs", !labels.Contains("System") && !labels.Contains("Party")
            && labels.Any(t => t.Contains("Select") && t.Contains("Back")));
        var rows = a.Select(x => screen.FindChild(x.Name, true, false) as Button).ToArray();
        Check("Rows are icon and name only", rows.All(r => r != null && r.Text == r.Name && !r.Text.Contains('0')));
        Check("Warrior highlighted first", screen.Highlighted == 0
            && menu.GetViewport().GuiGetFocusOwner() == rows[0]);

        // Highlight Hunter: details, portrait and the four icons follow.
        await Pad(JoyButton.DpadDown);
        await Until(() => screen.Highlighted == 1, 60);
        await Wait(3);   // queued-free detail rows settle
        labels = screen.FindChildren("*", "Label", true, false).Cast<Label>().Select(l => l.Text).ToArray();
        Check("Hunter details show", labels.Contains("Starting Ability") && labels.Contains("Loadout")
            && labels.Contains("Snap Shot") && labels.Contains("Piton & Line Arrows"));
        var portrait = screen.FindChild("Portrait", true, false) as TextureRect;
        Check("Hunter portrait shows", portrait?.Texture?.ResourcePath == a[1].Portrait, portrait?.Texture?.ResourcePath);

        // Back returns to the menu with its entry still focused.
        await Pad(JoyButton.B);
        Check("Back hides the screen", await Until(() => !screen.Visible));
        Check("Back goes back to its entry", menu.GetViewport().GuiGetFocusOwner() == entry,
            menu.GetViewport().GuiGetFocusOwner()?.Name);

        // Pick again, move to Assassin with the keyboard, select with Enter:
        // the arena starts with the Rogue kit applied.
        await Pad(JoyButton.A);
        await Until(() => screen.Visible);
        Send(new InputEventKey { PhysicalKeycode = Key.S, Pressed = true }); await Wait(2);
        Send(new InputEventKey { PhysicalKeycode = Key.S, Pressed = false }); await Wait(2);
        Send(new InputEventKey { PhysicalKeycode = Key.S, Pressed = true }); await Wait(2);
        Send(new InputEventKey { PhysicalKeycode = Key.S, Pressed = false });
        await Until(() => screen.Highlighted == 2, 60);
        Check("Keyboard moves the highlight", screen.Highlighted == 2, screen.Highlighted.ToString());
        Send(new InputEventKey { Keycode = Key.Enter, PhysicalKeycode = Key.Enter, Pressed = true }); await Wait(2);
        Send(new InputEventKey { Keycode = Key.Enter, PhysicalKeycode = Key.Enter, Pressed = false });
        await Wait(10);
        Check("Select goes back to the menu", !screen.Visible && menu.Visible);
        Check("Assassin applies the Rogue kit", player.Classes.Kit?.Definition.Name == "Rogue", player.Classes.Kit?.Definition.Name);
    }
}
