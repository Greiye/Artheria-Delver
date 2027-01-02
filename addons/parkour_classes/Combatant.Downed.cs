using System;
using Godot;

namespace ParkourClasses;

// Beaten, but not dead of it. For whoever has Kneels: a blow or blood loss that would have killed them puts them out cold instead, limp
// where they fell, and whoever wants them dead has to walk over and see to it. A fall, a pit, a pierced heart or a finishing move still
// ends them at once. With KneelsDown they wait on their knees for the choice instead, as they used to
public partial class Combatant
{
    public bool Kneels { get; set; }
    public bool Downed { get; private set; }
    public bool KnockedOut { get; private set; }        // ended, but not killed
    public event Action WentDown;
    public static bool KneelsDown { get; set; }         // the old way: on their knees until someone ends it
    public bool Finishable => KnockedOut && !IsAlive;   // out cold on the floor, and breathing
    public event Action<HitInfo> Finished;

    // yields: given up rather than beaten, as with a point at the throat. That is always on the knees
    public void GoDown(bool yields = false)
    {
        if (!IsAlive || Downed) return;
        if (!KneelsDown && !yields)
        {
            KnockedOut = true;
            WentDown?.Invoke();
            Lose(Health, true);
            return;
        }
        (Downed, Guarding, Yielded, Health) = (true, false, float.PositiveInfinity, Mathf.Max(Health, 1f));
        Stunned = Floored = Staggered = Asleep = Burning = Rooted = Slowed = Chilled = Frozen = Shocked = Lured = Fooled = 0f;
        Falls();
        WentDown?.Invoke();
    }

    // How it ends for them
    public void EndDowned(bool kill, HitInfo by)
    {
        if (!Downed) return;
        (Downed, KnockedOut, Yielded) = (false, !kill, 0f);
        PassOut(by);
    }

    // Killed where they lie
    public void Finish(HitInfo by)
    {
        if (!Finishable) return;
        (KnockedOut, Blow) = (false, by);
        Finished?.Invoke(by);
    }
}
