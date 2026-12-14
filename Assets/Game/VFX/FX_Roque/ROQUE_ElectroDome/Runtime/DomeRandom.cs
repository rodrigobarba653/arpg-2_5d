using UnityEngine;

namespace ROQUE.ElectroDome
{
    // Deterministic RNG used by Field/Particles/Resonance. Was part of ElectroDome V1.
    struct DomeRandom
    {
        uint state;

        public DomeRandom(int seed)
        {
            state = (uint)seed;
            if (state == 0) state = 0xA3C59AC3u;
        }

        public float Next()
        {
            // xorshift32 → [0,1)
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            return (state & 0x00FFFFFFu) / 16777216f;
        }

        public float Signed() => Next() * 2f - 1f;

        public Vector3 Unit()
        {
            float z = Next() * 2f - 1f;
            float t = Next() * (Mathf.PI * 2f);
            float r = Mathf.Sqrt(Mathf.Max(0f, 1f - z * z));
            return new Vector3(r * Mathf.Cos(t), z, r * Mathf.Sin(t));
        }
    }
}
