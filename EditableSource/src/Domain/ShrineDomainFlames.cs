using System;
using ThunderRoad;
using UnityEngine;
using UnityEngine.Rendering;

namespace ShrineNomad
{
    /// <summary>Domain-only fire renderer built on the existing R2 living-flame
    /// generator (ShrineFurnaceFlow). Hand ignition matches the normal Furnace; the
    /// arrow is the VIOLENT variant: shaking, oversized, with dozens of loose,
    /// thrashing tongues thrown off in every direction. World-space geometry,
    /// object sits at the origin, one mesh, one draw call.</summary>
    internal sealed class ShrineDomainFlames : MonoBehaviour
    {
        private readonly ShrineFurnaceGeometry geo=new ShrineFurnaceGeometry();
        private Mesh mesh;
        private MeshRenderer display;
        private Material material;
        private int frame=-1;
        private const int Samples=12;

        internal static ShrineDomainFlames Create()
        {
            GameObject go=new GameObject("SHRINE domain flames");
            ShrineDomainFlames f=go.AddComponent<ShrineDomainFlames>();
            f.Init();
            return f;
        }
        private void Init()
        {
            material=ShrineDomainShared.MakeMaterial("SHRINE domain flame",3110);
            if(material==null)return;
            mesh=new Mesh{name="SHRINE domain flame"};mesh.MarkDynamic();
            gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
            display=gameObject.AddComponent<MeshRenderer>();
            display.sharedMaterial=material;
            display.shadowCastingMode=ShadowCastingMode.Off;display.receiveShadows=false;
            display.lightProbeUsage=LightProbeUsage.Off;display.reflectionProbeUsage=ReflectionProbeUsage.Off;
            display.enabled=false;
        }
        internal void Begin()
        {
            if(material==null)return;
            geo.Clear(Vector3.zero);
            Camera cam=Camera.main;
            geo.hasEye=cam;if(cam)geo.eye=cam.transform.position;
            geo.highlight=1f;geo.emission=1.15f;
            // The same layered fire palette the regular Furnace uses, so the domain fire has the same
            // dark red / orange / yellow-white banding instead of one flat yellow.
            geo.anime=true;
            frame=Time.frameCount;
        }

        // Scratch arrays for the beam strips (no per-frame allocation).
        private readonly Vector3[] sp=new Vector3[16];
        private readonly float[] sw=new float[16],sc=new float[16];
        private readonly Color[] scol=new Color[16];

        internal static bool FingerTip(RagdollHand.Finger f,Vector3 palm,out Vector3 tip,out Vector3 dir)
        {
            tip=palm;dir=Vector3.up;
            if(f==null||f.distal==null||f.intermediate==null||!f.distal.mesh||!f.intermediate.mesh)return false;
            Vector3 bone=f.distal.mesh.position;
            Vector3 d=bone-f.intermediate.mesh.position;
            if(d.sqrMagnitude<.000001f||(bone-palm).sqrMagnitude>.0625f)return false;
            dir=d.normalized;tip=bone+dir*.016f;
            return true;
        }

