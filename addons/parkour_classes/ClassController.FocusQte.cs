using System;
using Godot;
using ParkourMovement;

namespace ParkourClasses;

// In Focus, time is slow enough to read a blow. Now and then one that comes at you then can be answered on a button: step out of it,
// turn it aside, or hit back through it. Pressed as it lands, each pays; pressed too soon, it is lost and the blow comes as it would.
// Rare by design: most blows in Focus are still yours to deal with the usual way
public enum FocusAnswer { Dodge, Parry, Riposte }

public partial class ClassController
{
    public static float FocusQteChance { get; set; } = 0.25f;       // of each blow that starts at you while Focus lasts
    public const float FocusGood = 0.30f, FocusPerfect = 0.12f;     // game seconds before it lands, so in slow motion far longer
    public const float RiposteDamage = 30f, RiposteFloors = 1.2f, ParryStun = 0.6f, PerfectParryStun = 1f, PerfectParryOpen = 2f;
    public static readonly (PadSlot Slot, FocusAnswer Answer, string Name)[] FocusAnswers =
        [(PadSlot.RB, FocusAnswer.Dodge, "Dodge"), (PadSlot.LT, FocusAnswer.Parry, "Parry"), (PadSlot.X, FocusAnswer.Riposte, "Riposte")];

    public float Focused { get; private set; }              // real seconds of it left
    public Combatant FocusFoe { get; private set; }         // whose blow is to be answered
    public float FocusClose => FocusFoe == null ? 0f : Mathf.Clamp(1f - FocusFoe.BlowIn / Mathf.Max(_focusFrom, 0.01f), 0f, 1f);       // 0 to 1 as it comes
    public bool FocusInTime => FocusFoe is { BlowIn: <= FocusGood };
    public event Action<FocusAnswer, bool> FocusAnswered;   // true: as it landed
    private Combatant _focusSeen;
    private float _focusFrom;

    public void BeginFocus(float seconds) => Focused = seconds;

    private void TickFocusQte(float dt)
    {
        Focused = Mathf.Max(0f, Focused - dt / Mathf.Max((float)Engine.TimeScale, 0.05f));
        if (_focusSeen != null && (!IsInstanceValid(_focusSeen) || _focusSeen.BlowIn <= 0f)) _focusSeen = null;
        if (FocusFoe != null && (!IsInstanceValid(FocusFoe) || FocusFoe.BlowIn <= 0f || !FocusFoe.IsAlive)) FocusFoe = null;
        if (Focused <= 0f || !Self.IsAlive) { FocusFoe = null; return; }

        if (FocusFoe == null && _focusSeen == null)
            foreach (var foe in Foes(3.4f))
            {
                if (foe.BlowIn <= 0f || foe.Facing.Dot(-Flat(foe.Body.GlobalPosition).Normalized()) < 0.5f) continue;
                _focusSeen = foe;       // one roll a blow
                if (GD.Randf() < FocusQteChance) (FocusFoe, _focusFrom) = (foe, foe.BlowIn);
                break;
            }
        if (FocusFoe == null) return;

        foreach (var (slot, answer, _) in FocusAnswers)
        {
            ForgetButton(slot);
            if (!(Pad == null ? Input.IsActionJustPressed(PadLayout.ActionOf(slot)) : Pad.IsPressed(slot))) continue;
            Answer(answer, FocusFoe);
            FocusFoe = null;
            return;
        }
    }

    private void Answer(FocusAnswer answer, Combatant foe)
    {
        bool good = foe.BlowIn <= FocusGood, perfect = foe.BlowIn <= FocusPerfect;
        FocusAnswered?.Invoke(answer, perfect);
        if (!good) { Say("Too soon"); return; }
        Self.Invulnerable = Mathf.Max(Self.Invulnerable, foe.BlowIn + 0.2f);
        switch (answer)
        {
            case FocusAnswer.Dodge:
                if (perfect) Self.Stamina = Self.FullStamina;
                Say(perfect ? "Perfect dodge: breath back" : "Dodged");
                break;
            case FocusAnswer.Parry:
                foe.Stunned = Mathf.Max(foe.Stunned, perfect ? PerfectParryStun : ParryStun);
                if (perfect) foe.Exposed = Mathf.Max(foe.Exposed, PerfectParryOpen);
                Say(perfect ? "Perfect parry: he is wide open" : "Parried");
                break;
            case FocusAnswer.Riposte:
                if (perfect) foe.Take(new HitInfo { Source = Self, Direction = Flat(foe.Body.GlobalPosition).Normalized(), Damage = RiposteDamage, Unblockable = true, Floor = RiposteFloors, Knockback = 2f });
                Say(perfect ? "Riposte" : "Turned aside: a riposte wants the last instant");
                break;
        }
    }
}
