using System.Collections.Generic;
using System.Linq;
using Godot;
using ParkourMovement;

namespace ParkourClasses;

// Fights with whole songs. LT raises the instrument, and the right stick is then a wheel of eight notes: the first four of a tune, in time, are its spell for
// everyone near, and playing on makes it stronger. A single note does nothing. Notes that fit, and parkour moves on the beat, build a crescendo, and the finale lets it all go.
public partial class BardKit : ClassKit
{
    public override ClassDefinition Definition { get; } = new("Bard", 9, 1f, MoveSet.All, [], 100f) { Shirt = new(0.95f, 0.42f, 0.68f) };

    public override KitAction[] Actions { get; } =
    [
        new("bard_swing", PadSlot.X), new("bard_dodge", PadSlot.RB), new("bard_song", PadSlot.LB), new("bard_raise", PadSlot.LT), new("bard_finale", PadSlot.RT), new("bard_play", PadSlot.L3),
    ];

    private static readonly string[] Names = [.. BardSongs.Songs.Select(s => s.Name)];
    private static readonly Color[] Paints = [CombatFx.Wind, CombatFx.Gold, CombatFx.Frost, CombatFx.Fire];
    private static readonly Strike Blow = new(1.5f, 1.8f, 10f, 0.14f, 0.28f) { Poise = 10f, Knockback = 3f };
    public const float Beat = 0.67f, SongTime = 8f;
    private const float Window = 0.13f, HalfWindow = 0.08f, SongReach = 12f, MoveGain = 6f, NoteGain = 6f, BlowCost = 8f, LongestPause = 3f, Hard = 0.25f;     // seconds, metres, crescendo, stamina, beats, and a stun that breaks a song

    private readonly SongRun _run = new(Window / Beat);
    private readonly NoteWheel _wheel = new();
    private readonly HashSet<Combatant> _touched = new();       // who the song that is on works on
    private int _picked;
    private int _barFrom;           // a beat that a bar of the band begins on
    private float _beat, _songLeft;
    private bool _wasFree = true;

    public float Crescendo { get; private set; }
    public Song? Singing => _run.Now;
    public int SongLevel => _run.Level;
    public static float Delay { get; set; }                     // seconds that sound and screen come late, and the player's notes with them
    private double Felt => Host.Pad == null ? Position - Delay / Beat : Position;       // the beat they heard as they pushed
    // For whoever plays by the clock: the note of the verse to push now, 0 for not yet, -1 when no song is on
    public int NoteDue => _run.Now == null ? -1 : _run.At(_run.Next(Position)) is var note && note.At - Position < 0.03 ? note.Step : 0;
    public float ToBeat => Mathf.Min(_beat, Beat - _beat);      // seconds to the nearest one
    public bool OnBeat => ToBeat <= Window;
    private bool InTime => Mathf.PosMod((float)Felt, 1f) * Beat is var past && (Mathf.Min(past, Beat - past) <= Window || Mathf.Abs(past - Beat * 0.5f) <= HalfWindow);       // halfway counts too
    public bool Raised { get; private set; }                    // the right stick is the instrument's

    private int SongMeter => _run.Verse?.Meter ?? 4;

    public override bool TriggersInMotion => true;
    public override bool ClaimsFlick => Raised || Playing;
    public override bool TakesLook => Raised || Playing;
    public override float MoveScale => Playing ? 0f : 1f;
    public override bool BlocksJump => Playing;
    public override KitPose Pose => Host.KitHasButtons ? new(KitPoseKind.Play, 0.7f + 0.3f * Mathf.Cos(_beat / Beat * Mathf.Tau)) : default;

    public override string Label(PadSlot slot) => Playing ? PlayLabel(slot) : slot switch
    {
        PadSlot.X when Choosing => Names[0],
        PadSlot.Y when Choosing => Names[1],
        PadSlot.B when Choosing => Names[2],
        PadSlot.RB when Choosing => Names[3],
        PadSlot.X => "Swing the instrument",
        PadSlot.RB => "Dodge",
        PadSlot.LB => $"Next song: {Names[(_picked + 1) % 4]}",
        PadSlot.LT => Raised ? "Right stick: notes" : "Raise the instrument (hold)",
        PadSlot.RT => "Finale",
        PadSlot.L3 => "Ritual, or play freely",
        _ => "",
    };