        /// <summary>Sukuna's palm ignition from the reference clip, driven by `palm` (0..1, how long both
        /// Furnaces have been held). First the palm and every finger joint light up as glowing red-orange
        /// dots; then fire sprouts from the fingertips and the palm and finally wraps the whole hand.
        /// `heat` (0..1) is the later debris heating, which swells the fire and adds the white-hot orb.</summary>
        internal void PalmHeat(RagdollHand hand,float now,float palm,float heat)
        {
            if(material==null||!hand||palm<=.01f)return;
            Vector3 centre=ShrineDomainShared.Palm(hand);
            Vector3 normal=hand.PalmDir;if(normal.sqrMagnitude<.2f)normal=hand.transform.up;normal.Normalize();
            Vector3 across=hand.transform.right;
            Vector3 fingers=hand.PointDir;if(fingers.sqrMagnitude<.2f)fingers=hand.transform.forward;fingers.Normalize();
            float glow=ShrineDomainShared.Smooth(palm/.45f);                 // stage 1: dots
            float fire=ShrineDomainShared.Smooth((palm-.35f)/.65f);          // stage 2: flames
            float flicker=.8f+.2f*Mathf.Sin(now*21f+centre.x*7f);
            Color hot=ShrineFurnaceFlow.Heat(.62f,1.1f),deep=ShrineFurnaceFlow.Heat(.18f,1.1f);
            // Glowing spot in the middle of the palm.
            geo.Disc(centre+normal*.012f,normal,.030f+.030f*glow+.02f*fire,hot,deep,.95f*glow*flicker);
            RagdollHand.Finger[] all={hand.fingerThumb,hand.fingerIndex,hand.fingerMiddle,hand.fingerRing,hand.fingerLittle};
            for(int i=0;i<all.Length;i++)
            {
                Vector3 tip,dir;
                if(!FingerTip(all[i],centre,out tip,out dir))continue;
                // The clip's dots sit on the finger joints: one on the middle joint, one on the tip.
                Vector3 joint=Vector3.Lerp(centre,tip,.55f);
                float stagger=Mathf.Clamp01(glow*1.6f-i*.12f);
                geo.Disc(joint+normal*.008f,normal,.014f+.006f*glow,hot,deep,.9f*stagger);
                geo.Disc(tip+normal*.006f,normal,.016f+.007f*glow,hot,deep,.95f*stagger*flicker);
                if(fire>.02f)
                {
                    // A flame lick off each fingertip, growing as the palm catches.
                    Vector3 up=(dir*.55f+normal*.35f+Vector3.up*.55f).normalized;
                    float len=(.10f+.16f*ShrineFurnaceFlow.Hash(i*5+2))*(.3f+.7f*fire)*(1f+.5f*heat);
                    ShrineFurnaceFlow.Tongue(geo,tip,up,len,.020f+.010f*fire,.7f+.1f*i,i*.21f,i*3.7f+(hand.side.ToString()=="Left"?0f:50f),
                        now,.035f,.06f,(i-2)*.04f,.46f,Mathf.Clamp01(fire*1.2f),1.15f,Samples-2);
                }
            }
            if(fire>.02f)
                ShrineFurnaceFlow.Ignition(geo,centre,normal,across,fingers,now,
                    Mathf.Clamp01(fire*(.75f+.25f*heat)),1.15f,Samples);
            if(heat>.35f)
                ShrineFurnaceFlow.Orb(geo,centre+normal*.06f,normal,now,
                    .05f+.09f*heat,Mathf.Clamp01(.4f+heat),0f,1.2f,Samples,geo.eye);
        }

        /// <summary>The domain's own fire arrow, drawn after the clip's: one long, thin, white-hot lance
        /// of fire held between the hands, a deep red glow around it, flame spikes standing up off it like
        /// the torches along its length, a pointed head, and loose sparks and tongues thrown off.
        /// charge = seconds held; it keeps swelling and shaking until the hands let go.</summary>
        /// <summary>a = FRONT hand (holds the arrow), b = DRAW hand (pulled back like the base Furnace bow), draw = hand separation in metres.</summary>
        internal void FireArrow(Vector3 a,Vector3 b,Vector3 aim,float now,float charge,float draw,RagdollHand frontHand=null)
        {
            if(material==null)return;
            Vector3 iTip=a,mTip=a,d;bool tips=false;
            if(frontHand && frontHand.fingerIndex!=null && frontHand.fingerMiddle!=null &&
               FingerTip(frontHand.fingerIndex,a,out iTip,out d) && FingerTip(frontHand.fingerMiddle,a,out mTip,out d))tips=true;
            // Domain Furnace arrow: 1.5x the former size.
            ShrineFlameArrow.Build(geo,a,b,aim,now,charge,draw,tips,iTip,mTip,1.5f);
        }

        /// <summary>R56: the Domain Furnace arrow once loosed - your launched-arrow look (the regular Furnace's in-flight
        /// lance, ShrineFurnaceVisuals.DrawArrow) at the domain arrow's 1.5x size, head at `tip`. Its tail never
        /// reaches back past where it was let go (so it does not flash through your head as it leaves).</summary>
        internal void FlyingArrow(Vector3 tip,Vector3 axis,float travelled,float now)
        {
            if(material==null)return;
            axis=axis.sqrMagnitude>1e-6f?axis.normalized:Vector3.forward;
            const float k=1.5f/.8f;
            float len=Mathf.Min(1.39f*k,.45f+travelled);
            ShrineFlameArrow.Build(geo,tip-axis*(.06f*k),tip-axis*(.06f*k+len),axis,now,1.5f,.6f,false,tip,tip,1.5f,true);
        }

        private void LateUpdate()
        {
            if(material==null||frame!=Time.frameCount){if(display)display.enabled=false;return;}
            int n=geo.vertices.Count;
            if(n==0){display.enabled=false;return;}
            mesh.Clear(false);
            mesh.SetVertices(geo.vertices);mesh.SetColors(geo.colors);mesh.SetTriangles(geo.triangles,0,true);
            display.enabled=true;
        }
        private void OnDestroy(){if(mesh)Destroy(mesh);}
    }
}
