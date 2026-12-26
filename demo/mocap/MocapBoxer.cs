using System.Collections.Generic;
using Godot;
using ParkourClasses;

// Boxing vs physics bag. PRIMARY motion (2026-12-26 pivot): free fighter
// mocap clips already retargeted on soldier.glb — box_jab/box_cross/
// box_hook/box_uppercut/box_stance from CMU Graphics Lab Mocap Database
// (free research+commercial; credits in demo/models/CREDITS.md, captures
// 15_13/13_17/14_01/17_10 via tools/retarget_bvh.py). Full-body with
// build-up; contact instant drives PhysicsBag impulse.
// PARKED/EXPERIMENTAL: curves from Michael's bag videos
// (tools/mocap/mocap_boxing.py -> curves.json) retained, revisit later;
// Shift+1-4 plays them. Keys 1-4 = free clips. PlaySequence() takes
// contact timestamps, starts early by build-up for comparison sync.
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
    public bool UseFreeMotion = true;
    // Free clip, contact fraction of the 1 s clip, wrist-speed scale.
    public static readonly Dictionary<string, (string Clip, float ContactT, float Speed)> FreeClips = new()
    {
        ["jab"] = ("box_jab", 0.42f, 2.0f),
        ["cross"] = ("box_cross", 0.45f, 2.6f),
        ["hook"] = ("box_hook", 0.45f, 2.3f),
        ["uppercut"] = ("box_uppercut", 0.48f, 2.2f),
    };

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
        // Idle = free CMU box_stance bounce (primary); mocap guard bounce parked.
        if (library.HasAnimation("box_stance"))
        {
            ParkourMovement.PoseClips.Loop(Anim.GetAnimation("box_stance"));
            Anim.Play("box_stance", 0.1f);
        }
        Bag = GetParent()?.GetNodeOrNull<PhysicsBag>("Bag");
    }

    public bool PlayPunch(string type)
    {
        if (UseFreeMotion && FreeClips.TryGetValue(type, out var free) && Anim != null && Anim.HasAnimation(free.Clip))
        {
            Anim.Play(free.Clip, 0.05f);
            _impactType = type;
            _impactIn = free.ContactT * (float)Anim.GetAnimation(free.Clip).Length;
            LastPlayed = type;
            return true;
        }
        return PlayMocapPunch(type);
    }

    // Parked experimental path: Michael-video curves at real timing.
    public bool PlayMocapPunch(string type)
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
        UseFreeMotion && FreeClips.TryGetValue(type, out var f) ? f.ContactT
        : Curves.TryGetValue(type, out var c) ? c.PeakT * c.Duration : 0.4f;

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
                float speed = UseFreeMotion && FreeClips.TryGetValue(_impactType, out var f) ? f.Speed
                    : Curves.TryGetValue(_impactType, out var c) ? c.PeakWristSpeed() : 1.5f;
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
        // Between punches: fall back into the free guard bounce.
        if (!Anim.IsPlaying() && Anim.HasAnimation("box_stance"))
            Anim.Play("box_stance", 0.12f);
        if (_seqT >= 0f) return;
        bool parked = Input.IsKeyPressed(Key.Shift);
        if (Input.IsKeyPressed(Key.Key1)) { if (parked) PlayMocapPunch("jab"); else PlayPunch("jab"); }
        else if (Input.IsKeyPressed(Key.Key2)) { if (parked) PlayMocapPunch("cross"); else PlayPunch("cross"); }
        else if (Input.IsKeyPressed(Key.Key3)) { if (parked) PlayMocapPunch("hook"); else PlayPunch("hook"); }
        else if (Input.IsKeyPressed(Key.Key4)) { if (parked) PlayMocapPunch("uppercut"); else PlayPunch("uppercut"); }
    }
}
