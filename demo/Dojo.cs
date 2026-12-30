using System.Collections.Generic;
using Godot;
using ParkourClasses;

// The dojo (Michael, 2026-12-26): a mat in the training grounds with
// SUMMON ENEMY / SUMMON ALLY buttons, pressed with the context button.
// One NPC per press, 8 alive per side, spawned as the player's current
// class, each lives 10 minutes then disappears, killed bodies fade out
// after the death anim instead of piling up, and everyone is leashed
// to the training area. Existing enemy/ally bodies and brains, no
// parallel AI. The physical sign carries the rules; floating text is
// only the short count/state over each button.
public partial class Dojo : Node3D
{
    public DemoPlayer Player { get; init; }
    public static readonly Vector3 Center = new(42f, 0.1f, 28f);   // open floor by the foe arena; buttons/sign south of the mat
    public const int Cap = 8;
    public const float Lifetime = 600f;         // 10 minutes each
    public const float DeathDespawn = 2f;       // death anim, then fade out
    public const float FadeWarn = 5f;           // pulse before lifetime ends
    public const float BoundsRadius = 24f;      // the training-area leash

    public sealed class Entry
    {
        public ClassEnemy Npc;
        public bool Ally;
        public float Age, DeadFor;
        public Vector3 Slot;
    }

    public IReadOnlyList<Entry> Entries => _entries;
    private readonly List<Entry> _entries = new();
    private EnemySquad _foeSquad, _allySquad;
    private EnemyTuning _foeTuning;
    private AllyTuning _allyTuning;
    private MeshInstance3D _enemyButton, _allyButton;
    private float _enemyFlash, _allyFlash;
    public Lever Lever { get; private set; }
    public Interactable EnemyButton { get; private set; }
    public Interactable AllyButton { get; private set; }

    public int AliveCount(bool ally) => _entries.FindAll(e => e.Ally == ally && IsInstanceValid(e.Npc) && e.Npc.Combatant.IsAlive).Count;
    public string SummonKind => Player.Classes.Kit?.Definition.Name ?? "Fighter";

    public override void _Ready()
    {
        Position = Center with { Y = 0f };
        BuildMat();
        EnemyButton = Button(new Vector3(-2.2f, 0f, 10.5f), "SUMMON ENEMY", new Color(0.75f, 0.16f, 0.12f), ally: false);
        AllyButton = Button(new Vector3(2.2f, 0f, 10.5f), "SUMMON ALLY", new Color(0.16f, 0.6f, 0.25f), ally: true);
        Lever = new Lever
        {
            Position = new Vector3(4.6f, 0f, 10.5f),
            OnPrompt = "Pull lever: summoned enemies passive",
            OffPrompt = "Push lever: summoned enemies aggressive",
            Flipped = on => { if (_foeTuning != null) _foeTuning.Attack = !on; Player.Flash(on ? "Dojo enemies passive" : "Dojo enemies aggressive"); },
        };
        AddChild(Lever);
        Sign(new Vector3(-5.8f, 0f, 12.2f), 0f,
            "DOJO\n[X] on a button summons one fighter of your current class.\n8 enemies / 8 allies at most. Each lives 10 minutes, then fades.\nKilled fighters fade out — no corpse pile. They stay in the training area.\nLever: summoned enemies passive / aggressive.");
    }

    private void BuildMat()
    {
        var mat = new Color(0.32f, 0.36f, 0.42f);
        YardSign.Box(this, new Vector3(0f, 0.03f, 0f), new Vector3(18f, 0.06f, 18f), mat);
        YardSign.Box(this, new Vector3(0f, 0.07f, 0f), new Vector3(18.4f, 0.03f, 0.5f), YardSign.Paint);
        YardSign.Box(this, new Vector3(0f, 0.07f, -9f), new Vector3(18.4f, 0.03f, 0.5f), YardSign.Paint);
        YardSign.Box(this, new Vector3(0f, 0.07f, 9f), new Vector3(18.4f, 0.03f, 0.5f), YardSign.Paint);
        YardSign.Box(this, new Vector3(-9f, 0.07f, 0f), new Vector3(0.5f, 0.03f, 18.4f), YardSign.Paint);
        YardSign.Box(this, new Vector3(9f, 0.07f, 0f), new Vector3(0.5f, 0.03f, 18.4f), YardSign.Paint);
        YardSign.Cylinder(this, new Vector3(0f, 0.08f, 0f), 2.2f, 0.03f, new Color(0.55f, 0.2f, 0.18f));
        // Boundary posts and rope: the leash made visible.
        for (int i = 0; i < 8; i++)
        {
            float a = i / 8f * Mathf.Tau;
            var at = new Vector3(Mathf.Sin(a) * 10.5f, 0f, Mathf.Cos(a) * 10.5f);
            YardSign.Post(this, at, 0.85f);
            float b = (i + 1) / 8f * Mathf.Tau;
            var next = new Vector3(Mathf.Sin(b) * 10.5f, 0f, Mathf.Cos(b) * 10.5f);
            Vector3 mid = (at + next) * 0.5f + Vector3.Up * 0.8f;
            var rope = YardSign.Box(this, mid, new Vector3(0.04f, 0.04f, at.DistanceTo(next)), new Color(0.65f, 0.2f, 0.18f));
            rope.LookAtFromPosition(mid, next + Vector3.Up * 0.8f);
        }
    }

