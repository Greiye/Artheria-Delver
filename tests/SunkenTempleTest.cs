using System.Linq;
using System.Threading.Tasks;
using Godot;

// The sunken temple from the landing to the way out, as a player would swim it: after the guide, past the others, away from the shark
public partial class SunkenTempleTest : UnderwaterProbe
{
    protected override async Task Run()
    {
        await Frames(30);
        Check("Starts dry on the landing", Player.IsOnFloor() && Me.DistanceTo(SunkenTemple.Start) < 1.5f, $"{Me}");
        var talk = Temple.Guide.GetChildren().OfType<Interactable>().Single();
        Check("The guide waits in the pool", Temple.Guide.Doing == Mermaid.Mind.Waits && talk.Live);
        await Put(new(0.6f, -0.5f, -3f), 0f);
        await Frames(60);
        talk.Act();
        await Frames(30);
        var chat = Temple.Guide.GetNode<Conversation>("Conversation");
        Check("and talks", chat.IsActive && chat.People.ContainsKey("guide"));
        for (int i = 0; i < 40 && IsInstanceValid(chat) && chat.IsActive; i++) { Press("ui_accept"); await Frames(12); }
        Check("Then she leads on", await Until(() => Temple.Guide.Doing == Mermaid.Mind.Leads, 3f), $"{Temple.Guide.Doing}");

        // She doesn't leave anyone behind
        await Frames(60 * 9);
        Check("She waits for who doesn't follow", Temple.Guide.At <= 2, $"lead {Temple.Guide.At}");

        await Follow(8, 90f);
        Check("After her through the tunnel and the hall", Me.Z > 55f && Self.IsAlive && Self.Health == Self.MaxHealth, $"{Me}, lead {Temple.Guide.At}, health {Self.Health}, breath {Player.Air.Left:0.00}");
        // A hard kick down the current, round the pillars
        foreach (var to in new Vector3[] { new(0f, -9.4f, 72f), new(1f, -9.4f, 80f), new(-1f, -9.4f, 86.5f), new(1f, -9.4f, 93f), new(-0.8f, -9.4f, 99.5f), new(0f, -9f, 107f) }) await SwimTo(to, 1.2f, true, 9f);
        Check("The shark wakes, and a hard kick gets away from it", Me.Z > 104f && Temple.Shark.Bites == 0 && Temple.Shark.Position.X < 4f, $"{Me}, {Temple.Shark.Bites} bites, shark {Temple.Shark.Position} {Temple.Shark.Doing}");
        await SwimTo(new(1f, -0.6f, 112f), 0.9f, true, 9f);
        Player.Rotation = new(0f, Mathf.Pi, 0f);
        Hold("forward", true); Hold("jump", true);
        bool dry = await Until(() => Temple.Done, 8f);
        Loose();
        Check("Up the shaft and out over the edge", dry, $"{Me}");
        Check("The guide has come along", await Until(() => Temple.Guide.Doing == Mermaid.Mind.Rests, 15f), $"{Temple.Guide.Doing} at {Temple.Guide.Position}");

        // Somebody who only swims along is caught
        await Put(new(0f, -10f, 70f));
        Temple.Shark.Position = new(7.6f, -10f, 73f);
        float health = Self.Health;
        for (int i = 0; i < 60 * 14 && Temple.Shark.Bites == 0; i++) { Look(new(0f, -9.2f, 104f)); Hold("forward", Me.Z < 100f); await Frames(1); }
        Loose();
        Check("A plain stroke doesn't", Temple.Shark.Bites > 0 && Self.Health < health && Self.IsAlive, $"{Self.Health}, {Me}");
        Check("It turns away after a bite", Temple.Shark.Doing == Shark.Mind.Turns);
        await Until(() => Temple.Shark.Doing == Shark.Mind.Hunts, 5f);
        Temple.Shark.TakeHit(20f, Temple.Shark.GlobalPosition, Vector3.Back);
        Check("and after a blow", Temple.Shark.Doing == Shark.Mind.Turns, $"{Temple.Shark.Combatant.Health}");
        await Put(new(0f, -8f, 50f));
        Check("It keeps to its run, and goes home", await Until(() => Temple.Shark.Doing == Shark.Mind.Sleeps, 40f), $"{Temple.Shark.Doing} at {Temple.Shark.Position}");

        // The others
        var one = Temple.Others[2];
        await Put(one.Position + new Vector3(0f, -0.9f, 3.6f), 0f);
        Check("One looks at who comes near", await Until(() => one.Doing == Mermaid.Mind.Looks, 4f), $"{one.Doing}");
        float apart = one.Position.DistanceTo(Me + Vector3.Up);
        bool yields = false;
        await SwimTo(one.Position, 1.2f, false, 5f, () => yields |= one.Doing == Mermaid.Mind.Yields);
        await Frames(90);
        Check("and makes way", yields && one.Position.DistanceTo(Me + Vector3.Up) > 1.4f, $"{apart:0.0} to {one.Position.DistanceTo(Me + Vector3.Up):0.0} m");
        var school = Temple.Fish[1];
        await Put(school.Middle - SunkenTemple.Site + new Vector3(0f, -1f, 0f));
        await Frames(50);
        float least = Enumerable.Range(0, school.Count).Min(i => (school.ToGlobal(school.Multimesh.GetInstanceTransform(i).Origin) - Player.GlobalPosition - Vector3.Up).Length());
        Check("Fish scatter", least > 1f, $"nearest {least:0.0} m");

        Temple.Free();
        await Frames(5);
        Check("Closing it leaves no water behind", Swimming.Waters.At(SunkenTemple.Site + new Vector3(0f, -3f, 0f)) == null && Self is { Wading: 1f, Swims: false, Submerged: false } && SunkenTemple.Now == null);
    }

    private async Task Follow(int until, float seconds)
    {
        for (int i = 0; i < seconds * 60f && Temple.Guide.At < until; i++)
        {
            Vector3 her = Temple.Guide.Position;
            // Through the doorways rather than their walls
            if (Me.Z < 10f && her.Z > 10f && Me.Y > -5.9f) her = new(0f, -5f, 9f);
            // and steeply down out of the pocket, for at its surface one has to look well down to dive
            if (Me.Z is > 20.5f and < 25.8f && her.Z > 26f && Me.Y > -5.4f) her = Me + new Vector3(0f, -1.5f, 1f);
            bool goes = her.DistanceTo(Me + Vector3.Up) > 2f;
            Look(her);
            Hold("forward", goes);
            Hold("jump", !goes && Self.Submerged && Me.Z is > 20.5f and < 25.5f);
            await Frames(1);
        }
        Loose();
    }

    private static void Press(string action)
    {
        foreach (bool down in new[] { true, false }) Input.ParseInputEvent(new InputEventAction { Action = action, Pressed = down });
    }
}
