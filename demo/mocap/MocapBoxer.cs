using System.Collections.Generic;
using Godot;
using ParkourClasses;

// Mocap boxing prototype: soldier rig driven by curves captured from Michael's
// bag videos (tools/mocap/mocap_boxing.py -> demo/mocap/curves.json).
// Keys 1-4 jab/cross/hook/uppercut, Space guard bounce, C combo sequence.
// PlaySequence() replays a segmented punch list at source timestamps; the
// comparison capture uses it so game side stays time-synced with real video.
public partial class MocapBoxer : Node3D
{
    public AnimationPlayer Anim;
    public Dictionary<string, MocapCurve> Curves = new();
    private float _seqT = -1f;
    private List<(float At, string Type)> _seq = new();
    private int _seqNext;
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
            if (name == "guard_bounce") continue;
            string clip = "mocap_" + name;
            if (!library.HasAnimation(clip))
                library.AddAnimation(clip, ParkourMovement.PoseClips.Build(skeleton, path, MocapCurves.ToPoses(curve)));
        }
        if (library.HasAnimation("box_stance"))
        {
            ParkourMovement.PoseClips.Loop(Anim.GetAnimation("box_stance"));
            Anim.Play("box_stance");
        }
    }

    public bool PlayPunch(string type)
    {
        string clip = "mocap_" + type;
        if (Anim == null || !Anim.HasAnimation(clip)) return false;
        // Captured windows include guard drift before/after; game tempo compresses them
        float dur = Curves.TryGetValue(type, out var c) ? Mathf.Clamp(c.Duration * 0.55f, 0.24f, 0.6f) : 0.4f;
        Anim.Play(clip, 0.03f, 1f / Mathf.Max(0.12f, dur));
        LastPlayed = type;
        return true;
    }

    public void PlaySequence(List<(float At, string Type)> punches)
    {
        _seq = punches; _seqNext = 0; _seqT = 0f;
    }

    public override void _Process(double delta)
    {
        if (_seqT >= 0f)
        {
            _seqT += (float)delta;
            while (_seqNext < _seq.Count && _seq[_seqNext].At <= _seqT)
                PlayPunch(_seq[_seqNext++].Type);
            if (_seqNext >= _seq.Count && !Anim.IsPlaying()) _seqT = -1f;
            return;
        }
        if (Input.IsKeyPressed(Key.Key1)) PlayPunch("jab");
        else if (Input.IsKeyPressed(Key.Key2)) PlayPunch("cross");
        else if (Input.IsKeyPressed(Key.Key3)) PlayPunch("hook");
        else if (Input.IsKeyPressed(Key.Key4)) PlayPunch("uppercut");
    }
}
