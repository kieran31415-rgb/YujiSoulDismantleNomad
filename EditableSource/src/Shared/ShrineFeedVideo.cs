using System;
using System.IO;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// Plays the finger-feed clip (Mahito scene 2.30s-5.05s, 41 frames at 15 fps) on a head-locked quad while the
    /// transfer blackout is up. The frames are one atlas JPG (Sounds/finger-feed-atlas.jpg, 7 x 6 cells of 384x216),
    /// so no Unity video module is needed. The blackout renders only the void layer, which this quad lives on.
    /// </summary>
    internal static class ShrineFeedVideo
    {
        private const int Cols=7,Rows=6,Frames=41;private const float Fps=15f;
        internal const float Seconds=Frames/Fps;
        private static Texture2D atlas;private static bool tried;
        private static GameObject quad;private static Material mat;private static Mesh mesh;private static int shown=-1;private static float started=-1f;
        internal static bool Playing{get{return quad;}}

        /// <summary>Loads the atlas ahead of time (called when the finger is ripped out) so the feed never hitches.</summary>
        internal static void Preload(string modRoot)
        {
            if(atlas||tried||string.IsNullOrEmpty(modRoot))return;
            tried=true;
            try
            {
                string path=Path.Combine(Path.Combine(modRoot,"Sounds"),"finger-feed-atlas.jpg");
                if(!File.Exists(path)){Debug.LogWarning("[SHRINE Soul] Feed video atlas missing: "+path);return;}
                atlas=new Texture2D(2,2,TextureFormat.RGB24,false);
                atlas.LoadImage(File.ReadAllBytes(path),true);
                atlas.wrapMode=TextureWrapMode.Clamp;atlas.filterMode=FilterMode.Bilinear;
                Debug.Log("[SHRINE Soul] Feed video atlas loaded "+atlas.width+"x"+atlas.height);
            }
            catch(Exception e){Debug.LogWarning("[SHRINE Soul] Feed video atlas: "+e.Message);atlas=null;}
        }

        internal static void Begin(string modRoot)
        {
            Preload(modRoot);
            End();
            Camera cam=Camera.main;
            if(!atlas||!cam)return;
            try
            {
                Shader sh=Shader.Find("Sprites/Default");
                if(!sh)return;
                mat=new Material(sh){name="SHRINE feed video",mainTexture=atlas,renderQueue=4000};
                quad=GameObject.CreatePrimitive(PrimitiveType.Quad);
                quad.name="SHRINE feed video";
                UnityEngine.Object.Destroy(quad.GetComponent<Collider>());
                quad.layer=ShrineDomainIntroFx.VoidLayer;
                quad.transform.SetParent(cam.transform,false);
                quad.transform.localPosition=new Vector3(0f,0f,1.2f);
                quad.transform.localRotation=Quaternion.identity;
                quad.transform.localScale=new Vector3(2.4f,1.35f,1f);   // fills the view at 1.2 m
                // Sprites/Default ignores material tiling/offset (it showed the whole atlas): the frame is
                // chosen through this quad's own mesh UVs instead.
                MeshFilter mf=quad.GetComponent<MeshFilter>();
                mesh=UnityEngine.Object.Instantiate(mf.sharedMesh);mesh.name="SHRINE feed video quad";
                mf.sharedMesh=mesh;
                MeshRenderer r=quad.GetComponent<MeshRenderer>();
                r.sharedMaterial=mat;r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;r.receiveShadows=false;
                started=Time.unscaledTime;
                quad.AddComponent<ShrineFeedVideoDriver>();
                SetFrame(0);
            }
            catch(Exception e){Debug.LogWarning("[SHRINE Soul] Feed video: "+e.Message);End();}
        }
        internal static void Tick()
        {
            if(!quad||!mat)return;
            int f=Mathf.Min(Frames-1,Mathf.FloorToInt((Time.unscaledTime-started)*Fps));
            SetFrame(f);
        }
        private static void SetFrame(int f)
        {
            if(!mesh || f==shown)return;
            shown=f;
            int col=f%Cols,row=f/Cols;
            // Texture rows start at the bottom; the atlas was written top-down.
            float u0=col/(float)Cols,u1=(col+1)/(float)Cols;
            float v0=1f-(row+1)/(float)Rows,v1=1f-row/(float)Rows;
            // Unity's built-in quad: vertices (-.5,-.5),(.5,-.5),(-.5,.5),(.5,.5).
            Vector3[] vs=mesh.vertices;var uv=new Vector2[vs.Length];
            for(int i=0;i<vs.Length;i++)uv[i]=new Vector2(vs[i].x<0f?u0:u1,vs[i].y<0f?v0:v1);
            mesh.uv=uv;
        }
        internal static void End()
        {
            if(quad)UnityEngine.Object.Destroy(quad);
            if(mat)UnityEngine.Object.Destroy(mat);
            if(mesh)UnityEngine.Object.Destroy(mesh);
            mesh=null;shown=-1;
            quad=null;mat=null;started=-1f;
        }
        internal static float Elapsed{get{return started<0f?0f:Time.unscaledTime-started;}}
    }
    internal sealed class ShrineFeedVideoDriver:MonoBehaviour{private void LateUpdate(){ShrineFeedVideo.Tick();}}
}
