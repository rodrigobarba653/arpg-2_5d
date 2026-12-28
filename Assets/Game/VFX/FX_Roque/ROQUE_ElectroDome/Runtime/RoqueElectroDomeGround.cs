using UnityEngine;

namespace ROQUE.ElectroDome
{
    // Local floor sampler used by Field/Particles. Was part of ElectroDome V1;
    // V2 Resonance still depends on it but did not ship the script.
    sealed class RoqueElectroDomeGround
    {
        float[,] heights;
        float halfExtent;
        int resolution;
        bool conform;
        float flatHeight;

        public void Prepare(Transform owner, RoqueElectroDomeProfile art)
        {
            var g = art.ground;
            flatHeight = g.clearance;
            conform = g.conform;
            resolution = Mathf.Clamp(g.grid, 3, 25);
            halfExtent = Mathf.Max(art.shape.finalRadius, art.shape.radius) * 1.15f;
            heights = new float[resolution, resolution];

            if (!conform || owner == null)
                return;

            var physics = owner.gameObject.scene.IsValid()
                ? owner.gameObject.scene.GetPhysicsScene()
                : Physics.defaultPhysicsScene;

            for (int z = 0; z < resolution; z++)
            {
                for (int x = 0; x < resolution; x++)
                {
                    float u = x / (resolution - 1f);
                    float v = z / (resolution - 1f);
                    float lx = Mathf.Lerp(-halfExtent, halfExtent, u);
                    float lz = Mathf.Lerp(-halfExtent, halfExtent, v);
                    Vector3 world = owner.TransformPoint(new Vector3(lx, 0f, lz));
                    float localY = flatHeight;
                    if (physics.Raycast(
                            world + Vector3.up * g.castRange,
                            Vector3.down,
                            out var hit,
                            g.castRange * 2f,
                            g.mask,
                            QueryTriggerInteraction.Ignore))
                    {
                        localY = owner.InverseTransformPoint(hit.point).y + g.clearance;
                    }

                    heights[x, z] = localY;
                }
            }
        }

        public float Height(float x, float z)
        {
            if (!conform || heights == null || resolution < 2)
                return flatHeight;

            float u = (x + halfExtent) / Mathf.Max(0.0001f, halfExtent * 2f);
            float v = (z + halfExtent) / Mathf.Max(0.0001f, halfExtent * 2f);
            u = Mathf.Clamp01(u);
            v = Mathf.Clamp01(v);

            float fx = u * (resolution - 1);
            float fz = v * (resolution - 1);
            int x0 = Mathf.Clamp(Mathf.FloorToInt(fx), 0, resolution - 2);
            int z0 = Mathf.Clamp(Mathf.FloorToInt(fz), 0, resolution - 2);
            float tx = fx - x0;
            float tz = fz - z0;

            float h00 = heights[x0, z0];
            float h10 = heights[x0 + 1, z0];
            float h01 = heights[x0, z0 + 1];
            float h11 = heights[x0 + 1, z0 + 1];
            return Mathf.Lerp(Mathf.Lerp(h00, h10, tx), Mathf.Lerp(h01, h11, tx), tz);
        }
    }
}
