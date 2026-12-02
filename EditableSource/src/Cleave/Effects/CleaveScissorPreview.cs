using System.Collections.Generic;
using ThunderRoad;
using UnityEngine;

namespace CleaveNomad
{
    /// <summary>
    /// Optional Cleave preview ("Cleave Scissor Preview", Visuals): while Cleave's hand is on a target, a dashed
    /// cut line wraps all the way round what the cut would go through (the plane of your palm and fingers), and
    /// small scissors run round that loop, snipping along the dashes, like a cut-here line. It follows the hand
    /// every frame. Purely visual; Cleave cuts exactly as before.
    /// </summary>
    internal static class CleaveScissorPreview
    {
        private const int Samples=48;
        // More scissors at higher Visual Intensity (Regular 3, Impact 4, High VFX 6).
        private static int ScissorCount{get{int t=ShrineNomad.ShrineVfx.Tier;return t>=2?6:t>=1?4:3;}}
        private const float Gap=.006f,Lap=2.2f;   // offset from the skin; seconds per lap
        private static readonly List<Collider> body=new List<Collider>(64);
        private static readonly Vector3[] raw=new Vector3[Samples];
        private static readonly Vector3[] loop=new Vector3[Samples];
        private static readonly Vector3[] loopOut=new Vector3[Samples];
        private static float nextSample;private static Collider sampled;
        private static Mesh mesh;private static Material mat;private static int lastFrame=-1;
        private static readonly List<Vector3> v=new List<Vector3>(2048);
        private static readonly List<Color> c=new List<Color>(2048);
        private static readonly List<int> t=new List<int>(4096);

        internal static void Draw(Collider target,Vector3 point,Vector3 outward,Vector3 fingerAxis)
        {
            if(!ShrineNomad.ShrineDismantleVisibility.ScissorPreviewOn || !target || lastFrame==Time.frameCount)return;
            lastFrame=Time.frameCount;
            if(outward.sqrMagnitude<.01f)return;
            outward.Normalize();
            Vector3 line=Vector3.ProjectOnPlane(fingerAxis,outward);
            if(line.sqrMagnitude<1e-4f)line=Vector3.Cross(outward,Vector3.up);
            Vector3 n=Vector3.Cross(line.normalized,outward).normalized;   // the cut plane's normal
            if(Time.unscaledTime>=nextSample || sampled!=target){Sample(target,point,n);nextSample=Time.unscaledTime+.05f;sampled=target;}
            Build();
        }

