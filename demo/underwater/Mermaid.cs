using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using ParkourDialogue;
using Swimming;

// A mermaid. All of them are friendly and can't be hurt. With Leads she is a guide: she talks, swims on, waits where the player falls
// behind and calls back. With Haunts she goes about her day, turns to look at whoever comes near and drifts out of their way.
public partial class Mermaid : Node3D
{
    public readonly record struct Colours(Color Scales, Color Hair, Color Shell);
    public readonly record struct Lead(Vector3 At, string Says, bool Runs = false);     // Runs: past the shark, so she doesn't wait
    public enum Mind { Waits, Leads, Rests, Wanders, Looks, Yields }

    public SunkenTemple Temple { get; init; }
    public Colours Look { get; init; }
    public Lead[] Leads { get; init; } = [];
    public Vector3[] Haunts { get; init; } = [];
    public Mind Doing { get; private set; } = Mind.Waits;
    public int At { get; private set; }                     // the lead she is at, or on her way to
    public Vector3 Velocity { get; private set; }

    private const float Pace = 2.3f, Dash = 4.9f, Stroll = 0.8f;                // m/s
    private const float Near = 3f, Behind = 7.5f, Called = 5.5f;                // m from the player: she hurries, she waits, she speaks
    private const float Sees = 5f, Shy = 2f;                                    // and the others: they look, they make way
    private const float Hips = 0.95f, Scale0 = 0.645f;
    private const string Talks = "res://dialogue/underwater/guide.dialogue";

    private AnimationPlayer _anim;
    private SpineWave _tail;
    private Interactable _talk;
    private Quaternion _pose = Quaternion.Identity;
    private float _rest, _greeted, _clock;
    private int _haunt;
    private bool _said, _met;
    private DemoPlayer Player => Temple.Player;
    private Vector3 Them => Player.GlobalPosition + Vector3.Up - Temple.GlobalPosition;      // the player's hips, in the temple's space

    public override void _Ready()
    {
        var model = GD.Load<PackedScene>("res://demo/underwater/models/mermaid.glb").Instantiate<Node3D>();
        // Turned about the hips, for she lies along her way as she swims
        (model.Position, model.RotationDegrees, model.Scale) = (Vector3.Down * Hips, new(0f, 180f, 0f), Vector3.One * Scale0);
        AddChild(model);
        foreach (var part in model.FindChildren("*", "MeshInstance3D", true, false).Cast<MeshInstance3D>())
            for (int i = 0; i < part.Mesh.GetSurfaceCount(); i++)
            {
                if (part.Mesh.SurfaceGetMaterial(i) is not StandardMaterial3D paint) continue;
                Color? own = paint.ResourceName switch { "MermaidScales" => Look.Scales, "MermaidHair" => Look.Hair, "MermaidShell" => Look.Shell, "MermaidHead" => Look.Hair, _ => null };
                if (own is not { } colour) continue;
                var mine = (StandardMaterial3D)paint.Duplicate();
                if (paint.AlbedoTexture is { } picture) mine.AlbedoTexture = Dyed(picture, colour); else mine.AlbedoColor = colour;
                if (paint.ResourceName == "MermaidScales") (mine.Metallic, mine.Roughness, mine.RimEnabled, mine.Rim) = (0.35f, 0.35f, true, 0.5f);
                part.SetSurfaceOverrideMaterial(i, mine);
            }
        _anim = (AnimationPlayer)model.FindChildren("*", "AnimationPlayer", true, false)[0];
        foreach (string name in new[] { "idle", "swim", "glide", "talk" }) _anim.GetAnimation(name).LoopMode = Animation.LoopModeEnum.Linear;
        _anim.PlaybackDefaultBlendTime = 0.35f;
        _anim.Play("idle");
        _anim.Seek(GD.Randf() * 2f, true);
        var skeleton = (Skeleton3D)model.FindChildren("*", "Skeleton3D", true, false)[0];
        skeleton.AddChild(_tail = new SpineWave { Name = "Tail" });
        skeleton.AddChild(new SpineWave { Name = "Hair", Prefix = "Long_", Reach = 12f, Beat = 0.35f, Lag = 0.8f });
        if (Leads.Length > 0) AddChild(_talk = new Interactable { Prompt = () => "Talk", Act = Speak, Range = 4.5f, AnchorHeight = 1f, Enabled = () => Doing is Mind.Waits });
        else Doing = Mind.Rests;
        _clock = GD.Randf() * 10f;
    }

