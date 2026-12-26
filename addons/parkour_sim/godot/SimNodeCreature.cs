using Godot;

// Bridge-side Node creature: benchmark counterpart to struct creatures.
// Same senses math as SimWorld.Tick, but per-entity Node + transform writes.
namespace ParkourSim.Godot
{
    public partial class SimNodeCreature : Node3D
    {
        public float Heading, Speed, Fear, FearOfNoise = 0.4f, DefSpeed = 3.2f;
        public float[] NoiseField; public int GridWidth = 128;
        private ulong _s = 88172645463325252UL;
        private float NextFloat()
        {
            _s ^= _s >> 12; _s ^= _s << 25; _s ^= _s >> 27;
            return ((_s * 0x2545F4914F6CDD1DUL) >> 40) * (1f / 16777216f);
        }
        public void Step(bool senses)
        {
            if (senses)
            {
                int cx = Mathf.Clamp((int)Position.X, 0, GridWidth - 1);
                int cy = Mathf.Clamp((int)Position.Z, 0, GridWidth - 1);
                float noise = NoiseField[cy * GridWidth + cx];
                Fear = Mathf.Clamp(noise * FearOfNoise, 0f, 1f);
                Heading = Fear > 0.3f ? Heading + 2.5f : Heading + (NextFloat() - 0.5f) * 0.6f;
                Speed = DefSpeed * (Fear > 0.3f ? 1.6f : 0.5f);
            }
            float dt = 1f / 20f;
            var p = Position;
            p.X = Mathf.Clamp(p.X + Mathf.Cos(Heading) * Speed * dt, 0, GridWidth - 1);
            p.Z = Mathf.Clamp(p.Z + Mathf.Sin(Heading) * Speed * dt, 0, GridWidth - 1);
            Position = p;
            Rotation = new Vector3(0, -Heading, 0);
        }
    }
}
