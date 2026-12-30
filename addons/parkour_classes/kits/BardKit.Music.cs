using System.Collections.Generic;
using System.Linq;
using Godot;
using ParkourMovement;

namespace ParkourClasses;

// The Bard's music. L3 plants the feet and starts a metronome: the right stick holds the note it sounds on every beat, the left stick sets the time, as with the
// Wind Waker, and a whole tune in its own time is a ritual. The buttons are an instrument to play anything on. All of it is written on the staff.
public partial class BardKit
{
    // Chosen once for every Bard, by the menu or while playing
    public static MusicKey Key { get; set; }
    public static Instrument Instrument { get; set; }
    public static BardBand Band { get; set; } = BardBand.InFights;
    public static bool ShowStaff { get; set; } = true;
    public static readonly string[] KeyNames = ["C", "G", "D", "A", "E", "B", "F#", "Db", "Ab", "Eb", "Bb", "F"];
    public static int KeyIndex { get => Pitch.Mod(Key.Fifths + (Key.Minor ? 3 : 0), 12); set { int f = value - (Key.Minor ? 3 : 0); Key = Key with { Fifths = f > 6 ? f - 12 : f }; } }
    public static bool Minor { get => Key.Minor; set { int index = KeyIndex; Key = Key with { Minor = value }; KeyIndex = index; } }

    private static readonly int[] Progression = [1, 6, 4, 5];           // C, Am, F, G
    private static readonly string[] KindNames = ["Notes", "Key chords", "Major chords", "Minor chords"];
    private const float SleepTime = 10f, MendBeat = 3f, RaisedHealth = 0.5f, Late = 0.17f, QuickLate = 0.1f, MousePush = 45f, MouseRest = 0.2f, Steady = 0.03f;     // seconds, health, a share, seconds, seconds, pixels, seconds, seconds

    private readonly record struct Cue(double At, Instrument On, Pitch[] Notes, float Volume, float Beats);
    private readonly List<Cue> _cues = new();
    private readonly Queue<int> _struck = new();        // notes from the keys and the mouse, not yet played
    private int _beats, _octave, _bar, _keyed, _flicked, _sounded, _heldBefore;
    private double _lastNote;
    private RitualRun _ritual = new([]), _before = new([]);     // _before is without the last beat's note, which may still be corrected
    private Vector2 _sweep;
    private float _sweepRest, _steady;
    private ChordKind _kind;
    private BardStage _stage;

    public bool Playing => _stage is { Playing: true };
    public BardStage Stage => _stage;
    public double Position => _beats + _beat / Beat;
    public int Octave => _octave;
    public ChordKind Chord => _kind;
    public override bool MakesMusic => true;
    public override bool Performing => Playing;
    internal protected override bool TakesOver(PadSlot slot) => Playing || base.TakesOver(slot);
    public override bool ClaimsSprintToggle => true;
    public int Meter { get; private set; } = 3;         // what a bar has while playing: 3 or 4 beats, or 9 halves
    private bool Quick => Meter == 9;
    private string TimeSign => Quick ? "9/8" : $"{Meter}/4";
    private int Tock => Quick ? 2 * (_beats - _bar) + (_beat >= Beat * 0.5f ? 1 : 0) : _beats - _bar;      // the metronome's, from 0
    private float TockTime => Quick ? Beat * 0.5f : Beat;
    private float SinceTock => Mathf.PosMod(_beat, TockTime);
    public RitualRun Rite => _ritual;
    public override Control Overlay => _stage?.Screen;
    public override KitProp Prop => Instrument switch { Instrument.Flute => KitProp.Flute, Instrument.Violin => KitProp.Violin, Instrument.Harp => KitProp.Harp, Instrument.Drum => KitProp.Drum, _ => KitProp.Lute };

