using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

// The four models with rimmed pixel pictures (tools/nine_slice.mjs), each from the same place in every version: -- out=<folder> [only=jeep,yard]
// Prints draw calls, triangles and the GPU's time of each view. Needs a display
public partial class NineShots : Node
{
    public override async void _Ready()
    {
        string Arg(string name, string none) => OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith(name + "="))?[(name.Length + 1)..] ?? none;
        string folder = Arg("out", "/tmp"), only = Arg("only", "");
        var shots = new List<(string Name, Func<Node3D> Make, Vector3 From, Vector3 To, float Fov)>
        {
            ("longsword", Sword, new(0.75f, 0.35f, -0.15f), new(0f, 0f, -0.36f), 62f),
            ("grip", Sword, new(0.3f, 0.17f, 0.12f), new(0f, 0f, -0.03f), 50f),
            ("barrel", () => YardModel.Make("barrel"), new(0.9f, 1.35f, 1.5f), new(0f, 0.45f, 0f), 42f),
            ("tower", () => YardModel.Make("timber-tower"), new(9f, 6f, 22f), new(0.3f, 6.6f, 0f), 48f),
            ("jeep", Jeep, new(3.4f, 2.3f, -4.2f), new(0f, 1.15f, 0f), 45f),
            ("jeep-back", Jeep, new(-3.4f, 2.6f, 4.4f), new(0f, 1.2f, 0f), 45f),
            ("yard", Yard, new(36f, 2.6f, 27f), new(60f, 4.6f, 25.2f), 46f),
        };
        foreach (var (name, make, from, to, fov) in shots.Where(s => only == "" || only.Split(',').Contains(s.Name)))
        {
            var stage = new Node3D();
            AddChild(stage);
            if (name != "yard")
            {
                stage.AddChild(new WorldEnvironment { Environment = new() { BackgroundMode = Godot.Environment.BGMode.Color, BackgroundColor = new("8fa3b3"), AmbientLightSource = Godot.Environment.AmbientSource.Color, AmbientLightColor = Colors.White, AmbientLightEnergy = 0.5f } });
                stage.AddChild(new DirectionalLight3D { RotationDegrees = new(-42f, name == "jeep" ? 150f : 35f, 0f), ShadowEnabled = true, LightEnergy = 1.1f });
            }
            stage.AddChild(make());
            var eye = new Camera3D { Fov = fov, Near = 0.02f };
            stage.AddChild(eye);
            eye.LookAtFromPosition(from, to);
            for (int i = 0; i < (name == "yard" ? 30 : 6); i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            foreach (var layer in GetTree().Root.FindChildren("*", "CanvasLayer", true, false)) ((CanvasLayer)layer).Visible = false;
            Rid view = GetViewport().GetViewportRid();
            RenderingServer.ViewportSetMeasureRenderTime(view, true);
            var times = new List<double>();
            for (int i = 0; i < 24; i++)
            {
                eye.MakeCurrent();
                await ToSignal(RenderingServer.Singleton, RenderingServer.SignalName.FramePostDraw);
                if (i > 5) times.Add(RenderingServer.ViewportGetMeasuredRenderTimeGpu(view));
            }
            GetViewport().GetTexture().GetImage().SavePng($"{folder}/{name}.png");
            GD.Print($"SHOT {name}: {Draws(RenderingServer.ViewportRenderInfoType.Visible)} + {Draws(RenderingServer.ViewportRenderInfoType.Shadow)} draw calls (seen + shadows), {RenderingServer.GetRenderingInfo(RenderingServer.RenderingInfo.TotalPrimitivesInFrame)} triangles, GPU {times.Order().ElementAt(times.Count / 2):0.00} ms");
            long Draws(RenderingServer.ViewportRenderInfoType of) => RenderingServer.ViewportGetRenderInfo(view, of, RenderingServer.ViewportRenderInfo.DrawCallsInFrame);
            stage.QueueFree();
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        GetTree().Quit();
    }

    private static Node3D Sword() => ParkourWeapons.WeaponModels.Sword();
    private static Node3D Jeep()
    {
        var jeep = new SteamJeep.JeepModel();
        jeep.Ready += () => { for (int i = 0; i < 4; i++) jeep.Wheel(i).Node.Position = new(i % 2 == 0 ? -1.23f : 1.23f, 0.56f, i > 1 ? 1.5f : -1.5f); };      // where a driven one puts them
        return jeep;
    }

    // By the east wall: the lodge stands there already; the jeep, a barrel and a sword in front of the camera are brought
    private static Node3D Yard()
    {
        var map = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        var (jeep, sword) = (Jeep(), Sword());
        (jeep.Position, jeep.Rotation) = (new(47f, 0f, 24.6f), new(0f, 1.05f, 0f));
        (sword.Position, sword.Rotation) = (new(38.6f, 2.15f, 27.35f), new(-1.3f, 0.9f, 0f));
        var barrel = YardModel.Make("barrel");
        barrel.Position = new(44.5f, 0f, 29f);
        map.AddChild(barrel);
        map.AddChild(jeep);
        map.AddChild(sword);
        return map;
    }
}