        /// <summary>Wraps the WHOLE cross-section the cut would go through: every collider of the creature
        /// that the cut plane crosses (torso and arms, both legs, ...). Rays come in from outside toward the
        /// section's centre in the cut plane; the first surface each meets is kept, so the line hugs the
        /// outside of the body all the way round, sitting just on the skin.</summary>
        private static void Sample(Collider col,Vector3 point,Vector3 n)
        {
            body.Clear();
            RagdollPart part=col.GetComponentInParent<RagdollPart>();
            Creature creature=part&&part.ragdoll?part.ragdoll.creature:col.GetComponentInParent<Creature>();
            if(creature && creature.ragdoll!=null)
            {
                foreach(RagdollPart rp in creature.ragdoll.parts)
                {
                    if(!rp || rp.isSliced)continue;
                    foreach(Collider pc in rp.GetComponentsInChildren<Collider>())
                    {
                        if(!pc || !pc.enabled || pc.isTrigger || !pc.gameObject.activeInHierarchy)continue;
                        Bounds bb=pc.bounds;
                        // Only what the plane really crosses.
                        float reachN=Mathf.Abs(n.x)*bb.extents.x+Mathf.Abs(n.y)*bb.extents.y+Mathf.Abs(n.z)*bb.extents.z;
                        if(Mathf.Abs(Vector3.Dot(bb.center-point,n))>reachN)continue;
                        body.Add(pc);
                    }
                }
            }
            if(!body.Contains(col))body.Add(col);
            // The section's centre: the middle of the crossed colliders, in the plane.
            Bounds all=col.bounds;
            foreach(Collider bc in body)all.Encapsulate(bc.bounds);
            Vector3 centre=all.center;centre-=n*Vector3.Dot(centre-point,n);
            Vector3 a=Vector3.ProjectOnPlane(point-centre,n);
            if(a.sqrMagnitude<1e-6f)a=Vector3.Cross(n,Vector3.up);
            if(a.sqrMagnitude<1e-6f)a=Vector3.Cross(n,Vector3.right);
            a.Normalize();Vector3 b=Vector3.Cross(n,a);
            float reach=all.extents.magnitude*2f+.3f;
            for(int i=0;i<Samples;i++)
            {
                float th=i/(float)Samples*Mathf.PI*2f;
                Vector3 d=a*Mathf.Cos(th)+b*Mathf.Sin(th);
                Ray ray=new Ray(centre+d*reach,-d);
                float best=float.MaxValue;Vector3 hitAt=Vector3.zero;
                foreach(Collider bc in body)
                {
                    RaycastHit h;
                    if(bc.Raycast(ray,out h,reach) && h.distance<best){best=h.distance;hitAt=h.point;}
                }
                raw[i]=best<float.MaxValue?hitAt+d*Gap:(i>0?raw[i-1]:centre+d*(.06f+Gap));
                loopOut[i]=d;
            }
            // Light smoothing so it reads as one clean line round the body (no jitter between samples),
            // never pulled inside the skin (keep the outer of raw/smoothed along the ray).
            for(int i=0;i<Samples;i++)
            {
                Vector3 sm=(raw[(i+Samples-1)%Samples]+raw[i]*2f+raw[(i+1)%Samples])*.25f;
                float dr=Vector3.Dot(raw[i]-centre,loopOut[i]),ds=Vector3.Dot(sm-centre,loopOut[i]);
                loop[i]=ds>=dr?sm:raw[i];
            }
        }

        private static void Build()
        {
            Camera cam=Camera.main;if(!cam)return;
            Vector3 eye=cam.transform.position;
            v.Clear();c.Clear();t.Clear();
            float time=Time.unscaledTime;
            // Dashed cut line: 40 dashes marching slowly round (bolder and faster at higher Visual Intensity).
            float boost=ShrineNomad.ShrineVfx.Scale(1.15f,1.3f);
            const int Dashes=40;float march=time*.35f*boost;
            for(int k=0;k<Dashes;k++)
            {
                float u0=(k+march%1f)/Dashes,u1=u0+.55f/Dashes;
                Stroke(At(u0),At(u1),.0045f*boost,eye);
            }
            // Scissors running round the loop, snipping (blades open and close).
            int count=ScissorCount;
            for(int s=0;s<count;s++)
            {
                float u=(time/Lap+s/(float)count)%1f;
                Vector3 p=At(u),ahead=At(u+.01f);
                Vector3 tangent=(ahead-p).normalized;
                Vector3 nrm=Out(u);
                float snip=.5f+.5f*Mathf.Sin(time*14f+s*2f);
                Scissors(p,tangent,nrm,.05f*boost,snip,eye);
                if(snip<.06f)ShrineNomad.ShrineVfx.Snip(p+tangent*.05f*boost,nrm);
            }
            if(v.Count==0)return;
            if(!mat)mat=ShrineNomad.ShrineDomainShared.MakeMaterial("SHRINE cleave scissors",3160);
            if(!mesh){mesh=new Mesh{name="SHRINE cleave scissors"};mesh.MarkDynamic();}
            mesh.Clear(false);mesh.SetVertices(v);mesh.SetColors(c);mesh.SetTriangles(t,0,true);
            if(mat)Graphics.DrawMesh(mesh,Matrix4x4.identity,mat,0);
        }

        private static Vector3 At(float u)
        {
            u=((u%1f)+1f)%1f;float f=u*Samples;int i=Mathf.FloorToInt(f)%Samples;int j=(i+1)%Samples;
            return Vector3.Lerp(loop[i],loop[j],f-Mathf.Floor(f));
        }
        private static Vector3 Out(float u)
        {
            u=((u%1f)+1f)%1f;float f=u*Samples;int i=Mathf.FloorToInt(f)%Samples;int j=(i+1)%Samples;
            return Vector3.Lerp(loopOut[i],loopOut[j],f-Mathf.Floor(f)).normalized;
        }