    private void SetUpStage()
    {
        (_beats, _bar, _barFrom, _pulse, _group, _set) = (0, 0, 0, 0, 0, null);
        _stage = new BardStage { Position = Vector3.Up * 1.2f };
        _stage.PianoKey += PlayKey;
        _stage.OctaveStep += by => _octave = Mathf.Clamp(_octave + by, -1, 1);
        _stage.NextChord += () => _kind = (ChordKind)(((int)_kind + 1) % 4);
        _stage.NextInstrument += () => { Instrument = (Instrument)(((int)Instrument + 1) % 5); BandSounds.Prepare(Instrument); };
        _stage.Leave += () => _stage.Playing = false;
        _stage.Number += PlayNumber;
        _stage.Wheel.Centre = () => Self.Body.GlobalPosition + Vector3.Up * 1.1f;
        Self.Body.AddChild(_stage);
        BandSounds.Prepare(Instrument);
    }

    public override void Unequip()
    {
        _cues.Clear();
        _stage.Playing = false;
        _stage.QueueFree();
        _stage = null;
    }

    private void TickMusic()
    {
        for (int i = 0; i < _cues.Count; i++)
        {
            var cue = _cues[i];
            if (cue.At > Position + 0.01) continue;
            foreach (var note in cue.Notes) _stage.Play(cue.On, note, cue.Volume, null, cue.Beats * Beat * 0.9f);
            _cues.RemoveAt(i--);
        }
        if (Host.Pad != null) return;       // nobody reads an enemy's staff
        var staff = _stage.Staff;
        staff.Visible = ShowStaff && Host.InCombat && !Host.Sword.Drawn;
        (staff.Key, staff.Beat) = (Key, Position);
        staff.Title = $"{Key.Name}   {Instrument}";
        staff.Settings = Playing ? $"{KindNames[(int)_kind]}   Octave {(_octave > 0 ? "+1" : _octave < 0 ? "-1" : "0")}" : _run.Now is { } song ? BardSongs.Songs[(int)song].Title : "";
        (staff.Meter, staff.BarFrom, staff.Time) = Playing ? (Quick ? 4.5 : Meter, _bar, TimeSign) : (SongMeter, _barFrom, _run.Verse?.Sign ?? "4/4");
        staff.Hints = !Playing ? [$"{PadLayout.Name(PadSlot.LT, !_stage.ByKeys)}: songs    {PadLayout.Name(PadSlot.L3, !_stage.ByKeys)}: rituals and free play"]
            : [_stage.ByKeys ? "Ritual: 1 to 8 or flick the mouse. Time: left and right arrows" : "Ritual: right stick holds the note, left stick sets the time",
                _stage.ByKeys ? "A to K white keys, W E T Y U black    X C octave   V chords   B instrument   Z leave" : "D-pad: up, down octave    left chords    right instrument"];
        ShowWheel();
    }

    private void ShowWheel()
    {
        var wheel = _stage.Wheel;
        wheel.Visible = (Raised || Playing) && Host.Pad == null;
        if (!wheel.Visible) return;
        (wheel.Stick, wheel.Pulse) = (HeldNote is > 0 and var held && Stick.Length() < NoteWheel.Rest ? NoteWheel.Way(held) : Stick, Playing ? SinceTock / TockTime : 1f - Mathf.Clamp((float)((_pulse - Position) / Groups[Pitch.Mod(_group - 1, Groups.Length)]), 0f, 1f));
        wheel.Strong = Playing ? Tock % (Quick ? 3 : Meter) == 0 : _group == 1;
        wheel.Lane = null;
        if (Raised && _run.Now != null && !_run.Strayed) ShowVerse();
        else if (Raised)
        {
            (wheel.Tune, wheel.Place) = _run.Opening(_picked);
            (wheel.Title, wheel.Next, wheel.Starts) = ($"{wheel.Tune.Name}: {wheel.Tune.Does}", wheel.Tune.Steps[wheel.Place] - '0', []);
        }
        else if (_ritual.Shown is { } rite) (wheel.Tune, wheel.Place, wheel.Title, wheel.Next, wheel.Starts) = (rite.Tune, rite.Place, $"{rite.Tune.Name}: {rite.Tune.Does}   {TimeSign}", rite.Tune.Steps[rite.Place] - '0', []);
        else (wheel.Tune, wheel.Title, wheel.Next, wheel.Starts) = (null, _starts.Length > 0 ? TimeSign : $"{TimeSign}: free play", 0, _starts);
        if (wheel.Lane == null) ShowComing(wheel.Tune, wheel.Place);
    }
    private (int, string)[] _starts = [];

