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
    private const float SleepTime = 10f, MendBeat = 3f, Late = 0.17f, MousePush = 45f, MouseRest = 0.2f, Steady = 0.03f;     // seconds, health, seconds, pixels, seconds, seconds

    private readonly record struct Cue(double At, Instrument On, Pitch[] Notes, float Volume, float Beats);
    private readonly List<Cue> _cues = new();
    private readonly Queue<int> _struck = new();        // notes from the keys and the mouse, not yet played
    private int _beats, _octave, _bar, _keyed, _flicked, _sounded, _heldBefore;
    private double _lastNote;
    private RitualRun _ritual = RitualRun.Empty, _before = RitualRun.Empty;     // _before is without the last beat's note, which may still be corrected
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
    public int Meter { get; private set; } = 3;         // beats in a bar while playing: 3, 4 or 6
    public RitualRun Rite => _ritual;
    public override Control Overlay => _stage?.Screen;
    public override KitProp Prop => Instrument switch { Instrument.Flute => KitProp.Flute, Instrument.Violin => KitProp.Violin, Instrument.Harp => KitProp.Harp, Instrument.Drum => KitProp.Drum, _ => KitProp.Lute };

    private void SetUpStage()
    {
        (_beats, _bar, _barFrom, _ritual) = (0, 0, 0, RitualRun.Empty);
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
        (staff.Meter, staff.BarFrom) = Playing ? (Meter, _bar) : (SongMeter, _barFrom);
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
        (wheel.Stick, wheel.Pulse) = (HeldNote is > 0 and var held && Stick.Length() < NoteWheel.Rest ? NoteWheel.Way(held) : Stick, _beat / Beat);
        wheel.Strong = Mathf.PosMod(_beats - (Playing ? _bar : _barFrom), Playing ? Meter : SongMeter) == 0;
        wheel.Lane = null;
        if (Raised && _run.Now != null && !_run.Strayed) ShowVerse();
        else if (Raised)
        {
            (wheel.Tune, wheel.Place) = _run.Opening(_picked);
            (wheel.Title, wheel.Next, wheel.Starts) = ($"{wheel.Tune.Name}: {wheel.Tune.Does}", wheel.Tune.Steps[wheel.Place] - '0', []);
        }
        else if (Meter == BardSongs.Meter && _ritual.Shown is { } rite) (wheel.Tune, wheel.Place, wheel.Title, wheel.Next, wheel.Starts) = (rite.Tune, rite.Place, $"{rite.Tune.Name}: {rite.Tune.Does}   {Meter}/4", rite.Tune.Steps[rite.Place] - '0', []);
        else (wheel.Tune, wheel.Title, wheel.Next, wheel.Starts) = (null, $"{Meter}/4{(Meter == BardSongs.Meter ? "" : ": free play")}", 0, Meter == BardSongs.Meter ? RitualStarts : []);
        if (wheel.Lane == null) ShowComing(wheel.Tune, wheel.Place);
    }
    private static readonly (int, string)[] RitualStarts = [.. BardSongs.Rituals.Select(r => (r.Steps[0] - '0', r.Name))];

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
            _lane.Add(new(note.Step, (float)(note.At - at), (float)note.Length, _run.WasHit(n) ? 1 : note.At < at - _run.Window ? -1 : 0));
        (wheel.Lane, wheel.LaneBar, wheel.LaneMeter) = (_lane, (float)(_barFrom - at), verse.Meter);
        if (next == _shownNote) return;
        (_shownNote, _shownTune) = (next, null);
        var coming = new List<(double, Pitch?, double)>();
        double first = _run.Start + System.Math.Max(0, System.Math.Floor((at - _run.Start) / verse.Length)) * verse.Length;
        for (double lap = first; lap < at + 9; lap += verse.Length)
            foreach (var (step, from, length) in verse.All)
                if (lap + from is var when && when >= System.Math.Min(due.At, at) - 0.01 && when < at + 9 && (step == 0 || when >= due.At - 0.01)) coming.Add((when, step > 0 ? Key.Degree(step) : null, length));
        _stage.Staff.Coming = [.. coming];
    }

    // The next few notes on the staff, a beat each
    private int _shownPlace = -1, _shownBeat;
    private Tune _shownTune;
    private void ShowComing(Tune tune, int place)
    {
        if (_shownNote < 0 && tune == _shownTune && place == _shownPlace && _beats == _shownBeat) return;
        (_shownTune, _shownPlace, _shownBeat, _shownNote) = (tune, place, _beats, -1);
        _stage.Staff.Coming = tune == null ? [] : [.. Enumerable.Range(0, Mathf.Min(4, tune.Steps.Length - place)).Select(i => (_beats + 1.0 + i, (Pitch?)Key.Degree(tune.Steps[place + i] - '0'), 1.0))];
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

    private void SoundStep(int step, float volume, float seconds, Color color, double length = 1)
    {
        Pitch pitch = Key.Degree(step);
        _stage.Play(Instrument, pitch, volume, null, seconds);
        Write([pitch], color, 0, length);
    }

    // Home, wide and loud
    private void LastChord()
    {
        Pitch[] chord = [Key.Degree(1), Key.Degree(3), Key.Degree(5), Key.Degree(8)];
        foreach (var note in chord) _stage.Play(Instrument, note, 0f, null, Beat * 2f);
        Write(chord, CombatFx.Gold, 0, 4);
    }

    // The campfire band behind it: a drum, then a lute, then a violin, as the crescendo grows
    private void BandBar()
    {
        if (Band == BardBand.Off || (Playing && (Band != BardBand.Always || Meter != 4))) return;
        double bar = _beats;
        if (!Playing && SongMeter == 3)
        {
            foreach (float at in new[] { 0f, 1f, 2f }) _cues.Add(new(bar + at, Instrument.Drum, [Key.Degree(at == 0f ? 1 : 5)], at == 0f ? -10f : -14f, 0.5f));
            if (Crescendo >= 15f) foreach (float at in new[] { 1f, 2f }) _cues.Add(new(bar + at, Instrument.Lute, BarChord(), -13f, 0.5f));
            if (Crescendo >= 50f) _cues.Add(new(bar, Instrument.Violin, [BarChord()[2]], -17f, 3f));
            return;
        }
        foreach (float at in new[] { 0f, 1.5f, 2f, 3f }) _cues.Add(new(bar + at, Instrument.Drum, [Key.Degree(at == 3f ? 5 : 1)], at == 3f ? -13f : -10f, 0.5f));
        if (Crescendo >= 15f) foreach (float at in new[] { 0f, 2f, 2.5f, 3f }) _cues.Add(new(bar + at, Instrument.Lute, BarChord(), -13f, 0.5f));
        if (Crescendo >= 50f) _cues.Add(new(bar, Instrument.Violin, [BarChord()[2]], -17f, 4f));
    }

    // --- the right stick, or what stands in for it

    // Up is +Y. An enemy's is on its own pad
    private Vector2 Stick => Host.Pad?.Look ?? Host.LookStick * new Vector2(1f, -1f);

    // The note held for the metronome: the stick's, a key's, or the last flick of the mouse
    private int HeldNote => Stick.Length() >= NoteWheel.Push ? NoteWheel.At(Stick, Meter == BardSongs.Meter ? (IsLate ? _before : _ritual).Wanted : []) : _keyed > 0 ? _keyed : _flicked;

    private bool IsLate => _beat <= Late && _beats > _bar;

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
        int step = NoteWheel.At(_sweep, Raised ? _run.Wanted(Felt, _picked) : Meter == BardSongs.Meter ? _ritual.Wanted : []);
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
            _ritual = _before = RitualRun.Empty;
        }
        if (!Playing) return false;
        Host.StayInCombat();
        SetTime(wishDir);
        // A moment late is still that beat's note, unless the right one has sounded and the hand is off to the next
        int held = HeldNote;
        (_steady, _heldBefore) = (held == _heldBefore ? _steady + dt : 0f, held);
        if (IsLate && held > 0 && _steady >= Steady && held != _sounded && (_sounded == 0 || (Meter == BardSongs.Meter && _before.Wanted.Contains(held) && !_before.Wanted.Contains(_sounded)))) RitualNote(held);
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
        int meter = aside < -0.6f ? 4 : aside > 0.6f ? 6 : 3;
        if (meter == Meter) return;
        (Meter, _bar) = (meter, _beats);
        _ritual = _before = RitualRun.Empty;
    }

    private void RitualBeat(Vector3 feet)
    {
        bool first = (_beats - _bar) % Meter == 0;
        Host.Sound("beat", feet, first ? 0f : -6f, first ? 1.25f : 1f);
        (_before, _sounded) = (_ritual, 0);
        if (HeldNote is > 0 and var held) RitualNote(held);
        else if (Position - _lastNote > LongestPause) _ritual = _before = RitualRun.Empty;
    }

    private void RitualNote(int step)
    {
        if (Self.Stunned > 0f) return;
        (_sounded, _lastNote) = (step, Position);
        _stage.Wheel.Ring(step);
        SoundStep(step, 0f, Beat * 0.9f, Colors.White);
        if (Meter != BardSongs.Meter) return;
        (_ritual, var done, var on) = _before.Hear(step);
        if (done == Ritual.Sleep) Lull();
        if (done == Ritual.Mending || on == Ritual.Mending) Mend(done != null);
        if (done == Ritual.Sleep) _ritual = RitualRun.Empty;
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
