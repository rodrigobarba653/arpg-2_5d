using UnityEditor;
using UnityEngine;

namespace ROQUE.ElectroDome.Editor
{
    [CustomEditor(typeof(RoqueElectroDomeEmitter))]
    public sealed class RoqueElectroDomeEmitterEditor : UnityEditor.Editor
    {
        static readonly string[] phases={"Contact","Wave","Form","Peak","Rupture","Afterglow"};
        static readonly string[] sections={"timing","direction","shape","arcs","ground","membrane","resonance","impact","wave","surface","fragments","embers","dust","lighting","cinematic"};
        SerializedObject art;
        bool advanced, contact, diagnostics, finishing, placement;
        static readonly string[] tiers={"Low","Medium","High","Cinematic Ultra"};
        string status;
        void Field(string path,string label)
        {
            var property=art.FindProperty(path);
            if(property!=null) EditorGUILayout.PropertyField(property,new GUIContent(label),true);
        }
        void Source(string name,string label)
        {
            EditorGUILayout.PropertyField(serializedObject.FindProperty(name),new GUIContent(label),true);
        }
        void Slider(string path,string label,float min,float max)
        {
            var property=art.FindProperty(path);
            if(property==null) return;
            EditorGUI.BeginChangeCheck();
            float value=EditorGUILayout.Slider(label,property.floatValue,min,max);
            if(EditorGUI.EndChangeCheck()) property.floatValue=value;
        }
        void OnDisable()
        {
            art?.Dispose();
            art=null;
        }
        public override bool RequiresConstantRepaint()
        {
            var e=target as RoqueElectroDomeEmitter;
            return e && Application.isPlaying && e.Preview && e.Preview.gameObject.activeSelf && !e.freezePreview;
        }
        public override void OnInspectorGUI()
        {
            var e=(RoqueElectroDomeEmitter)target;
            bool live=Application.isPlaying && e.gameObject.scene.IsValid() && e.isActiveAndEnabled;
            serializedObject.Update();
            Source("useResonance","Resonance V2");
            if(e.useResonance)
            {
                Source("useOriginalTuning","Use original profile tuning");
                if(!e.useOriginalTuning) Source("resonanceProfile","V2 profile override");
            }
            placement=EditorGUILayout.Foldout(placement,"Camera and quality",true);
            if(placement)
            {
                Source("quality","Quality");
                int active=-1;
                var selected=serializedObject.FindProperty("quality");
                for(int i=0;i<tiers.Length;i++)
                    if(selected.objectReferenceValue && selected.objectReferenceValue.name==tiers[i]+" V2") active=i;
                EditorGUI.BeginChangeCheck();
                int chosen=GUILayout.SelectionGrid(active,tiers,2,EditorStyles.miniButton);
                if(EditorGUI.EndChangeCheck() && chosen>=0)
                    selected.objectReferenceValue=Resources.Load<RoqueElectroDomeQuality>("RoqueElectroDomeV2/"+tiers[chosen]+" V2");
                Source("effectCamera","Gameplay camera");
            }
            if(!live && GUILayout.Button("Use Resonance V2 + High"))
            {
                serializedObject.FindProperty("resonanceProfile").objectReferenceValue=Resources.Load<RoqueElectroDomeProfile>("RoqueElectroDomeV2/JYN Thunder God V2 Resonance");
                serializedObject.FindProperty("quality").objectReferenceValue=Resources.Load<RoqueElectroDomeQuality>("RoqueElectroDomeV2/High V2");
                serializedObject.FindProperty("useResonance").boolValue=true;
                serializedObject.FindProperty("useOriginalTuning").boolValue=false;
            }
            contact=EditorGUILayout.Foldout(contact,"Impact and attack settings",true);
            if(contact)
            {
                Source("profile","Original profile");
                Source("impactOrigin","Fist origin");
                Source("localOffset","Local offset");
                Source("facingSprite","Facing sprite");
                Source("groundDetection","Project to ground");
                Source("groundMask","Ground layers");
                Source("groundDistance","Distance");
                Source("surfaceOffset","Floor clearance");
                Source("alignToSurface","Align to floor");
                Source("size","Emitter scale");
                Source("power","Emitter power");
                Source("speed","Emitter speed");
                Source("poolSize","Combat pool");
                Source("maximumDistance","Maximum distance");
                Source("seed","Seed");
                Source("varySeed","Vary attack seed");
                Source("reducedFlashing","Reduce flicker");
                Source("reducedDarkening","Reduce darkness");
            }
            bool changed=serializedObject.ApplyModifiedProperties();
            if(!live)
            {
                if(e.facingSprite && !e.facingSprite.GetComponent<ResonanceReceiver>() && GUILayout.Button("Add optional sprite highlights"))
                {
                    var receiver=Undo.AddComponent<ResonanceReceiver>(e.facingSprite.gameObject);
                    receiver.source=e.facingSprite;
                    EditorUtility.SetDirty(receiver);
                }
                EditorGUILayout.HelpBox("Enter Play Mode in your gameplay scene to test at the fist. An empty V2 profile field uses JYN — THUNDER GOD V2 / RESONANCE.",MessageType.Info);
                if(e.Source && GUILayout.Button("Select active profile")) Selection.activeObject=e.Source;
                return;
            }
            var profile=e.Working;
            if(!profile || !e.quality) { EditorGUILayout.HelpBox("Assign an art and quality profile.",MessageType.Error); return; }
            if(art==null || art.targetObject!=profile)
            {
                art?.Dispose();
                art=new SerializedObject(profile);
                status=null;
            }
            art.Update();
            if(e.capturing) { EditorGUILayout.HelpBox("Recording eight Game View frames. Keep Game View visible.",MessageType.Info); return; }
            EditorGUILayout.Space();
            var cam=e.effectCamera ? e.effectCamera : Camera.main;
            if(!cam) EditorGUILayout.HelpBox("Assign the live Unity Camera rendering the scene. Camera.main is missing.",MessageType.Warning);
            else if((cam.cullingMask & (1<<e.gameObject.layer))==0)
                EditorGUILayout.HelpBox("The selected camera excludes the emitter layer. Check the gameplay camera culling mask.",MessageType.Warning);
            else EditorGUILayout.LabelField("Game View",cam.name);
            if(GUILayout.Button("PLAY FX IN GAME",GUILayout.Height(35))) e.PlayPreview();
            EditorGUILayout.BeginHorizontal();
            if(GUILayout.Button("RESTART FX")) e.PlayPreview();
            if(GUILayout.Button("STOP / CLEAR FX")) e.StopPreview();
            EditorGUILayout.EndHorizontal();
            EditorGUILayout.BeginHorizontal();
            e.loopPreview=GUILayout.Toggle(e.loopPreview,"Loop");
            e.freezePreview=GUILayout.Toggle(e.freezePreview,"Freeze");
            using(new EditorGUI.DisabledScope(!e.profile || !e.useResonance))
            {
                EditorGUI.BeginChangeCheck();
                e.compareOriginal=GUILayout.Toggle(e.compareOriginal,"Compare V1");
                if(EditorGUI.EndChangeCheck()) changed=true;
            }
            EditorGUILayout.EndHorizontal();
            if(e.loopPreview) e.loopGap=EditorGUILayout.Slider("Loop gap (s)",e.loopGap,.05f,4);
            EditorGUI.BeginChangeCheck();
            float normalized=EditorGUILayout.Slider("FX time",e.normalizedTime,0,1);
            if(EditorGUI.EndChangeCheck()) e.InspectTime(normalized);
            int phase=GUILayout.SelectionGrid(-1,phases,3,EditorStyles.miniButton);
            if(phase>=0)
            {
                var active=e.compareOriginal && e.profile ? e.profile : profile;
                e.InspectTime(ResonanceCapture.Moment(active.timing,phase)/active.Duration);
            }
            serializedObject.Update();
            Field("resonance.speed","FX speed");
            Field("resonance.power","Overall power");
            if(advanced) Source("layers","Visible layers");
            changed|=serializedObject.ApplyModifiedProperties();
            EditorGUILayout.Space();
            if(e.compareOriginal) EditorGUILayout.HelpBox("V1 comparison uses the original profile. Clear Compare V1 to see your V2 edits.",MessageType.Info);
            using(new EditorGUI.DisabledScope(e.compareOriginal))
            {
                Field("resonance.scale","World scale");
                Slider("membrane.opacity","Membrane visibility",0,1);
                Slider("resonance.ribbons.emission","Resonance ribbons",0,5);
                Field("cinematic.enabled","Enable darkness");
                Slider("cinematic.darkness","Cinematic Scene Darkness",0,1);
                Field("cinematic.offsetEV","Relative EV");
                finishing=EditorGUILayout.Foldout(finishing,"Shape, particles and lighting",true);
                if(finishing)
                {
                    Field("shape.radius","Dome radius");
                    Field("shape.height","Dome height");
                    Slider("direction.violence","Electrical violence",0,3);
                    Slider("direction.complexity","Electrical density",.1f,2);
                    Field("membrane.enabled","Plasma membrane");
                    Slider("membrane.iridescence","Iridescence",0,2);
                    Slider("resonance.optics.glow","Master glow",0,4);
                    Field("resonance.optics.starCount","Resonance stars");
                    Slider("resonance.atmosphere.opacity","Ionized air",0,1);
                    Field("lighting.environment","Environmental lights");
                    Slider("lighting.intensity","Light intensity",0,16);
                    Field("lighting.sprites","Sprite illumination");
                    Slider("lighting.spriteIntensity","Sprite intensity",0,8);
                }
                advanced=EditorGUILayout.Foldout(advanced,"Advanced settings",true);
                if(advanced)
                {
                    foreach(string path in sections) EditorGUILayout.PropertyField(art.FindProperty(path),true);
                    Field("microArcs","Residual micro-arcs");
                    Field("microReach","Connection distance");
                    Field("quantization","Pixel integration");
                    Field("worldGrid","Pixel grid");
                    Field("colorSteps","Color levels");
                    Field("softIntersection","Soft intersections");
                }
            }
            changed|=art.ApplyModifiedProperties();
            if(!e.quality.membrane || !profile.membrane.enabled || (e.layers&DomeLayers.Membrane)==0)
                EditorGUILayout.HelpBox("Membrane is off in the selected quality, profile or layer mask. High V2 enables it.",MessageType.Info);
            if((e.layers&DomeLayers.Exposure)==0)
                EditorGUILayout.HelpBox("Enable Exposure in Visible layers to apply scene darkness.",MessageType.Info);
            var error=profile.ValidationError();
            if(error!=null) EditorGUILayout.HelpBox(error,MessageType.Warning);
            using(new EditorGUI.DisabledScope(error!=null))
            {
                bool apply=GUILayout.Button("APPLY SETTINGS");
                if(apply || (changed && e.Preview && e.Preview.gameObject.activeSelf)) e.ApplyPreview();
                if(GUILayout.Button("SAVE CURRENT SETTINGS TO PROFILE")) Save(e,profile);
            }
            if(!string.IsNullOrEmpty(status)) EditorGUILayout.HelpBox(status,MessageType.Info);
            diagnostics=EditorGUILayout.Foldout(diagnostics,"Capture and performance",true);
            if(diagnostics)
            {
                EditorGUILayout.LabelField("Profile",e.Source.name);
                if(e.Preview && e.Preview.gameObject.activeSelf)
                {
                    var fx=e.Preview;
                    EditorGUILayout.LabelField($"Test   {fx.Clock:0.00} s   ·   {fx.ParticleCount} particles   ·   {fx.ActiveLights} lights   ·   {fx.Exposure:0.00} EV");
                }
#if ENABLE_LEGACY_INPUT_MANAGER
                e.shortcutEnabled=EditorGUILayout.Toggle("Enable test shortcut",e.shortcutEnabled);
                if(e.shortcutEnabled) e.shortcut=(KeyCode)EditorGUILayout.EnumPopup("Test key",e.shortcut);
#endif
                using(new EditorGUI.DisabledScope(RoqueElectroDomeBenchmark.Running))
                {
                    if(GUILayout.Button("Capture 8 Game View frames")) ResonanceCapture.Start(e);
                    if(GUILayout.Button("Measure baseline, one hit and overlap"))
                    {
                        e.StopPreview();
                        RoqueElectroDomeBenchmark.Start(e);
                    }
                }
            }
        }
        void Save(RoqueElectroDomeEmitter emitter,RoqueElectroDomeProfile copy)
        {
            var source=emitter.Source;
            if(!source || !AssetDatabase.Contains(source)) return;
            if(!AssetDatabase.IsOpenForEdit(source)) { status="The source profile is read-only."; return; }
            Undo.RecordObject(source,"Save ElectroDome art");
            string name=source.name;
            EditorUtility.CopySerialized(copy,source);
            source.hideFlags=HideFlags.None;
            source.name=name;
            EditorUtility.SetDirty(source);
            AssetDatabase.SaveAssetIfDirty(source);
            status="Saved art to "+name+". Emitter placement, camera, quality and test toggles stay on the scene component.";
        }
    }
    [CustomEditor(typeof(RoqueElectroDomeProfile))]
    public sealed class RoqueElectroDomeProfileEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            if(Application.isPlaying)
            {
                EditorGUILayout.HelpBox("Tune the temporary copy on the live emitter. Use Save Current Settings to Profile to keep edits.",MessageType.Info);
                return;
            }
            DrawDefaultInspector();
        }
    }
}
