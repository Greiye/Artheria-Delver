// ParkourSim core: plain C#, zero Godot references (enforced by SimSpikeTest).
// Slice 1 spike: entity store, 1 m stimulus grid, deterministic RNG, 20 Hz
// world tick with 10 Hz senses. Decisions locked 2026-12-26: JSON defs,
// 1 m cells, 20 Hz, DM 5th participant, 64 Active cap, binary deltas later.
using System;
using System.Collections.Generic;
using System.Text.Json;

namespace ParkourSim
{
    public readonly struct EntityId
    {
        public readonly int Index; public readonly int Generation;
        public EntityId(int i, int g) { Index = i; Generation = g; }
        public bool IsValid => Index >= 0;
        public static readonly EntityId Invalid = new EntityId(-1, 0);
    }

    public enum SimTier : byte { Active = 0, Nearby = 1, Abstract = 2, Dormant = 3 }

    public struct CreatureState
    {
        public float X, Y, Heading, Speed, Hunger, Fear;
        public int DefId, Generation;
        public SimTier Tier;
        public bool Alive;
    }

    // Deterministic named-stream RNG (xorshift64*). Same seed+intents = same run.
    public struct SimRng
    {
        private ulong _s;
        public SimRng(ulong seed) { _s = seed == 0 ? 0x9E3779B97F4A7C15UL : seed; }
        public static SimRng Stream(ulong worldSeed, string name)
        {
            ulong h = worldSeed ^ 1469598103934665603UL;
            foreach (char c in name) { h ^= c; h *= 1099511628211UL; }
            return new SimRng(h);
        }
        public uint NextUInt()
        {
            _s ^= _s >> 12; _s ^= _s << 25; _s ^= _s >> 27;
            return (uint)((_s * 0x2545F4914F6CDD1DUL) >> 32);
        }
        public float NextFloat() => (NextUInt() >> 8) * (1f / 16777216f);
    }

    // AoS struct store, free-list reuse bumps generation. Preallocated, no growth.
    public sealed class EntityStore
    {
        public readonly CreatureState[] Creatures;
        private readonly int[] _free; private int _freeCount;
        public int AliveCount { get; private set; }
        public EntityStore(int capacity)
        {
            Creatures = new CreatureState[capacity];
            _free = new int[capacity];
            for (int i = capacity - 1; i >= 0; i--) _free[_freeCount++] = i;
        }
        public EntityId Spawn(int defId, float x, float y, SimTier tier)
        {
            if (_freeCount == 0) return EntityId.Invalid; // cap = design error, no resize
            int i = _free[--_freeCount];
            ref var c = ref Creatures[i];
            c.DefId = defId; c.X = x; c.Y = y; c.Heading = 0; c.Speed = 0;
            c.Hunger = 0; c.Fear = 0; c.Tier = tier; c.Alive = true;
            AliveCount++;
            return new EntityId(i, c.Generation);
        }
        public bool Despawn(EntityId id)
        {
            if (!IsAlive(id)) return false;
            ref var c = ref Creatures[id.Index];
            c.Alive = false; c.Generation++;
            _free[_freeCount++] = id.Index; AliveCount--;
            return true;
        }
        public bool IsAlive(EntityId id) =>
            id.Index >= 0 && id.Index < Creatures.Length
            && Creatures[id.Index].Alive
            && Creatures[id.Index].Generation == id.Generation;
        public int CountTier(SimTier t)
        {
            int n = 0;
            for (int i = 0; i < Creatures.Length; i++)
                if (Creatures[i].Alive && Creatures[i].Tier == t) n++;
            return n;
        }
    }

