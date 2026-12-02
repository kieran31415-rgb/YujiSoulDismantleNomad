using System.Collections.Generic;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// R64: the Waffle's preview. With the World Cutting Slash charged, holding the trigger spreads its white line
    /// into a grid over 4 seconds: rows and columns 1.5m apart grow outward from the line until the grid is 60x60m.
    /// It is drawn as the cross-section of the cuts at the same distance as the World Cutting Slash's line (in front of
    /// the nearest enemy in your sights, else 6m), so every hole you see is the size the cut will leave. When it is let
    /// go it freezes, flashes and opens into black cuts with white edges, like the World Cutting Slash's line.
    /// </summary>
    internal sealed class ShrineWorldWaffle : MonoBehaviour
    {
        private const int Pieces=10;
        // R68: one per hand, so both hands can charge (and show) their own line at once.
        private static readonly Dictionary<RagdollHand,ShrineWorldWaffle> byHand=new Dictionary<RagdollHand,ShrineWorldWaffle>();
        private RagdollHand owner;
        private static Material material;
        private float over,lastHold;
        private bool ready,releasing;
        private float releasedAt;
        private RagdollHand hand;
        private Mesh mesh;
        private Vector3 fEye,fForward,fAxis;private float fDistance,fExtent;
        private readonly List<Vector3> v=new List<Vector3>(8192);
        private readonly List<Color> c=new List<Color>(8192);
        private readonly List<int> t=new List<int>(24576);
        private const float ReleaseSeconds=.75f;

        /// <summary>Called every frame while it charges (over 0..1) and while it is held charged.</summary>
        internal static void Hold(RagdollHand hand,float over,bool ready)
        {
            if(!hand)return;
            ShrineWorldWaffle current;
            if(!byHand.TryGetValue(hand,out current) || !current)
            {
                var go=new GameObject("SHRINE Waffle grid");
                current=go.AddComponent<ShrineWorldWaffle>();
                current.owner=hand;
                current.Prepare();
                byHand[hand]=current;
            }
            current.hand=hand;current.over=Mathf.Clamp01(over);current.ready=ready;current.lastHold=Time.unscaledTime;
        }
        internal static void End(RagdollHand hand=null)
        {
            foreach(RagdollHand h in new List<RagdollHand>(byHand.Keys))
            {
                if(hand && h!=hand)continue;
                ShrineWorldWaffle w=byHand[h];
                if(w && !w.releasing)Destroy(w.gameObject);
                byHand.Remove(h);
            }
        }
        internal static void Release(RagdollHand hand)
        {
            ShrineWorldWaffle current;
            if(!hand || !byHand.TryGetValue(hand,out current))return;
            byHand.Remove(hand);
            if(!current)return;
            current.releasing=true;current.releasedAt=Time.unscaledTime;
        }

        private void Prepare()
        {
            if(!material)
            {
                Shader shader=Shader.Find("Sprites/Default");
                if(!shader)shader=Shader.Find("Unlit/Transparent");
                if(shader){material=new Material(shader){name="SHRINE Waffle grid",renderQueue=4008};material.mainTexture=Texture2D.whiteTexture;}
            }
            mesh=new Mesh{name="SHRINE Waffle grid"};mesh.MarkDynamic();
            mesh.indexFormat=UnityEngine.Rendering.IndexFormat.UInt32;
            gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
            var r=gameObject.AddComponent<MeshRenderer>();
            r.sharedMaterial=material;r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;r.receiveShadows=false;
        }

        private void LateUpdate()
        {
            if(!material){Destroy(gameObject);return;}
            transform.position=Vector3.zero;transform.rotation=Quaternion.identity;
            Camera cam=Camera.main;
            if(releasing){DrawRelease(cam);return;}
            if(Time.unscaledTime-lastHold>.12f){if(owner)End(owner);else Destroy(gameObject);return;}
            if(!cam)return;
            Vector3 eye=cam.transform.position,forward=cam.transform.forward;
            Vector3 axis=Vector3.zero;
            if(ShrineAppearanceSettings.AimHandSign && hand)axis=Vector3.ProjectOnPlane(Vector3.Cross(hand.PalmDir,forward),forward);
            if(axis.sqrMagnitude<.04f)axis=Vector3.Cross(Vector3.up,forward);
            axis.Normalize();
            float distance=ShrineWorldWarp.EnemyDistance(eye,forward,axis);
            // Grows from the World Cutting Slash's single line out to the full 60x60m.
            float extent=Mathf.Lerp(ShrineWorldSlash.WaffleSpacing,ShrineWorldSlash.WaffleHalf,Mathf.SmoothStep(0f,1f,over));
            fEye=eye;fForward=forward;fAxis=axis;fDistance=distance;fExtent=extent;
            v.Clear();c.Clear();t.Clear();
            float alpha=ready?.9f:Mathf.Lerp(.45f,.8f,over);
            Grid(eye,eye,forward,axis,distance,extent,ready?.0008f:.0006f,new Color(1f,1f,1f,alpha));
            Upload();
        }

        private void DrawRelease(Camera cam)
        {
            float age=Time.unscaledTime-releasedAt;
            if(age>=ReleaseSeconds){Destroy(gameObject);return;}
            Vector3 eye=cam?cam.transform.position:fEye;
            v.Clear();c.Clear();t.Clear();
            float open=Mathf.Clamp01((age-.04f)/.06f);
            float fade=1f-Mathf.Pow(Mathf.Clamp01((age-.12f)/(ReleaseSeconds-.12f)),2f);
            if(age<.04f)Grid(eye,fEye,fForward,fAxis,fDistance,fExtent,.0014f,new Color(1f,1f,1f,1f));   // the flash
            else
            {
                Grid(eye,fEye,fForward,fAxis,fDistance,fExtent,Mathf.Lerp(.0014f,.002f,open),new Color(1f,1f,1f,.9f*fade));
                Grid(eye,fEye,fForward,fAxis,fDistance,fExtent,Mathf.Lerp(.0002f,.001f,open),new Color(0f,0f,0f,.97f*fade));
            }
            Upload();
        }

        /// <summary>The grid's rows and columns at distance in front of from, out to extent either side.</summary>
        private void Grid(Vector3 viewer,Vector3 from,Vector3 forward,Vector3 axis,float distance,float extent,float angle,Color col)
        {
            Vector3 up=Vector3.Cross(forward,axis).normalized;
            Vector3 centre=from+forward*distance;
            int steps=Mathf.RoundToInt(ShrineWorldSlash.WaffleHalf/ShrineWorldSlash.WaffleSpacing);
            for(int i=-steps;i<=steps;i++)
            {
                float o=i*ShrineWorldSlash.WaffleSpacing;
                if(Mathf.Abs(o)>extent+.01f)continue;
                // Rows and columns near the growing edge fade in.
                float edge=Mathf.Clamp01((extent-Mathf.Abs(o))/ShrineWorldSlash.WaffleSpacing+.35f);
                Color k=col;k.a*=edge;
                Line(viewer,centre+up*o,axis,extent,angle,k);
                Line(viewer,centre+axis*o,up,extent,angle,k);
            }
        }

        /// <summary>A straight line through mid along dir, half long, as a camera-facing strip of constant on-screen
        /// width that fades out at its ends.</summary>
        private void Line(Vector3 viewer,Vector3 mid,Vector3 dir,float half,float angle,Color col)
        {
            for(int i=0;i<Pieces;i++)
            {
                float ua=i/(float)Pieces*2f-1f,ub=(i+1)/(float)Pieces*2f-1f;
                Vector3 a=mid+dir*(ua*half),b=mid+dir*(ub*half);
                Vector3 side=Vector3.Cross(b-a,(a+b)*.5f-viewer);
                if(side.sqrMagnitude<1e-10f)continue;
                side.Normalize();
                float wa=Vector3.Distance(a,viewer)*angle,wb=Vector3.Distance(b,viewer)*angle;
                Color ca=col;ca.a*=1f-Mathf.Pow(Mathf.Abs(ua),4f);
                Color cb=col;cb.a*=1f-Mathf.Pow(Mathf.Abs(ub),4f);
                int k=v.Count;
                v.Add(a-side*wa);v.Add(a+side*wa);v.Add(b+side*wb);v.Add(b-side*wb);
                c.Add(ca);c.Add(ca);c.Add(cb);c.Add(cb);
                t.Add(k);t.Add(k+1);t.Add(k+2);t.Add(k);t.Add(k+2);t.Add(k+3);
                t.Add(k);t.Add(k+2);t.Add(k+1);t.Add(k);t.Add(k+3);t.Add(k+2);
            }
        }

        private void Upload(){mesh.Clear();mesh.SetVertices(v);mesh.SetColors(c);mesh.SetTriangles(t,0,true);}

        private void OnDestroy(){if(mesh)Destroy(mesh);if(owner && byHand.ContainsKey(owner) && byHand[owner]==this)byHand.Remove(owner);}
    }
}
