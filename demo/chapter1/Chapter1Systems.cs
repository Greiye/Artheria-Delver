using System;
using System.Collections.Generic;
using Godot;
using ParkourClasses;

// Chapter 1 systems batch (Michael approved 2026-12-26: items 1,2,3,4,5,8,9,10,11,12).
// Torch light master tricks: ONE pooled OmniLight follows the player (no shadows on any
// dynamic light), braziers share a capped pool of 4 lights assigned to the nearest,
// glow is emissive sprites/labels (no light), lights distance-culled by pool assignment,
// flicker is energy noise on the single torch light. Before: 3 chapter lights always on
// (artifact/floor2/gold) + VN stage lights. After: torch 1 + brazier pool <=4 + artifact/gold
// tells, all shadowless; only nearest braziers ever lit.
public partial class Chapter1
{
    public float NoiseNow { get; private set; }
    public float TorchBurn { get; private set; } = 1f;
    public int LightPoolActive { get; private set; }
    public List<string> Relics { get; } = [];
    public HashSet<string> Visited { get; } = [];

    private OmniLight3D _torch, _coreLight, _flareLight;
    private readonly List<OmniLight3D> _brazierPool = [];
    private readonly Vector3[] _braziers = [new(-7, -10.4f, 12), new(7, -10.4f, 44), new(-6, -10.4f, 58), new(6, -10.4f, 70), new(0, 1.2f, -14)];
    private Node3D _sentinelNode, _sporeNode, _batNode;
    private float _sentinelCd, _sporeCd, _batCd, _slamAt = -1f, _puffAt = -1f, _swoopAt = -1f, _flareAt = -1f;
    private Vector3 _batHome = new(0, -9.5f, 38), _swoopFrom, _puffPos;
    private MeshInstance3D _slamRing, _puffBall, _flareBall;
    private Label _noiseLabel, _mapLabel;
    private readonly List<(Vector3 At, string Id)> _pickups = [];
    private readonly List<Node3D> _pickupNodes = [];
    private int _pitons;
    private bool _systemsReady;

    private void SystemsReady()
    {
        // Off means not made: no torch lights, no monster models, no loot, no labels.
        if (SystemRegistry.IsOn("torch")) { SystemRegistry.Run("torch", MakeLights); MakeEmbers(); }
        if (SystemRegistry.IsOn("monsters")) SystemRegistry.Run("monsters", MakeMonsters);
        if (SystemRegistry.IsOn("loot")) SystemRegistry.Run("loot", MakeLoot);
        // Traversal set dressing: bounce mushrooms Floor 1, anchors, checkpoint totem.
        foreach (var at in new[] { new Vector3(-3, 0.25f, -20), new Vector3(3, 0.25f, -13) })
        {
            AddChild(new MeshInstance3D { Position = at, Mesh = new SphereMesh { Radius = 0.9f, Height = 0.7f, Material = new StandardMaterial3D { AlbedoColor = new(0.10f, 0.42f, 0.38f), Roughness = 0.45f, EmissionEnabled = true, Emission = new(0.05f, 0.55f, 0.48f), EmissionEnergyMultiplier = 0.5f } } });
            Label("bounce", at + new Vector3(0, 0.9f, 0), new Color(0.6f, 1f, 0.9f));
        }
        Label("rope anchor (E)", new(-6.5f, -8.6f, 40), new Color(1f, 0.9f, 0.6f));
        Label("grapple point (E)", new(-2.5f, -10f, 40), new Color(1f, 0.9f, 0.6f));
        Label("checkpoint totem", new(3, -10.6f, 9), new Color(0.8f, 1f, 0.8f));
        Prop("ruin-pedestal.glb", new(3, -12, 9));
        if (SystemRegistry.IsOn("noise-map"))
        {
            _noiseLabel = new Label { Name = "NoiseDebug" };
            _noiseLabel.SetAnchorsPreset(Control.LayoutPreset.BottomLeft);
            _noiseLabel.AddThemeFontSizeOverride("font_size", 16);
            _ui.AddChild(_noiseLabel);
            _mapLabel = new Label { Name = "SketchMap", HorizontalAlignment = HorizontalAlignment.Right };
            _mapLabel.SetAnchorsPreset(Control.LayoutPreset.TopRight);
            _mapLabel.AddThemeFontSizeOverride("font_size", 16);
            _ui.AddChild(_mapLabel);
        }
        _systemsReady = true;
    }