        /// <summary>A black ink line with a thin white outline so it reads on any skin, facing the eye.</summary>
        private static void Stroke(Vector3 a,Vector3 b,float w,Vector3 eye)
        {
            Quad(a,b,w*1.9f,ShrineNomad.ShrineDismantleVisibility.Rim(new Color(.95f,.95f,.97f,.9f)),eye);
            Quad(a,b,w,ShrineNomad.ShrineDismantleVisibility.Core(new Color(0f,0f,0f,1f)),eye);
        }
        private static void Quad(Vector3 a,Vector3 b,float w,Color col,Vector3 eye)
        {
            Vector3 dir=b-a;if(dir.sqrMagnitude<1e-8f)return;
            Vector3 side=Vector3.Cross(dir,eye-(a+b)*.5f).normalized*w*.5f;
            int i=v.Count;
            v.Add(a-side);v.Add(a+side);v.Add(b+side);v.Add(b-side);
            c.Add(col);c.Add(col);c.Add(col);c.Add(col);
            t.Add(i);t.Add(i+1);t.Add(i+2);t.Add(i);t.Add(i+2);t.Add(i+3);
        }
        /// <summary>Line-art scissors lying on the skin: two looped handles behind, two crossing blades pointing
        /// along the loop; snip 0..1 opens and closes the blades.</summary>
        private static void Scissors(Vector3 pivot,Vector3 fwd,Vector3 up,float size,float snip,Vector3 eye)
        {
            Vector3 side=Vector3.Cross(up,fwd).normalized;
            float open=Mathf.Lerp(.08f,.42f,snip);
            for(int k=-1;k<=1;k+=2)
            {
                Vector3 bladeDir=(fwd*Mathf.Cos(open)+side*k*Mathf.Sin(open)).normalized;
                Vector3 tip=pivot+bladeDir*size;
                Stroke(pivot,tip,.0055f,eye);
                // Handle: arm back past the pivot to a small ring.
                Vector3 handleDir=(-fwd*Mathf.Cos(open)+side*k*Mathf.Sin(open)*1.6f).normalized;
                Vector3 ringCentre=pivot+handleDir*size*.55f;
                Stroke(pivot,ringCentre-handleDir*size*.18f,.0045f,eye);
                const int Ring=10;float r=size*.18f;
                for(int q=0;q<Ring;q++)
                {
                    float a0=q/(float)Ring*Mathf.PI*2f,a1=(q+1)/(float)Ring*Mathf.PI*2f;
                    Vector3 p0=ringCentre+(handleDir*Mathf.Cos(a0)+side*Mathf.Sin(a0))*r;
                    Vector3 p1=ringCentre+(handleDir*Mathf.Cos(a1)+side*Mathf.Sin(a1))*r;
                    Stroke(p0+up*.001f,p1+up*.001f,.004f,eye);
                }
            }
        }
    }
    /// <summary>
    /// Yuji Visuals: a landed Cleave is drawn as a scissor cut instead of the razor flash. A dashed cut-here
    /// line appears across the limb, a pair of scissors runs along it snipping, and the line it has passed
    /// turns into a solid ink cut, then everything fades. ~0.45s, purely visual.
    /// </summary>
    internal sealed class CleaveScissorCut : MonoBehaviour
    {
        private const float BaseRun=.24f,BaseLife=.46f;
        private Vector3 centre,along,outward;
        private float length,born,Run=BaseRun,Life=BaseLife,thick=1f;
        private Mesh mesh;private static Material mat;
        private readonly List<Vector3> v=new List<Vector3>(512);
        private readonly List<Color> c=new List<Color>(512);
        private readonly List<int> t=new List<int>(1024);
        private static int live;