    // The scales and the scalp are painted teal in the pictures: whatever is teal in one takes another colour, as light or dark as it was
    private static Texture2D Dyed(Texture2D picture, Color to)
    {
        if (Dyes.TryGetValue((picture, to), out var made)) return made;
        var image = picture.GetImage();
        if (image.IsCompressed()) image.Decompress();
        image.ClearMipmaps();
        image.Convert(Image.Format.Rgba8);
        var data = image.GetData();
        float most = 1f;
        for (int i = 0; i < data.Length; i += 4) if (Teal(data, i)) most = Mathf.Max(most, Mathf.Max(data[i + 1], data[i + 2]));
        for (int i = 0; i < data.Length; i += 4)
        {
            if (!Teal(data, i)) continue;
            float light = 0.25f + 1.1f * Mathf.Max(data[i + 1], data[i + 2]) / most;
            (data[i], data[i + 1], data[i + 2]) = (Tint(to.R), Tint(to.G), Tint(to.B));
            byte Tint(float c) => (byte)Mathf.Clamp(c * light * 255f, 0f, 255f);
        }
        var dyed = Image.CreateFromData(image.GetWidth(), image.GetHeight(), false, Image.Format.Rgba8, data);
        dyed.GenerateMipmaps();
        return Dyes[(picture, to)] = ImageTexture.CreateFromImage(dyed);
    }
    private static bool Teal(byte[] data, int at) => data[at + 2] > data[at] + 12;
    private static readonly Dictionary<(Texture2D, Color), Texture2D> Dyes = new();

    public void Begin()
    {
        (Doing, At, _said, Position, Velocity) = (Mind.Waits, 0, false, Leads[0].At, Vector3.Zero);
        ResetPhysicsInterpolation();
    }

    private void Speak()
    {
        var state = new DialogueState();
        if (IsInstanceValid(_anim)) _anim.Play("talk");
        Conversation.Start(this, Player, Talks, _met ? "again" : "start", state, () => { _met = true; Go(1); }, ("guide", this));
    }

