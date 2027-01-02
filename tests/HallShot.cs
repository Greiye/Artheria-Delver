using System;
using System.Linq;
using Godot;

// A picture of the hall from anywhere, of any version of it: -- out=/tmp/a.png from=-9,2.1,2.4 to=-12.5,0.8,-2.4
// Several at once: -- out=/tmp/a.png,/tmp/b.png from=0,3,9;0,9,40 to=0,1,-10;0,0,0     plain=1 leaves out the HUD
// menu=System opens the pause menu at that category, row=Brightness picks the row that starts so (spaces as _), press=Measure presses a button of it
// game=1 has the yard as the game does, with no class without a rack
// pad=1 has the HUD speak of the pad
// For tools/progress.sh. Needs a display and --fixed-fps 60
public partial class HallShot : Node
{
    public override async void _Ready()
    {
        string Arg(string name, string none = null) => OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith(name + "="))?[(name.Length + 1)..] ?? none ?? throw new ArgumentException(name);
        Vector3[] Points(string name) => Arg(name).Split(';').Select(at => at.Split(',').Select(n => float.Parse(n, System.Globalization.CultureInfo.InvariantCulture)).ToArray() is var p ? new Vector3(p[0], p[1], p[2]) : default).ToArray();
        if (Arg("game", "0") == "1") typeof(DemoPlayer).GetProperty("YardRules")?.SetValue(null, true);      // as the game has it, not the suites
        var map = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(map);
        for (int i = 0; i < 20; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
        if (Arg("pad", "0") == "1") Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = JoyButton.Paddle1, Pressed = true });
        if (Arg("plain", "0") == "1") foreach (var layer in GetTree().Root.FindChildren("*", "CanvasLayer", true, false)) ((CanvasLayer)layer).Visible = false;
        if (Arg("menu", "") is { Length: > 0 } category)
        {
            // Either takes several, for a version that lacks the first: menu=Developer|Practice row=Sun_shadows|Advanced
            var menu = map.GetNode<PauseMenu>("PauseMenu");
            menu.Open();
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            var buttons = menu.FindChildren("*", "Button", true, false).Cast<Button>().ToArray();
            category.Split('|').Select(name => buttons.FirstOrDefault(b => b.Text == name)).First(b => b != null).GrabFocus();
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            string Named(Control c) => c.GetParent() is HBoxContainer line && line.GetChild(0) is Label label ? label.Text : c is Button b ? b.Text : "";
            var rows = menu.FindChildren("*", "Control", true, false).Cast<Control>().Where(c => c.FocusMode == Control.FocusModeEnum.All && c.IsVisibleInTree()).ToArray();
            Arg("row", "").Replace('_', ' ').Split('|').Where(r => r != "").Select(r => rows.FirstOrDefault(c => Named(c).StartsWith(r))).FirstOrDefault(c => c != null)?.GrabFocus();
            // press=Measure_draw_calls presses that button of the page. A version without it just closes the menu
            if (Arg("press", "").Replace('_', ' ') is { Length: > 0 } press)
            {
                if (buttons.FirstOrDefault(b => b.IsVisibleInTree() && b.Text.StartsWith(press)) is { } hit) hit.EmitSignal(BaseButton.SignalName.Pressed); else menu.Close();
                for (int i = 0; i < 45; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            }
        }
        var camera = new Camera3D { Fov = 55f };
        AddChild(camera);
        var (files, from, to) = (Arg("out").Split(','), Points("from"), Points("to"));
        for (int shot = 0; shot < files.Length; shot++)
        {
            camera.LookAtFromPosition(from[shot], to[shot]);
            for (int i = 0; i < 6; i++) { camera.MakeCurrent(); await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame); }
            await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
            GetViewport().GetTexture().GetImage().SavePng(files[shot]);
            GD.Print($"{files[shot]}: {RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalDrawCallsInFrame)} draw calls, {RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalPrimitivesInFrame)} triangles");
        }
        GetTree().Quit();
    }
}
