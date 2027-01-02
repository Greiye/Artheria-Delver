using System;
using System.Linq;
using Godot;
using ParkourClasses;

// KORI's two outfits, their colors, the dog, and the closet that changes them
public partial class ClosetTest : Node
{
    private int _failures;
    private DemoPlayer _player;

    private void Check(string what, bool ok, string saw = "")
    {
        GD.Print($"{(ok ? "PASS" : "FAIL")} {what}   {saw}");
        if (!ok) _failures++;
    }

    private MeshInstance3D Kori => (MeshInstance3D)_player.Visual.FindChild("KORI", true, false);
    private bool CoatSwings => ((SpringBoneSimulator3D)_player.Visual.FindChild("CoatSprings", true, false)).Active;
    // The player's camera keeps the head as a mesh of its own, to leave it out in first person
    private MeshInstance3D[] Heads => Kori.GetParent().GetChildren().OfType<MeshInstance3D>().Where(m => m.Name.ToString().StartsWith("KORIHead")).ToArray();
    private int Worn => Triangles(Kori.Mesh) + Heads.Sum(h => Triangles(h.Mesh));
    private static int Triangles(Mesh mesh) => mesh.SurfaceGetArrays(0)[(int)Mesh.ArrayType.Index].AsInt32Array().Length / 3;
    private Color Dye(int x, int y) => BodyLook.Under(Kori).DetailAlbedo.GetImage().GetPixel(x / 4, y / 4);
    private static bool Same(Color a, Color b) => Mathf.Abs(a.R - b.R) + Mathf.Abs(a.G - b.G) + Mathf.Abs(a.B - b.B) < 0.03f;
    private static readonly Vector2I Chest = new(806, 90), Thigh = new(780, 260), Wrist = new(660, 168);

    public override async void _Ready()
    {
        try { await Run(); }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private async System.Threading.Tasks.Task Run()
    {
        var map = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(map);
        _player = map.GetNode<DemoPlayer>("Player");
        await Frames(10);

        Check("Starts as KORI in the fitted outfit", _player.Visual.Visible && _player.Outfit == Outfit.Fitted && !CoatSwings);
        int fitted = Worn;
        Check("Under 1,000 triangles", fitted is > 500 and <= 1000, $"{fitted}");
        Check("Slate top, charcoal leggings", Same(Dye(Chest.X, Chest.Y), Outfits.Tops[0].Color) && Same(Dye(Wrist.X, Wrist.Y), Outfits.Tops[0].Color) && Same(Dye(Thigh.X, Thigh.Y), Outfits.Leggings[0].Color));
        _player.UseClass("Fighter");
        Check("A class colors the top", Same(Dye(Chest.X, Chest.Y), _player.Classes.Kit.Definition.Shirt) && Same(Dye(Thigh.X, Thigh.Y), Outfits.Leggings[0].Color));

        // The same skeleton under both: every bind on a bone of its own name, at the same rest
        var bones = Kori.GetNode<Skeleton3D>(Kori.Skeleton);
        var skin = Kori.Skin;
        _player.Outfit = Outfit.LabCoat;
        _player.Dress();
        var old = Kori.Skin;
        int Bone(Skin of, int i) => of.GetBindName(i) != "" ? bones.FindBone(of.GetBindName(i)) : of.GetBindBone(i);
        Check("Both outfits hang on the same bones", skin.GetBindCount() == old.GetBindCount() && Enumerable.Range(0, skin.GetBindCount()).All(i =>
            Bone(skin, i) >= 0 && Bone(skin, i) == Bone(old, i) && skin.GetBindPose(i).Origin.DistanceTo(old.GetBindPose(i).Origin) < 0.001f), $"{skin.GetBindCount()} binds");
        Check("The lab coat is the old model, and swings", Worn == 977 && Heads.Length == 1 && CoatSwings, $"{Worn}, {Heads.Length} heads");
        _player.UseClass("None");
        Check("Undyed without a class", BodyLook.Under(Kori) == null);

        // At the wardrobe, with the button
        _player.GlobalPosition = Closet.Spot + new Vector3(1.15f, 0.1f, 0.95f);
        _player.Velocity = Vector3.Zero;
        await Frames(20);
        var use = Interactable.All.Single(i => i.Called == "The closet");
        Check("The wardrobe is in reach and opens it", use.Live && _player.GlobalPosition.DistanceTo(use.GlobalPosition) < use.Range);
        use.Act();
        await Frames(3);
        var closet = GetTree().Root.GetNode<Closet>("Closet");
        Check("The world waits", GetTree().Paused);
        void Pick(OptionButton row, int i) { row.Select(i); row.EmitSignal(OptionButton.SignalName.ItemSelected, i); }
        Pick(closet.Clothes, 0);
        Pick(closet.Tops, 4);
        Pick(closet.Leggings, 2);
        Check("What is picked is put on", Worn == fitted && Heads.Length == 1 && Same(Dye(Chest.X, Chest.Y), Outfits.Tops[4].Color) && Same(Dye(Thigh.X, Thigh.Y), Outfits.Leggings[2].Color));
        _player.Classes.Self.Take(new HitInfo { Damage = 5f, Direction = Vector3.Back, NeverKills = true });      // before the marks have seen the new clothes
        Check("A hit right then marks them", _player.FindChildren("*", "", true, false).OfType<WoundMarks>().First().On(BodyZone.Torso).Blows > 0f);
        _player.UseClass("Fighter");
        Check("A picked color stays over the class's", Same(Dye(Chest.X, Chest.Y), Outfits.Tops[4].Color));
        Pick(closet.Body, 1);
        Check("The dog", _player.Dog is { Visible: true } && !_player.Visual.Visible && closet.Clothes.Disabled);

        // As on the next start
        (_player.PlayAsDog, _player.Top, _player.Leggings) = (false, 0, 0);
        _player.Dress();
        OptionsStore.Apply();
        Check("Kept for the next run", _player.PlayAsDog && _player.Top == 4 && _player.Leggings == 2 && _player.Dog.Visible, $"{_player.PlayAsDog} {_player.Top} {_player.Leggings}");
        _player.HumanOnly = true;
        _player.Dress();
        Check("Only the human body where the dog can't be", _player.Visual.Visible && !_player.Dog.Visible);
        _player.HumanOnly = false;
        Pick(closet.Body, 0);
        Check("And KORI again", _player.Visual.Visible && !_player.Dog.Visible && _player.Dog.ProcessMode == ProcessModeEnum.Disabled);
        closet.FindChild("Done", true, false).EmitSignal(BaseButton.SignalName.Pressed);
        await Frames(4);
        Check("Done goes back to the game", GetTree().Root.GetNodeOrNull("Closet") == null && !GetTree().Paused);
    }

    private async System.Threading.Tasks.Task Frames(int count)
    {
        for (int i = 0; i < count; i++) await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }
}