    // Leads on from here
    public void Go(int to) => (Doing, At, _said) = (Mind.Leads, Mathf.Clamp(to, 0, Leads.Length - 1), false);

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        (_clock, _rest, _greeted) = (_clock + dt, _rest - dt, _greeted - dt);
        if (Leads.Length > 0) Guides(dt); else Lives(dt);
        Position += Velocity * dt;
        Pose(dt);
    }

    private void Guides(float dt)
    {
        float apart = Position.DistanceTo(Them);
        if (Doing == Mind.Waits)
        {
            Slow(dt);
            Greet(apart < 9f);
            return;
        }
        // The player came to again elsewhere: she is there before them
        if (apart > 26f)
        {
            int near = 0;
            for (int i = 0; i < Leads.Length; i++) if (Leads[i].At.DistanceTo(Them) < Leads[near].At.DistanceTo(Them)) near = i;
            (Position, At, _said, Velocity) = (Leads[near].At, near, false, Vector3.Zero);
            ResetPhysicsInterpolation();
            return;
        }
        var lead = Leads[At];
        Vector3 to = lead.At - Position;
        if (to.Length() < 0.5f)
        {
            Slow(dt);
            if (At == Leads.Length - 1) { Doing = Mind.Rests; return; }
            if (lead.Says == null) { if (lead.Runs || apart < Behind) Next(); return; }
            if (!_said && apart < Called) { (_said, _rest) = (true, 1.6f); Temple.Say("Guide", lead.Says); }
            if (_said && _rest <= 0f) Next();
            return;
        }
        // Ahead of the player along the way, not of one who has overtaken her
        bool behind = !lead.Runs && apart > Behind && (lead.At - Them).Length() > to.Length();
        if (behind) { Slow(dt); Greet(true); return; }
        float pace = lead.Runs ? Dash : apart < Near || (lead.At - Them).Length() < to.Length() ? Dash * 0.75f : Pace;
        Swim(to.Normalized() * Mathf.Min(pace, to.Length() * 2.5f + 0.4f), 6f, dt);
    }

    private void Next() => (At, _said) = (At + 1, false);

    private void Lives(float dt)
    {
        Vector3 off = Position - Them;
        float apart = off.Length();
        if (apart < Shy)
        {
            Doing = Mind.Yields;
            Vector3 aside = (off with { Y = off.Y * 0.3f }).Normalized();
            // Never into a wall: whoever is pressed goes toward the middle of the hall instead
            if (Mathf.Abs(Position.X + aside.X) > 12f || Position.Z + aside.Z is < 38f or > 63f) aside = (new Vector3(0f, -6f, 50f) - Position).Normalized().Slide(off.Normalized());
            Swim(aside * 1.7f, 4f, dt);
            return;
        }
        if (apart < Sees)
        {
            Doing = Mind.Looks;
            Slow(dt);
            Greet(true);
            return;
        }
        Vector3 to = Haunts[_haunt] - Position;
        if (to.Length() < 0.6f)
        {
            if (Doing != Mind.Rests) (Doing, _rest) = (Mind.Rests, 3f + GD.Randf() * 5f);
            Slow(dt);
            if (_rest <= 0f) (_haunt, Doing) = ((_haunt + 1) % Haunts.Length, Mind.Wanders);
            return;
        }
        Doing = Mind.Wanders;
        Swim(to.Normalized() * Stroll * (1f + 0.25f * Mathf.Sin(_clock * 0.7f)), 1.5f, dt);
    }

    private void Swim(Vector3 want, float gain, float dt) => Velocity = Velocity.MoveToward(want, gain * dt);
    private void Slow(float dt) => Velocity = Velocity.MoveToward(Vector3.Up * 0.05f * Mathf.Sin(_clock * 1.3f), 4f * dt);

    private void Greet(bool sees)
    {
        if (!sees || _greeted > 0f || _anim.CurrentAnimation == "talk") return;
        _greeted = 11f;
        _anim.Play("greet");
        _anim.Queue("idle");
    }

    private void Pose(float dt)
    {
        float pace = Velocity.Length();
        bool goes = pace > 0.35f;
        Vector3 ahead = goes ? Velocity / pace : Doing is Mind.Wanders or Mind.Rests && Position.DistanceTo(Them) > Sees * 1.5f ? -Basis.Z : Them - Position;
        if (!goes) ahead.Y = 0f;
        if (ahead.LengthSquared() > 0.001f && Mathf.Abs(ahead.Normalized().Y) < 0.98f)
            _pose = _pose.Slerp(Basis.LookingAt(ahead, Vector3.Up).GetRotationQuaternion(), 1f - Mathf.Exp(-(goes ? 4f : 2.5f) * dt)).Normalized();
        Quaternion = _pose;
        (_tail.Reach, _tail.Beat) = goes ? (10f + pace * 1.5f, 0.5f + pace * 0.28f) : (9f, 0.4f);
        string clip = goes ? pace > 3f ? "glide" : "swim" : "idle";
        if (!goes && _anim.CurrentAnimation == "greet") return;
        if (_anim.CurrentAnimation != clip) _anim.Play(clip);
        _anim.SpeedScale = goes ? Mathf.Clamp(pace / 1.6f, 0.5f, 1.5f) : 1f;
    }
}
