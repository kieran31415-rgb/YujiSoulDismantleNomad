using System.Collections.Generic;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// Black cut lines left in the world by Dismantle: a slash that hits a wall leaves a line of
    /// exactly its own length and thickness along its cut axis (many small marks from a Weak
    /// barrage, one long gash from a Karate chop); a slash that runs along the floor cuts a line
    /// along its path. One combined mesh, one draw call, oldest scars recycled, all fade out.
    /// </summary>
    internal static class ShrineTerrainScars
    {
        private sealed class Scar{internal Vector3 a,b,n;internal float width,born;internal bool flat,capA,capB;}
        private const int Max=1400;
        private const float Life=40f,FadeTime=6f;
        private static readonly List<Scar> scars=new List<Scar>(Max);
        private static Mesh mesh;private static Material mat;
        private static readonly List<Vector3> v=new List<Vector3>(Max*6);
        private static readonly List<Color> c=new List<Color>(Max*6);
        private static readonly List<int> t=new List<int>(Max*12);
        private static int builtFrame=-1;
        private static GameObject driver;

        /// <summary>Only static level geometry takes scars: nothing with a rigidbody (weapons, props),
        /// no items, creatures or player parts.</summary>
        internal static bool Scarrable(Collider c)
        {
            if(!c || c.isTrigger || !c.enabled)return false;
            if(c.attachedRigidbody)return false;
            if(c.GetComponentInParent<Item>() || c.GetComponentInParent<Creature>() || c.GetComponentInParent<RagdollPart>())return false;
            if(c.GetComponentInParent<Player>())return false;
            return ShrineCollisionResolver.IsWorld(c);
        }

        /// <summary>A straight cut of `length` along `axis` centred on `point`, lying on the surface.</summary>
        internal static void Line(Vector3 point,Vector3 normal,Vector3 axis,float length,float width)
        {
            if(normal.sqrMagnitude<.01f)return;
            // Visual Intensity: deeper, longer gashes at Impact / High VFX.
            length*=ShrineVfx.Scale(1.08f,1.15f);
            width*=ShrineVfx.Scale(1.25f,1.5f);
            normal.Normalize();
            axis=Vector3.ProjectOnPlane(axis,normal);
            if(axis.sqrMagnitude<.01f)axis=Vector3.Cross(normal,Vector3.up);
            if(axis.sqrMagnitude<.01f)axis=Vector3.Cross(normal,Vector3.right);
            axis.Normalize();
            Add(point-axis*length*.5f,point+axis*length*.5f,normal,width);
        }

        /// <summary>A segment of a cut running along the ground.</summary>
        internal static void Segment(Vector3 a,Vector3 b,Vector3 normal,float width)
        {
            if((b-a).sqrMagnitude<.0004f)return;
            width*=ShrineVfx.Scale(1.2f,1.4f);
            Add(a,b,normal.sqrMagnitude>.01f?normal.normalized:Vector3.up,width);
        }

        /// <summary>R52: one piece of a continuous cut - an even-width band (no lens taper), so a chain of them
        /// reads as one unbroken line; only the chain's two ends come to a point.</summary>
        internal static void Ribbon(Vector3 a,Vector3 b,Vector3 normal,float width,bool capA,bool capB)
        {
            if((b-a).sqrMagnitude<.0004f || normal.sqrMagnitude<.01f)return;
            width*=ShrineVfx.Scale(1.25f,1.5f);
            Add(a,b,normal.normalized,width,true,capA,capB);
        }

        private static void Add(Vector3 a,Vector3 b,Vector3 n,float width,bool flat=false,bool capA=false,bool capB=false)
        {
            Ensure();
            // Never in the player's face.
            Camera cam=Camera.main;
            if(cam && ((a+b)*.5f-cam.transform.position).sqrMagnitude<.64f)return;
            if(scars.Count>=Max)scars.RemoveAt(0);
            scars.Add(new Scar{a=a+n*.012f,b=b+n*.012f,n=n,width=Mathf.Max(.012f,width),born=Time.time,flat=flat,capA=capA,capB=capB});
            builtFrame=-1;
        }

        private static void Ensure()
        {
            if(driver)return;
            driver=new GameObject("SHRINE terrain scars");
            Object.DontDestroyOnLoad(driver);
            driver.AddComponent<ShrineTerrainScarDriver>();
        }

        internal static void Clear(){scars.Clear();builtFrame=-1;}

        /// <summary>An even band from a to b (overlapping its neighbours a little so joints never gap); a capped end
        /// tapers to a point beyond the end.</summary>
        private static void Band(Scar s,Vector3 dir,float len,Vector3 side,float alpha)
        {
            Color core=new Color(0f,0f,0f,.97f*alpha),rim=new Color(.08f,.05f,.04f,0f);
            float w=s.width;
            Vector3 a=s.a-dir*(s.capA?0f:w*.5f),b=s.b+dir*(s.capB?0f:w*.5f);
            Vector3 inner=side*.7f,outer=side*1.6f;
            int i=v.Count;
            v.Add(a+inner);v.Add(b+inner);v.Add(b-inner);v.Add(a-inner);          // core
            v.Add(a+outer);v.Add(b+outer);v.Add(b-outer);v.Add(a-outer);          // soft rim
            c.Add(core);c.Add(core);c.Add(core);c.Add(core);c.Add(rim);c.Add(rim);c.Add(rim);c.Add(rim);
            t.Add(i);t.Add(i+1);t.Add(i+2);t.Add(i);t.Add(i+2);t.Add(i+3);
            t.Add(i+4);t.Add(i+5);t.Add(i+1);t.Add(i+4);t.Add(i+1);t.Add(i);
            t.Add(i+3);t.Add(i+2);t.Add(i+6);t.Add(i+3);t.Add(i+6);t.Add(i+7);
            if(s.capA)Tip(a,-dir,inner,outer,w,core,rim);
            if(s.capB)Tip(b,dir,inner,outer,w,core,rim);
        }
        private static void Tip(Vector3 at,Vector3 dir,Vector3 inner,Vector3 outer,float w,Color core,Color rim)
        {
            int i=v.Count;
            Vector3 point=at+dir*Mathf.Max(.25f,w*6f);
            v.Add(at+inner);v.Add(at-inner);v.Add(point);v.Add(at+outer);v.Add(at-outer);
            c.Add(core);c.Add(core);c.Add(core);c.Add(rim);c.Add(rim);
            t.Add(i);t.Add(i+1);t.Add(i+2);
            t.Add(i+3);t.Add(i);t.Add(i+2);t.Add(i+1);t.Add(i+4);t.Add(i+2);
        }

        internal static void Draw()
        {
            if(scars.Count==0)return;
            if(!mat)mat=ShrineDomainShared.MakeMaterial("SHRINE terrain scars",2460);
            if(!mat)return;
            float now=Time.time;
            scars.RemoveAll(s=>now-s.born>Life);
            if(scars.Count==0)return;
            if(!mesh){mesh=new Mesh{name="SHRINE terrain scars"};mesh.MarkDynamic();}
            v.Clear();c.Clear();t.Clear();
            foreach(Scar s in scars)
            {
                float alpha=1f-Mathf.Clamp01((now-s.born-(Life-FadeTime))/FadeTime);
                // A fresh cut opens over a few frames, then stays.
                float open=Mathf.Clamp01((now-s.born)/.06f);
                Vector3 dir=s.b-s.a;float len=dir.magnitude;if(len<1e-4f)continue;
                dir/=len;
                Vector3 side=Vector3.Cross(s.n,dir).normalized*(s.width*.5f*open);
                Vector3 mid=(s.a+s.b)*.5f;
                int i=v.Count;
                if(s.flat){Band(s,dir,len,side,alpha);continue;}
                // Lens-shaped gash: sharp ends, widest in the middle; black core, dark brown rim.
                // R46: environmental cuts keep their dark colour whatever the Slash Colour (Pure White too).
                Color core=new Color(0f,0f,0f,.97f*alpha),rim=new Color(.08f,.05f,.04f,.0f);
                v.Add(s.a);v.Add(mid+side*1.6f);v.Add(mid+side*.7f);v.Add(s.b);v.Add(mid-side*.7f);v.Add(mid-side*1.6f);
                c.Add(core);c.Add(rim);c.Add(core);c.Add(core);c.Add(core);c.Add(rim);
                v.Add(Vector3.Lerp(s.a,mid,.5f)+side*.45f);c.Add(core);
                v.Add(Vector3.Lerp(mid,s.b,.5f)+side*.45f);c.Add(core);
                v.Add(Vector3.Lerp(mid,s.b,.5f)-side*.45f);c.Add(core);
                v.Add(Vector3.Lerp(s.a,mid,.5f)-side*.45f);c.Add(core);
                // core fan: a, q1, m+, q2, b, q3, m-, q4
                int a=i,mo=i+1,mp=i+2,b=i+3,mm=i+4,mo2=i+5,q1=i+6,q2=i+7,q3=i+8,q4=i+9;
                t.Add(a);t.Add(q1);t.Add(q4);
                t.Add(q1);t.Add(mp);t.Add(mm);t.Add(q1);t.Add(mm);t.Add(q4);
                t.Add(mp);t.Add(q2);t.Add(q3);t.Add(mp);t.Add(q3);t.Add(mm);
                t.Add(q2);t.Add(b);t.Add(q3);
                // soft rim
                t.Add(a);t.Add(mo);t.Add(q1);t.Add(q1);t.Add(mo);t.Add(mp);t.Add(mp);t.Add(mo);t.Add(q2);t.Add(q2);t.Add(mo);t.Add(b);
                t.Add(a);t.Add(q4);t.Add(mo2);t.Add(q4);t.Add(mm);t.Add(mo2);t.Add(mm);t.Add(q3);t.Add(mo2);t.Add(q3);t.Add(b);t.Add(mo2);
            }
            mesh.Clear();
            if(v.Count>0)
            {
                mesh.SetVertices(v);mesh.SetColors(c);mesh.SetTriangles(t,0,true);
                Graphics.DrawMesh(mesh,Matrix4x4.identity,mat,0);
            }
        }
    }

    internal sealed class ShrineTerrainScarDriver:MonoBehaviour
    {
        private Level level;
        private void LateUpdate()
        {
            if(level!=Level.current){level=Level.current;ShrineTerrainScars.Clear();}
            ShrineTerrainScars.Draw();
        }
    }
}