    private void MakeLights()
    {
        _torch = new OmniLight3D { Name = "TorchLight", LightColor = new(1f, 0.62f, 0.30f), ShadowEnabled = false, OmniRange = 9f, LightEnergy = 0f };
        AddChild(_torch);
        for (int i = 0; i < 4; i++)
        {
            var l = new OmniLight3D { LightColor = new(1f, 0.55f, 0.25f), ShadowEnabled = false, OmniRange = 10f, LightEnergy = 0f };
            AddChild(l); _brazierPool.Add(l);
        }
        _coreLight = new OmniLight3D { Position = new(0, -8.8f, 64.6f), LightColor = new(0.2f, 0.95f, 0.9f), ShadowEnabled = false, OmniRange = 7f };
        AddChild(_coreLight);
        _flareLight = new OmniLight3D { LightColor = new(1f, 0.3f, 0.2f), ShadowEnabled = false, OmniRange = 12f, LightEnergy = 0f };
        AddChild(_flareLight);
    }

    private void MakeMonsters()
    {
        _sentinelNode = Prop("monster-sentinel.glb", new(-5, -12, 34));
        _sporeNode = Prop("monster-mushnub.glb", new(4, -12, 28));
        _batNode = Prop("monster-bat.glb", _batHome);
        _slamRing = new MeshInstance3D { Visible = false, Mesh = new CylinderMesh { TopRadius = 3.2f, BottomRadius = 3.2f, Height = 0.08f, Material = Paint(new Color(0.9f, 0.25f, 0.15f, 0.7f)) } };
        AddChild(_slamRing);
        _puffBall = Ball(new Color(0.4f, 0.95f, 0.8f), 0.45f);
        _flareBall = Ball(new Color(1f, 0.35f, 0.2f), 0.18f);
        _flareBall.MaterialOverride = Beacon(new Color(1f, 0.35f, 0.2f));      // marks the way back, so the dark must not hide it
    }

    private void MakeLoot()
    {
        // Loot: relics passive, consumable, lore tablets (environmental text).
        AddPickup(new(-5, 0.6f, -18), "relic-cap", "Relic: deep-lung charm (+stamina cap)");
        AddPickup(new(5, -11.4f, 36), "relic-slow", "Relic: still-water bead (slow-time lasts longer)");
        AddPickup(new(-5, -11.4f, 52.5f), "consumable", "Sporecap tonic (stamina restored)");
        AddPickup(new(3, 0.6f, -9), "lore1", "Tablet: 'We fed the guardian our names. It kept the battery.'");
        AddPickup(new(-4, -11.4f, 30), "lore2", "Tablet: 'Dust falls where the wall is lying.'");
    }

    private MeshInstance3D Ball(Color c, float r)
    {
        var m = new MeshInstance3D { Visible = false, Mesh = new SphereMesh { Radius = r, Height = r * 2, Material = Paint(c) } };
        AddChild(m); return m;
    }

    private void AddPickup(Vector3 at, string id, string text)
    {
        _pickups.Add((at, id));
        var node = Prop(id.StartsWith("lore") ? "ruin-pedestal.glb" : "floor2-gold-small.glb", at - new Vector3(0, 0.6f, 0), 0f, 0.7f);
        Label(text.Split(':')[0], at + new Vector3(0, 0.8f, 0), new Color(1f, 0.95f, 0.7f));
        _pickupNodes.Add(node);
    }

    private void SystemsTick(float dt)
    {
        if (!_systemsReady) return;
        float speed = new Vector2(Player.Velocity.X, Player.Velocity.Z).Length();
        NoiseNow = MonsterBehavior.NoiseRadius(speed, Player.IsSprinting, Player.Motor.IsCrouching) * Chapter1Rules.NoiseScale;
        if (_noiseLabel != null) _noiseLabel.Text = Now is Phase.Floor1 or Phase.Floor2 or Phase.Golem ? $"noise {NoiseNow:0}m  torch {TorchBurn * 100:0}%" : "";
        if (_torch != null) TorchTick(dt);
        SightTick(dt);
        if (_sentinelNode != null) MonsterTick(dt);
        PickupTick();
        if (_mapLabel != null) MapTick();
        if (_flareAt > 0f && _flareLight != null) { _flareAt -= dt; _flareLight.LightEnergy = Mathf.Max(0f, _flareAt); _flareBall.Visible = _flareAt > 0f; }
        if (_coreLight != null) _coreLight.LightEnergy = Now == Phase.Golem ? 1.2f + 0.8f * Mathf.Sin(Time * 4f) : 0.4f;
        // Bounce mushrooms.
        if (Now == Phase.Floor1 && Player.Velocity.Y <= 0.5f)
            foreach (var at in new[] { new Vector3(-3, 0.5f, -20), new Vector3(3, 0.5f, -13) })
                if (At.DistanceTo(at) < 1.3f) { var v = Player.Velocity; v.Y = 11f; Player.Velocity = v; if (!Verbs.Contains("bounce")) Verbs.Add("bounce"); }
    }

