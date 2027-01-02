using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using ParkourClasses;
using ParkourMovement;
using ParkourWeapons;

public enum DummyMode { Idle, Guard, Attack, Roam, Knife, Sword, SwordAttack, SwordGuard, Hammer, Staff, Sticks, Shield, Pistol, Leather, Plate, PlateSword }

// Someone to try the classes on: a soldier in a red shirt, who stands there, blocks, punches every two seconds,
// walks about, has a knife or a hammer, or has a sword to fight with, or only to cut or only to guard. The last four are fought by ClassEnemy.
public partial class CombatDummy : CharacterBody3D, IDamageable
{
    [Export] public DummyMode Mode { get; set; }
    [Export] public float AttackEvery { get; set; } = 2f;
    [Export] public float DownTime { get; set; } = 3f;
    [Export] public float RoamRadius { get; set; } = 3.5f;
    [Export] public float RoamSpeed { get; set; } = 1.3f;
    [Export] public float RearmTime { get; set; } = 10f;        // seconds until a knife that was taken is replaced
    [Export] public Color Shirt { get; set; } = new(0.62f, 0.07f, 0.06f);

    public Combatant Combatant { get; } = new() { Team = 1 };
    public Striker Striker { get; } = new();
    public Sword Sword { get; private set; }         // with DummyMode.Sword, and the head behind it
    public SwordDrill Drill { get; private set; }
    public event System.Action<string> Stepped;      // on what, for footsteps
    public Color? Pants { get; init; }
    public float Size { get; init; } = 1f;        
    public string Current { get; private set; } = "";

    private const float StepLength = 0.68f;
    private static PackedScene _soldier;
    protected readonly float _gravity = ProjectSettings.GetSetting("physics/3d/default_gravity").AsSingle();
    private Node3D _model, _knife, _hammer;
    private bool Swordsman => Mode is DummyMode.Sword or DummyMode.SwordAttack or DummyMode.SwordGuard or DummyMode.PlateSword;
    private bool Armable => Swordsman || Mode is DummyMode.Knife or DummyMode.Hammer;
    public bool Fights { get; set; } = true;        // off, it only defends itself
    protected AnimationPlayer _anim;
    protected Reel _reel;
    protected SlipBody _bend;           // a class fighter's
    protected float Sunk => _reel.HipDrop + (_bend?.HipDrop ?? 0f);
    private HandIK _legs;       // keeps the feet on the floor as the knees give
    protected Skeleton3D _skeleton;
    protected float _lock;      // seconds a clip played once still has to go
    protected float _down;      // seconds until it gets up
    private float _attackIn, _unarmed, _rest, _pace;
    private float _walked;
    protected bool _floored;
    private bool _onFront;
    protected Vector3 _home;
    private Vector3 _goal;
    private FloatItem _mark;
    private string _markText = "";
    private bool _covering;

    // One coat of paint for all of them
    private static readonly Dictionary<Color, StandardMaterial3D> Cloth = new(), Uniform = new();
    // Where the coat and the shirt are, front and back, on KORI's texture as if it were 1024 px (tools/kori/low.py prints them; tools/pixel_people.py makes it 256)
    private static readonly Rect2I[] ClothCells = { new(648, 0, 304, 362), new(0, 362, 304, 362), new(0, 724, 85, 194), new(85, 724, 85, 194) };
    private const int TextureSize = 1024, MaskSize = 256;
    private static ImageTexture _undyed, _mask, _undyedUniform;

