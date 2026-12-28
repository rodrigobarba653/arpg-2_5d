using System.Collections;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace ROQUE.ElectroDome.Editor
{
    // This file keeps its original GUID on upgrade. All tests run through the player's live camera.
    internal static class ResonanceCapture
    {
        internal static float Moment(DomeTiming t,int phase)
        {
            switch(phase)
            {
                case 0: return Mathf.Lerp(t.ignition.x,t.ignition.y,.32f);
                case 1: return Mathf.Lerp(t.ground.x,t.ground.y,.55f);
                case 2: return Mathf.Lerp(t.formation.x,t.formation.y,.58f);
                case 3: return Mathf.Lerp(t.containment.x,t.containment.y,.56f);
                case 4: return Mathf.Lerp(t.rupture.x,t.rupture.y,.43f);
                default: return Mathf.Lerp(t.residual.x,t.residual.y,.34f);
            }
        }
        internal static void Start(RoqueElectroDomeEmitter emitter)
        {
            if(emitter.capturing || !emitter.isActiveAndEnabled) return;
            string folder=EditorUtility.OpenFolderPanel("Save Game View frames","","");
            if(string.IsNullOrEmpty(folder)) return;
            string path=Path.Combine(folder,"ElectroDome-"+System.DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"));
            Directory.CreateDirectory(path);
            emitter.StartCoroutine(Capture(emitter,path));
        }
        static IEnumerator Capture(RoqueElectroDomeEmitter emitter,string directory)
        {
            string[] names={"00-gameplay","01-contact","02-propagation","03-formation","04-containment","05-rupture","06-residual","07-recovery"};
            emitter.StopPreview();
            emitter.capturing=true;
            var end=new WaitForEndOfFrame();
            try
            {
                for(int i=0;i<names.Length;i++)
                {
                    if(i==1) emitter.PlayPreview();
                    if(i>0 && i<7)
                    {
                        var fx=emitter.Preview;
                        if(!fx || !fx.gameObject.activeSelf) yield break;
                        emitter.InspectTime(Moment(fx.Profile.timing,i-1)/fx.Duration);
                    }
                    if(i==7) emitter.StopPreview();
                    yield return null;
                    yield return end;
                    Texture2D frame=ScreenCapture.CaptureScreenshotAsTexture();
                    if(!frame) yield break;
                    try { File.WriteAllBytes(Path.Combine(directory,names[i]+".png"),frame.EncodeToPNG()); }
                    finally { Object.Destroy(frame); }
                }
                Debug.Log("ElectroDome Game View captures saved in "+directory);
            }
            finally
            {
                emitter.capturing=false;
                emitter.StopPreview();
            }
        }
    }
}
