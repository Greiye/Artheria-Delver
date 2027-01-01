using System;
using System.Collections.Generic;
using System.Linq;
using Godot;
using SteamPower;
using SteamWagon;

namespace SteamGarage;

// How every part of one wagon is, and what that does to it. Put it under the Wagon.
public partial class WagonCondition : Node
{
    public const float RepairLoss = 0.08f, RepairShare = 0.4f;      // each mend tops out that much lower; the share of the price it costs
    private const float Hour = 1f / 3600f;

    [Export] public float WearScale { get; set; } = 1f;             // 0 is no wear. 1 takes 10 to 30% off the hardest worked parts in an hour's driving
    [Export] public float CrashScale { get; set; } = 1f;
    public Func<int, string, bool> Charge { get; set; }             // (cost, what for): takes payment, true if paid. Unset, work is free

    public Wagon Wagon { get; private set; }
    public Dictionary<string, List<MeshInstance3D>> Meshes { get; private set; }
    public event Action<string> Changed, Broke;                     // by a step that shows, or taken off, put on, mended

    private sealed class State { public bool Fitted = true; public float Now = 1f, Limit = 1f, Told = 1f; public int Tier; }
    private readonly Dictionary<string, State> _parts;

    // Another vehicle has its own list, and its own way of finding the meshes
    public virtual IReadOnlyDictionary<string, PartInfo> All => WagonParts.All;
    public virtual string Called => "Steam wagon";
    protected virtual Dictionary<string, List<MeshInstance3D>> Find() => WagonParts.Find(Wagon.Model);
    public WagonCondition() => _parts = All.Keys.ToDictionary(id => id, _ => new State());
    public string Names(IEnumerable<string> ids) => string.Join(", ", ids.Select(id => All[id].Label.ToLower()));
    private Vector3[] _places;
    private float _since;

    public static WagonCondition Of(Wagon wagon) => wagon.GetChildren().OfType<WagonCondition>().FirstOrDefault();

    public override void _Ready()
    {
        Wagon = GetParent<Wagon>();
        if (Wagon.IsNodeReady()) Join(); else Wagon.Ready += Join;
    }

    private void Join()
    {
        Meshes = Find();
        Wagon.Bumped += Crash;
        Wagon.Boiler.Melted += Burnt;
        Apply();
    }

    public override void _ExitTree()
    {
        if (Meshes == null) return;
        Wagon.Bumped -= Crash;
        Wagon.Boiler.Melted -= Burnt;
    }

    // ---------- reading ----------
    public bool Fitted(string id) => _parts[id].Fitted;
    public float Now(string id) => _parts[id].Now;                              // 0 is broken, 1 new
    public float Health(string id) => _parts[id].Fitted ? _parts[id].Now : 0f;
    public int Tier(string id) => _parts[id].Tier;                              // of PartTier.All
    public float Overall => _parts.Keys.Average(Health);
    public IEnumerable<string> Missing => _parts.Keys.Where(id => !Fitted(id));

    protected virtual string[] Needed => _needed;
    private static readonly string[] _needed = { "boiler", "tubes", "firebox", "grate", "smokebox", "safety", "engine", "valves", "piston_l", "piston_r", "crank", "chain", "tank" };
    public List<string> WhyNoSteam => Needed.Where(id => Health(id) <= 0.02f).ToList();
    public List<string> WhyNoRoll => All.Values.Where(p => p.NeededToRoll && !Fitted(p.Id)).Select(p => p.Id).ToList();
    private bool HoldsSteam => All.Values.All(p => !p.HoldsSteam || Health(p.Id) > 0.02f);
    public bool HoldsFire => HoldsSteam && Health("grate") > 0.02f && Fitted("smokebox");

    public List<string> BlocksRemoval(string id) => All.Values.Where(p => Fitted(p.Id) && (All[id].Behind.Contains(p.Id) || p.On.Contains(id))).Select(p => p.Id).ToList();
    public List<string> BlocksFitting(string id) => All[id].Behind.Where(Fitted).ToList();
    public List<string> MissingMounts(string id) => All[id].On.Where(other => !Fitted(other)).ToList();