    // Those that are ready and go in this time
    private void SetRituals()
    {
        _ritual = _before = new([.. _rites.Where(r => BardSongs.Rituals[(int)r].Quick ? Quick : Meter == BardSongs.Meter)]);
        _starts = [.. _ritual.Of.Select(r => BardSongs.Rituals[(int)r]).Select(r => (r.Steps[0] - '0', r.Name))];
    }

    // The verse slides past the wheel, and over the staff, in its own rhythm
    private readonly List<WheelView.Bead> _lane = new();
    private int _shownNote = -1;
    private void ShowVerse()
    {
        var (wheel, verse, song) = (_stage.Wheel, _run.Verse, BardSongs.Songs[(int)_run.Now]);
        double at = Felt;
        int next = _run.Next(at);
        var due = _run.At(next);
        (wheel.Tune, wheel.Starts, wheel.Title, wheel.Next) = (null, [], $"{song.Name}: {song.Does}   {_run.Level}/{SongRun.Strongest}", due.At - at < 1.2 ? due.Step : 0);
        _lane.Clear();
        for (int n = System.Math.Max(0, next - 4); _run.At(n) is var note && note.At < at + WheelView.Ahead; n++)
            _lane.Add(new(note.Step, (float)(note.At - at), (float)note.Length, _run.WasHit(n) ? 1 : note.At < at - _run.Window ? -1 : 0, note.Sharp ? "#" : note.Roll > 1 ? $"x{note.Roll}" : ""));
        (wheel.Lane, wheel.LaneBar, wheel.LaneMeter) = (_lane, (float)(_barFrom - at), (float)verse.Meter);
        if (next == _shownNote) return;
        (_shownNote, _shownTune) = (next, null);
        var coming = new List<(double, Pitch?, double)>();
        double first = _run.Start + System.Math.Max(0, System.Math.Floor((at - _run.Start) / verse.Length)) * verse.Length;
        for (double lap = first; lap < at + 9; lap += verse.Length)
            foreach (var note in verse.All)
                if (lap + note.At is var when && when >= System.Math.Min(due.At, at) - 0.01 && when < at + 9 && (note.Step == 0 || when >= due.At - 0.01)) coming.Add((when, note.Step > 0 ? PitchOf(note) : null, note.Length));
        _stage.Staff.Coming = [.. coming];
    }

    // The next few notes on the staff, a beat each
    private int _shownPlace = -1, _shownBeat;
    private Tune _shownTune;
    private void ShowComing(Tune tune, int place)
    {
        if (_shownNote < 0 && tune == _shownTune && place == _shownPlace && Tock == _shownBeat) return;
        (_shownTune, _shownPlace, _shownBeat, _shownNote) = (tune, place, Tock, -1);
        _stage.Staff.Coming = tune == null ? [] : [.. Enumerable.Range(0, Mathf.Min(tune.Quick ? 8 : 4, tune.Steps.Length - place)).Select(i => (tune.Quick ? _bar + (Tock + 1 + i) * 0.5 : _beats + 1.0 + i, (Pitch?)Key.Degree(tune.Steps[place + i] - '0'), tune.Quick ? 0.5 : 1.0))];
    }

