using System.Collections.Generic;
using Godot;
using ParkourClasses;

// Mocap boxing: soldier rig driven by curves captured from Michael's bag
// videos (tools/mocap/mocap_boxing.py -> demo/mocap/curves.json). Curves are
// full guard->windup->peak->recovery windows played at REAL source timing
// (no tempo compression), so the anticipation build-up is visible. At the
// captured contact instant (PeakT) the punch strikes the PhysicsBag with an
// impulse scaled by captured wrist speed.
// Keys 1-4 jab/cross/hook/uppercut. PlaySequence() takes source PEAK
// timestamps and starts each punch early by its build-up length, so game
// contact stays time-synced with the real video in comparison captures.
public partial class MocapBoxer : Node3D
{
    public AnimationPlayer Anim;
    public Dictionary<string, MocapCurve> Curves = new();
    public PhysicsBag Bag;
    private float _seqT = -1f;
    private List<(float At, string Type)> _seq = new();
    private int _seqNext;
    private float _impactIn = -1f;
    private string _impactType = "";
    public string LastPlayed = "";

    public override void _Ready()
    {
        var model = GD.Load<PackedScene>("res://demo/models/soldier.glb").Instantiate<Node3D>();
        AddChild(model);
        Anim = model.FindChildren("*", "AnimationPlayer", true, false)[0] as AnimationPlayer;
        var skeleton = model.FindChildren("*", "Skeleton3D", true, false)[0] as Skeleton3D;
        Curves = MocapCurves.Load("res://demo/mocap/curves.json");
        var library = Anim.GetAnimationLibrary("");
        string path = Anim.GetNode(Anim.RootNode).GetPathTo(skeleton);
        foreach (var (name, curve) in Curves)
        {
            string clip = "mocap_" + name;
            if (!library.HasAnimation(clip))
                library.AddAnimation(clip, ParkourMovement.PoseClips.Build(skeleton, path, MocapCurves.ToPoses(curve)));
        }
        // Idle = captured guard bounce: whole-body rhythm (hips, legs, head,
        // guard hands) between punches, not a frozen stance.
        if (library.HasAnimation("mocap_guard_bounce"))
        {
            ParkourMovement.PoseClips.Loop(Anim.GetAnimation("mocap_guard_bounce"));
            float dur = Curves.TryGetValue("guard_bounce", out var gb) ? gb.Duration : 2f;
            Anim.Play("mocap_guard_bounce", 0.1f, 1f / Mathf.Max(0.5f, dur));
        }
        else if (library.HasAnimation("box_stance"))
        {
            ParkourMovement.PoseClips.Loop(Anim.GetAnimation("box_stance"));
            Anim.Play("box_stance");
        }
        Bag = GetParent()?.GetNodeOrNull<PhysicsBag>("Bag");
    }

    public bool PlayPunch(string type)
    {
        string clip = "mocap_" + type;
        if (Anim == null || !Anim.HasAnimation(clip)) return false;
        // Real source timing: clip is 1 s of normalized keys, play at
        // 1/duration so windup, strike and recovery take as long as they
        // did on camera.
        float dur = Curves.TryGetValue(type, out var c) ? c.Duration : 0.8f;
        Anim.Play(clip, 0.03f, 1f / Mathf.Max(0.12f, dur));
        _impactType = type;
        _impactIn = (c?.PeakT ?? 0.5f) * dur;
        LastPlayed = type;
        return true;
    }

    // Seconds of build-up before contact for a punch type.
    public float BuildupSeconds(string type) =>
        Curves.TryGetValue(type, out var c) ? c.PeakT * c.Duration : 0.4f;

    public void PlaySequence(List<(float At, string Type)> punches)
    {
        _seq = punches; _seqNext = 0; _seqT = 0f;
    }

    public override void _Process(double delta)
    {
        if (_impactIn >= 0f)
        {
            _impactIn -= (float)delta;
            if (_impactIn < 0f && Bag != null)
            {
                Vector3 facing = GlobalBasis.Z.Normalized();   // model faces +Z
                float speed = Curves.TryGetValue(_impactType, out var c) ? c.PeakWristSpeed() : 1.5f;
                if (GlobalPosition.DistanceTo(Bag.GlobalPosition) < 1.8f)
                    Bag.Strike(facing, _impactType, speed);
            }
        }
        if (_seqT >= 0f)
        {
            _seqT += (float)delta;
            // At = source contact time; start early by the build-up length.
            while (_seqNext < _seq.Count &&
                   _seq[_seqNext].At - BuildupSeconds(_seq[_seqNext].Type) <= _seqT)
                PlayPunch(_seq[_seqNext++].Type);
            if (_seqNext >= _seq.Count && !Anim.IsPlaying()) _seqT = -1f;
        }
        // Between punches: fall back into the captured guard bounce.
        if (!Anim.IsPlaying() && Anim.HasAnimation("mocap_guard_bounce"))
        {
            float dur = Curves.TryGetValue("guard_bounce", out var gb) ? gb.Duration : 2f;
            Anim.Play("mocap_guard_bounce", 0.12f, 1f / Mathf.Max(0.5f, dur));
        }
        if (_seqT >= 0f) return;
        if (Input.IsKeyPressed(Key.Key1)) PlayPunch("jab");
        else if (Input.IsKeyPressed(Key.Key2)) PlayPunch("cross");
        else if (Input.IsKeyPressed(Key.Key3)) PlayPunch("hook");
        else if (Input.IsKeyPressed(Key.Key4)) PlayPunch("uppercut");
    }
}