    // Everything that has to come off for this part, in order, it last
    public List<string> RemovalPlan(string id)
    {
        var plan = new List<string>();
        void Plan(string one) { foreach (string other in BlocksRemoval(one)) if (!plan.Contains(other)) Plan(other); if (!plan.Contains(one)) plan.Add(one); }
        Plan(id);
        return plan;
    }

    // Every missing part, or those wanted and what they stand on, in an order they can go on in
    public List<string> FittingPlan(Func<string, bool> wanted = null)
    {
        var on = _parts.Keys.Where(Fitted).ToHashSet();
        var want = new HashSet<string>();
        void Want(string id) { if (on.Contains(id) || !want.Add(id)) return; foreach (string under in All[id].On) Want(under); }
        foreach (string id in _parts.Keys) if (wanted?.Invoke(id) ?? true) Want(id);
        var plan = new List<string>();
        while (want.Count > 0)
        {
            // Not one that would be in the way of another
            string next = want.FirstOrDefault(id => All[id].On.All(on.Contains) && !All[id].Behind.Any(on.Contains) && !want.Any(other => other != id && All[other].Behind.Contains(id)));
            if (next == null) break;
            want.Remove(next); on.Add(next); plan.Add(next);
        }
        return plan;
    }

    // ---------- work ----------
    public bool Remove(string id)
    {
        if (!Fitted(id) || BlocksRemoval(id).Count > 0) return false;
        _parts[id].Fitted = false;
        if (id == "tank") Wagon.Boiler.TakeWater(-Wagon.Boiler.TankMost);
        Tell(id);
        return true;
    }

    public bool Fit(string id)
    {
        if (Fitted(id) || BlocksFitting(id).Count > 0 || MissingMounts(id).Count > 0) return false;
        _parts[id].Fitted = true;
        Tell(id);
        return true;
    }

    public float RepairLimit(string id) => Mathf.Max(0f, _parts[id].Limit - RepairLoss);
    public bool CanRepair(string id) => !Fitted(id) && RepairLimit(id) > Now(id) + 0.01f;
    public int RepairCost(string id) => Mathf.CeilToInt(Price(id, Tier(id)) * RepairShare * Mathf.Max(0f, RepairLimit(id) - Now(id)));

    public int Price(string id, int tier) => Mathf.CeilToInt(All[id].Price * PartTier.All[tier].Price);

    // Both on a part that is off the wagon
    public bool Repair(string id)
    {
        if (!CanRepair(id) || !Pays(RepairCost(id), $"Mend: {All[id].Label}")) return false;
        _parts[id].Limit = _parts[id].Now = RepairLimit(id);
        Tell(id);
        return true;
    }

    public bool Replace(string id, int tier = 0)
    {
        if (Fitted(id) || !Pays(Price(id, tier), $"New: {All[id].Label}, {PartTier.All[tier].Name.ToLower()}")) return false;
        _parts[id].Tier = tier;
        _parts[id].Limit = _parts[id].Now = 1f;
        Tell(id);
        return true;
    }

    private bool Pays(int cost, string what) => cost <= 0 || Charge == null || Charge(cost, what);

    // ---------- damage ----------
    public void Damage(string id, float much)
    {
        var part = _parts[id];
        much *= PartTier.All[part.Tier].Wears;
        if (much <= 0f || !part.Fitted || part.Now <= 0f) return;
        part.Now = Mathf.Max(0f, part.Now - much);
        if (part.Now <= 0f) Broke?.Invoke(id);
        if (part.Now <= 0f || part.Told - part.Now > 0.02f) { part.Told = part.Now; Changed?.Invoke(id); }
    }

    // Near a place in the wagon's own space: a crash, a blow, a blast
    public void DamageAt(Vector3 at, float much, float radius = 1.3f)
    {
        _places ??= All.Keys.Select(Middle).ToArray();
        int i = 0;
        foreach (string id in All.Keys) Damage(id, much * Mathf.Clamp(1f - _places[i++].DistanceTo(at) / radius, 0f, 1f));
        Apply();
    }