    // 1 m cells, dense fields. Stamp + decay, sampled by senses.
    public sealed class SimGrid
    {
        public readonly int Width, Height;
        public readonly float[] Noise, Light, Scent, Mana;
        public SimGrid(int w, int h)
        {
            Width = w; Height = h;
            Noise = new float[w * h]; Light = new float[w * h];
            Scent = new float[w * h]; Mana = new float[w * h];
        }
        public int Cell(float x, float y)
        {
            int cx = Math.Clamp((int)x, 0, Width - 1);
            int cy = Math.Clamp((int)y, 0, Height - 1);
            return cy * Width + cx;
        }
        public void Stamp(float[] field, float x, float y, float amount, int radius)
        {
            int cx = (int)x, cy = (int)y;
            for (int dy = -radius; dy <= radius; dy++)
            for (int dx = -radius; dx <= radius; dx++)
            {
                int px = cx + dx, py = cy + dy;
                if (px < 0 || py < 0 || px >= Width || py >= Height) continue;
                float fall = 1f / (1f + dx * dx + dy * dy);
                field[py * Width + px] += amount * fall;
            }
        }
        public void Decay(float noiseK, float scentK)
        {
            for (int i = 0; i < Noise.Length; i++) { Noise[i] *= noiseK; Scent[i] *= scentK; }
        }
    }

    public struct CreatureDef { public string Id; public float Speed, SenseRadius, FearOfNoise; }

    // JSON defs (data/sim/*.json) -> frozen tables, string ids resolved at load.
    public static class DefTables
    {
        public static CreatureDef[] LoadCreatures(string json, out Dictionary<string, int> byId)
        {
            using var doc = JsonDocument.Parse(json);
            var list = new List<CreatureDef>(); byId = new Dictionary<string, int>();
            foreach (var el in doc.RootElement.EnumerateArray())
            {
                var d = new CreatureDef
                {
                    Id = el.GetProperty("id").GetString(),
                    Speed = el.GetProperty("speed").GetSingle(),
                    SenseRadius = el.GetProperty("sense_radius").GetSingle(),
                    FearOfNoise = el.GetProperty("fear_of_noise").GetSingle(),
                };
                if (byId.ContainsKey(d.Id)) throw new InvalidOperationException("duplicate def " + d.Id);
                byId[d.Id] = list.Count; list.Add(d);
            }
            return list.ToArray();
        }
    }

    public sealed class SimWorld
    {
        public const int ActiveCap = 64, NearbyCap = 256, TickHz = 20;
        public readonly EntityStore Store;
        public readonly SimGrid Grid;
        public readonly CreatureDef[] Defs;
        public long TickCount { get; private set; }
        private SimRng _brain;
        public SimWorld(int capacity, int gridW, int gridH, CreatureDef[] defs, ulong seed)
        {
            Store = new EntityStore(capacity);
            Grid = new SimGrid(gridW, gridH);
            Defs = defs;
            _brain = SimRng.Stream(seed, "brains");
        }
        // One 20 Hz tick. Senses/AI at 10 Hz (every other tick), fields decay 2 Hz.
        // Hot loop: no allocations, no LINQ, no strings.
        public void Tick()
        {
            TickCount++;
            bool senses = (TickCount & 1) == 0;
            if (TickCount % 10 == 0) Grid.Decay(0.5f, 0.95f);
            var cs = Store.Creatures;
            for (int i = 0; i < cs.Length; i++)
            {
                if (!cs[i].Alive || cs[i].Tier == SimTier.Dormant) continue;
                ref var c = ref cs[i];
                if (senses)
                {
                    int cell = Grid.Cell(c.X, c.Y);
                    float noise = Grid.Noise[cell];
                    var def = Defs[c.DefId];
                    c.Fear = Math.Clamp(noise * def.FearOfNoise, 0f, 1f);
                    // Utility: flee loud cells, else wander. Deterministic stream.
                    c.Heading = c.Fear > 0.3f
                        ? c.Heading + 2.5f
                        : c.Heading + (_brain.NextFloat() - 0.5f) * 0.6f;
                    c.Speed = def.Speed * (c.Fear > 0.3f ? 1.6f : 0.5f);
                }
                float dt = 1f / TickHz;
                c.X = Math.Clamp(c.X + MathF.Cos(c.Heading) * c.Speed * dt, 0, Grid.Width - 1);
                c.Y = Math.Clamp(c.Y + MathF.Sin(c.Heading) * c.Speed * dt, 0, Grid.Height - 1);
                c.Hunger = Math.Min(1f, c.Hunger + dt * 0.001f);
            }
        }
    }
}