    private void Sign(Vector3 at, float yaw, string text)
    {
        var root = new Node3D { Position = at, Rotation = new Vector3(0f, yaw, 0f) };
        AddChild(root);
        YardSign.Box(root, new Vector3(-1.1f, 0.8f, 0f), new Vector3(0.12f, 1.6f, 0.12f), YardSign.WoodDark, collide: true);
        YardSign.Box(root, new Vector3(1.1f, 0.8f, 0f), new Vector3(0.12f, 1.6f, 0.12f), YardSign.WoodDark, collide: true);
        YardSign.Box(root, new Vector3(0f, 1.75f, 0f), new Vector3(2.9f, 1.35f, 0.08f), YardSign.WoodDark, collide: true);
        root.AddChild(new Label3D
        {
            Text = text, Position = new Vector3(0f, 1.75f, 0.06f), PixelSize = 0.0035f, FontSize = 40,
            Width = 760f, AutowrapMode = TextServer.AutowrapMode.WordSmart,
            HorizontalAlignment = HorizontalAlignment.Center, Modulate = new Color(0.98f, 0.94f, 0.86f),
        });
    }

    private Interactable Button(Vector3 at, string label, Color color, bool ally)
    {
        YardSign.Pedestal(this, at, 0.95f);
        var cap = new MeshInstance3D
        {
            Mesh = new CylinderMesh { TopRadius = 0.3f, BottomRadius = 0.34f, Height = 0.14f },
            Position = at + Vector3.Up * 1.12f,
            MaterialOverride = new StandardMaterial3D { AlbedoColor = color, Roughness = 0.45f },
        };
        AddChild(cap);
        if (ally) _allyButton = cap; else _enemyButton = cap;
        // Short label on the pedestal face; the sign carries the rules.
        AddChild(new Label3D
        {
            Text = label, Position = at + new Vector3(0f, 0.62f, 0.42f), PixelSize = 0.003f, FontSize = 44,
            HorizontalAlignment = HorizontalAlignment.Center, Modulate = Colors.White, OutlineSize = 8,
        });
        var button = new Interactable
        {
            Position = at, Range = 2.6f, AnchorHeight = 1.5f,
            Prompt = () => AliveCount(ally) >= Cap ? $"{label} — full ({Cap}/{Cap})" : $"Summon {(ally ? "ally" : "enemy")} ({ClassDefinition.LabelOf(SummonKind)})",
            StateText = () => $"{AliveCount(ally)}/{Cap}",
            Act = () => Summon(ally),
        };
        AddChild(button);
        return button;
    }