    private void TorchTick(float dt)
    {
        bool lit = Loan.Length > 0 && Now is Phase.Floor1 or Phase.Floor2 or Phase.Golem or Phase.Gold or Phase.Floor3;
        if (lit && TorchBurn > 0f) TorchBurn = Mathf.Max(0f, TorchBurn - dt / Chapter1Rules.TorchBurnSeconds);
        foreach (var b in _braziers)
            if (At.DistanceTo(b) < 2.4f && TorchBurn < 1f) { TorchBurn = 1f; Say("Torch relit", "Brazier flame catches."); }
        _torch.Position = At + new Vector3(0.5f, 2.6f, 0);      // held high: at head height it burned the face white
        float flicker = 0.9f + 0.1f * Mathf.Sin(Time * 23f) * Mathf.Sin(Time * 7.3f);
        _torch.LightEnergy = lit ? 1.7f * TorchBurn * flicker : 0f;
        _torch.OmniRange = Chapter1Rules.TorchRadius(TorchBurn);
        // Brazier pool: nearest 4 only, rest culled (energy 0).
        var sorted = new List<Vector3>(_braziers);
        sorted.Sort((a, b) => At.DistanceSquaredTo(a).CompareTo(At.DistanceSquaredTo(b)));
        LightPoolActive = 0;
        for (int i = 0; i < _brazierPool.Count; i++)
        {
            bool on = i < sorted.Count && At.DistanceTo(sorted[i]) < 26f;
            _brazierPool[i].Position = on ? sorted[i] : Vector3.Zero;
            _brazierPool[i].LightEnergy = on ? 1.1f * flicker : 0f;
            if (on) LightPoolActive++;
        }
    }

    private void MonsterTick(float dt)
    {
        if (Now is not (Phase.Floor2 or Phase.Golem)) return;
        _sentinelCd -= dt; _sporeCd -= dt; _batCd -= dt;
        // Sentinel: slow chase + telegraphed slam.
        float dS = At.DistanceTo(_sentinelNode.Position);
        var actS = MonsterBehavior.Decide(MonsterKind.Sentinel, dS, NoiseNow, _sentinelCd);
        if (actS == MonsterAction.Chase) MoveToward(_sentinelNode, At with { Z = Mathf.Clamp(At.Z, SecondArea + 1f, LeapFrom - 1f) }, MonsterBehavior.Speed(MonsterKind.Sentinel) * dt, -12f);
        if (actS == MonsterAction.TelegraphSlam && _slamAt < 0f)
        {
            _slamAt = 0.9f; _sentinelCd = MonsterBehavior.Cooldown(MonsterKind.Sentinel);
            _slamRing.Position = new Vector3(_sentinelNode.Position.X, -11.9f, _sentinelNode.Position.Z);
            _slamRing.Visible = true; Say("Sentinel slam", "Red ring = move.");
        }
        if (_slamAt > 0f && (_slamAt -= dt) <= 0f)
        {
            _slamRing.Visible = false;
            if (At.DistanceTo(_slamRing.Position) < 3.2f) Hurt(Chapter1Rules.TrapPower(26f) * Chapter1Rules.MonsterDamageScale, "Slammed");
        }
        // Sporecap: ranged puff.
        float dP = At.DistanceTo(_sporeNode.Position);
        if (MonsterBehavior.Decide(MonsterKind.Sporecap, dP, NoiseNow, _sporeCd) == MonsterAction.SporePuff)
        {
            _sporeCd = MonsterBehavior.Cooldown(MonsterKind.Sporecap);
            _puffAt = 0f; _puffPos = _sporeNode.Position + new Vector3(0, 1f, 0);
            _puffBall.Visible = true;
        }
        if (_puffAt >= 0f)
        {
            _puffAt += dt;
            _puffPos = _puffPos.Lerp(At + new Vector3(0, 1f, 0), dt * 2.2f);
            _puffBall.Position = _puffPos;
            if (_puffPos.DistanceTo(At + new Vector3(0, 1f, 0)) < 0.9f) { _puffAt = -1f; _puffBall.Visible = false; Hurt(Chapter1Rules.TrapPower(18f) * Chapter1Rules.MonsterDamageScale, "Spore puff"); }
            else if (_puffAt > 3f) { _puffAt = -1f; _puffBall.Visible = false; }
        }
        // Screecher: noise-hunt swoop.
        float dB = At.DistanceTo(_batNode.Position);
        if (MonsterBehavior.Decide(MonsterKind.Screecher, dB, NoiseNow, _batCd) == MonsterAction.Swoop && _swoopAt < 0f)
        {
            _swoopAt = 0f; _swoopFrom = _batNode.Position; _batCd = MonsterBehavior.Cooldown(MonsterKind.Screecher);
            Say("Screecher!", "It heard you. Crouch-walk is silent.");
        }
        if (_swoopAt >= 0f)
        {
            _swoopAt += dt * 1.6f;
            float t = Mathf.Min(_swoopAt, 1f);
            _batNode.Position = _swoopFrom.Lerp(At + new Vector3(0, 1.2f, 0), Mathf.Sin(t * Mathf.Pi * 0.5f))
                + new Vector3(0, Mathf.Sin(t * Mathf.Pi) * -1.2f, 0);
            if (t >= 1f)
            {
                if (At.DistanceTo(_batNode.Position) < 2f) Hurt(Chapter1Rules.TrapPower(16f) * Chapter1Rules.MonsterDamageScale, "Swooped");
                _swoopAt = -1f; _batNode.Position = _batHome;
            }
        }
        else _batNode.Position = _batHome + new Vector3(Mathf.Sin(Time * 1.3f) * 2f, Mathf.Sin(Time * 2.1f) * 0.4f, 0);
    }