    public override void _Ready()
    {
        SetMeta("surface", "body");     // for the sound of hits
        CollisionLayer = Combatant.FighterLayer;
        CollisionMask = 1 | Combatant.FighterLayer;
        AddChild(_collider = new CollisionShape3D { Shape = _capsule = new CapsuleShape3D { Radius = 0.35f * Size, Height = 1.8f * Size }, Position = Vector3.Up * 0.9f * Size });
        AddChild(_lying = new HitPart { Whose = this });
        _lying.AddChild(new CollisionShape3D { Shape = new CapsuleShape3D { Radius = 0.2f * Size, Height = 1.75f * Size }, RotationDegrees = new Vector3(90f, 0f, 0f) });
        if (Size != 1f) (Combatant.Size, Combatant.Height, Combatant.Radius) = (Size, 1.8f * Size, 0.35f * Size);
        AddChild(Combatant);
        AddChild(Striker);
        Striker.Fighter = Combatant;
        Striker.Aim = _ => Wounds.Any();
        Striker.Mark = (_, foe) => foe.AnyMark(Wounds.Any());
        _attackIn = AttackEvery;
        _home = _goal = GlobalPosition;

        _soldier ??= GD.Load<PackedScene>("res://demo/models/soldier.glb");
        AddChild(_model = _soldier.Instantiate<Node3D>());
        _model.Scale = Vector3.One * (1.8f / 2.79f * Size);
        DressSoldier(_model, Shirt, Pants);
        var skeleton = _skeleton = (Skeleton3D)_model.FindChildren("*", "Skeleton3D", true, false)[0];
        _anim = (AnimationPlayer)_model.FindChildren("*", "AnimationPlayer", true, false)[0];
        PoseClips.AddTo(_anim, skeleton);
        foreach (var name in new[] { "idle", "guard", "walk", "crawl", "prone_aim" }) _anim.GetAnimation(name).LoopMode = Animation.LoopModeEnum.Linear;
        _pace = PoseClips.GaitSpeed(_anim, skeleton, "walk") * _model.Scale.X;
        Outfits.Chart();
        WoundMarks.On(Combatant, skeleton);
        if (Mode is DummyMode.Leather or DummyMode.Plate or DummyMode.PlateSword)
        {
            string[] ids = Mode == DummyMode.Leather ? ["leather_suit", "open_helmet"] : ["plate_suit", "plate_helmet"];
            PlateArmor.Wear(skeleton, Combatant.Worn = System.Array.FindAll(Armor.All, a => System.Array.IndexOf(ids, a.Id) >= 0));
        }
        StatusLook.On(Combatant);
        skeleton.AddChild(_reel = new Reel());
        skeleton.AddChild(_legs = StepFeet.LegIk());
        _knife = WeaponModels.InHand(skeleton, WeaponModels.Knife());
        _hammer = Mode == DummyMode.Hammer ? WeaponModels.InHand(skeleton, WeaponModels.Hammer()) : null;
        if (Swordsman)
        {
            AddChild(Combatant.Sword = Sword = new Sword { Fighter = Combatant, Parries = false, Catches = false, Pushing = 0.6f, WindUpTime = 0.18f, SwingTime = 0.24f, Damage = 14f });
            Drill = new SwordDrill { Sword = Sword, Guards = Mode != DummyMode.SwordAttack, Attacks = Mode != DummyMode.SwordGuard };
            var hands = new HandIK();
            skeleton.AddChild(hands);
            AddChild(new SwordArms { Sword = Sword, Ik = hands, Skeleton = skeleton, Offset = () => Vector3.Down * Sunk, Owns = true });
        }
        if (Armable)
            skeleton.AddChild(new HandSway { Grip = () => Combatant.Trembles, Amount = () => !Combatant.Armed || !Combatant.IsAlive || _floored || Striker.IsBusy || Sword is { IsBusy: true } ? 0f : Mode == DummyMode.Knife ? 0.7f : Mode == DummyMode.Hammer ? 1.3f : 1f, Tired = () => 1f - Combatant.Stamina / Combatant.FullStamina });
        Arm();
        // Status floats through the de-overlap manager: one short label
        // per NPC (never stacked duplicates), signs carry the detail.
        FloatingLabels.Ensure(this);
        _mark = FloatingLabels.Register(
            () => IsInstanceValid(this) ? GlobalPosition + Vector3.Up * 2.05f * Size : Vector3.Zero,
            () => IsInstanceValid(this) ? _markText : "",
            () => FloatingLabels.Instance?.LockedBody?.Invoke() == this ? FloatPriority.LockedStatus : FloatPriority.NpcName,
            MarkColor);
        LastOn(skeleton);
        LimbClearance.Add(skeleton, this, () => Combatant.HeldPoseWeight > 0.05f, () => false, () => IsCrawling || _floored, () => IsLimp);
        Play("idle");
        _anim.Advance(GD.Randf() * 2f);

        Combatant.WentDown += () => { Striker.Cancel(); _lock = 0f; };
        Combatant.Died += () => { _down = DownTime; Striker.Cancel(); CollisionLayer = 0; if (IsCrawling) { StopCrawling(); _onFront = true; OneShot("fall_front", 3.84f, 3.85f, 0.05f, 0.3f); } else if (Combatant.HeldPoseWeight > 0.5f) LieAsHeld(); else if (Current == "yield") { _onFront = true; OneShot("fall_front", 1.7f, 3.85f, 0.7f, 0.15f); } else if (!_floored) OneShot("fall_back", 0.06f, 0.56f, 0.6f); _floored = true; };
        Combatant.Raised += () => { if (_limpMotor != null) EndLimp(false); _down = 0f; Arm(); CollisionLayer = Combatant.FighterLayer; };
        Combatant.Struck += Feel;
        Striker.Started += Swing;
    }

