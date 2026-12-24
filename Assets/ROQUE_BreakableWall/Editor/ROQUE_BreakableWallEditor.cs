using UnityEditor;
using UnityEngine;
namespace Roque.Earthborn
{
    [CustomEditor(typeof(ROQUE_BreakableWall))]
    public sealed class ROQUE_BreakableWallEditor : Editor
    {
        bool preview;
        void OnEnable()
        {
            EditorApplication.playModeStateChanged+=Mode;
            AssemblyReloadEvents.beforeAssemblyReload+=Clear;
            Undo.undoRedoPerformed+=Refresh;
        }
        void OnDisable()
        {
            EditorApplication.playModeStateChanged-=Mode;
            AssemblyReloadEvents.beforeAssemblyReload-=Clear;
            Undo.undoRedoPerformed-=Refresh;
            Clear();
        }
        void Clear()
        {
            if(preview && target) ((ROQUE_BreakableWall)target).PreviewSlit(false);
            preview=false;
        }
        void Mode(PlayModeStateChange state) { Clear(); }
        void Refresh()
        {
            if(preview && target) ((ROQUE_BreakableWall)target).PreviewSlit(true);
            SceneView.RepaintAll();
        }
        // Only edit the parameters used by these three variations. Preserve hand-drawn curves,
        // color, particle tuning and destruction settings. SerializedProperty supports Undo.
        void SetShape(int variant)
        {
            bool small=variant==0,wide=variant==2;
            var shape=serializedObject.FindProperty("slitShape");
            var rays=serializedObject.FindProperty("slitRays");
            shape.FindPropertyRelative("height").floatValue=small ? 1.52f:wide ? 2.35f:2.54f;
            shape.FindPropertyRelative("verticalOffset").floatValue=small ? .05f:0;
            shape.FindPropertyRelative("horizontalOffset").floatValue=0;
            shape.FindPropertyRelative("width").floatValue=small ? .74f:wide ? 1.72f:1;
            shape.FindPropertyRelative("zigzag").floatValue=small ? .73f:wide ? 1.63f:1;
            shape.FindPropertyRelative("jaggedness").floatValue=small ? .5f:wide ? 1.32f:1;
            shape.FindPropertyRelative("lean").floatValue=0;
            shape.FindPropertyRelative("edgeLift").floatValue=1;
            rays.FindPropertyRelative("length").floatValue=small ? .72f:wide ? 1.23f:1;
            rays.FindPropertyRelative("spread").floatValue=small ? .71f:wide ? 1.37f:1;
            rays.FindPropertyRelative("angle").floatValue=wide ? -20.05f:0;
            serializedObject.FindProperty("slitLighting").FindPropertyRelative("bloomRadius").floatValue=small ? .8f:wide ? 1.25f:1;
        }
        public override bool RequiresConstantRepaint()=>Application.isPlaying;
        public override void OnInspectorGUI()
        {
            var wall=(ROQUE_BreakableWall)target;
            bool instance=!EditorUtility.IsPersistent(wall) && wall.gameObject.scene.isLoaded;
            bool live=Application.isPlaying && instance;
            if(live)
            {
                EditorGUILayout.LabelField(wall.IsOpen ? "Passage open":"Hits   "+wall.Stage+" / 3",EditorStyles.boldLabel);
                using(new EditorGUILayout.HorizontalScope())
                {
                    using(new EditorGUI.DisabledScope(!wall.CanHit))
                        if(GUILayout.Button("Test Hit",GUILayout.Height(29))) wall.Hit();
                    if(GUILayout.Button("Reset Wall",GUILayout.Height(29))) wall.ResetWall();
                }
            }
            serializedObject.Update();
            EditorGUILayout.PropertyField(serializedObject.FindProperty("showSlit"),new GUIContent("Show slit before first hit"));
            if(wall.showSlit)
            {
                if(!Application.isPlaying && instance)
                {
                    if(GUILayout.Button(preview ? "End Slit Preview":"Preview Slit in Scene",GUILayout.Height(26)))
                    {
                        if(preview) Clear();
                        else { preview=true;Refresh(); }
                    }
                }
                using(new EditorGUILayout.HorizontalScope())
                {
                    if(GUILayout.Button("Subtle")) SetShape(0);
                    if(GUILayout.Button("Reference")) SetShape(1);
                    if(GUILayout.Button("Wide")) SetShape(2);
                }
                if(live && wall.Stage>0) EditorGUILayout.HelpBox("Reset Wall to see the idle slit.",MessageType.Info);
                EditorGUILayout.PropertyField(serializedObject.FindProperty("slitShape"),new GUIContent("Size and shape"),true);
                EditorGUILayout.PropertyField(serializedObject.FindProperty("slitLighting"),new GUIContent("Light and local bloom"),true);
                EditorGUILayout.PropertyField(serializedObject.FindProperty("slitRays"),new GUIContent("Light shafts"),true);
                EditorGUILayout.PropertyField(serializedObject.FindProperty("slitDust"),new GUIContent("Floating dust"),true);
            }
            else if(preview) Clear();
            EditorGUILayout.Space();
            DrawPropertiesExcluding(serializedObject,"m_Script","showSlit","slitShape","slitLighting","slitRays","slitDust");
            if(serializedObject.ApplyModifiedProperties()) Refresh();
        }
    }
}
