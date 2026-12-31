using Godot;

namespace ParkourClasses;

// The cut under way, a little ahead of time, for whoever means to be out of its way
public partial class Sword
{
    public float WindsFor => State == SwordState.WindUp ? _length - _time : 0f;                                                     // seconds until it goes
    public float CutsFor => State switch { SwordState.WindUp => WindsFor + SwingNow * _pace, SwordState.Swing => _length - _time, _ => 0f };    // and until it is through

    // Whoever holds it has picked their spot and turns no more until the cut is through: somebody has let them think it will land
    public bool Committed { get => _committed && CutsFor > 0f; set => _committed = value; }
    private bool _committed;

    // The blade that many seconds from now, or false while it isn't cutting. Where its holder stands and looks now is where they will then
    public bool Foretell(float ahead, out Vector3 hilt, out Vector3 tip)
    {
        (hilt, tip) = (default, default);
        float winds = WindsFor, all = CutsFor;
        if (all <= 0f || ahead < winds || ahead > all) return false;
        float t = State == SwordState.WindUp ? (ahead - winds) / (all - winds) : (_time + ahead) / _length;
        var pose = Path.Strike(_from, Mathf.Lerp(_work.StartsAt, 1f, Mathf.Min(1f, t)));
        (hilt, tip) = (Body * Kind.On(pose, 0f), Body * Kind.On(pose, 1f));
        return true;
    }
}