        internal static void Spawn(Vector3 centre,Vector3 along,Vector3 outward,float length)
        {
            if(along.sqrMagnitude<1e-4f || outward.sqrMagnitude<1e-4f || length<=0f || live>=12)return;
            GameObject go=new GameObject("SHRINE Yuji scissor cut");
            CleaveScissorCut cut=go.AddComponent<CleaveScissorCut>();
            cut.centre=centre;cut.along=along.normalized;cut.outward=outward.normalized;
            // Impact / High VFX: like the regular Cleave flash, 80% longer and twice as long-lasting.
            bool impact=ShrineNomad.ShrineVfx.IsImpact;
            bool big=ShrineNomad.ShrineDismantleVisibility.BigCleave;
            cut.length=length*(impact?1.8f:1f)*(big?2f:1f);
            float life=(impact?2f:1f)*(big?2f:1f);
            cut.Run=BaseRun*life;cut.Life=BaseLife*life;cut.thick=big?2f:1f;
            cut.born=ShrineNomad.ShrineFocusTime.Now;
            live++;
        }
        private void OnDestroy(){live=Mathf.Max(0,live-1);if(mesh)Destroy(mesh);}

        private void LateUpdate()
        {
            float age=ShrineNomad.ShrineFocusTime.Now-born;
            if(age>=Life){Destroy(gameObject);return;}
            Camera cam=Camera.main;
            if(!cam)return;
            Vector3 eye=cam.transform.position;
            v.Clear();c.Clear();t.Clear();
            float fade=1f-Mathf.Clamp01((age-Run)/(Life-Run));
            fade*=fade;
            Vector3 a=centre-along*length*.5f+outward*.006f,b=centre+along*length*.5f+outward*.006f;
            float run=Mathf.Clamp01(age/Run);
            float boost=ShrineNomad.ShrineVfx.Scale(1.15f,1.3f)*thick;
            Color rim=ShrineNomad.ShrineDismantleVisibility.Rim(new Color(.95f,.95f,.97f,.9f*fade));
            Color ink=ShrineNomad.ShrineDismantleVisibility.Core(new Color(0f,0f,0f,fade));
            // The cut the scissors have already made: a solid ink line from a to the scissors.
            Vector3 head=Vector3.Lerp(a,b,run);
            if(run>.01f)
            {
                ShrineNomad.ShrineInk.EyeQuad(v,c,t,a,head,.009f*boost,.009f*boost,rim,eye);
                ShrineNomad.ShrineInk.EyeQuad(v,c,t,a,head,.0045f*boost,.0045f*boost,ink,eye);
            }
            // Still to cut: the dashed cut-here line.
            const int Dashes=14;
            for(int k=0;k<Dashes;k++)
            {
                float u0=k/(float)Dashes,u1=u0+.55f/Dashes;
                if(u1<=run)continue;
                u0=Mathf.Max(u0,run);
                Vector3 p0=Vector3.Lerp(a,b,u0),p1=Vector3.Lerp(a,b,u1);
                ShrineNomad.ShrineInk.EyeQuad(v,c,t,p0,p1,.0075f*boost,.0075f*boost,rim,eye);
                ShrineNomad.ShrineInk.EyeQuad(v,c,t,p0,p1,.0038f*boost,.0038f*boost,ink,eye);
            }
            // The scissors themselves, snipping fast as they run, then lingering open at the end.
            if(age<Life)
            {
                float snip=run<1f ? .5f+.5f*Mathf.Sin(age*48f) : .9f;
                ShrineNomad.ShrineInk.Scissors(v,c,t,head,along,outward,.07f*boost,snip,false,eye,ink,rim,true,8);
                if(run<1f && snip<.1f)ShrineNomad.ShrineVfx.Snip(head,outward);
            }
            if(v.Count==0)return;
            if(!mat)mat=ShrineNomad.ShrineDomainShared.MakeMaterial("SHRINE Yuji scissor cut",3165);
            if(!mat)return;
            if(!mesh){mesh=new Mesh{name="SHRINE Yuji scissor cut"};mesh.MarkDynamic();}
            mesh.Clear(false);mesh.SetVertices(v);mesh.SetColors(c);mesh.SetTriangles(t,0,true);
            Graphics.DrawMesh(mesh,Matrix4x4.identity,mat,0);
        }
    }
}