    private void MoveToward(Node3D node, Vector3 target, float step, float floorY)
    {
        var to = new Vector3(target.X - node.Position.X, 0, target.Z - node.Position.Z);
        if (to.Length() > 0.1f) node.Position += to.Normalized() * step;
        node.Position = new Vector3(node.Position.X, floorY, node.Position.Z);
        node.LookAt(GlobalPosition + target, Vector3.Up);
    }

    private void Hurt(float power, string what)
    {
        var (stam, hp) = Chapter1Rules.TrapHit(Self.Stamina, power);
        Self.Stamina -= stam;
        if (hp > 0f) Self.Take(new HitInfo { Damage = hp, Unblockable = true });
        Say(what, "Stamina first, blood second.");
    }

    private void PickupTick()
    {
        for (int i = _pickups.Count - 1; i >= 0; i--)
        {
            if (At.DistanceTo(_pickups[i].At) > 1.8f) continue;
            string id = _pickups[i].Id;
            _pickupNodes[i].QueueFree(); _pickups.RemoveAt(i); _pickupNodes.RemoveAt(i);
            switch (id)
            {
                case "relic-cap": Relics.Add(id); Self.StaminaCap = Mathf.Min(1f, Self.StaminaCap + Chapter1Rules.RelicStaminaBonus); Say("Relic", "Deep-lung charm: stamina cap up."); break;
                case "relic-slow": Relics.Add(id); Chapter1Rules.SlowTimeAssist += 0.5f; Say("Relic", "Still-water bead: slow-time drains slower."); break;
                case "consumable": Self.Stamina = 100f * Self.StaminaCap; Say("Tonic", "Stamina restored."); break;
                case "lore1": Say("Tablet", "'We fed the guardian our names. It kept the battery.'"); break;
                case "lore2": Say("Tablet", "'Dust falls where the wall is lying.'"); break;
            }
            if (!Verbs.Contains("loot")) Verbs.Add("loot");
        }
    }

    private void MapTick()
    {
        string room = Now switch
        {
            Phase.Floor1 => At.Z < -16 ? "Cave mouth" : "Ruin court",
            Phase.Floor2 => At.Z < SecondArea ? "Broken causeway" : At.Z < LeapFrom ? "Scythe gallery" : "The leap",
            Phase.Golem => "Guardian arena", Phase.Gold => "Gold room",
            Phase.Floor3 => "Collapse ascent", _ => "",
        };
        if (room != "") Visited.Add(room);
        float fade = Now == Phase.Floor1 ? 1f : Now == Phase.Floor3 ? 0.55f : 0.75f;   // sketch fades with depth
        _mapLabel.Modulate = new Color(1, 1, 1, fade);
        _mapLabel.Text = Visited.Count == 0 ? "" : "map: " + string.Join(" · ", Visited);
    }