    private void Write(Pitch[] notes, Color color, int octave = 0, double length = 0)
    {
        (_stage.Staff.Key, _stage.Staff.Beat) = (Key, Position);
        _stage.Staff.Write(notes, color, octave, length);
    }

    // The chord of this bar, or home while a song is on. Its root is kept low
    private Pitch[] BarChord()
    {
        int degree = _run.Now != null ? 1 : Progression[Pitch.Mod(_beats / 4, 4)];
        if (Key.Degree(degree).Midi > 64) degree -= 7;
        return [Key.Degree(degree), Key.Degree(degree + 2), Key.Degree(degree + 4)];
    }

    private static Pitch PitchOf(VerseNote note) => Key.Degree(note.Step) is var plain && note.Sharp ? Key.Sharp(plain) : plain;

    private void SoundStep(VerseNote note, float volume, Color color)
    {
        Pitch pitch = PitchOf(note);
        double each = note.Length / note.Roll;
        _stage.Play(Instrument, pitch, volume, null, Beat * 0.9f * (float)each);
        for (int i = 1; i < note.Roll; i++) _cues.Add(new(Position + i * each, Instrument, [pitch], volume - 2f, (float)each));
        Write([pitch], color, 0, note.Length);
    }

    // Home, wide and loud
    private void LastChord()
    {
        Pitch[] chord = [Key.Degree(1), Key.Degree(3), Key.Degree(5), Key.Degree(8)];
        foreach (var note in chord) _stage.Play(Instrument, note, 0f, null, Beat * 2f);
        Write(chord, CombatFx.Gold, 0, 4);
    }

    // The campfire band behind it: a drum, then a lute, then a violin, as the crescendo grows
    private void BandBar(double bar)
    {
        if (Band == BardBand.Off || (Playing && (Band != BardBand.Always || Meter != 4))) return;
        double meter = Playing ? 4 : SongMeter;
        var (low, high, lute) = Beats[Playing ? "4/4" : _run.Verse?.Sign ?? "4/4"];
        foreach (float at in low) _cues.Add(new(bar + at, Instrument.Drum, [Key.Degree(1)], -10f, 0.5f));
        foreach (float at in high) _cues.Add(new(bar + at, Instrument.Drum, [Key.Degree(5)], -13f, 0.5f));
        if (Crescendo >= 15f) foreach (float at in lute) _cues.Add(new(bar + at, Instrument.Lute, BarChord(), -13f, 0.5f));
        if (Crescendo >= 50f) _cues.Add(new(bar, Instrument.Violin, [BarChord()[2]], -17f, (float)meter));
    }
    // By the time: when in a bar the drum strikes low and high, and the lute
    private static readonly Dictionary<string, (float[] Low, float[] High, float[] Lute)> Beats = new()
    {
        ["4/4"] = ([0f, 1.5f, 2f], [3f], [0f, 2f, 2.5f, 3f]), ["3/4"] = ([0f], [1f, 2f], [1f, 2f]), ["6/8"] = ([0f, 1.5f], [1f, 2.5f], [0f, 1f, 1.5f, 2.5f]),
        ["7/8"] = ([0f, 1.5f], [1f, 2.5f], [1f, 2f, 3f]), ["5/4"] = ([0f, 3f], [1f, 2f, 4f], [0f, 3f]),
    };

    // --- the right stick, or what stands in for it

    // Up is +Y. An enemy's is on its own pad
    private Vector2 Stick => Host.Pad?.Look ?? Host.LookStick * new Vector2(1f, -1f);

    // The note held for the metronome: the stick's, a key's, or the last flick of the mouse
    private int HeldNote => Stick.Length() >= NoteWheel.Push ? NoteWheel.At(Stick, (IsLate ? _before : _ritual).Wanted) : _keyed > 0 ? _keyed : _flicked;

    private bool IsLate => SinceTock <= (Quick ? QuickLate : Late) && Tock > 0;

