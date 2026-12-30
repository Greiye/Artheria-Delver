using System;
using System.Collections.Generic;
using Godot;

// The context button (Michael, 2026-12-26): X on the pad, E on keys,
// for every class — pick up floor items, pull levers, press buttons.
// Nearest valid target in range and facing cone wins; the prompt floats
// over it. With no target in range the press falls through to whatever
// the class/dash does with that button, as before.
public partial class Interactable : Node3D
{
    public static readonly List<Interactable> All = new();

    public Func<string> Prompt;                 // "Summon enemy", "Pull lever"
    public Action Act;
    public Action<float> Held;                  // instead of Act: every step the button is down for, with its length
    public Func<bool> Enabled = () => true;
    public float Range = 2.4f;
    public float AnchorHeight = 1.35f;
    public FloatPriority Priority = FloatPriority.Interactable;
    public string Called = "";                  // what it is, for the close look and the senses in town
    public Func<string> StateText;              // short floating state, e.g. "2/8"; signs carry the rules

    public Vector3 Anchor => GlobalPosition + Vector3.Up * AnchorHeight;
    public string CalledOrParent => Called == "" && GetParent() is Townsfolk who ? who.Called : Called;
    public bool Live => IsInsideTree() && Enabled();

    public override void _Ready()
    {
        All.Add(this);
        if (GetParent() is Townsfolk who) who.Talk = this;
        FloatingLabels.Ensure(this);
        if (StateText != null)
            _state = FloatingLabels.Register(() => Anchor + Vector3.Up * 0.35f, () => StateText(), () => Priority,
                new Color(0.75f, 0.9f, 1f));
    }

    private FloatItem _state;
    public override void _ExitTree() { All.Remove(this); FloatingLabels.Unregister(_state); }
}

public static class InteractPicker
{
    public const float ConeDot = 0.25f;         // ~75 degrees either way
    public const float PointBlank = 0.9f;       // this close, facing doesn't matter

    // Index of the winner, or -1. Nearest valid target in range + cone.
    public static int Pick(IReadOnlyList<(Vector3 At, float Range, bool Enabled)> targets, Vector3 from, Vector3 facing)
    {
        int best = -1;
        float least = float.MaxValue;
        Vector3 flatFacing = (facing with { Y = 0f }).Normalized();
        for (int i = 0; i < targets.Count; i++)
        {
            var (at, range, enabled) = targets[i];
            if (!enabled) continue;
            Vector3 to = (at - from) with { Y = 0f };
            float distance = to.Length();
            if (distance > range) continue;
            if (distance > PointBlank && flatFacing.Dot(to / distance) < ConeDot) continue;
            if (distance < least) (best, least) = (i, distance);
        }
        return best;
    }
}

// A lever that flips between two states with a visible arm. The dojo's
// lever sets summoned enemies passive/aggressive; the shape is generic
// so other levers route through the same context button.
public partial class Lever : Interactable
{
    public bool On { get; private set; }
    public string OnPrompt = "Pull lever", OffPrompt = "Push lever";
    public Action<bool> Flipped;
    private Node3D _arm;

    public override void _Ready()
    {
        Prompt = () => On ? OffPrompt : OnPrompt;
        Act = () => { On = !On; Flipped?.Invoke(On); };
        base._Ready();
        YardSign.Box(this, new Vector3(0f, 0.45f, 0f), new Vector3(0.34f, 0.9f, 0.34f), YardSign.Stone, collide: true);
        _arm = new Node3D { Position = new Vector3(0f, 0.9f, 0f) };
        AddChild(_arm);
        YardSign.Cylinder(_arm, new Vector3(0f, 0.34f, 0f), 0.035f, 0.68f, YardSign.Wood);
        YardSign.Sphere(_arm, new Vector3(0f, 0.7f, 0f), 0.09f, new Color(0.8f, 0.25f, 0.2f));
    }

    public override void _Process(double delta)
    {
        float want = On ? 0.7f : -0.7f;
        _arm.Rotation = new Vector3(Mathf.LerpAngle(_arm.Rotation.X, want, 1f - Mathf.Exp(-10f * (float)delta)), 0f, 0f);
    }
}