    // The loose limbs go after whatever else poses the body
    public override void _ExitTree() => FloatingLabels.Unregister(_mark);

    protected virtual void LastOn(Skeleton3D skeleton) => LimpLimbs.On(Combatant, skeleton);

    protected virtual void Swing(Strike strike)
    {
        if (OwnClip(strike)) return;
        OneShot(Combatant.Armed ? "slash" : "punch_cross", 0f, Combatant.Armed ? 0.95f : 0.85f, strike.WindUp + strike.Recover);
    }

    // On the floor it is always one of the low ones
    protected bool OwnClip(Strike strike)
    {
        if (!IsCrawling && strike.Clip == null) return false;
        string clip = IsCrawling && strike.Clip?.StartsWith("prone") != true ? strike.Left ? "prone_swipe_left" : "prone_swipe_right" : strike.Clip;
        if (clip == strike.Clip && strike.Lands > 0f) OneShot(clip, 0f, strike.Lands, strike.WindUp);      // the rest of it follows the blow
        else OneShot(clip, 0f, 0.99f, strike.WindUp + strike.Recover);
        return true;
    }

    // The player's model, told apart by its coat: dyed through a mask, so the seams and folds still show.
    // Without a coat's color it has its own look
    public static void Dress(Node3D model, Color? shirt)
    {
        foreach (var node in model.FindChildren("*", "MeshInstance3D", true, false))
        {
            var mesh = (MeshInstance3D)node;
            if (!mesh.Name.ToString().StartsWith("KORI") || mesh.Mesh.SurfaceGetMaterial(0)?.ResourceName != "KORICloth") continue;     // not what it holds, nor its head
            if (shirt is not { } coat) { mesh.SetSurfaceOverrideMaterial(0, null); continue; }
            if (!Cloth.TryGetValue(coat, out var paint))
            {
                if (mesh.Mesh.SurfaceGetMaterial(0) is not StandardMaterial3D was) continue;
                paint = (StandardMaterial3D)was.Duplicate();
                paint.AlbedoTexture = _undyed ??= Bleach(was.AlbedoTexture, ClothCells.Select(c => Cell(c, was.AlbedoTexture.GetWidth())).ToArray());
                paint.DetailEnabled = true;
                paint.DetailBlendMode = BaseMaterial3D.BlendModeEnum.Mul;
                paint.DetailMask = _mask ??= ClothMask();
                paint.DetailAlbedo = Dye(coat);
                Cloth[coat] = paint;
            }
            mesh.SetSurfaceOverrideMaterial(0, paint);
        }
    }

    // The soldier's clothes are pieces of their own that share one texture. Without a color for the pants they keep theirs
    public static void DressSoldier(Node3D model, Color shirt, Color? pants)
    {
        foreach (var node in model.FindChildren("*", "MeshInstance3D", true, false))
        {
            var mesh = (MeshInstance3D)node;
            string name = mesh.Name.ToString();
            Color? dye = name.StartsWith("body_Cube") || name.StartsWith("arm_") ? shirt : name.StartsWith("hips_Cube") || name.StartsWith("leg_") ? pants : null;
            if (dye is not { } color || mesh.Mesh.SurfaceGetMaterial(0) is not StandardMaterial3D was) continue;
            if (!Uniform.TryGetValue(color, out var paint))
            {
                paint = (StandardMaterial3D)was.Duplicate();
                paint.AlbedoTexture = _undyedUniform ??= Bleach(was.AlbedoTexture, new Rect2I(Vector2I.Zero, (Vector2I)was.AlbedoTexture.GetSize()));
                paint.AlbedoColor = color;
                Uniform[color] = paint;
            }
            mesh.SetSurfaceOverrideMaterial(0, paint);
        }
    }

