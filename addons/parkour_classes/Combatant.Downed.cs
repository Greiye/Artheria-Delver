using System;
using Godot;

namespace ParkourClasses;

// On their knees with nothing left, until someone ends it or walks away. For whoever has Kneels: a blow or blood loss that would
// have killed them leaves them there instead. A fall, a pit, a pierced heart or a finishing move still ends them at once
public partial class Combatant
{
    public bool Kneels { get; set; }
    public bool Downed { get; private set; }
    public bool KnockedOut { get; private set; }        // ended, but not killed
    public event Action WentDown;

    public void GoDown()
    {
        if (!IsAlive || Downed) return;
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
}