    private void PlayNumber(int step, bool down)
    {
        if (down) (_keyed, _flicked) = (step, 0); else if (_keyed == step) _keyed = 0;
        if (down && Raised) _struck.Enqueue(step);
    }

    // A flick of the mouse is a push of the stick. Bringing the hand back straight after is not
    public override void Swept(Vector2 by)
    {
        if (_sweepRest > 0f) return;
        _sweep += new Vector2(by.X, -by.Y);
        if (_sweep.Length() < MousePush) return;
        int step = NoteWheel.At(_sweep, Raised ? _run.Wanted(Felt, _picked) : _ritual.Wanted);
        (_sweep, _sweepRest) = (Vector2.Zero, MouseRest);
        if (Raised) _struck.Enqueue(step); else _flicked = step;
    }

    // --- rituals and playing freely

    private static readonly PadSlot[] Steps = [PadSlot.X, PadSlot.Y, PadSlot.B, PadSlot.RB];
    private static readonly string[] StepActions = [.. Steps.Select(PadLayout.ActionOf)];

    // True while the buttons are the instrument's
    private bool TickPlaying(Vector3 wishDir)
    {
        float dt = (float)Self.GetPhysicsProcessDeltaTime();
        (_sweepRest, _sweep) = (_sweepRest - dt, _sweep * Mathf.Exp(-6f * dt));
        if (Pressed("bard_play"))
        {
            if (!Playing && Host.SwordOut) Host.ToggleSword();
            if (!Playing) { Lower(); (_bar, _keyed, _flicked, Meter) = (_beats, 0, 0, BardSongs.Meter); }
            _stage.Playing = !Playing;
            SetRituals();
        }
        if (!Playing) return false;
        Host.StayInCombat();
        SetTime(wishDir);
        // A moment late is still that beat's note, unless the right one has sounded and the hand is off to the next
        int held = HeldNote;
        (_steady, _heldBefore) = (held == _heldBefore ? _steady + dt : 0f, held);
        if (IsLate && held > 0 && _steady >= Steady && held != _sounded && (_sounded == 0 || (_before.Wanted.Contains(held) && !_before.Wanted.Contains(_sounded)))) RitualNote(held);
        for (int i = 0; i < 4; i++)
        {
            if (Input.IsActionJustPressed(ButtonMap.Id(StepActions[i])))
            {
                var note = Key.Degree(StepNumber(i) + 7 * _octave);
                if (Input.IsActionPressed(InputOf("bard_raise"))) note = Key.Flat(note);
                else if (Input.IsActionPressed(InputOf("bard_finale"))) note = Key.Sharp(note);
                Sound(note, Steps[i]);
            }
            else if (!Input.IsActionPressed(ButtonMap.Id(StepActions[i]))) _stage.LetGo(Steps[i]);
        }
        return true;
    }

    private void SetTime(Vector3 wishDir)
    {
        float aside = wishDir.Dot(Self.Body.GlobalBasis.X);
        int meter = aside < -0.6f ? 4 : aside > 0.6f ? 9 : 3;
        if (meter == Meter) return;
        (Meter, _bar) = (meter, _beats);
        SetRituals();
    }

    // Every one of the metronome's
    private void RitualBeat()
    {
        bool first = Tock % Meter == 0;
        Host.Sound("beat", Self.Body.GlobalPosition + Vector3.Up * 0.05f, first ? 0f : Quick && Tock % 3 != 0 ? -12f : -6f, first ? 1.25f : 1f);
        (_before, _sounded) = (_ritual, 0);
        if (HeldNote is > 0 and var held) RitualNote(held);
        else if (Position - _lastNote > LongestPause) _ritual = _before = _ritual.Afresh();
    }

