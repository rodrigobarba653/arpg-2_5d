using UnityEditor;
using UnityEngine;

namespace Roque.Earthborn
{
    [CustomEditor(typeof(ROQUE_BreakableWall))]
    public sealed class ROQUE_BreakableWallEditor : Editor
    {
        public override bool RequiresConstantRepaint() => Application.isPlaying;
        public override void OnInspectorGUI()
        {
            var wall=(ROQUE_BreakableWall)target;
            serializedObject.Update();
            DrawPropertiesExcluding(serializedObject,"m_Script");
            serializedObject.ApplyModifiedProperties();
            EditorGUILayout.Space();
            bool live=Application.isPlaying && !EditorUtility.IsPersistent(wall) && wall.gameObject.scene.isLoaded;
            EditorGUILayout.LabelField(live ? (wall.IsOpen ? "Passage open":"Hits   "+wall.Stage+" / 3") :
                "Select the scene instance in Play Mode.", EditorStyles.boldLabel);
            using(new EditorGUILayout.HorizontalScope())
            {
                using(new EditorGUI.DisabledScope(!live || !wall.CanHit))
                    if(GUILayout.Button("Test Hit",GUILayout.Height(29))) wall.Hit();
                using(new EditorGUI.DisabledScope(!live))
                    if(GUILayout.Button("Reset Wall",GUILayout.Height(29))) wall.ResetWall();
            }
        }
    }
}