    // Of a part, in the wagon's own space
    public Vector3 Middle(string id)
    {
        var box = new Aabb();
        for (int i = 0; i < Meshes[id].Count; i++)
        {
            var mesh = Meshes[id][i];
            var its = Wagon.GlobalTransform.AffineInverse() * mesh.GlobalTransform * mesh.GetAabb();
            box = i == 0 ? its : box.Merge(its);
        }
        return box.GetCenter();
    }

    // What is off or broken is put back in working order, no better than that. The rest is left as it is
    public void Patch(float to = 0.5f)
    {
        foreach (var (id, part) in _parts) if (!part.Fitted || part.Now < 0.1f) { (part.Fitted, part.Now, part.Limit) = (true, Mathf.Max(part.Now, to), Mathf.Max(part.Limit, to)); Tell(id); }
    }
    public void Make(string id, int tier) { _parts[id].Tier = tier; Tell(id); }
    public void Set(string id, float now) { _parts[id].Now = Mathf.Clamp(now, 0f, 1f); Tell(id); }

    private void Crash(float lost, Vector3 at) => DamageAt(at, Mathf.Max(0f, lost - 2.5f) / 12f * CrashScale);
    private void Burnt() { Damage("tubes", 0.35f * WearScale); Damage("firebox", 0.2f * WearScale); Damage("grate", 0.1f * WearScale); Apply(); }
    private void Tell(string id) { _parts[id].Told = _parts[id].Now; Apply(); Changed?.Invoke(id); }

    // ---------- saving ----------
    public Godot.Collections.Dictionary Save()
    {
        var data = new Godot.Collections.Dictionary();
        foreach (var (id, part) in _parts) data[id] = new Godot.Collections.Array { part.Fitted, part.Now, part.Limit, part.Tier };
        return data;
    }

    // Parts it doesn't know are passed over, and those not in it are new
    public void Load(Godot.Collections.Dictionary data)
    {
        foreach (var (id, part) in _parts)
        {
            var saved = data.TryGetValue(id, out var found) ? found.AsGodotArray() : null;
            (part.Fitted, part.Now, part.Limit) = saved is { Count: >= 3 } ? (saved[0].AsBool(), Mathf.Clamp(saved[1].AsSingle(), 0f, 1f), Mathf.Clamp(saved[2].AsSingle(), 0f, 1f)) : (true, 1f, 1f);
            part.Tier = saved is { Count: > 3 } ? Mathf.Clamp(saved[3].AsInt32(), 0, PartTier.All.Count - 1) : 0;
            part.Told = part.Now;
        }
        Apply();
        foreach (string id in _parts.Keys) Changed?.Invoke(id);
    }

    // ---------- what it does ----------
    protected virtual string[] Pulling => _pulling;
    private static readonly string[] _pulling = { "engine", "valves", "piston_l", "piston_r", "crank", "chain" };

    // Sound down to 80%, then fading to `worst` when broken, and more than sound if it is better made. Missing is nothing at all
    protected float Does(string id, float worst) => !Fitted(id) ? 0f : Mathf.Lerp(worst, 1f, Mathf.Min(1f, Now(id) / 0.8f)) * WagonParts.Gain(id, Tier(id));

    public virtual void Apply()
    {
        if (Meshes == null) return;
        var boiler = Wagon.Boiler;
        boiler.Tightness = HoldsSteam ? Does("boiler", 0.4f) * Does("tubes", 0.3f) * Does("safety", 0.6f) * Does("firebox", 0.6f) : 0f;
        boiler.Draws = HoldsFire ? Mathf.Max(0.25f, Does("chimney", 0.6f)) * Does("smokebox", 0.7f) * Does("tubes", 0.7f) * Does("grate", 0.4f) : 0f;
        boiler.Feeds = Fitted("tank") ? Does("pump", 0f) : 0f;
        boiler.TankHolds = WagonParts.Gain("tank", Tier("tank"));
        boiler.TakeWater(0f);
        Wagon.Engine.Health = Pulling.All(id => Health(id) > 0.02f)
            ? Does("engine", 0.6f) * Does("valves", 0.5f) * (Does("piston_l", 0.3f) + Does("piston_r", 0.3f)) * 0.5f * Does("crank", 0.7f) * Does("chain", 0.7f) : 0f;
        Wagon.Steers = Does("steering", 0.35f);
        for (int i = 0; i < 4; i++)
        {
            Wagon.Wheels[i].Grips = Does($"wheel_{WagonParts.Ends[i]}", 0.5f);
            Wagon.Wheels[i].Brakes = Does($"brake_{WagonParts.Ends[i]}", 0.15f);
        }
        LetOff();
        if (Showing) return;
        foreach (var (id, meshes) in Meshes)
            foreach (var mesh in meshes)
            {
                if (mesh.GetParent() is not WagonInsides && !id.StartsWith("brake_")) mesh.Visible = Fitted(id);
                if (mesh != Wagon.Model.Parts["fire"]) mesh.MaterialOverride = Look(id);
            }
    }