    // A texture with the cloth to dye bleached, so that white comes out white and black black
    private static ImageTexture Bleach(Texture2D worn, params Rect2I[] cells)
    {
        const float lit = 0.76f;        // how bright the lit cloth is. The darker cloth comes up to it
        var image = worn.GetImage();
        if (image.IsCompressed()) image.Decompress();
        image.ClearMipmaps();
        image.Convert(Image.Format.Rgb8);
        byte[] data = image.GetData();
        int width = image.GetWidth();
        var bleached = Enumerable.Range(0, 256).Select(v => (byte)(255f * Mathf.Min(1f, Mathf.Pow(v / 255f / lit, 0.7f)))).ToArray();
        foreach (var cell in cells)
            for (int y = cell.Position.Y; y < cell.End.Y; y++)
                for (int x = cell.Position.X; x < cell.End.X; x++)
                {
                    int i = (y * width + x) * 3;
                    data[i] = data[i + 1] = data[i + 2] = bleached[Math.Max(data[i], Math.Max(data[i + 1], data[i + 2]))];
                }
        image = Image.CreateFromData(width, image.GetHeight(), false, Image.Format.Rgb8, data);
        image.GenerateMipmaps();
        return ImageTexture.CreateFromImage(image);
    }

    // Where a cell is on a picture that many pixels wide. Its edges are rounded, not its size, so that cells side by side still meet
    public static Rect2I Cell(Rect2I at, int wide)
    {
        static int On(int v, int wide) => (v * wide + TextureSize / 2) / TextureSize;
        var from = new Vector2I(On(at.Position.X, wide), On(at.Position.Y, wide));
        return new(from, new Vector2I(On(at.End.X, wide), On(at.End.Y, wide)) - from);
    }

    private static ImageTexture ClothMask()
    {
        var mask = Image.CreateEmpty(MaskSize, MaskSize, false, Image.Format.L8);
        foreach (var cell in ClothCells) mask.FillRect(Cell(cell, MaskSize), Colors.White);
        return ImageTexture.CreateFromImage(mask);
    }

    private static ImageTexture Dye(Color coat)
    {
        var dye = Image.CreateEmpty(1, 1, false, Image.Format.Rgb8);
        dye.Fill(coat);
        return ImageTexture.CreateFromImage(dye);
    }

    public float TakeHit(float damage, Vector3 point, Vector3 direction) => Take(damage, point, direction, true);
    public float TakeCut(float damage, Vector3 point, Vector3 direction, Vector3 along) => Take(damage, point, direction, true, along, Depths.Slash);
    public float TakePierce(float damage, Vector3 point, Vector3 direction, float depth) => Take(damage, point, direction, true, null, depth);
    public float TakeBlow(float damage, Vector3 point, Vector3 direction) => Take(damage, point, direction, false);

    protected virtual float Take(float damage, Vector3 point, Vector3 direction, bool cuts, Vector3? along = null, float depth = 0f)
    {
        float health = Combatant.Health;
        Combatant.Take(new HitInfo { Damage = damage, Direction = new Vector3(direction.X, 0f, direction.Z).Normalized(), BackstabMult = 1.5f, At = point, Cuts = cuts, Along = along, Path = direction.Normalized(), Depth = depth });
        return health - Combatant.Health;
    }

    private void Feel(HitInfo hit, HitResult result, float damage)
    {
        if (result != HitResult.Hit || !Combatant.IsAlive || Combatant.HeldBy != null) return;
        HitImpact.React(_reel, Combatant.LastHit, hit.Direction, Mathf.Clamp(0.2f + damage / 40f + hit.Knockback / 25f, 0.2f, 0.9f));
        if (_floored || Combatant.Floored > 0f || (damage < 4f && hit.Knockback < 5f)) return;
        bool behind = hit.Direction.Dot(Combatant.Facing) > 0.4f;
        OneShot(behind ? "flinch_back" : damage >= 14f ? "flinch_head" : "flinch_body", 0f, 0.99f, 0.6f, 0.05f);
    }

