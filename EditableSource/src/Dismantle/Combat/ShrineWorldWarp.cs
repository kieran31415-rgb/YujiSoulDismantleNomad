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
        // R68: one per hand, so both hands can charge (and show) their own line at once.
        private static readonly Dictionary<RagdollHand,ShrineWorldWarp> byHand=new Dictionary<RagdollHand,ShrineWorldWarp>();
        private RagdollHand owner;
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
            if(!hand)return;
            ShrineWorldWarp current;
            if(!byHand.TryGetValue(hand,out current) || !current)
            {
                var go=new GameObject("SHRINE World Cutting Slash warp");
                current=go.AddComponent<ShrineWorldWarp>();
                current.owner=hand;
                current.Prepare();
                byHand[hand]=current;
            }
            current.hand=hand;current.over=Mathf.Clamp01(over);current.ready=ready;current.lastHold=Time.unscaledTime;
        }
        /// <summary>Removes this hand's line (every hand's when hand is null) unless it is already playing its release.</summary>
        internal static void End(RagdollHand hand=null)
        {
            foreach(RagdollHand h in new List<RagdollHand>(byHand.Keys))
            {
                if(hand && h!=hand)continue;
                ShrineWorldWarp w=byHand[h];
                if(w && !w.releasing)Destroy(w.gameObject);
                byHand.Remove(h);
            }
        }
        /// <summary>R48: the line IS the slash - on release it freezes where it is, flashes, opens into a thin black
        /// cut with white edges and fades (the space itself made the target, as in the manga panel).</summary>
        internal static void Release(RagdollHand hand)
        {
            ShrineWorldWarp current;
            if(!hand || !byHand.TryGetValue(hand,out current))return;
            byHand.Remove(hand);   // a new charge starts its own line
            if(!current)return;
            current.releasing=true;current.releasedAt=Time.unscaledTime;current.frozen=false;
        }
        private bool releasing,frozen;
        private float releasedAt;
        private Vector3 fEye,fForward,fAxis;private float fDistance,fReach;
        private const float ReleaseSeconds=.7f;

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
            if(!material){Destroy(gameObject);return;}
            if(releasing){DrawRelease();return;}
            if(Time.unscaledTime-lastHold>.12f){if(owner)End(owner);else Destroy(gameObject);return;}
            Camera cam=Camera.main;
            if(!cam)return;
            transform.position=Vector3.zero;transform.rotation=Quaternion.identity;
            Vector3 eye=cam.transform.position,forward=cam.transform.forward;
            // Same cut line the release will use.
            Vector3 axis=Vector3.zero;
            if(ShrineAppearanceSettings.AimHandSign && hand)axis=Vector3.ProjectOnPlane(Vector3.Cross(hand.PalmDir,forward),forward);
            if(axis.sqrMagnitude<.04f)axis=Vector3.Cross(Vector3.up,forward);
            axis.Normalize();
            // R47: just the white line - on the nearest enemy in your sights (slightly in front of them), else 6m out.
            float distance=EnemyDistance(eye,forward,axis);
            float reach=Mathf.Lerp(MinReach,MaxReach,Mathf.SmoothStep(0f,1f,over))*Mathf.Deg2Rad;
            v.Clear();c.Clear();t.Clear();
            for(int i=0;i<Samples;i++)
            {
                float th=Mathf.Lerp(-reach,reach,i/(float)(Samples-1));
                line[i]=eye+(forward*Mathf.Cos(th)+axis*Mathf.Sin(th))*distance;
            }
            Strip(eye,ready?.0009f:.0006f,new Color(1f,1f,1f,ready?.95f:Mathf.Lerp(.35f,.8f,over)));
            fEye=eye;fForward=forward;fAxis=axis;fDistance=distance;fReach=reach;
            mesh.Clear();mesh.SetVertices(v);mesh.SetColors(c);mesh.SetTriangles(t,0,true);
        }

        private void DrawRelease()
        {
            float age=Time.unscaledTime-releasedAt;
            if(age>=ReleaseSeconds){Destroy(gameObject);return;}
            Camera cam=Camera.main;
            Vector3 eye=cam?cam.transform.position:fEye;
            // Frozen in the world where it was cut (it no longer follows your head or hand).
            for(int i=0;i<Samples;i++)
            {
                float th=Mathf.Lerp(-fReach,fReach,i/(float)(Samples-1));
                line[i]=fEye+(fForward*Mathf.Cos(th)+fAxis*Mathf.Sin(th))*fDistance;
            }
            v.Clear();c.Clear();t.Clear();
            float open=Mathf.Clamp01((age-.04f)/.06f);
            float fade=1f-Mathf.Pow(Mathf.Clamp01((age-.12f)/(ReleaseSeconds-.12f)),2f);
            if(age<.04f)Strip(eye,.0016f,new Color(1f,1f,1f,1f));                       // the flash
            else
            {
                Strip(eye,Mathf.Lerp(.0016f,.0024f,open),new Color(1f,1f,1f,.95f*fade));  // white edges
                Strip(eye,Mathf.Lerp(.0002f,.0012f,open),new Color(0f,0f,0f,.97f*fade));  // the cut
            }
            mesh.Clear();mesh.SetVertices(v);mesh.SetColors(c);mesh.SetTriangles(t,0,true);
        }

        /// <summary>Distance to draw the line: just in front of the nearest living enemy the cut plane crosses
        /// within 12 degrees of the gaze, else the regular distance.</summary>
        internal static float EnemyDistance(Vector3 eye,Vector3 forward,Vector3 axis)
        {
            float best=float.MaxValue;
            List<Creature> all=Creature.allActive;
            if(all!=null)
                foreach(Creature cr in all)
                {
                    if(!cr || cr.isPlayer || cr.isKilled || !cr.gameObject.activeInHierarchy)continue;
                    Vector3 at=cr.ragdoll!=null && cr.ragdoll.targetPart?cr.ragdoll.targetPart.transform.position:cr.transform.position+Vector3.up*1.2f;
                    Vector3 rel=at-eye;
                    float along=Vector3.Dot(rel,forward);
                    if(along<1f)continue;
                    if(Vector3.Angle(forward,rel)>12f)continue;
                    float d=rel.magnitude;
                    if(d-.45f>=Distance)continue;   // R51: only an enemy nearer than the usual 6m pulls the line in
                    if(d<best)best=d;
                }
            return best<float.MaxValue?Mathf.Max(.8f,best-.45f):Distance;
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

        private void OnDestroy(){if(mesh)Destroy(mesh);if(owner && byHand.ContainsKey(owner) && byHand[owner]==this)byHand.Remove(owner);}
    }
}
