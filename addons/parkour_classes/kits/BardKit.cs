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

    private static readonly Color[] Paints = [CombatFx.Wind, CombatFx.Gold, CombatFx.Frost, CombatFx.Fire, CombatFx.Life, CombatFx.Arcane, CombatFx.Stone, new(1f, 0.5f, 0.8f)];
    private static readonly Strike Blow = new(1.5f, 1.8f, 10f, 0.14f, 0.28f) { Poise = 10f, Knockback = 3f };
    public const float Beat = 0.67f, SongTime = 8f;
    private const float Window = 0.13f, HalfWindow = 0.08f, SongReach = 12f, ReelReach = 8f, MoveGain = 6f, NoteGain = 6f, BlowCost = 8f, LongestPause = 3f, Hard = 0.25f;     // seconds, metres, crescendo, stamina, beats, and a stun that breaks a song

    private readonly SongRun _run = new(Window / Beat);
    private readonly NoteWheel _wheel = new();
    private readonly HashSet<Combatant> _touched = new();       // who the song that is on works on
    private int _picked;                                        // a place in the set
    private Song[] _set;
    private Ritual[] _rites;
    private double _barFrom, _pulse;                            // a beat that a bar of the band begins on, and the next that a foot taps
    private int _group;                                         // which of the bar's groups that one begins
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

    private double SongMeter => _run.Verse?.Meter ?? 4;
    private double[] Groups => _run.Verse?.Groups ?? Four;
    private static readonly double[] Four = [1, 1, 1, 1];
    private Tune InSet(int place) => BardSongs.Songs[(int)_run.Of[place % _run.Of.Length]];

    public override bool TriggersInMotion => true;
    public override bool ClaimsFlick => Raised || Playing;
    public override bool TakesLook => Raised || Playing;
    public override float MoveScale => Playing ? 0f : 1f;
    public override bool BlocksJump => Playing;
    public override KitPose Pose => Host.KitHasButtons ? new(KitPoseKind.Play, 0.7f + 0.3f * Mathf.Cos(_beat / Beat * Mathf.Tau)) : default;

    public override string Label(PadSlot slot) => Playing ? PlayLabel(slot) : slot switch
    {
        PadSlot.X when Choosing => InSet(0).Name,
        PadSlot.Y when Choosing => InSet(1).Name,
        PadSlot.B when Choosing => InSet(2).Name,
        PadSlot.RB when Choosing => InSet(3).Name,
        PadSlot.X => "Swing the instrument",
        PadSlot.RB => "Dodge",
        PadSlot.LB => $"Next song: {InSet((_picked + 1) % SongBook.Places).Name}",
        PadSlot.LT => Raised ? "Right stick: notes" : "Raise the instrument (hold)",
        PadSlot.RT => "Finale",
        PadSlot.L3 => "Ritual, or play freely",
        _ => "",
    };

    public override PadLayer[] Sheet =>
    [
        PadLayer.Of("", "In combat, triggers in every move", (PadSlot.X, "Swing the instrument"), (PadSlot.RB, "Dodge"),
            (PadSlot.LB, "Next song: tap. Hold to pick"), (PadSlot.LT, "Raise the instrument (hold): the right stick plays notes"), (PadSlot.RT, "Finale: spends the crescendo"), (PadSlot.L3, "Ritual, or play freely: feet planted")),
        new("+LT", "while LT is held", [(PadPart.RightStick, "Notes 1 to 8: 1 is down, then clockwise up the scale. In time with the beat")]),
        new("+LB", "while LB is held", [.. SongBook.Set.Select(s => BardSongs.Songs[(int)s]).Select((s, i) => (SongParts[i], $"{s.Name}: {Spaced(s.Steps)}, {s.Does}"))]),
        new("L3", "in a ritual or playing freely, L3 to stop",
        [
            (PadPart.RightStick, "Hold a note: it sounds on every beat"), (PadPart.LeftStick, "Time: 3/4, left 4/4, right a quick 9/8"),
            (PadPart.FaceLeft, "Step 1, or 5 with LB"), (PadPart.FaceTop, "Step 2, or 6"), (PadPart.FaceRight, "Step 3, or 7"), (PadPart.RB, "Step 4, or 8"),
            (PadPart.LB, "Hold: steps 5 to 8"), (PadPart.LT, "Hold: flat"), (PadPart.RT, "Hold: sharp"), (PadPart.Up, "Octave up"), (PadPart.Down, "Octave down"),
            (PadPart.Left, "Notes, key chords, major, minor"), (PadPart.Right, "Lute, flute, violin, harp, drum"),
        ]),
    ];
    // The song that picking it with LB held would take
    private static readonly PadPart[] SongParts = [PadPart.FaceLeft, PadPart.FaceTop, PadPart.FaceRight, PadPart.RB];
    private static string Spaced(string steps) => string.Join(" ", steps.ToCharArray());
    public override string SheetNote => $"Four notes in time are a song; play its verse and it grows. Rituals: {string.Join(", ", SongBook.Rites.Select(r => BardSongs.Rituals[(int)r]).Select(r => $"{r.Name} {Spaced(r.Steps)} in {(r.Quick ? "9/8" : "3/4")}"))}. A music stand changes the songs you have ready; sheet music teaches new ones.";
    public override string Status => Playing ? $"Playing the {Instrument.ToString().ToLower()} in {TimeSign}{(_ritual.Shown is { } rite ? $"   {rite.Tune.Name} {rite.Place}/{rite.Tune.Steps.Length}" : "")}"
        : $"Crescendo {Crescendo:0}   {(OnBeat ? "( o )" : "  .  ")}   {(_run.Now is { } song ? $"{BardSongs.Songs[(int)song].Name} {_run.Level}, {_songLeft:0.0} s" : $"{InSet(_picked).Name}: {Spaced(InSet(_picked).Steps)}, {InSet(_picked).Does}")}";

    public override void Equip() { (Crescendo, _beat) = (0f, 0f); SetUpStage(); }
    public override void Exit()
    {
        EndSong();
        Lower();
        (_ritual, _stage.Playing, _stage.Staff.Visible, _stage.Wheel.Visible) = (_ritual.Afresh(), false, false, false);
        _cues.Clear();
    }

    protected override string WhyNot(string action) => !Playing && action == "bard_finale" && Crescendo < 10f ? "Needs 10 crescendo" : "";

    internal protected override bool QuickPick(int which) { _picked = which; Host.Say($"{InSet(which).Name} picked"); return true; }
    public override string QuickText(int which) => $"Pick {InSet(which).Name}";

    public override void Tick(float dt, Vector3 wishDir)
    {
        TakeSet();
        bool first = _beat < Beat * 0.5f;
        if ((_beat += dt) >= Beat) { _beat -= Beat; _beats++; OnTheBeat(); }
        else if (first && _beat >= Beat * 0.5f && Quick && Playing) RitualBeat();
        if (Position + 0.01 >= _pulse) Pulse();
        TickMusic();
        Judge();
        if (Self.Stunned > Hard) Shaken();
        if (_run.Now != null && (_songLeft -= dt) <= 0f) EndSong();
        Crescendo = Mathf.Max(0f, Crescendo - 0.8f * dt);
        if (TickPlaying(wishDir)) return;
        _picked = Choose("bard_song", _picked, SongBook.Places, dt);
        Moves();
        if (Choosing) { Lower(); return; }
        TickRaised(dt);
        if (Dodge("bard_dodge", wishDir, DodgeRules.Roll, 0.22f)) { Gain(OnBeat ? MoveGain : 0f); return; }
        if (!CanActAnywhere) return;
        if (Crescendo >= 10f && Pressed("bard_finale")) { Finale(); return; }
        if (Host.CanAct && Pressed("bard_swing") && Self.Spend(BlowCost)) Striker.Begin(Blow);
    }

    protected override string BlastSound => "spell_burst";

    // Another Bard has every song ready, the player's what was prepared
    private void TakeSet()
    {
        var (set, rites) = Host.Pad != null ? (SongRun.Every, RitesOfOthers) : (SongBook.Set, SongBook.Rites);
        if (set == _set && rites == _rites) return;
        if (set != _set) { EndSong(); _run.Of = set; }
        (_set, _rites, _picked) = (set, rites, 0);
        SetRituals();
    }
    private static readonly Ritual[] RitesOfOthers = System.Enum.GetValues<Ritual>();

    private void OnTheBeat()
    {
        if (Playing) RitualBeat();
        if (_run.Now == Song.Drums) Blast(Self.Body.GlobalPosition + Vector3.Up * 1.05f, 6f, new HitInfo { Damage = 2f + 2f * _run.Level, Poise = 8f }, CombatFx.Fire, volume: -10f);
    }

    // What a foot taps: every beat, or one and a half where the song goes in threes
    private void Pulse()
    {
        Vector3 feet = Self.Body.GlobalPosition + Vector3.Up * 0.05f;
        CombatFx.Ring(Self.Body, feet, 1.1f, new Color(Crescendo > 66f ? CombatFx.Gold : CombatFx.Arcane, 0.7f), Beat * 0.6f);
        if (!Playing && Band == BardBand.Off) Host.Sound("beat", feet, -3f);
        if (_group == 0) { BandBar(_pulse); Bar(feet); }
        _pulse += Groups[_group];
        _group = (_group + 1) % Groups.Length;
    }

    // The songs that work once a bar, from its first beat
    private void Bar(Vector3 feet)
    {
        if (_run.Now == Song.WarDrums) Blast(feet + Vector3.Up, 6f, new HitInfo { Damage = 4f + 4f * _run.Level, Poise = 20f, Knockback = 3f }, CombatFx.Stone, volume: -6f);
        if (_run.Now != Song.Reel) return;
        CombatFx.Ring(Self.Body.GetParent(), feet, ReelReach, Paints[(int)Song.Reel], 0.5f);
        foreach (var foe in Area.Within(Self, feet, ReelReach)) foe.Unbalance(6f * _run.Level, (0.2f + 0.1f * _run.Level) / foe.Weight);
    }

    // The band's bars go on from the next whole beat
    private void PlainTime() => (_barFrom, _pulse, _group) = (System.Math.Ceiling(_pulse - 0.01), System.Math.Ceiling(_pulse - 0.01), 0);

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
        var note = _run.Now != null ? _run.At(next) : default;
        _lastNote = Position;
        _stage.Wheel.Ring(step);
        Host.StayInCombat();
        var was = _run.Now;
        var heard = _run.Hear(step, Felt, inTime);
        bool good = heard != Heard.Nothing || (was == null && inTime);
        if (heard == Heard.Cast || !_run.WasHit(next)) note = new(0, step, 1);
        SoundStep(note with { Step = step }, good ? 0f : -5f, good ? Colors.White : new Color(0.65f, 0.65f, 0.7f));
        if (heard != Heard.Nothing) Gain(NoteGain);
        if (heard != Heard.Cast) return;
        if (was != _run.Now) Release();
        (_songLeft, _picked) = (SongTime, System.Array.IndexOf(_run.Of, _run.Now.Value));
        // The band goes over to its time with the verse
        (_barFrom, _pulse, _group) = (_run.Start + _run.Verse.Pickup, _run.Start + _run.Verse.Pickup, 0);
        while (_pulse - Groups[^1] >= _run.Start && _group != 1) (_pulse, _group) = (_pulse - Groups[^1], Groups.Length - 1);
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
        if (_run.Now is not (Song.Drums or Song.Reel)) foreach (var c in Area.Within(Self, here, SongReach, _run.Now != Song.Lullaby)) _touched.Add(c);
        Reach(SongTime);
        foreach (var c in _touched) if (GodotObject.IsInstanceValid(c)) CombatFx.Burst(Self.Body.GetParent(), Area.Middle(c), Paints[song], 20, 2f);
    }

    private void Reach(float seconds)
    {
        foreach (var c in _touched)
        {
            if (!GodotObject.IsInstanceValid(c)) continue;
            c.SongLevel = _run.Level;
            switch (_run.Now)
            {
                case Song.March: c.Hasted = Mathf.Max(c.Hasted, seconds); break;
                case Song.Anthem: c.Buffed = Mathf.Max(c.Buffed, seconds); break;
                case Song.Lullaby: c.Slowed = Mathf.Max(c.Slowed, seconds); break;
                case Song.Shanty: c.Rallied = Mathf.Max(c.Rallied, seconds); break;
                case Song.Rag: c.LightFooted = Mathf.Max(c.LightFooted, seconds); break;
                case Song.WarDrums: c.Firm = Mathf.Max(c.Firm, seconds); break;
            }
        }
    }

    // It stops working at once, wherever it did
    private void Release()
    {
        foreach (var c in _touched) if (GodotObject.IsInstanceValid(c)) c.EndSong();
        _touched.Clear();
        PlainTime();
    }

    private void EndSong()
    {
        if (_run.Now != null) Release();
        _run.Clear();
    }

    // A hard blow ends whatever is being played
    private void Shaken()
    {
        if (_run.Now != null || _ritual.Begun) Host.Say("The music is broken off");
        EndSong();
        _ritual = _before = _ritual.Afresh();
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