    // A knife or a sword of their own, unlike any other
    private void Arm()
    {
        _unarmed = 0f;
        Combatant.Dropped = null;
        Combatant.Arms = !Armable ? Weapon.None : Swordsman ? Weapon.Sword : Mode == DummyMode.Hammer ? Weapon.Hammer : Weapon.Knife;
        Combatant.Armed = Armable;
        Combatant.Holding = Combatant.Armed ? WeaponItem.New(Combatant.Arms) : null;
        if (Sword != null) Sword.Item = Combatant.Holding;
    }

    public override void _PhysicsProcess(double delta)
    {
        float dt = (float)delta;
        Rise(dt);
        if (TickLimp(dt)) return;
        KeepLow(dt);
        LieDown();
        bool able = Combatant.IsAlive && Combatant.Stunned <= 0f && Combatant.HeldBy == null && !_floored && Combatant.Yielded <= 0f;
        if (Mode == DummyMode.Guard) Combatant.Guarding = able && !IsCrawling;
        if (Sword == null) Cover(able && !IsCrawling);
        if (Fights && Mode is DummyMode.Attack or DummyMode.Knife or DummyMode.Hammer && able && !IsCrawling && Combatant.Fooled <= 0f) Attack(dt);
        if (Sword != null) Fence(dt, able && !IsCrawling);
        var lost = Armable && !Combatant.Armed && Combatant.IsAlive ? LooseWeapon.Nearest(Combatant, FetchRange) : null;
        if (Armable && !Combatant.Armed && Combatant.IsAlive && lost == null && !(Combatant.HasSmall && Combatant.Parts.Gone(Small.RightHand)) && (_unarmed += dt) > RearmTime) Arm();
        Vector3 walk = lost != null && able && !IsCrawling && !Striker.IsBusy ? Fetch(lost, dt) : _strayed && able && !IsCrawling && Combatant.Armed ? Return(dt) : able && IsCrawling ? CrawlAbout(dt) : able && Combatant.Lured > 0f ? Go(Combatant.LuredTo, dt) : Mode == DummyMode.Roam && able ? Roam(dt) : Vector3.Zero;
        Combatant.Tick(dt);
        Combatant.Height = (IsCrawling ? 0.5f : 1.8f) * Size;
        Striker.Tick(dt);
        Sword?.Tick(dt);

        if (Combatant.Carried) { Velocity = Vector3.Zero; return; }
        Vector3 push = Combatant.Push;
        Velocity = new Vector3(push.X + walk.X, IsOnFloor() ? 0f : Velocity.Y - _gravity * dt, push.Z + walk.Z);
        MoveAndSlide();
        Tread(walk.Length() * dt);
        if (GlobalPosition.Y < -20f) { GlobalPosition = _home; Velocity = Vector3.Zero; } // thrown off the map
    }

    // Back on its feet some time after it was beaten
    protected void Rise(float dt)
    {
        if (_down <= 0f || !GetsUp || (_down -= dt) > 0f) return;
        Combatant.Raise();
    }
    protected virtual bool GetsUp => !StaysDown;
    public bool StaysDown { get; init; }       // beaten, it is

    // Where a move of its own puts the body
    protected virtual Transform3D Moved(Transform3D body) => body;

    // A footstep every so many metres
    protected void Tread(float metres)
    {
        if (IsOnFloor() && !_floored && !IsCrawling && (_walked += metres) > StepLength)
        {
            _walked = 0f;
            string on = "";
            for (int i = 0; i < GetSlideCollisionCount(); i++) if (GetSlideCollision(i) is { } touched && touched.GetNormal().Y > 0.7f) on = HitSounds.SurfaceOf(touched.GetCollider());     // the floor, not what it brushes past
            Stepped?.Invoke(on == "" ? "stone" : on);
        }
    }

