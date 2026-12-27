using System;
using BuildingModule;
using Godot;

// Headless test for the Delta texture slice: atlas loads at 512x512,
// Paint returns cached shader materials, translucent stays flat,
// Restyle only touches flat materials.
// Run: godot --headless --fixed-fps 60 --path . res://tests/delta_textures_test.tscn
public partial class DeltaTexturesTest : Node
{
    private int _bad;
    private void Check(bool ok, string what) { if (!ok) _bad++; GD.Print((ok ? "ok    " : "FAIL  ") + what); }

    public override void _Ready()
    {
        try
        {
            var atlas = GD.Load<Texture2D>("res://demo/textures/delta_atlas.png");
            Check(atlas != null && atlas.GetWidth() == 512 && atlas.GetHeight() == 512, "atlas 512x512");
            Check(BuildingModule.DeltaTextures.Enabled, "enabled by default");
            var stone = BuildingModule.DeltaTextures.Paint(new Color(0.42f, 0.44f, 0.40f));
            Check(stone is ShaderMaterial, "stone paint is shader material");
            Check(ReferenceEquals(stone, BuildingModule.DeltaTextures.Paint(new Color(0.42f, 0.44f, 0.40f))), "paint cached");
            Check(BuildingModule.DeltaTextures.Paint(new Color(0.9f, 0.25f, 0.15f, 0.7f)) is StandardMaterial3D, "translucent telegraph stays flat");
            Check(BuildingModule.DeltaTextures.Mat(BuildingModule.DeltaTextures.Tile.EmissiveCyan, Colors.White, true) is ShaderMaterial, "emissive strip material");
            var root = new Node3D();
            AddChild(root);
            root.AddChild(new CsgBox3D { Material = new StandardMaterial3D { AlbedoColor = Colors.Gray } });
            root.AddChild(new CsgBox3D { Material = new StandardMaterial3D { AlbedoTexture = atlas } });
            Check(BuildingModule.DeltaTextures.Restyle(root) == 1, "restyle touches flat only, skips textured");
        }
        catch (Exception e) { _bad++; GD.Print("FAIL  " + e); }
        GD.Print(_bad == 0 ? "ALL PASSED" : _bad + " FAILED");
        GetTree().Quit(_bad == 0 ? 0 : 1);
    }
}