    public override PadLayer[] Sheet { get; } =
    [
        PadLayer.Of("", "In combat, triggers in every move", (PadSlot.X, "Swing the instrument"), (PadSlot.RB, "Dodge"),
            (PadSlot.LB, "Next song: tap. Hold to pick"), (PadSlot.LT, "Raise the instrument (hold): the right stick plays notes"), (PadSlot.RT, "Finale: spends the crescendo"), (PadSlot.L3, "Ritual, or play freely: feet planted")),
        new("+LT", "while LT is held", [(PadPart.RightStick, "Notes 1 to 8: 1 is down, then clockwise up the scale. In time with the beat")]),
        new("+LB", "while LB is held", [.. BardSongs.Songs.Select((s, i) => (SongParts[i], $"{s.Name}: {Spaced(s.Steps)}, {s.Does}"))]),
        new("L3", "in a ritual or playing freely, L3 to stop",
        [
            (PadPart.RightStick, "Hold a note: it sounds on every beat"), (PadPart.LeftStick, "Time: 3/4, left 4/4, right 6/4"),
            (PadPart.FaceLeft, "Step 1, or 5 with LB"), (PadPart.FaceTop, "Step 2, or 6"), (PadPart.FaceRight, "Step 3, or 7"), (PadPart.RB, "Step 4, or 8"),
            (PadPart.LB, "Hold: steps 5 to 8"), (PadPart.LT, "Hold: flat"), (PadPart.RT, "Hold: sharp"), (PadPart.Up, "Octave up"), (PadPart.Down, "Octave down"),
            (PadPart.Left, "Notes, key chords, major, minor"), (PadPart.Right, "Lute, flute, violin, harp, drum"),
        ]),
    ];
    // The song that picking it with LB held would take
    private static readonly PadPart[] SongParts = [PadPart.FaceLeft, PadPart.FaceTop, PadPart.FaceRight, PadPart.RB];
    private static string Spaced(string steps) => string.Join(" ", steps.ToCharArray());
    public override string SheetNote => $"Four notes in time are a song; play its verse and it grows. Rituals are in 3/4: {string.Join(", ", BardSongs.Rituals.Select(r => $"{r.Name} {Spaced(r.Steps)}"))}.";
    public override string Status => Playing ? $"Playing the {Instrument.ToString().ToLower()} in {Meter}/4{(_ritual.Shown is { } rite ? $"   {rite.Tune.Name} {rite.Place}/{rite.Tune.Steps.Length}" : "")}"
        : $"Crescendo {Crescendo:0}   {(OnBeat ? "( o )" : "  .  ")}   {(_run.Now is { } song ? $"{Names[(int)song]} {_run.Level}, {_songLeft:0.0} s" : $"{Names[_picked]}: {Spaced(BardSongs.Songs[_picked].Steps)}, {BardSongs.Songs[_picked].Does}")}";

    public override void Equip() { (Crescendo, _beat) = (0f, 0f); SetUpStage(); }
    public override void Exit()
    {
        EndSong();
        Lower();
        (_ritual, _stage.Playing, _stage.Staff.Visible, _stage.Wheel.Visible) = (RitualRun.Empty, false, false, false);
        _cues.Clear();
    }

    protected override string WhyNot(string action) => !Playing && action == "bard_finale" && Crescendo < 10f ? "Needs 10 crescendo" : "";

    public override void Tick(float dt, Vector3 wishDir)
    {
        if ((_beat += dt) >= Beat) { _beat -= Beat; _beats++; OnTheBeat(); }
        TickMusic();
        Judge();
        if (Self.Stunned > Hard) Shaken();
        if (_run.Now != null && (_songLeft -= dt) <= 0f) EndSong();
        Crescendo = Mathf.Max(0f, Crescendo - 0.8f * dt);
        if (TickPlaying(wishDir)) return;
        _picked = Choose("bard_song", _picked, 4, dt);
        Moves();
        if (Choosing) { Lower(); return; }
        TickRaised(dt);
        if (Dodge("bard_dodge", wishDir, DodgeRules.Roll, 0.22f)) { Gain(OnBeat ? MoveGain : 0f); return; }
        if (!CanActAnywhere) return;
        if (Crescendo >= 10f && Pressed("bard_finale")) { Finale(); return; }
        if (Host.CanAct && Pressed("bard_swing") && Self.Spend(BlowCost)) Striker.Begin(Blow);
    }

    protected override string BlastSound => "spell_burst";

    private void OnTheBeat()
    {
        Vector3 feet = Self.Body.GlobalPosition + Vector3.Up * 0.05f;
        CombatFx.Ring(Self.Body, feet, 1.1f, new Color(Crescendo > 66f ? CombatFx.Gold : CombatFx.Arcane, 0.7f), Beat * 0.6f);
        if (Playing) RitualBeat(feet);
        else if (Band == BardBand.Off) Host.Sound("beat", feet, -3f);
        if (Mathf.PosMod(_beats - _barFrom, SongMeter) == 0) BandBar();
        if (_run.Now == Song.Drums) Blast(feet + Vector3.Up, 6f, new HitInfo { Damage = 2f + 2f * _run.Level, Poise = 8f }, CombatFx.Fire, volume: -10f);
    }

    // Off into a parkour move, or up into the air, on the beat
    private void Moves()
    {
        bool free = Host.Motor.FreeToAct && Self.Body.IsOnFloor();
        if (_wasFree && !free && OnBeat) { Gain(MoveGain); CombatFx.Burst(Self.Body.GetParent(), Host.Chest, CombatFx.Gold, 14, 2f); }
        _wasFree = free;
    }

    private void Gain(float amount) => Crescendo = Mathf.Clamp(Crescendo + amount, 0f, 100f);

    // --- fight songs