    public bool Summon(bool ally)
    {
        if (AliveCount(ally) >= Cap)
        {
            if (ally) _allyFlash = 0.6f; else _enemyFlash = 0.6f;
            Player.Flash($"Dojo {(ally ? "allies" : "enemies")} full ({Cap}/{Cap})");
            return false;
        }
        string kind = SummonKind;
        int slot = AliveCount(ally);
        Vector3 at = Center + new Vector3((slot % 4 - 1.5f) * 2.6f, 0.05f, (ally ? 6.5f : -6.5f) + (slot / 4) * (ally ? 2.2f : -2.2f));
        ClassEnemy npc;
        if (ally)
        {
            _allyTuning ??= new AllyTuning { KeepUp = false, Range = BoundsRadius, Follow = true, StartFights = true };
            _allySquad ??= new EnemySquad(_allyTuning)
            {
                Leader = Player.Classes.Self,
                Focus = () => Player.Classes.Target is { IsAlive: true } t && t.Team != Player.Classes.Self.Team ? t : null,
                Spares = c => c.Body is not (ClassEnemy or Ally),
            };
            npc = Player.MakeAlly(kind, at, _allySquad);
        }
        else
        {
            _foeTuning ??= new EnemyTuning { Attack = Lever == null || !Lever.On };
            _foeSquad ??= new EnemySquad(_foeTuning) { Spares = Player.OffLimits };
            npc = Player.MakeFoe(kind, at, _foeSquad, yaw: 0f);
        }
        npc.DownTime = 999f;   // the dojo despawn owns the body, not get-up
        _entries.Add(new Entry { Npc = npc, Ally = ally, Slot = at });
        FloatingLabels.Register(() => IsInstanceValid(npc) ? npc.GlobalPosition + Vector3.Up * 2.25f : Vector3.Zero,
            () => IsInstanceValid(npc) && npc.Combatant.IsAlive ? kind : "",
            () => FloatPriority.NpcName, ally ? ClassAlly.Green : new Color(1f, 0.55f, 0.45f));
        Player.Flash($"Summoned {(ally ? "ally" : "enemy")}: {kind} ({AliveCount(ally)}/{Cap})");
        return true;
    }

    public override void _PhysicsProcess(double delta) => Tick((float)delta);

    // Public so tests can run the 600 s lifetime on a simulated clock.
    public void Tick(float dt)
    {
        if (_enemyFlash > 0f) _enemyFlash -= dt;
        if (_allyFlash > 0f) _allyFlash -= dt;
        PaintButton(_enemyButton, new Color(0.75f, 0.16f, 0.12f), AliveCount(false) >= Cap, _enemyFlash);
        PaintButton(_allyButton, new Color(0.16f, 0.6f, 0.25f), AliveCount(true) >= Cap, _allyFlash);
        for (int i = _entries.Count - 1; i >= 0; i--)
        {
            var e = _entries[i];
            if (!IsInstanceValid(e.Npc)) { _entries.RemoveAt(i); continue; }
            e.Age += dt;
            if (!e.Npc.Combatant.IsAlive)
            {
                e.DeadFor += dt;
                Fade(e.Npc, Mathf.Clamp((e.DeadFor - (DeathDespawn - 0.8f)) / 0.8f, 0f, 1f));
                if (e.DeadFor >= DeathDespawn) Remove(i);
                continue;
            }
            if (e.Age >= Lifetime) { Remove(i); continue; }
            if (e.Age > Lifetime - FadeWarn)
                Fade(e.Npc, 0.35f + 0.3f * Mathf.Sin(e.Age * 6f));   // warning pulse
            // Leash: head back inside; far outside, back to the mat.
            Vector3 flat = (e.Npc.GlobalPosition - Center) with { Y = 0f };
            if (flat.Length() > BoundsRadius + 10f)
            {
                e.Npc.GlobalPosition = e.Slot;
                e.Npc.Velocity = Vector3.Zero;
                e.Npc.ResetPhysicsInterpolation();
            }
            else if (flat.Length() > BoundsRadius) e.Npc.Brain?.HeadFor(Center);
        }
    }

    private void Remove(int i)
    {
        var e = _entries[i];
        _entries.RemoveAt(i);
        if (IsInstanceValid(e.Npc)) { e.Npc.Classes?.Props?.PutDown(); e.Npc.QueueFree(); }
    }

    public void Clear() { for (int i = _entries.Count - 1; i >= 0; i--) Remove(i); }

    private static void Fade(Node3D npc, float transparency)
    {
        foreach (var node in npc.FindChildren("*", "GeometryInstance3D", true, false))
            if (node is GeometryInstance3D geo) geo.Transparency = Mathf.Clamp(transparency, 0f, 1f);
    }

    private static void PaintButton(MeshInstance3D button, Color color, bool full, float flash)
    {
        if (button?.MaterialOverride is not StandardMaterial3D mat) return;
        mat.AlbedoColor = flash > 0f && (int)(flash * 12f) % 2 == 0 ? Colors.White
            : full ? color.Darkened(0.55f) : color;
        mat.EmissionEnabled = !full;
        mat.Emission = color * 0.35f;
    }
}
