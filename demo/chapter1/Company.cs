using System;
using System.Collections.Generic;
using Godot;
using ParkourClasses;

// Who comes along to the temple: a companion who climbs, fights and talks, and a dog. The story hasn't said who the companion is yet, so
// the name and the lines are stand-ins. Their voice is recorded (demo/voices).
public partial class Company : Node
{
    public const string Kind = "Ranger", CompanionName = "Your companion";

    public DemoPlayer Player { get; init; }
    public ClassAlly Companion { get; private set; }
    public Pet Dog { get; private set; }
    public string Line { get; private set; } = "";
    public HashSet<string> Said { get; } = new();

    private readonly Queue<string> _lines = new();
    private Label _text;
    private AudioStreamPlayer _voice;
    private float _left, _quiet;

    public static Company Join(DemoPlayer player)
    {
        var company = new Company { Name = "Company", Player = player };
        player.GetParent().AddChild(company);
        return company;
    }

    public override void _Ready()
    {
        var tuning = new AllyTuning { ShowName = false, ShowMark = false, Practice = false, DownTime = 6f, Distance = 2.6f };
        Vector3 at = Player.GlobalPosition;
        Companion = Player.MakeAlly(Kind, ClassAlly.Spot(Player, 1) ?? at, Player.MakeBand(tuning));
        CombatDummy.DressSoldier(Companion, new(0.55f, 0.4f, 0.2f), new(0.22f, 0.25f, 0.2f));
        Player.GetParent().AddChild(Dog = new Pet { Name = "Dog", Player = Player, Position = ClassAlly.Spot(Player, 2) ?? at });
        Dog.Barked += mind => Say("dog-" + mind, mind == Pet.Mind.Secret ? "The dog's found something. Look." : "Follow the dog. It knows the way on.");

        var layer = new CanvasLayer { Layer = 25 };
        AddChild(layer);
        AddChild(_voice = new AudioStreamPlayer { Bus = ParkourMovement.AudioBuses.Voice });
        layer.AddChild(_text = new Label { HorizontalAlignment = HorizontalAlignment.Center, AnchorLeft = 0.2f, AnchorRight = 0.8f, AnchorTop = 0.17f, AnchorBottom = 0.17f, AutowrapMode = TextServer.AutowrapMode.WordSmart, MouseFilter = Control.MouseFilterEnum.Ignore });
        _text.AddThemeFontSizeOverride("font_size", (int)(22 * Chapter1Rules.TextScale));
        _text.AddThemeConstantOverride("outline_size", 8);
        _text.AddThemeColorOverride("font_outline_color", Colors.Black);
    }

    // The way through the part of the level they are in, and where it leads
    public void Take(Route route, Func<Vector3?> way = null, Func<IEnumerable<Vector3>> secrets = null)
    {
        Companion.Runner?.LetGo();
        Companion.Runner = route == null ? null : new RouteRunner(Companion, route) { MaxJump = 5f };
        Dog.Take(route);
        (Dog.Way, Dog.Secrets) = (way, secrets);
    }

    public void Bring() { Companion.Bring(); Dog.Bring(); }

    // Each line once, one after another
    public void Say(string key, string line) { if (Said.Add(key)) _lines.Enqueue(line); }

    // What can't wait for the others
    public void Shout(string key, string line)
    {
        if (!Said.Add(key)) return;
        _lines.Clear();
        (_left, _quiet) = (0f, 0f);
        _lines.Enqueue(line);
    }

    public override void _Process(double delta)
    {
        if (_left > 0f && (_left -= (float)delta) <= 0f) (_text.Text, Line, _quiet) = ("", "", 0.4f);
        if (_left > 0f || (_quiet -= (float)delta) > 0f || !_lines.TryDequeue(out var line)) return;
        Line = line;
        _text.Text = $"{CompanionName}: {line}";
        // Low in the picture during a camera shot, else clear of the character and the readouts
        _text.AnchorTop = _text.AnchorBottom = Player.ProcessMode == ProcessModeEnum.Disabled ? 0.79f : 0.17f;
        _left = 1.6f + line.Length * 0.055f;
        _voice.Stream = SpokenLines.Of("companion", line);
        if (_voice.Stream == null) return;
        _voice.Play();
        _left = Mathf.Max(_left, (float)_voice.Stream.GetLength() + 0.3f);
    }

    public override void _ExitTree()
    {
        if (IsInstanceValid(Companion)) Companion.QueueFree();
        if (IsInstanceValid(Dog)) Dog.QueueFree();
    }
}
