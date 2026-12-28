using UnityEditor;
using UnityEngine;

namespace Roque.Earthborn
{
    [CustomEditor(typeof(ROQUE_BreakableGrid))]
    public sealed class ROQUE_BreakableGridEditor : Editor
    {
        public override bool RequiresConstantRepaint() => Application.isPlaying;
        public override void OnInspectorGUI()
        {
            var grid=(ROQUE_BreakableGrid)target;
            serializedObject.Update();
            DrawPropertiesExcluding(serializedObject,"m_Script");
            serializedObject.ApplyModifiedProperties();
            EditorGUILayout.Space();
            bool live=Application.isPlaying && !EditorUtility.IsPersistent(grid) && grid.gameObject.scene.isLoaded;
            EditorGUILayout.LabelField(live ? (grid.IsOpen ? "Passage open":"Hits   "+grid.Stage+" / 3") :
                "Select the scene instance in Play Mode.", EditorStyles.boldLabel);
            using(new EditorGUILayout.HorizontalScope())
            {
                using(new EditorGUI.DisabledScope(!live || !grid.CanHit))
                    if(GUILayout.Button("Test Hit",GUILayout.Height(29))) grid.Hit();
                using(new EditorGUI.DisabledScope(!live))
                    if(GUILayout.Button("Reset Grid",GUILayout.Height(29))) grid.ResetGrid();
            }
        }
    }
}
