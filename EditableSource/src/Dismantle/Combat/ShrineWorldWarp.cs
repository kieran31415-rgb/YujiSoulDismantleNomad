using System.Collections.Generic;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// R46: the space warping along the World Cutting Slash's line during the second charge (2.5s to 5s).
    /// It lies in exactly the plane the slash will cut - through your eyes, along your gaze, turned to the line of your
    /// hand - so it follows your hand as you aim. It starts as a short ripple and spreads out to the whole field of
    /// view by 5s, the bands shaking harder as it grows; at 5s a white hairline runs down its middle (ready).
    /// The warp is drawn as interleaved rippling bands of light and dark (a refraction shader cannot be shipped).
    /// </summary>
    internal sealed class ShrineWorldWarp : MonoBehaviour
    {
        private const float Distance=6f,MaxReach=80f,MinReach=6f;
        private const int Strands=6,Samples=64;
        private static ShrineWorldWarp current;
        private float over,lastHold;
        private bool ready;
        private RagdollHand hand;
        private Mesh mesh;
        private static Material material;
        private readonly List<Vector3> v=new List<Vector3>(Strands*Samples*4);
        private readonly List<Color> c=new List<Color>(Strands*Samples*4);
        private readonly List<int> t=new List<int>(Strands*Samples*12);
        private readonly Vector3[] line=new Vector3[Samples];

        /// <summary>Called every frame of the second charge.</summary>
        internal static void Hold(RagdollHand hand,float over,bool ready)
        {
            if(!current)
            {
                var go=new GameObject("SHRINE World Cutting Slash warp");
                current=go.AddComponent<ShrineWorldWarp>();
                current.Prepare();
            }
            current.hand=hand;current.over=Mathf.Clamp01(over);current.ready=ready;current.lastHold=Time.unscaledTime;
        }
        internal static void End(){if(current)Destroy(current.gameObject);current=null;}

        private void Prepare()
        {
            if(!material)
            {
                Shader shader=Shader.Find("Sprites/Default");
                if(!shader)shader=Shader.Find("Unlit/Transparent");
                if(shader){material=new Material(shader){name="SHRINE World warp",renderQueue=4008};material.mainTexture=Texture2D.whiteTexture;}
            }
            mesh=new Mesh{name="SHRINE World warp"};mesh.MarkDynamic();
            gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
            var r=gameObject.AddComponent<MeshRenderer>();
            r.sharedMaterial=material;r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;r.receiveShadows=false;
        }

        private void LateUpdate()
        {
            if(Time.unscaledTime-lastHold>.12f || !material){End();return;}
            Camera cam=Camera.main;
            if(!cam)return;
            transform.position=Vector3.zero;transform.rotation=Quaternion.identity;
            Vector3 eye=cam.transform.position,forward=cam.transform.forward;
            // Same cut line the release will use.
            Vector3 axis=Vector3.zero;
            if(ShrineAppearanceSettings.AimHandSign && hand)axis=Vector3.ProjectOnPlane(Vector3.Cross(hand.PalmDir,forward),forward);
            if(axis.sqrMagnitude<.04f)axis=Vector3.Cross(Vector3.up,forward);
            axis.Normalize();
            Vector3 normal=Vector3.Cross(forward,axis).normalized;
            float reach=Mathf.Lerp(MinReach,MaxReach,Mathf.SmoothStep(0f,1f,over))*Mathf.Deg2Rad;
            float time=Time.unscaledTime;
            float amp=Mathf.Lerp(.0025f,.011f,over);        // ripple height, radians
            float shake=Mathf.Lerp(.0004f,.0022f,over);      // violent jitter on top
            v.Clear();c.Clear();t.Clear();
            for(int s=0;s<Strands;s++)
            {
                float lane=(s-(Strands-1)*.5f)/(Strands*.5f);   // -1..1 across the band
                float phase=s*1.7f,freq=7f+s*1.3f,speed=9f+over*14f+s;
                for(int i=0;i<Samples;i++)
                {
                    float u=i/(float)(Samples-1);
                    float th=Mathf.Lerp(-reach,reach,u);
                    float edge=1f-Mathf.Pow(Mathf.Abs(u*2f-1f),2.5f);   // fades to nothing at the ends
                    float wave=Mathf.Sin(th*freq*6f+time*speed+phase)*.6f+Mathf.Sin(th*freq*13f-time*speed*1.6f+phase*2f)*.4f;
                    float off=(lane*amp*1.6f+wave*amp*edge+Random.Range(-1f,1f)*shake*edge);
                    Vector3 dir=forward*Mathf.Cos(th)+axis*Mathf.Sin(th);
                    line[i]=eye+(dir+normal*off)*Distance;
                }
                bool dark=(s&1)==0;
                float a=Mathf.Lerp(.12f,.42f,over)*(1f-.35f*Mathf.Abs(lane));
                Color col=dark?new Color(0f,0f,0f,a):new Color(1f,1f,1f,a*.8f);
                float width=Mathf.Lerp(.0006f,.0016f,over)*(1f-.3f*Mathf.Abs(lane));
                Strip(eye,width,col);
            }
            if(ready)
            {
                for(int i=0;i<Samples;i++)
                {
                    float th=Mathf.Lerp(-reach,reach,i/(float)(Samples-1));
                    line[i]=eye+(forward*Mathf.Cos(th)+axis*Mathf.Sin(th)+normal*Random.Range(-1f,1f)*.0004f)*Distance;
                }
                Strip(eye,.0007f,new Color(1f,1f,1f,.9f));
            }
            mesh.Clear();mesh.SetVertices(v);mesh.SetColors(c);mesh.SetTriangles(t,0,true);
        }

        /// <summary>The current polyline as a camera-facing strip of constant on-screen width.</summary>
        private void Strip(Vector3 eye,float angle,Color col)
        {
            for(int i=0;i<Samples-1;i++)
            {
                Vector3 a=line[i],b=line[i+1];
                float fadeA=1f-Mathf.Pow(Mathf.Abs(i/(float)(Samples-1)*2f-1f),3f),fadeB=1f-Mathf.Pow(Mathf.Abs((i+1)/(float)(Samples-1)*2f-1f),3f);
                Vector3 side=Vector3.Cross(b-a,(a+b)*.5f-eye);
                if(side.sqrMagnitude<1e-10f)continue;
                side.Normalize();
                float wa=Vector3.Distance(a,eye)*angle,wb=Vector3.Distance(b,eye)*angle;
                int k=v.Count;
                v.Add(a-side*wa);v.Add(a+side*wa);v.Add(b+side*wb);v.Add(b-side*wb);
                Color ca=col;ca.a*=fadeA;Color cb=col;cb.a*=fadeB;
                c.Add(ca);c.Add(ca);c.Add(cb);c.Add(cb);
                t.Add(k);t.Add(k+1);t.Add(k+2);t.Add(k);t.Add(k+2);t.Add(k+3);
                t.Add(k);t.Add(k+2);t.Add(k+1);t.Add(k);t.Add(k+3);t.Add(k+2);
            }
        }

        private void OnDestroy(){if(mesh)Destroy(mesh);if(current==this)current=null;}
    }
}