    // Steel is bright and masterwork gilt; iron is as it was painted
    public Material Look(string id) => Tier(id) == 0 ? null : _finishes[Tier(id)] ??= Finish(PartTier.All[Tier(id)]);
    private readonly ShaderMaterial[] _finishes = new ShaderMaterial[PartTier.All.Count];
    private static ShaderMaterial Finish(PartTier tier)
    {
        var finish = new ShaderMaterial { Shader = GD.Load<Shader>("res://addons/steam_garage/xray/finish.gdshader") };
        finish.SetShaderParameter("metal", tier.Metal);
        return finish;
    }
    public bool Showing { get; set; }           // the garage draws the parts itself, missing ones too

    // An open boiler holds neither steam nor fire
    private void LetOff()
    {
        var boiler = Wagon.Boiler;
        if (!HoldsFire && boiler.Lit) boiler.Douse();
        if (!HoldsSteam && boiler.Heat > 100f) boiler.Load(boiler.Save() with { Heat = 100f });
    }

    // What else this vehicle has that wears. wears: hours, times the scale
    protected virtual void Wears(float wears, float speed, float works) { }

    public override void _PhysicsProcess(double delta)
    {
        if (Meshes == null || (_since += (float)delta) < 0.1f) return;
        float dt = _since, wears = dt * WearScale * Hour;
        _since = 0f;
        LetOff();
        // Rusted through it drips: empty in five minutes at the worst
        if (Health("tank") < 0.5f) Wagon.Boiler.TakeWater(-Wagon.Boiler.Tuning.TankFull * (0.5f - Health("tank")) * 2f * dt / 300f);
        if (wears <= 0f || Wagon.Parked) return;
        float speed = Mathf.Abs(Wagon.RoadSpeed), works = Wagon.Engine.Effort * Mathf.Min(speed / 5f, 1.5f), hot = Wagon.Boiler.Glow;
        Damage("tubes", hot * 0.12f * wears); Damage("grate", hot * 0.15f * wears); Damage("chimney", hot * 0.05f * wears); Damage("smokebox", hot * 0.05f * wears);
        Damage("firebox", hot * 0.05f * wears); Damage("boiler", hot * 0.03f * wears);
        Damage("safety", (Wagon.Boiler.Blowing ? 0.6f : 0.02f) * wears);
        foreach (string id in new[] { "piston_l", "piston_r", "valves" }) Damage(id, works * wears);
        Damage("engine", works * 0.25f * wears); Damage("crank", works * 0.25f * wears); Damage("chain", works * 0.8f * wears);
        Damage("pump", 0.15f * wears); Damage("tank", 0.04f * wears); Damage("steering", Mathf.Abs(Wagon.Steer) * speed * 0.02f * wears);
        Wears(wears, speed, works);
        for (int i = 0; i < 4; i++)
        {
            var wheel = Wagon.Wheels[i];
            Damage($"wheel_{WagonParts.Ends[i]}", (speed * 0.02f + (speed > 0.5f ? Mathf.Max(0f, wheel.Slip - 1f) : 0f)) * wears);
            Damage($"brake_{WagonParts.Ends[i]}", Wagon.Braking * speed * 0.35f * wears);
        }
        Apply();
    }
}