    private void TickRaised(float dt)
    {
        bool up = Held("bard_raise") && Host.TriggersLive;
        if (up && !Raised) _stage.Numbers = true;
        else if (!up) { Lower(); return; }
        Raised = true;
        if (Position - _lastNote > LongestPause) _run.Forget();
        int step = _wheel.Begin(Stick, dt, _run.Wanted(Felt, _picked));
        if (_struck.Count > 0) step = _struck.Dequeue();
        if (step > 0) Note(step);
    }

    private void Lower()
    {
        if (!Raised) return;
        Raised = _stage.Numbers = false;
        _wheel.Clear();
        _struck.Clear();
    }

    private void Note(int step)
    {
        bool inTime = InTime;
        int next = _run.Now != null ? _run.Next(Felt) : 0;
        double length = _run.Now != null ? _run.At(next).Length : 1;
        _lastNote = Position;
        _stage.Wheel.Ring(step);
        Host.StayInCombat();
        var was = _run.Now;
        var heard = _run.Hear(step, Felt, inTime);
        bool good = heard != Heard.Nothing || (was == null && inTime);
        if (heard == Heard.Cast || !_run.WasHit(next)) length = 1;
        SoundStep(step, good ? 0f : -5f, Beat * 0.9f * (float)length, good ? Colors.White : new Color(0.65f, 0.65f, 0.7f), length);
        if (heard != Heard.Nothing) Gain(NoteGain);
        if (heard != Heard.Cast) return;
        if (was != _run.Now) Release();
        (_songLeft, _picked) = (SongTime, (int)_run.Now);
        // The band goes over to its time with the verse
        _barFrom = (int)(_run.Start + _run.Verse.Pickup);
        _cues.RemoveAll(c => c.At > _run.Start - 0.1);
        Perform();
    }

    // What the last phrase was worth
    private void Judge()
    {
        switch (_run.Tick(Felt))
        {
            case Heard.Stronger or Heard.Kept: _songLeft = SongTime; Perform(); break;
            case Heard.Weaker: Reach(_songLeft); break;
            case Heard.Broke: Release(); Host.Say("The song falls apart"); break;
        }
    }

    // The song that is on, for everyone near
    private void Perform()
    {
        int song = (int)_run.Now;
        Vector3 here = Self.Body.GlobalPosition + Vector3.Up * 0.1f;
        for (int i = 0; i < _run.Level; i++) CombatFx.Ring(Self.Body.GetParent(), here, SongReach - i, Paints[song], 0.9f);
        Host.Sound("spell_cast", Host.Chest, -8f, 0.9f + 0.1f * _run.Level);
        foreach (var c in Area.Within(Self, here, SongReach, _run.Now != Song.Lullaby)) if (_run.Now != Song.Drums) _touched.Add(c);
        Reach(SongTime);
        foreach (var c in _touched) if (GodotObject.IsInstanceValid(c)) CombatFx.Burst(Self.Body.GetParent(), Area.Middle(c), Paints[song], 20, 2f);
    }

    private void Reach(float seconds)
    {
        foreach (var c in _touched)
        {
            if (!GodotObject.IsInstanceValid(c)) continue;
            c.SongLevel = _run.Level;
            if (_run.Now == Song.March) c.Hasted = Mathf.Max(c.Hasted, seconds);
            else if (_run.Now == Song.Anthem) c.Buffed = Mathf.Max(c.Buffed, seconds);
            else c.Slowed = Mathf.Max(c.Slowed, seconds);
        }
    }

    // It stops working at once, wherever it did
    private void Release()
    {
        foreach (var c in _touched) if (GodotObject.IsInstanceValid(c)) (c.Hasted, c.Buffed, c.Slowed) = (0f, 0f, 0f);
        _touched.Clear();
    }

    private void EndSong()
    {
        if (_run.Now != null) Release();
        _run.Clear();
    }

    // A hard blow ends whatever is being played
    private void Shaken()
    {
        if (_run.Now != null || _ritual != RitualRun.Empty) Host.Say("The music is broken off");
        EndSong();
        _ritual = _before = RitualRun.Empty;
    }

    private void Finale()
    {
        float part = Crescendo / 100f, reach = 4f + 8f * part;
        Crescendo = 0f;
        Host.Recover(0.4f);
        Vector3 here = Self.Body.GlobalPosition + Vector3.Up * 0.5f;
        for (int i = 1; i <= 3; i++) CombatFx.Ring(Self.Body.GetParent(), here, reach * i / 3f, CombatFx.Gold, 0.3f + 0.2f * i);
        foreach (var friend in Area.Within(Self, here, reach, true)) { friend.Heal(friend == Self ? 20f * part : 40f * part); CombatFx.Burst(Self.Body.GetParent(), Area.Middle(friend), CombatFx.Life, 24, 2f); }
        Blast(here, reach, new HitInfo { Damage = 30f * part, Poise = 40f * part, Knockback = 6f + 8f * part, Stun = 0.4f * part }, CombatFx.Gold);
        LastChord();
    }
}