    private void RitualNote(int step)
    {
        if (Self.Stunned > 0f) return;
        (_sounded, _lastNote) = (step, Position);
        _stage.Wheel.Ring(step);
        SoundStep(new(0, step, Quick ? 0.5 : 1), 0f, Colors.White);
        (_ritual, var done, var on) = _before.Hear(step);
        if (done == Ritual.Sleep) Lull();
        if (done == Ritual.Mending || on == Ritual.Mending) Mend(done != null);
        if (done == Ritual.Dawn) RaiseOne();
        if (done is Ritual.Sleep or Ritual.Dawn) _ritual = _ritual.Afresh();
    }

    // The nearest friend who has been beaten gets up again
    private void RaiseOne()
    {
        Vector3 here = Self.Body.GlobalPosition + Vector3.Up * 0.1f;
        CombatFx.Ring(Self.Body.GetParent(), here, SongReach, CombatFx.Gold, 1.4f);
        Host.Sound("spell_cast", Host.Chest, -2f, 1.2f);
        Combatant fallen = null;
        foreach (var c in Combatant.All)
            if (c != Self && !c.IsAlive && c.Team == Self.Team && !c.IsQueuedForDeletion() && c.Body.GlobalPosition.DistanceTo(here) is var far && far <= SongReach && (fallen == null || far < fallen.Body.GlobalPosition.DistanceTo(here))) fallen = c;
        if (fallen == null) { Host.Say("Nobody near has fallen"); return; }
        fallen.Raise(RaisedHealth);
        CombatFx.Burst(Self.Body.GetParent(), Area.Middle(fallen), CombatFx.Gold, 40, 2.5f);
    }

    private void Lull()
    {
        Vector3 here = Self.Body.GlobalPosition + Vector3.Up * 0.1f;
        CombatFx.Ring(Self.Body.GetParent(), here, SongReach, CombatFx.Frost, 1.4f);
        Host.Sound("spell_frost", Host.Chest);
        foreach (var foe in Area.Within(Self, here, SongReach)) { foe.Asleep = SleepTime; CombatFx.Burst(Self.Body.GetParent(), Area.Middle(foe), CombatFx.Frost, 24, 1.5f); }
    }

    // A little with every note, for as long as the tune goes on
    private void Mend(bool begins)
    {
        Vector3 here = Self.Body.GlobalPosition + Vector3.Up * 0.1f;
        CombatFx.Ring(Self.Body.GetParent(), here, SongReach, new Color(CombatFx.Life, begins ? 1f : 0.4f), 0.9f);
        foreach (var friend in Area.Within(Self, here, SongReach, true)) { friend.Heal(MendBeat); CombatFx.Burst(Self.Body.GetParent(), Area.Middle(friend), CombatFx.Life, begins ? 24 : 8, 1.5f); }
    }

    private int StepNumber(int button) => button + (Input.IsActionPressed(InputOf("bard_song")) ? 5 : 1);

    private void PlayKey(int semitones, bool down)
    {
        if (down) Sound(Key.Spell(60 + semitones + 12 * _octave), semitones);
        else _stage.LetGo(semitones);
    }

    // Only music
    private void Sound(Pitch root, object button)
    {
        var notes = Chords.Build(Key, root, Instrument == Instrument.Drum ? ChordKind.Notes : _kind);
        foreach (var note in notes) _stage.Play(Instrument, note, notes.Length > 1 ? -4f : 0f, button);
        Write(notes, Colors.White, _octave);
    }

    // What the buttons do while it plays. The keyboard's are on the staff instead
    private string PlayLabel(PadSlot slot)
    {
        if (slot == PadSlot.L3) return "Stop playing";
        if (_stage.ByKeys && slot is not (PadSlot.X or PadSlot.LT)) return "";
        int at = System.Array.IndexOf(Choices, slot);
        if (at < 4) return at < 0 ? slot == PadSlot.LB ? "Hold: steps 5 to 8" : "" : $"{StepNumber(at)}   {Key.Degree(StepNumber(at)).Name}";
        return slot == PadSlot.LT ? "Hold: flat" : "Hold: sharp";
    }
}
