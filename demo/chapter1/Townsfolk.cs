using System;
using System.Collections.Generic;
using Godot;
using SceneTuning;
using ParkourMovement;

// Someone about town with no part in any fight: the soldier in other clothes. Stands, or walks to and fro between two places.
public partial class Townsfolk : Node3D
{
    public Color Shirt { get; init; } = new(0.4f, 0.35f, 0.3f);
    public Color Pants { get; init; } = new(0.2f, 0.13f, 0.08f);
    public float Size { get; init; } = 1f;
    public Vector3? To { get; set; }                    // walks there from where it was put and back, from the parent. Null stands
    public bool Stays { get; set; }                     // once there it stays
    public string Called { get; init; } = "Townsperson";
    public Interactable Talk { get; set; }              // what X does with them, once there is something
    public static readonly List<Townsfolk> All = new();
    public Func<Vector3> Avoid { get; init; }           // waits for whoever is right in front
    public bool Arrived { get; private set; }

    private static PackedScene _soldier;
    private AnimationPlayer _anim;
    private Vector3 _from;
    private float _pace, _pause;
    private bool _back;

    public override void _EnterTree() => All.Add(this);
    public override void _ExitTree() => All.Remove(this);

    public override void _Ready()
    {
        _soldier ??= GD.Load<PackedScene>("res://demo/models/soldier.glb");
        var model = _soldier.Instantiate<Node3D>();
        AddChild(model);
        model.Rotation = new(0f, Mathf.Pi, 0f);     // it faces +Z
        model.Scale = Vector3.One * (1.8f / 2.79f * Size);
        CombatDummy.DressSoldier(model, Shirt, Pants);
        _anim = (AnimationPlayer)model.FindChildren("*", "AnimationPlayer", true, false)[0];
        foreach (var name in new[] { "idle", "walk" }) _anim.GetAnimation(name).LoopMode = Animation.LoopModeEnum.Linear;
        _pace = PoseClips.GaitSpeed(_anim, (Skeleton3D)model.FindChildren("*", "Skeleton3D", true, false)[0], "walk") * model.Scale.X;
        if (Town) ReadyForTown((Skeleton3D)model.FindChildren("*", "Skeleton3D", true, false)[0]);
        _from = Position;
        _anim.Play("idle");
        _anim.Advance(GD.Randf() * 2f);
        AddChild(new SparseAnimation { Player = _anim, Body = this });
        if (To != null) return;
        // Somebody to bump into. In a crowd that is not a wall: enemies and the camera see past it
        var body = new StaticBody3D { CollisionLayer = Town ? ParkourClasses.Combatant.FighterLayer : 1u };
        body.AddChild(new CollisionShape3D { Shape = new CapsuleShape3D { Radius = 0.3f, Height = 1.8f * Size }, Position = Vector3.Up * 0.9f * Size });
        AddChild(body);
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        if (Town) { LiveInTown(dt); return; }
        bool walks = false;
        if (To is { } to && !(Arrived && Stays) && (_pause -= dt) <= 0f)
        {
            Vector3 way = ((_back ? _from : to) - Position) with { Y = 0f };
            if (way.Length() < 0.15f) (Arrived, _back, _pause) = (true, !_back, Stays ? 0f : (float)GD.RandRange(1.0, 4.0));
            else
            {
                Vector3 dir = way.Normalized(), near = (Avoid?.Invoke() ?? Vector3.One * 1000f) - GlobalPosition;
                Rotation = new(0f, Mathf.LerpAngle(Rotation.Y, Mathf.Atan2(-dir.X, -dir.Z), 1f - Mathf.Exp(-6f * dt)), 0f);
                walks = near.Length() > 1.1f || near.Dot(dir) < 0f;
                if (walks) Position += dir * Mathf.Min(_pace * dt, way.Length());
            }
        }
        string clip = walks ? "walk" : "idle";
        if (_anim.CurrentAnimation != clip) _anim.Play(clip, 0.2f);
    }

    public void Face(Vector3 at) => Rotation = new(0f, Mathf.Atan2(GlobalPosition.X - at.X, GlobalPosition.Z - at.Z), 0f);
}
