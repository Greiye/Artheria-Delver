using System;
using System.Linq;
using System.Threading.Tasks;
using Godot;
using ParkourClasses;

// Headless playthrough of the Project Delve intro: stall, bar, both waves, the Dealbreaker, the job, and the climb, done with the buttons.
// Run: godot --headless --fixed-fps 60 --path . res://tests/delve_intro_test.tscn [-- --class=Rogue]
public partial class DelveIntroTest : Node
{
    private int _failures;
    private Node3D _map;
    private DemoPlayer _player;
    private Chapter1 _chapter;
    private DelveIntro _intro;

    private void Check(string name, bool ok, string detail = "")
    {
        GD.Print((ok ? "PASS " : "FAIL ") + name + (detail == "" ? "" : " — " + detail));
        if (!ok) _failures++;
    }

    public override async void _Ready()
    {
        ProcessMode = ProcessModeEnum.Always;
        try { await Run(); }
        catch (Exception e) { Check("No exception", false, e.ToString()); }
        GD.Print(_failures == 0 ? "ALL PASSED" : $"{_failures} FAILED");
        GetTree().Quit(_failures == 0 ? 0 : 1);
    }

    private async Task Frames(int n) { for (int i = 0; i < n; i++) await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame); }
    private async Task<bool> Until(Func<bool> done, int frames = 600) { for (int i = 0; i < frames && !done(); i++) await Frames(1); return done(); }
    private Vector3 At => _player.GlobalPosition - DelveIntro.Site;
    private Combatant Self => _player.Classes.Self;

    private async Task Tap(string action, int held = 3) { Input.ActionPress(action); await Frames(held); Input.ActionRelease(action); await Frames(2); }

    private async Task Open(bool skip = true)
    {
        if (_map != null) { _map.QueueFree(); await Frames(3); }
        _map = GD.Load<PackedScene>("res://demo/parkour_test.tscn").Instantiate<Node3D>();
        AddChild(_map);
        _map.ProcessMode = ProcessModeEnum.Pausable;
        _player = _map.GetNode<DemoPlayer>("Player");
        _player.Enemies = false;
        await Frames(3);
        _chapter = Chapter1.Open(_player);
        _intro = _map.GetNode<DelveIntro>("DelveIntro");
        await Frames(3);
        if (skip) { _intro.Shot.End(); await Frames(7); }
    }

    // Stands at something and uses it with the button, as a player would
    private async Task Use(Vector3 from, Vector3 facing)
    {
        _player.GoTo(DelveIntro.Site + from, Mathf.Atan2(-facing.X, -facing.Z), 8);
        await Frames(20);
        await Tap("interact");
    }

    // Through a talk, taking the first answer or the one asked for
    private async Task Converse(int answer = 0)
    {
        await Until(() => _intro.Dialogue.IsActive, 60);
        for (int i = 0; i < 40 && _intro.Dialogue.IsActive; i++)
        {
            await Frames(2);
            if (_intro.Dialogue.Balloon is not { } balloon || !IsInstanceValid(balloon)) continue;
            balloon.CompleteTyping();
            if (answer > 0 && balloon.ResponseCount > 0) balloon.ChooseResponse(answer);
            else
            {
                // The first answer has the focus, so A on the pad does both
                Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = JoyButton.A, Pressed = true });
                await Frames(3);
                Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = JoyButton.A, Pressed = false });
            }
        }
        await Frames(4);
    }

    // On to the next question, and this answer to it
    private async Task Pick(int answer)
    {
        for (int i = 0; i < 30; i++)
        {
            await Frames(3);
            if (_intro.Dialogue.Balloon is not { } balloon || !IsInstanceValid(balloon)) continue;
            balloon.CompleteTyping();
            if (balloon.ResponseCount > 0) { balloon.ChooseResponse(answer); await Frames(3); return; }
            balloon.Advance();
        }
    }

    // From the middle of a palm to the nearest of the weapon's held parts
    private float PalmGap(bool right) => _intro.Taking?.Off(right) ?? 1f;

    private void Fell(ClassEnemy foe)
    {
        foe.Combatant.Invulnerable = 0f;
        foe.Combatant.Tough = false;
        foe.Combatant.Take(new HitInfo { Damage = 9999f, Unblockable = true, Source = Self });
    }

    private async Task Run()
    {
        OptionsStore.File = "user://delve_intro_test.cfg";
        SystemRegistry.Reload();
        string only = OS.GetCmdlineUserArgs().FirstOrDefault(a => a.StartsWith("--class="))?[8..];
        if (only == null) { await Opening(); await EmptyHands(); }
        foreach (var ware in DelveIntro.Wares) if (only == null || ware.Class == only) await Purchase(ware);
        if (only == null || only == "Fighter") await Playthrough();
    }

    // The opening: skipped only by holding, and left alone it comes to rest where the player's camera is
    private async Task Opening()
    {
        await Open(skip: false);
        Check("It opens on the town, with nothing to do", _intro.Now == DelveIntro.Beat.Opening && !_player.Camera.Camera.Current && _player.ProcessMode == ProcessModeEnum.Disabled);
        await Frames(120);
        await Tap("jump", 5);
        Check("A press doesn't skip it", !_intro.Shot.Over);
        Check("Holding does", await Held("jump", () => _intro.Now == DelveIntro.Beat.Street, 60) && _player.Camera.Camera.Current && _player.ProcessMode == ProcessModeEnum.Inherit);
        await Open(skip: false);
        Transform3D last = default;
        float seconds = 0f;
        for (; seconds < 40f && _intro.Now == DelveIntro.Beat.Opening; seconds += 1f / 60f) { last = GetViewport().GetCamera3D().GlobalTransform; await Frames(1); }
        await Frames(1);
        var own = _player.Camera.Camera.GlobalTransform;
        Check("It lasts 20 to 30 seconds", seconds is >= 20f and <= 30f, $"{seconds:0.0} s");
        Check("And ends where the player's camera is", last.Origin.DistanceTo(own.Origin) < 0.05f && last.Basis.Z.AngleTo(own.Basis.Z) < 0.02f, $"{last.Origin.DistanceTo(own.Origin):0.000} m, {last.Basis.Z.AngleTo(own.Basis.Z):0.000} rad");
    }

    private async Task<bool> Held(string action, Func<bool> done, int frames) { Input.ActionPress(action); bool did = await Until(done, frames); Input.ActionRelease(action); await Frames(3); return did; }

    // Nothing but walking, running, looking and using things until there is a weapon
    private async Task EmptyHands()
    {
        await Open();
        Vector3 from = At;
        Input.ActionPress("forward"); await Frames(60); Input.ActionRelease("forward"); await Frames(20);
        Check("Walks", At.Z > from.Z + 1.5f, $"{At}");
        Vector3 stood = At;
        float high = At.Y, tall = ((CapsuleShape3D)_player.Motor.Collider.Shape).Height;
        foreach (string action in new[] { "jump", "crouch", "dash", "fighter_light", "fighter_heavy", "attack", "slide", "roll", "flip", "prime_stance", "spin_modifier" })
        {
            if (!InputMap.HasAction(action)) continue;
            Input.ActionPress(action);
            for (int i = 0; i < 12; i++) { await Frames(1); high = Mathf.Max(high, At.Y); tall = Mathf.Min(tall, ((CapsuleShape3D)_player.Motor.Collider.Shape).Height); }
            Input.ActionRelease(action); await Frames(4);
        }
        Check("Nor does any of it move the player", ((At - stood) with { Y = 0f }).Length() < 0.1f, $"{At - stood}");
        Check("No jump, no crouch, nothing drawn, no blow", high < 0.25f && tall > 1.5f && !_player.Weapons.IsRaised && _player.Weapons.Items.Count == 0 && _player.Classes.Kit == null, $"{high:0.00} {tall:0.00} {_player.Weapons.Items.Count}");
    }

    // Each weapon: talked over, paid for, held, and its class able to get up the temple by hand
    private async Task Purchase(DelveIntro.Ware ware)
    {
        await Open();
        Check($"{ware.Name}: starts with no class", _player.Classes.Kit == null && _player.Bare && _intro.Now == DelveIntro.Beat.Street);
        int i = Array.IndexOf(DelveIntro.Wares, ware);
        var spot = new Vector3(-3.6f, 0.1f, 34f + DelveIntro.Along(i));
        await Use(spot, Vector3.Left);
        Check($"{ware.Name}: the button opens the talk", _intro.Dialogue.IsActive, _player.Task);
        var talk = _intro.Dialogue;
        Check($"{ware.Name}: she asks what weapon tonight", talk.Balloon.BodyText == "What weapon tonight?", talk.Balloon.BodyText);
        await Pick(i);
        await Frames(5);
        Check($"{ware.Name}: the camera goes to it", talk.Shows == ware.Cue, talk.Shows);
        await Pick(1);
        Check($"{ware.Name}: another costs nothing", _intro.Bought == null && _intro.Talk.Gold == DelveIntro.Purse && _player.Classes.Kit == null && talk.IsActive);
        await Pick(i);
        await Pick(0);
        for (int t = 0; t < 30 && talk.IsActive; t++) { talk.Balloon?.CompleteTyping(); talk.Balloon?.Advance(); await Frames(3); }
        await Frames(2);
        var taking = _intro.Taking;
        Check($"{ware.Name}: it changes hands", taking != null && _player.ProcessMode == ProcessModeEnum.Disabled);
        if (taking == null) return;
        float far = 0f, seconds = 0f;
        for (; IsInstanceValid(taking) && !taking.Over; seconds += 1f / 60f)
        {
            if (seconds > 3.2f) far = Mathf.Max(far, Mathf.Max(PalmGap(true), PalmGap(false)));
            await Frames(1);
        }
        Check($"{ware.Name}: four to six seconds, both hands on it", seconds is > 4f and < 6f && far < 0.05f, $"{seconds:0.0} s, {far * 100f:0.0} cm off");
        await Frames(4);
        Check($"{ware.Name}: makes a {ware.Class}", _intro.Bought == ware && _player.Classes.Kit?.Definition.Name == ware.Class && _intro.Talk.Gold == DelveIntro.Purse - 50, _player.Classes.Kit?.Definition.Name);
        Check($"{ware.Name}: the task names its buttons", !ParkourMovement.MoveList.Fill(_player.Task, true).Contains("not bound"), ParkourMovement.MoveList.Fill(_player.Task, true));
        if (ware.Cue == "axe") Check("The axe is in the hand", _player.PropHands.Held?.Kind.Name == "hatchet");
        string[] worn = [.. _player.Weapons.Skeleton.GetChildren().Select(c => c.Name.ToString())];
        Check($"{ware.Name}: worn if it is to be worn", worn.Count(n => n.StartsWith("Gauntlet_")) == (ware.Cue == "gauntlets" ? 12 : 0) && worn.Count(n => n.StartsWith("Boot_")) == (ware.Cue == "boots" ? 4 : 0) && _player.Classes.Self.Bracers == (ware.Cue == "gauntlets"), string.Join(" ", worn));
        if (ware.Cue is "gauntlets" or "boots") Check($"{ware.Name}: no blade besides", _player.Classes.Carried.Count == 0);
        if (ware.Cue == "longsword") Check("The longsword is what it draws", _player.Weapons.Pick(ParkourWeapons.Weapon.Knife)?.Name == "Longsword");
        _intro.ToTemple(["torch"]);
        await Up(ware.Class);
    }

    // The whole way by the buttons: hand over hand, the plank, hand over hand, down and up beside the bridge, the stairs
    private async Task Up(string who)
    {
        Check($"{who}: fades to the foot of the temple", await Until(() => _intro.Now == DelveIntro.Beat.Climb, 200) && At.DistanceTo(DelveIntro.Temple) < 1f, $"{At}");
        Check($"{who}: the camera move can be skipped", _intro.Shot is { Over: false } && _player.ProcessMode == ProcessModeEnum.Disabled);
        _intro.Shot._Input(new InputEventAction { Action = "jump", Pressed = true });
        await Frames(2);
        Check($"{who}: and gives the view back", _intro.Shot.Over && _player.Camera.Camera.Current && _player.ProcessMode == ProcessModeEnum.Inherit);
        await Frames(30);
        int start = _intro.Falls;
        float seconds = await Wall(3.2f, 5.5f);
        Check($"{who}: up the first wall by hand", _intro.Rest == 1, $"{seconds:0.0} s at agility {_player.Motor.Agility.Rating}, grip {_player.Motor.Grip:0.00}, ledge {_intro.Rest}, {At}, falls {_intro.Falls - start}");
        if (_intro.Rest != 1) return;
        await Walk(new(6.1f, 5.5f, 221.5f)); await Walk(new(6.1f, 5.5f, 228f)); await Walk(new(1f, 5.5f, 230f));
        Check($"{who}: round the gap by the plank", _intro.Rest == 2, $"ledge {_intro.Rest}, {At}, falls {_intro.Falls - start}");
        seconds = await Wall(1.2f, 11f);
        Check($"{who}: up the second wall by hand", _intro.Rest == 3, $"{seconds:0.0} s at agility {_player.Motor.Agility.Rating}, grip {_player.Motor.Grip:0.00}, ledge {_intro.Rest}, {At}, falls {_intro.Falls - start}");
        Check($"{who}: the ledge has come down", _intro.Collapsed);
        if (_intro.Rest != 3) return;
        await Walk(new(-6.2f, 11f, 239f)); await Walk(new(-6.2f, 9.4f, 245f));
        Input.ActionPress("forward");
        for (int i = 0; i < 400 && At.Z < 248.5f; i++) { if (i % 40 == 5 && _player.IsOnFloor()) Input.ActionPress("jump"); if (i % 40 == 9) Input.ActionRelease("jump"); await Frames(1); }
        Input.ActionRelease("jump"); Input.ActionRelease("forward");
        await Frames(20);
        await Walk(new(0f, 11f, 250f));
        Check($"{who}: past the broken bridge the slow way", _intro.Rest == 4, $"ledge {_intro.Rest}, {At}, falls {_intro.Falls - start}");
        if (_intro.Rest != 4) return;
        await Walk(new(0f, 12.6f, 262.5f));
        Check($"{who}: in at the door, and on to Floor 1", await Until(() => _chapter.Now == Chapter1.Phase.Floor1, 200), $"{_chapter.Now}, {At}");
        await Frames(200);
        Check($"{who}: the intro is gone and limb climbing as it was", !IsInstanceValid(_intro) && !_player.Motor.LimbClimbing && _player.GlobalPosition.DistanceTo(Chapter1.Site + new Vector3(0f, 0.2f, -28f)) < 2f, $"{_player.GlobalPosition}");
    }

    private float _x;
    private async Task<float> Wall(float x, float top)
    {
        float foot = At.Y;
        await Walk(new(x, foot, foot > 1f ? 231.8f : 212.8f));
        _player.Rotation = new(0f, Mathf.Pi, 0f);
        await Frames(5);
        Input.ActionPress("forward");
        await Frames(4);
        await Tap("jump");
        bool limbs = false;
        int frames = 0, onWall = 0;
        for (; frames < 60 * 45 && !(At.Y > top - 0.2f && _player.IsOnFloor()); frames++)
        {
            limbs |= _player.Motor.IsLimbClimbing;
            if (_player.Motor.IsLimbClimbing) onWall++;
            // Lets go of the wall to mantle once on the edge
            if (_player.Motor.IsOnLedge && frames % 30 == 0) await Tap("jump");
            else if (!_player.Motor.IsGripping && _player.IsOnFloor() && frames % 90 == 60) await Tap("jump");
            await Frames(1);
        }
        await Frames(25);
        Input.ActionRelease("forward");
        await Frames(10);
        Check("  limb by limb", limbs);
        return onWall / 60f;
    }

    private async Task Walk(Vector3 to)
    {
        Input.ActionPress("forward", 0.75f);
        for (int i = 0; i < 700; i++)
        {
            Vector3 way = (to - At) with { Y = 0f };
            if (way.Length() < 0.35f || !IsInstanceValid(_intro) || _intro.Now == DelveIntro.Beat.Done) break;
            _player.Rotation = new(0f, Mathf.Atan2(-way.X, -way.Z), 0f);
            await Frames(1);
        }
        Input.ActionRelease("forward");
        await Frames(12);
    }

    private async Task Playthrough()
    {
        await Open();
        Check("It is night", _map.GetNode<DirectionalLight3D>("Sun").LightEnergy < 0.2f);
        await Use(new(-3.6f, 0.1f, 32.5f), Vector3.Left);
        await Pick(0); await Pick(0); await Converse(0);
        await Until(() => _intro.Taking != null, 30);
        _intro.Taking.End();
        await Frames(4);
        Check("Two of them wait in the tavern without a fight", _intro.Now == DelveIntro.Beat.Tavern && _intro.Left == 2);
        await Use(new(-3.8f, 0.1f, 70.6f), Vector3.Right * -1f);
        await Frames(120);
        Check("Nobody swings before the question", Self.Health >= Self.MaxHealth || _intro.Dialogue.IsActive);
        await Converse(0);
        Check("The question starts the first wave", await Until(() => _intro.Now == DelveIntro.Beat.WaveOne, 120));

        // Down in the first wave: it starts over
        Self.Take(new HitInfo { Damage = 9999f, Unblockable = true });
        await Until(() => !Self.IsAlive, 30);
        Check("Down is game over", await Until(() => _chapter.Over is { Title: "Game over" }, 600) && GetTree().Paused);
        Check("With another go lit first, and the menu below", _chapter.Over.First.Text == "Retry from checkpoint" && _chapter.Over.First.HasFocus() && _chapter.Over.Named("Main menu") != null);
        await Frames(60);
        Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = JoyButton.A, Pressed = true }); await Frames(3);
        Input.ParseInputEvent(new InputEventJoypadButton { ButtonIndex = JoyButton.A, Pressed = false });
        await Frames(5);
        Check("After a knockout the wave starts over", await Until(() => Self.IsAlive && _intro.Now == DelveIntro.Beat.WaveOne && _intro.Left == 1 && _intro.Falls == 1, 900), $"{_intro.Now} {_intro.Left}");
        Self.MaxHealth = Self.Health = 99999f;

        Check("One fights and one only watches", _intro.Runner is { Squad.Tuning.Attack: false } && _intro.Foes.Count == 2 && _intro.Foes[0].Squad.Tuning is { Attack: true, Speed: EnemyTuning.EasedSpeed, Blows: EnemyTuning.EasedBlows } && _intro.Foes[0].Combatant.BlowPace == EnemyTuning.EasedBlows, $"{_intro.Foes.Count}");
        Fell(_intro.Foes[0]);
        await Frames(3);
        Check("Beaten, he is limp on the floor and breathing", _intro.Foes[0].Motor.IsRagdolling && _intro.Foes[0].Combatant.Finishable);
        Check("The one who watched goes for help, with the camera on him", await Until(() => _intro.Now == DelveIntro.Beat.Call, 30) && _intro.Shot is { Over: false } && _player.ProcessMode == ProcessModeEnum.Disabled, $"{_intro.Now}");
        var runner = _intro.Runner;
        Check("And gets through the back room door", await Until(() => _intro.Now == DelveIntro.Beat.Mend, 400) && runner.GlobalPosition.Z - DelveIntro.Site.Z > 81f, $"{runner.GlobalPosition - DelveIntro.Site}");
        await Frames(5);
        Check("Which shuts, and the player has the evening back", !_intro.GetNode<CampaignDoor>("BackRoomDoor").Open && _player.ProcessMode == ProcessModeEnum.Inherit && _player.Camera.Camera.Current);
        await Frames(400);
        Check("Nobody comes while the wounds are seen to", _intro.Now == DelveIntro.Beat.Mend && Self.Health == Self.MaxHealth, $"{_intro.Now}");
        await Use(new(0f, 0.1f, 78.6f), Vector3.Back);
        Check("The door is the player's to open, on two of them", await Until(() => _intro.Now == DelveIntro.Beat.WaveTwo, 30) && _intro.Left == 2 && _intro.GetNode<CampaignDoor>("BackRoomDoor").Open, $"{_intro.Now} {_intro.Left}");
        var armored = _intro.Armored;
        Check("One in a helmet and gauntlets, and no more armor than that", armored.Combatant is { Bracers: true, Worn: [{ Id: "open_helmet" }] } && armored.FindChildren("Plate_chest", "BoneAttachment3D", true, false).Count == 0 && armored.FindChildren("Gauntlet_*", "BoneAttachment3D", true, false).Count > 0 && _intro.Foes.Count(f => f.Combatant.Worn.Length > 0) == 1, $"{armored.FindChildren("*", "BoneAttachment3D", true, false).Count}");
        _player.GlobalPosition = DelveIntro.Site + new Vector3(4f, 0.1f, 70f);
        Check("They come through it after the player", await Until(() => _intro.Foes.Where(f => f.Combatant.IsAlive).All(f => f.GlobalPosition.Z - DelveIntro.Site.Z < 80f), 900), string.Join(" ", _intro.Foes.Select(f => (f.GlobalPosition - DelveIntro.Site).ToString("0.0"))));
        foreach (var foe in _intro.Foes.ToArray()) Fell(foe);
        Check("Both down, the yard door waits", await Until(() => _intro.Now == DelveIntro.Beat.Rest, 30));
        await Frames(300);
        Check("For as long as the player likes", _intro.Now == DelveIntro.Beat.Rest && _intro.Boss == null);
        await Use(new(0f, 0.1f, 98.6f), Vector3.Back);
        Check("Opened, the Dealbreaker comes in", await Until(() => _intro.Now == DelveIntro.Beat.BossEntry, 60) && _player.ProcessMode == ProcessModeEnum.Disabled, $"{_intro.Now}");
        Check("The scene ends by itself", await Until(() => _intro.Now == DelveIntro.Beat.Boss, 400) && _player.ProcessMode == ProcessModeEnum.Inherit && _player.Camera.Camera.Current);
        await Frames(5);
        Self.MaxHealth = Self.Health = 99999f;
        var boss = _intro.Boss;
        var suit = boss.FindChildren("Plate_*", "BoneAttachment3D", true, false).Cast<BoneAttachment3D>().ToArray();
        Check("He wears his plate, both sides", suit.Length == 17 && suit.All(p => p.GetChild<MeshInstance3D>(0).Mesh.GetSurfaceCount() > 0), $"{suit.Length} pieces");
        Check("He carries a hammer", boss.Classes.Kit is IStaffUser { Staff.Tip: StaffTip.Hammer });

        // Left to himself beside a post he hits it sooner or later
        var post = _intro.Things.Standing.First(p => p.Kind.Name == "post");
        post.TakeBlow(500f, post.GlobalPosition, Vector3.Forward);
        Check("Ordinary blows don't use the post up", !post.IsBroken);
        bool stuck = false;
        for (int i = 0; i < 60 * 60 && !stuck; i++)
        {
            // He can break one another way, kicking it over as a thing to hand, and then it is gone: stand by the next
            if (!IsInstanceValid(post) || post.IsBroken) post = _intro.Things.Standing.FirstOrDefault(p => IsInstanceValid(p) && !p.IsBroken && p.Kind.Name == "post");
            if (post == null) break;
            Vector3 beside = post.GlobalPosition with { Y = 0.1f }, away = ((beside - boss.GlobalPosition) with { Y = 0f }).Normalized();
            if (_player.GlobalPosition.DistanceTo(beside) > 1.1f) _player.GlobalPosition = beside + away.Rotated(Vector3.Up, 1.3f) * 0.8f;
            await Frames(1);
            stuck = _intro.PostsBroken > 0;
        }
        Check("His hammer sticks in a post, and leaves him open", stuck && boss.Combatant.Staggered > 1.5f, $"{boss.Combatant.Staggered:0.0} s");
        Fell(boss);
        Check("Then somebody has an offer", await Until(() => _intro.Now == DelveIntro.Beat.Offer, 60));
        Check("He walks up and talks", await Until(() => _intro.Dialogue.IsActive, 1500));
        await Converse(0);
        await Until(() => _intro.Dialogue.IsActive, 10);
        await Converse(0);          // straight on into what he lends
        Check("And over the gear, and that is Part 2", _chapter.Part == 2 && _chapter.Loan.Length > 0, $"{_chapter.Now} {_chapter.Loan.Length}");
        Check("Agreed, it fades to the temple", await Until(() => _intro.Now == DelveIntro.Beat.Climb, 200) && _map.GetNode<DirectionalLight3D>("Sun").LightEnergy > 0.5f);

        // Off a ledge
        _intro.Shot.End();
        _player.GlobalPosition = DelveIntro.Site + new Vector3(0f, 5.6f, 218f);
        await Until(() => _intro.Rest == 1, 60);
        int falls = _intro.Falls;
        _player.GlobalPosition = DelveIntro.Site + new Vector3(0f, 5.2f, 224.7f);
        Check("A fall leads back to the last ledge", await Until(() => _intro.Falls == falls + 1, 200) && At.DistanceTo(new(0f, 5.6f, 217.5f)) < 1f && _chapter.Loan.Length > 0, $"{At}");
    }
}