    // Traversal keys: E rope/grapple anchors, F piton, G flare (PEAK-inspired mechanics).
    private bool SystemsInput(InputEventKey key)
    {
        if (key.Keycode == Key.F && _pitons < 3 && Now is Phase.Floor2 or Phase.Golem)
        {
            _pitons++;
            Box(At + new Vector3(0, -0.4f, 0), new(0.5f, 0.3f, 0.5f), new Color(0.8f, 0.7f, 0.3f), "Piton" + _pitons);
            Say("Piton placed", $"{_pitons}/3 anchors. Stand on it, rest.");
            return true;
        }
        if (key.Keycode == Key.G && Now is Phase.Floor2 or Phase.Golem or Phase.Floor3)
        {
            if (_flareBall == null || _flareLight == null) { Say("No flare", "Torch and monster systems are off."); return true; }
            _flareAt = 6f;
            _flareBall.Position = At + new Vector3(0, 0.4f, -4f);
            _flareLight.Position = _flareBall.Position;
            _flareBall.Visible = true;
            Say("Flare", "Red light marks the way back.");
            return true;
        }
        if (key.Keycode != Key.E) return false;
        if (At.DistanceTo(new Vector3(-6.5f, -11f, 40)) < 3f)
        {
            if (!Array.Exists(Loan, i => i == "rope")) { Say("No rope", "The loan tier gates this shortcut."); return true; }
            Player.GoTo(GlobalPosition + new Vector3(-6.5f, -7.6f, 40), Mathf.Pi, Player.Motor.Row.Rating);
            if (!Verbs.Contains("rope")) Verbs.Add("rope");
            Say("Rope climb", "Anchor holds. Shortcut up.");
            return true;
        }
        if (At.DistanceTo(new Vector3(-2.5f, -11f, 40)) < 2.5f)
        {
            if (!Array.Exists(Loan, i => i == "grapple")) { Say("No grapple", "Great tier only. The long way is open."); return true; }
            var v = Player.Velocity; v = new Vector3(0, 6.5f, 10.5f); Player.Velocity = v;
            if (!Verbs.Contains("grapple")) Verbs.Add("grapple");
            Say("Grapple swing", "Over the drop.");
            return true;
        }
        return false;
    }

    // Golem death crumble + shake (procedural anims).
    private void GolemCrumble()
    {
        for (int i = 0; i < 8; i++)
        {
            var chunk = new MeshInstance3D
            {
                Position = new Vector3((i % 4 - 1.5f) * 1.1f, -9.5f + (i / 4) * 1.4f, 63f + (i % 3)),
                Mesh = new BoxMesh { Size = Vector3.One * (0.5f + i * 0.07f), Material = Paint(new Color(0.42f, 0.44f, 0.40f)) },
            };
            AddChild(chunk);
            var tween = CreateTween();
            tween.TweenProperty(chunk, "position:y", -11.7f, 0.7f + i * 0.08f).SetTrans(Tween.TransitionType.Bounce);
            tween.Parallel().TweenProperty(chunk, "rotation:x", 1.8f, 0.9f);
        }
        Say("Guardian crumbles", "Stone rain. The fake wall sighs open.");
    }

    // Tavern hub post-escape: VN staging, 3 upgrade cards, then recap.
    private void ShowHub()
    {
        var root = VnRoot("Hub");
        VnDialogue(root, "He counts the gold twice. \"You knew it was a battery.\" A smile. \"Spend, delver.\"\n" +
            $"[b]Gold {Gold}[/b] — buyout 200, tavern upgrade 300, or keep it all.");
        var cards = new[]
        {
            ("buyout", "Buy the loan gear", "torch"),
            ("upgrade", "Tavern upgrade", "rope"),
            ("keep", "Keep the gold", "grapple"),
        };
        Button first = null;
        for (int i = 0; i < cards.Length; i++)
        {
            var (id, label, item) = cards[i];
            int price = Chapter1Rules.HubPrice(id);
            var card = VnCard((Chapter1Rules.Tier)i, price > 0 ? $"{label} — {price}g" : label, [item], 0.075f + i * 0.205f, neutral: true);
            card.Name = "HubCard" + id;
            card.Disabled = Gold < price;
            card.Pressed += () =>
            {
                Gold -= price;
                if (id == "buyout") Verbs.Add("own-gear");
                if (id == "upgrade") Verbs.Add("tavern-upgrade");
                CloseVn(root);
                ShowRecap();
            };
            root.AddChild(card);
            first ??= card;
        }
        Input.MouseMode = Input.MouseModeEnum.Visible;
        first?.GrabFocus();
    }
}