    // From one spot near home to another, with a pause at each
    private Vector3 Roam(float dt)
    {
        Vector3 to = (_goal - GlobalPosition) with { Y = 0f };
        if (to.Length() < 0.3f || _blocked > 0.5f)
        {
            if ((_rest -= dt) > 0f) return Vector3.Zero;
            _rest = (float)GD.RandRange(0.4, 1.4);
            _goal = _home + Vector3.Forward.Rotated(Vector3.Up, GD.Randf() * Mathf.Tau) * RoamRadius * (float)GD.RandRange(0.4, 1.0);
            // Pressed between a crate and the floor no way is free: a little step up
            if (_blocked > 0.5f) GlobalPosition += Vector3.Up * 0.02f;
            _blocked = 0f;
            return Vector3.Zero;
        }
        // By how little it gets on, not by touching a wall: it would touch that still when it sets off again, and never leave
        _blocked = ((GlobalPosition - _wasAt) with { Y = 0f }).Length() < 0.3f * RoamSpeed * Combatant.Pace * dt ? _blocked + dt : 0f;
        _wasAt = GlobalPosition;
        return Go(_goal, dt);
    }
    private float _blocked;
    private Vector3 _wasAt;

    // Its weapon was knocked away: walks over and picks up the nearest of its sort, then goes back to its place
    private const float FetchRange = 8f, ArmsReach = 0.8f;
    private bool _strayed;

    private Vector3 Fetch(LooseWeapon weapon, float dt)
    {
        _strayed = true;
        if (((weapon.GlobalPosition - GlobalPosition) with { Y = 0f }).Length() > ArmsReach) return Go(weapon.GlobalPosition, dt);
        weapon.ArmWith(Combatant);
        _unarmed = 0f;
        return Vector3.Zero;
    }

    private Vector3 Return(float dt)
    {
        Vector3 way = Go(_home, dt);
        if (way == Vector3.Zero) _strayed = false;
        return way;
    }

    private Vector3 Go(Vector3 goal, float dt)
    {
        Vector3 way = (goal - GlobalPosition) with { Y = 0f };
        if (way.Length() < 0.3f) return Vector3.Zero;
        Rotation = new Vector3(0f, Mathf.RotateToward(Rotation.Y, Mathf.Atan2(-way.X, -way.Z), 4f * dt), 0f);
        return Combatant.Facing * (IsCrawling ? CrawlSpeed : RoamSpeed * Combatant.Pace);
    }

    // Whoever is near, once turned a little more toward them
    private Combatant Watch(float dt)
    {
        Combatant foe = null;
        foreach (var node in GetTree().GetNodesInGroup(Combatant.Group))
            if (node is Combatant c && c.Team != Combatant.Team && c.IsAlive && c.GlobalPosition.DistanceTo(GlobalPosition) < (c.Hidden ? 1.5f : 6f)) foe = c;
        if (foe == null) return null;
        Vector3 to = foe.GlobalPosition - GlobalPosition;
        if (Sword is not { Committed: true }) Rotation = new Vector3(0f, Mathf.RotateToward(Rotation.Y, Mathf.Atan2(-to.X, -to.Z), 2f * dt), 0f);
        return foe;
    }

    // Bare-handed until the sword is back
    private void Fence(float dt, bool able)
    {
        Sword.Drawn = Combatant.Armed && Combatant.IsAlive && !IsCrawling && !Combatant.Limp(BodyZone.RightArm);
        Sword.Able = able || Sword.Other != null;
        if (able && Combatant.Fooled <= 0f && Watch(dt) is var foe) Drill.Tick(dt, foe);
    }

    private void Attack(float dt)
    {
        if (Striker.IsBusy || Watch(dt) == null) return;
        if ((_attackIn -= dt) > 0f) return;
        _attackIn = AttackEvery;
        Striker.Begin(Combatant.Armed && Mode == DummyMode.Hammer ? new Strike(1.6f, 1.6f, 24f, 0.7f, 0.65f) { Poise = 24f, Knockback = 5f } : Combatant.Armed ? new Strike(1.55f, 1.6f, 16f, 0.5f, 0.45f) { Blade = true, Poise = 10f } : new Strike(1.45f, 1.6f, 10f, 0.5f, 0.3f) { Poise = 10f });
    }

