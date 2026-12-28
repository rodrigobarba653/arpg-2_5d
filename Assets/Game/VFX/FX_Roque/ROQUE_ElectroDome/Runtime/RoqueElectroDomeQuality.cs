using UnityEngine;

namespace ROQUE.ElectroDome
{
    // Quality budgets shipped with ElectroDome V1; V2 Resonance packages reference this type by GUID.
    [CreateAssetMenu(menuName = "Roque/ElectroDome/Quality")]
    public sealed class RoqueElectroDomeQuality : ScriptableObject
    {
        [Min(1)] public int primary = 29;
        [Min(0)] public int branches = 86;
        [Min(6)] public int segments = 41;
        [Min(32)] public int particles = 1140;
        [Range(0, 8)] public int lights = 4;
        [Range(0, 24)] public int microArcs = 8;
        [Min(0)] public float populationScale = 1f;
        public bool membrane = true;
        public bool distortion = true;
    }
}
