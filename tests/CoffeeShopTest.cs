using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;

// The coffee shop: that one can walk in, up the stairs and out again, order at the counter and at the hatch, sit and drink, what the cup is
// worth and for how long, its hours, and that it stays cheap enough for a phone.
public partial class CoffeeShopTest : OpenWorldProbe
{
    private CoffeeShop Shop => World.Coffee;
    private int Endurance => Player.Classes.Self.Stats.Endurance;
    private Vector3 Spot(float x, float z, float y = 0f) => Local(Shop.ToGlobal(new(x, y, z)));

    private async Task Put(float x, float z, Vector3 toward, float y = 0.1f)
    {
        Vector3 way = Shop.GlobalBasis * toward;
        Player.GoTo(Shop.ToGlobal(new(x, y, z)), Mathf.Atan2(-way.X, -way.Z), 8);
        World.Cells.Settle(Player.GlobalPosition);
        await Frames(40);
    }

    private async Task Say(int pick)
    {
        var talk = Shop.GetNode<Conversation>("Conversation");
        for (int i = 0; i < 900 && IsInstanceValid(talk) && talk.IsActive; i++)
        {
            var balloon = talk.Balloon;
            if (balloon != null) { balloon.CompleteTyping(); if (balloon.ResponseCount > 0) { balloon.ChooseResponse(pick); pick = 3; } else balloon.Advance(); }
            await Frames(3);
        }
        await Frames(20);
    }

    protected override async Task Run()
    {
        Cheap();
        await Walk();
        await Coffee();
        await Hours();
    }

    private void Cheap()
    {
        int all = 0;
        foreach (string name in new[] { "coffee_shop", "coffee_inside", "coffee_terrace", "coffee_door", "house_stone", "house_timber", "house_tall" })
        {
            var mesh = GD.Load<ArrayMesh>($"res://demo/town/meshes/{name}.res");
            int triangles = mesh.SurfaceGetArrayIndexLen(0) / 3;
            all += triangles;
            Check($"{name} is one draw call", mesh.GetSurfaceCount() == 1 && mesh.SurfaceGetMaterial(0).ResourcePath == "res://demo/town/town.tres" && triangles < 17000, $"{triangles} triangles");
        }
        Check("the corner stays under 55,000 triangles", all < 55000, $"{all}");
    }

    private async Task Walk()
    {
        await Put(0.3f, 12.5f, Vector3.Forward);
        Check("one stands on the terrace", StandsFree(out string why), why);
        bool inside = await GoBy([Spot(0.3f, 7f), Spot(0.1f, 3f), Spot(0.2f, 0f)], false, 0.5f, 12f);
        Check("one walks in by the door", inside && Shop.Inside(Player.GlobalPosition) && StandsFree(out why), why);
        bool up = await GoBy([Spot(0.3f, -4.1f), Spot(1.5f, -4.35f), Spot(1.85f, -3.6f), Spot(1.85f, 1.3f)], false, 0.5f, 12f);
        Check("and up the stairs", up && Me.Y > 2.9f, $"{Me}");
        up = await GoBy([Spot(0.4f, 1.6f), Spot(0f, 4.2f), Spot(0f, 5.7f)], false, 0.5f, 12f);
        Check("out on the balcony", up && Me.Y > 2.9f, $"{Me}");
        await Frames(30);
        Check("whose rail holds", !await GoBy([Spot(0f, 8f)], false, 0.5f, 1.5f) && Me.Y > 2.9f, $"{Me}");
        up = await GoBy([Spot(0f, 4.2f), Spot(1.85f, 1.5f), Spot(1.85f, -3.9f), Spot(0.3f, -4f), Spot(0.2f, 1f)], false, 0.5f, 12f);
        Check("and down again", up && Me.Y < 0.5f, $"{Me}");
    }

    private async Task Coffee()
    {
        int was = Endurance;
        await Put(-0.3f, 0.1f, Vector3.Left);
        Check("the keeper stands at the counter", Shop.Keeper.Visible && Shop.Inside(Shop.Keeper.GlobalPosition));
        Check("one can order there", Player.InteractPrompt.Contains("Order"), Player.InteractPrompt);
        await Tap(DemoPlayer.InteractAction);
        await Say(0);
        Check("and has a cup", Shop.HasCup && Endurance == was, $"{Endurance}");
        int seat = Enumerable.Range(10, 5).First(i => Seat(i)?.Enabled() == true);
        Shop.Sit(seat);
        await Frames(30);
        Check("sits on the chair, facing the table", Player.GlobalPosition.DistanceTo(Shop.Seats[seat].GlobalPosition) < 0.6f && (-Player.GlobalBasis.Z).Dot(-Shop.Seats[seat].GlobalBasis.Z) > 0.99f);
        Check("a moment is not enough", Endurance == was);
        await Until(() => Shop.Lift > 0, 6f);
        Check("then the coffee is worth one endurance", Endurance == was + 1, $"{was} -> {Endurance}");
        Shop.Sitting.StandUp();
        await Frames(30);
        Check("one gets up where one stood, the cup drunk", !Shop.HasCup && Shop.Sitting == null && StandsFree(out _));
        Shop.Serve();
        Shop.Sit(seat);
        await Frames(240);
        Check("a second cup adds nothing", Endurance == was + 1, $"{Endurance}");
        Shop.Sitting.StandUp();
        await Frames(30);

        await Put(-4.1f, 0f, Vector3.Right);
        Check("the hatch sells too", Player.InteractPrompt.Contains("Order"), Player.InteractPrompt);
        await Tap(DemoPlayer.InteractAction);
        await Say(0);
        Check("and gives one", Shop.HasCup);
        World.Segment = Segment.Dusk;
        Check("the next part of the day takes it back", Endurance == was, $"{Endurance}");

        await Put(0.3f, 12.5f, Vector3.Forward);
        await Until(() => Enumerable.Range(0, 10).Any(i => Seat(i)?.Enabled() == false), 30f);
        int guest = Enumerable.Range(0, 10).Count(i => Seat(i)?.Enabled() == false);
        Check("guests sit outside, and their chairs are taken", guest >= 2, $"{guest}");
    }

    private Interactable Seat(int i) => Shop.Seats[i].GetChildren().OfType<Interactable>().First();

    private async Task Hours()
    {
        World.Segment = Segment.Night;
        await Put(0.3f, 14f, Vector3.Back);
        await Until(() => Shop.DoorOpen == 0f && !Shop.Keeper.Visible, 60f);
        Check("closed at night, the keeper gone", Shop.DoorOpen == 0f && !Shop.Keeper.Visible, $"{Shop.DoorOpen} {Shop.Keeper.Visible}");
        Check("and nobody gets in", !await GoBy([Spot(0.1f, 6.3f), Spot(0.1f, 3f)], false, 0.5f, 2.5f) && !(Shop.ToLocal(Player.GlobalPosition).Z < 4.8f), $"{Me}");
        World.Segment = Segment.Morning;
        await Put(0.3f, 12f, Vector3.Back);
        await Until(() => Shop.DoorOpen == 1f && Shop.Keeper.Visible, 10f);
        Check("open again in the morning", Shop.DoorOpen == 1f && Shop.Keeper.Visible);
        // Anyone still inside at closing time can leave
        await Put(0.2f, 1.5f, Vector3.Back);
        World.Segment = Segment.Night;
        await Frames(120);
        Check("nobody is locked in", Shop.DoorOpen == 1f && await GoBy([Spot(0.1f, 3f), Spot(0.3f, 8f)], false, 0.5f, 12f), $"{Me}");
    }
}