    // From however they were being held to the clip of lying on the back, without the body moving: the clip lies down by
    // itself, so the model is turned the other way by as much, and comes upright as the hold's pose fades.
    private void LieAsHeld()
    {
        int hips = Bone("Hips"), neck = Bone("Neck");
        Vector3 At(int bone) => _skeleton.GetBoneGlobalPose(bone).Origin * _skeleton.GlobalBasis.Scale.X;
        Basis turned = Combatant.HeldPose.Basis.Orthonormalized();
        Vector3 middle = Combatant.HeldPose.Origin + turned * At(hips), spine = At(neck) - At(hips);
        _onFront = Combatant.FaceDown;
        if (_onFront) OneShot("fall_front", 3.84f, 3.85f, 0.05f, 0f); else OneShot("fall_back", 0.55f, 0.56f, 0.05f, 0f);
        _anim.Advance(0);
        turned *= new Basis(new Quaternion((At(neck) - At(hips)).Normalized(), spine.Normalized()));
        Combatant.HeldPose = new Transform3D(turned, middle - turned * At(hips));
    }

    private int Bone(string ending) { for (int i = 0; i < _skeleton.GetBoneCount(); i++) if (_skeleton.GetBoneName(i).EndsWith(ending)) return i; return 0; }

    protected void Play(string clip, float rate = 1f, float blend = 0.2f)
    {
        if (Current != clip) _anim.SpeedScale = 1f;
        if (Current != clip || !_anim.IsPlaying()) _anim.Play(clip, blend);
        _anim.SpeedScale = rate;
        Current = clip;
    }

    // Plays part of a clip, backward too, in this many seconds
    protected void OneShot(string clip, float from, float to, float seconds, float blend = 0.1f)
    {
        _anim.SpeedScale = 1f;
        _anim.Play(clip, blend);
        _anim.Seek(from, true);
        _anim.SpeedScale = (to - from) / seconds;
        (Current, _lock) = (clip, seconds);
    }

    // Where the body was on the last two physics ticks, so the model can be drawn in between on a faster screen, as the player's is
    private Transform3D _before, _latest;
    private ulong _tick = ulong.MaxValue;

    private Transform3D Between()
    {
        ulong tick = Engine.GetPhysicsFrames();
        if (tick != _tick) (_before, _latest, _tick) = (_tick == ulong.MaxValue ? GlobalTransform : _latest, GlobalTransform, tick);
        float left = 1f - Mathf.Clamp((float)Engine.GetPhysicsInterpolationFraction(), 0f, 1f);
        if (_before.Origin.DistanceTo(_latest.Origin) > 0.8f) return _latest;       // put somewhere else, not moved
        return new Transform3D(new Basis(_latest.Basis.GetRotationQuaternion().Slerp(_before.Basis.GetRotationQuaternion(), left)), _latest.Origin.Lerp(_before.Origin, left));
    }

    public override void _Process(double delta)
    {
        float dt = (float)delta;
        _lock -= dt;
        bool flying = Combatant.Carried && Combatant.HeldBy == null;
        if (Combatant is { HeldBy: not null, HeldClip: not "", IsAlive: true })
        {
            (_floored, _lock) = (false, 0f);
            Play(Combatant.HeldClip, Combatant.HeldPace > 0f ? Combatant.HeldPace : 0.7f + Combatant.HeldPoseWeight * 0.5f, 0.12f);
            _lock = 0.02f;
        }
        if ((Combatant.Floored > 0f || flying) && !_floored && !IsCrawling && Combatant.HeldBy == null)
        {
            (_floored, _onFront) = (true, Combatant.FaceDown);
            if (Combatant.HeldPoseWeight > 0.5f) LieAsHeld();
            else if (_onFront) OneShot("fall_front", 1.7f, 3.85f, 0.6f);
            else OneShot("fall_back", flying ? 0.25f : 0.4f, 0.56f, flying ? 0.35f : 0.15f);
        }
        if (_floored && Combatant.FaceDown && !_onFront && Combatant.HeldPoseWeight <= 0.5f) { _onFront = true; OneShot("fall_front", 1.7f, 3.85f, 0.6f, 0.15f); }
        if (_floored && !flying && Combatant.IsAlive && Combatant.Floored <= 0f && Combatant.HeldBy == null && !Combatant.Crawling) GetUpFrom(_onFront);

        Vector3 flat = Velocity with { Y = 0f };
        if (_floored) { if (_lock <= 0f) _anim.SpeedScale = 0f; }
        else if (_lock <= 0f)
        {
            float walking = (flat - Combatant.Push).Dot(Combatant.Facing);
            if (Combatant.Yielded > 0f && Combatant.IsAlive) Play("yield");
            else if (IsCrawling) CrawlClip(flat.Length() < 0.05f ? 0f : (flat - Combatant.Push).Length());
            else if (Gait(flat - Combatant.Push)) { }
            else if ((Mode == DummyMode.Roam || Combatant.Lured > 0f) && walking > 0.2f && _pace > 0f) Play("walk", walking / _pace);
            else if (Combatant.Guarding || ((Mode == DummyMode.Attack || Armable) && Combatant.IsAlive)) Play("guard");
            else Play("idle");
        }
        _knife.Visible = Combatant.Armed && Combatant.Sword is not { Drawn: true } && Sword == null && _hammer == null;
        if (_hammer != null) _hammer.Visible = Combatant.Armed;

        // The model faces +Z. Someone who has hold of the body says where it goes
        var at = Between();
        var own = new Transform3D(at.Basis * new Basis(Vector3.Up, Mathf.Pi), at.Origin + Vector3.Down * Sunk);
        float held = Combatant.HeldPoseWeight;
        _legs.Floor = held > 0f || IsCrawling || !IsOnFloor() ? 0f : 0.07f;
        _legs.Left.Shift = _legs.Right.Shift = held > 0f ? Vector3.Zero : Vector3.Up * Sunk;
        own = Moved(Combatant.Leaning(own));
        if (_bend == null && Combatant.Doubled is > 0.01f and var bent) own *= new Transform3D(new Basis(Vector3.Right, bent * 0.35f), Vector3.Zero);     // the model faces +Z
        if (_over > 0f) own *= new Transform3D(Basis.Identity, Vector3.Up * (0.15f + 0.1f * Mathf.Sin(Mathf.Pi * _over))) * new Transform3D(new Basis(Vector3.Back, Mathf.Pi * Mathf.SmoothStep(0f, 1f, _over)), Vector3.Zero).TranslatedLocal(Vector3.Down * 0.15f);
        own.Origin += _slip;
        if (held > 0f) own = own.InterpolateWith(Combatant.HeldPose.Orthonormalized(), Mathf.SmoothStep(0f, 1f, held));
        _model.GlobalTransform = new Transform3D(own.Basis.Orthonormalized().Scaled(Vector3.One * (1.8f / 2.79f * Size)), own.Origin + Combatant.Shiver);

        _markText = Combatant.Downed ? "" : Thought + (Combatant.Ailment != "" ? Combatant.Ailment.ToLower() : !Combatant.IsAlive ? "" : Combatant.Asleep > 0f ? "asleep" : Combatant.Frozen > 0f ? "frozen" : Combatant.Shocked > 0f ? "shocked" : Combatant.Staggered > 0f ? "staggered" : Combatant.Fooled > 0f ? "fooled" : Combatant.Stamina <= 0f ? "winded" : Combatant.Rooted > 0f ? "rooted" : Combatant.Burning > 0f ? "burning" : Combatant.Stunned > 0.3f ? "stunned" : Combatant.Slowed > 0f ? "slowed" : Striker is { IsBusy: true, HasLanded: false } ? "!" : Wounds.Enabled ? Combatant.Summary() : "");
    }

    // Covers up against a feint, and forgets what it was about to do
    protected void Cover(bool able)
    {
        if (Combatant.Fooled > 0f && able) { Striker.Cancel(); Combatant.Guarding = _covering = true; }
        else if (_covering) _covering = Combatant.Guarding = Mode == DummyMode.Guard && able;
    }

    // For those who move about in ways of their own: true when it has chosen a clip
    protected virtual bool Gait(Vector3 velocity) => false;
    protected virtual string Thought => "";
    protected virtual Color MarkColor => new(1f, 0.45f, 0.3f);
}
