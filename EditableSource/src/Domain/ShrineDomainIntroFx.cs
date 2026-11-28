using System.Collections.Generic;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// The domain opening after the reference (Sukuna's domain expansion), played in real time while the
    /// world runs at 1%:
    ///  ink   - black ink erupts from behind the caster's head: ragged, spiky tendrils swirl outward
    ///          chaotically, thicken and swallow the view;
    ///  void  - the cameras then show only the caster and the domain: a true black void;
    ///  vortex- pale blade-like shapes spiral in on the shrine's spot and bulge up into a mound,
    ///          out of which the shrine rises (mouth / skulls handled by ShrineDomainModel);
    ///  return- the world comes back.
    /// </summary>
    internal sealed class ShrineDomainIntroFx
    {
        private Mesh ink,vortex;private Material inkMat,vortexMat;
        private readonly List<Vector3> v=new List<Vector3>(16384);
        private readonly List<Color> c=new List<Color>(16384);
        private readonly List<int> t=new List<int>(24576);
        private readonly Vector3[] pts=new Vector3[32];
        private readonly float[] wid=new float[32];
        private Vector3 inkOrigin,inkBack,vortexAt;private float vortexRadius;

        // ---------- void: the cameras render only the caster and the domain ----------
        private struct CamState{internal Camera cam;internal int mask;internal CameraClearFlags clear;internal Color bg;}
        private readonly List<CamState> saved=new List<CamState>();
        internal static int VoidLayer{get{return voidLayer>=0?voidLayer:(voidLayer=FindLayer());}}
        private static int voidLayer=-1;
        private static int FindLayer()
        {
            for(int i=31;i>=8;i--)if(string.IsNullOrEmpty(LayerMask.LayerToName(i)))return i;
            return GameManager.GetLayer(LayerName.ObjectViewer);
        }
        internal bool VoidOn{get{return saved.Count>0;}}
        internal void EnterVoid()
        {
            if(VoidOn)return;
            int keep=(1<<VoidLayer)|(1<<GameManager.GetLayer(LayerName.Avatar))|(1<<GameManager.GetLayer(LayerName.PlayerHandAndFoot))|
                     (1<<GameManager.GetLayer(LayerName.Highlighter));
            foreach(Camera cam in Object.FindObjectsOfType<Camera>())
            {
                if(!cam || cam.cameraType!=CameraType.Game || !cam.enabled)continue;
                saved.Add(new CamState{cam=cam,mask=cam.cullingMask,clear=cam.clearFlags,bg=cam.backgroundColor});
                cam.cullingMask=keep;cam.clearFlags=CameraClearFlags.SolidColor;cam.backgroundColor=Color.black;
            }
        }
        internal void ExitVoid()
        {
            foreach(CamState s in saved)if(s.cam){s.cam.cullingMask=s.mask;s.cam.clearFlags=s.clear;s.cam.backgroundColor=s.bg;}
            saved.Clear();
        }

        // ---------- ink ----------
        internal void BeginInk(Vector3 headPos,Vector3 lookForward)
        {
            lookForward.y=0f;if(lookForward.sqrMagnitude<.01f)lookForward=Vector3.forward;lookForward.Normalize();
            inkBack=-lookForward;
            inkOrigin=headPos+inkBack*.35f+Vector3.up*.08f;
            if(!inkMat)inkMat=ShrineDomainShared.MakeMaterial("SHRINE domain ink",3070);
            if(!ink){ink=new Mesh{name="SHRINE domain ink",indexFormat=UnityEngine.Rendering.IndexFormat.UInt32};ink.MarkDynamic();}
        }
        /// <summary>u 0..1 over the ink phase; layer to draw on.</summary>
        internal void DrawInk(float u,float now,int layer)
        {
            if(!inkMat || u<=0f)return;
            Camera cam=Camera.main;Vector3 eye=cam?cam.transform.position:inkOrigin;
            v.Clear();c.Clear();t.Clear();
            // Grows from behind the head, slowly at first, then explosively; a ragged core blob plus
            // ~44 spiky tendrils that whip round the caster as they grow (chaotic swirl), then thicken.
            float grow=Mathf.Pow(Mathf.Clamp01(u),1.6f);
            const int Tendrils=44;
            for(int k=0;k<Tendrils;k++)
            {
                float h1=ShrineDomainShared.Hash(k,11),h2=ShrineDomainShared.Hash(k,23),h3=ShrineDomainShared.Hash(k,37);
                // Directions start behind the head and fan out round to the sides and front.
                float yaw=(h1-.5f)*Mathf.PI*2f*(.35f+.65f*grow);
                float pitch=(h2-.45f)*1.6f;
                float swirl=(h3-.5f)*7f*u+Mathf.Sin(now*3f+k)*.25f;   // chaotic spin as they grow
                Quaternion q=Quaternion.AngleAxis((yaw+swirl)*Mathf.Rad2Deg,Vector3.up);
                Vector3 baseDir=q*inkBack;
                baseDir=(baseDir*Mathf.Cos(pitch)+Vector3.up*Mathf.Sin(pitch)).normalized;
                float len=(.6f+6.5f*h2)*grow*(1f+.3f*Mathf.Sin(now*9f+k*2.1f));
                if(len<.05f)continue;
                Vector3 side=Vector3.Cross(baseDir,Vector3.up);if(side.sqrMagnitude<.01f)side=Vector3.right;side.Normalize();
                Vector3 bin=Vector3.Cross(baseDir,side);
                int n=14;
                for(int i=0;i<n;i++)
                {
                    float s=i/(n-1f);
                    // Hooked, writhing tendril: bends sideways more toward its tip, kinks re-roll fast.
                    float bend=Mathf.Sin(s*3.1f+h3*6f+now*6f)*.5f*s*len*.35f;
                    float kink=(ShrineDomainShared.Hash(k*31+i,Mathf.FloorToInt(now*20f))-.5f)*.12f*s*len;
                    pts[i]=inkOrigin+baseDir*(len*s)+side*(bend+kink)+bin*(Mathf.Cos(s*2.3f+k)*.2f*s*len*.3f);
                    float body=Mathf.Lerp(.25f,1.2f,grow)*(.18f+.25f*h1);
                    wid[i]=body*Mathf.Pow(1f-s,.8f)*(1f+.35f*(ShrineDomainShared.Hash(k*7+i,3)-.5f));
                }
                Strip(n,eye,new Color(0f,0f,0f,1f),1f);
            }
            // Ragged core mass: overlapping black blobs around the origin, swelling with the tendrils.
            for(int k=0;k<14;k++)
            {
                float h1=ShrineDomainShared.Hash(k,5),h2=ShrineDomainShared.Hash(k,9);
                Vector3 off=new Vector3(h1-.5f,(h2-.5f)*.8f,ShrineDomainShared.Hash(k,13)-.5f)*1.6f*grow;
                Blob(inkOrigin+off+inkBack*.3f*grow,(.25f+.9f*h2)*grow*(1f+.15f*Mathf.Sin(now*7f+k)),eye);
            }
            ink.Clear();
            if(v.Count==0)return;
            ink.SetVertices(v);ink.SetColors(c);ink.SetTriangles(t,0,true);
            Graphics.DrawMesh(ink,Matrix4x4.identity,inkMat,layer);
        }

        // ---------- closed barrier: a black sphere wall rising round the caster and sealing overhead ----------
        private Mesh dome;
        internal void DrawBarrier(float u,Vector3 centre,float radius,int layer)
        {
            if(u<=0f)return;
            if(!inkMat)inkMat=ShrineDomainShared.MakeMaterial("SHRINE domain ink",3070);
            if(!dome){dome=new Mesh{name="SHRINE closed barrier",indexFormat=UnityEngine.Rendering.IndexFormat.UInt32};dome.MarkDynamic();}
            v.Clear();c.Clear();t.Clear();
            float top=ShrineDomainShared.EaseOutCubic(Mathf.Clamp01(u))*Mathf.PI*.5f;  // elevation reached
            const int Seg=48,Rings=16;
            for(int r=0;r<=Rings;r++)
            {
                float el=top*r/Rings;
                for(int s=0;s<=Seg;s++)
                {
                    float a=s*6.283f/Seg;
                    v.Add(centre+new Vector3(Mathf.Cos(a)*Mathf.Cos(el),Mathf.Sin(el),Mathf.Sin(a)*Mathf.Cos(el))*radius);
                    // Black wall; the rising lip glows blood red.
                    float lip=r==Rings&&u<1f?1f:0f;
                    c.Add(lip>0f?new Color(.55f,.02f,.02f,1f):Color.black);
                }
            }
            for(int r=0;r<Rings;r++)for(int s=0;s<Seg;s++)
            {
                int a0=r*(Seg+1)+s,b0=a0+Seg+1;
                t.Add(a0);t.Add(b0);t.Add(a0+1);t.Add(a0+1);t.Add(b0);t.Add(b0+1);
            }
            dome.Clear();dome.SetVertices(v);dome.SetColors(c);dome.SetTriangles(t,0,true);
            Graphics.DrawMesh(dome,Matrix4x4.identity,inkMat,layer);
        }

        // ---------- closed enclosure: a solid black sphere that closes round the caster ----------
        // It appears as a band at eye level and grows up and down at the same time until it seals overhead
        // and under your feet, shutting out the outside world. A thin dark-red line marks each closing rim.
        // fade 0..1 then fades the sealed sphere out evenly (the chamber opens inside it).
        private Mesh shell;
        internal void DrawEnclosure(float close,float fade,Vector3 centre,float radius,float floorY,int layer)
        {
            close=Mathf.Clamp01(close);
            if(close<=0f || fade>=1f)return;
            if(!inkMat)inkMat=ShrineDomainShared.MakeMaterial("SHRINE domain ink",3070);
            if(!inkMat)return;
            if(!shell){shell=new Mesh{name="SHRINE closed sphere",indexFormat=UnityEngine.Rendering.IndexFormat.UInt32};shell.MarkDynamic();}
            float reach=ShrineDomainShared.EaseOutCubic(close)*Mathf.PI*.5f;   // elevation covered above and below
            float alpha=1f-ShrineDomainShared.Smooth(fade);
            v.Clear();c.Clear();t.Clear();
            const int Seg=56,Rings=24;
            Color black=new Color(0f,0f,0f,alpha),rim=new Color(.5f,.02f,.02f,alpha);
            for(int r=0;r<=Rings;r++)
            {
                float el=Mathf.Lerp(-reach,reach,r/(float)Rings);
                bool edge=close<1f && (r==0||r==Rings);
                for(int sg=0;sg<=Seg;sg++)
                {
                    float az=sg*6.2832f/Seg;
                    Vector3 n=new Vector3(Mathf.Cos(el)*Mathf.Cos(az),Mathf.Sin(el),Mathf.Cos(el)*Mathf.Sin(az));
                    v.Add(Floor(centre+n*radius,floorY));
                    c.Add(edge?rim:black);
                }
            }
            for(int r=0;r<Rings;r++)for(int sg=0;sg<Seg;sg++)
            {
                int a0=r*(Seg+1)+sg,b0=a0+Seg+1;
                t.Add(a0);t.Add(b0);t.Add(a0+1);t.Add(a0+1);t.Add(b0);t.Add(b0+1);
            }
            shell.Clear();shell.SetVertices(v);shell.SetColors(c);shell.SetTriangles(t,0,false);
            shell.bounds=new Bounds(centre,Vector3.one*radius*2.5f);
            Graphics.DrawMesh(shell,Matrix4x4.identity,inkMat,layer);
        }

        /// <summary>The shell's underside lies flat just above the floor, so the ground never shows through.</summary>
        private static Vector3 Floor(Vector3 p,float floorY){if(p.y<floorY+.04f)p.y=floorY+.04f;return p;}

        // ---------- vortex ----------
        internal void BeginVortex(Vector3 at,float radius)
        {
            vortexAt=at;vortexRadius=radius;
            if(!vortexMat)vortexMat=ShrineDomainShared.MakeMaterial("SHRINE domain vortex",3065);
            if(!vortex){vortex=new Mesh{name="SHRINE domain vortex",indexFormat=UnityEngine.Rendering.IndexFormat.UInt32};vortex.MarkDynamic();}
        }
        /// <summary>u 0..1: pale blades spiral in fast, tighten, then bulge upward into a mound and fade
        /// as the shrine takes their place.</summary>
        internal void DrawVortex(float u,float now,int layer)
        {
            if(!vortexMat || u<=0f || u>=1f)return;
            Camera cam=Camera.main;Vector3 eye=cam?cam.transform.position:vortexAt;
            v.Clear();c.Clear();t.Clear();
            float fade=Mathf.Clamp01(u/.12f)*(1f-ShrineDomainShared.Smooth((u-.75f)/.25f));
            float tighten=ShrineDomainShared.Smooth(u/.6f);
            float bulge=ShrineDomainShared.Smooth((u-.35f)/.5f);
            const int Blades=22;
            for(int k=0;k<Blades;k++)
            {
                float h1=ShrineDomainShared.Hash(k,41),h2=ShrineDomainShared.Hash(k,43);
                float a0=k*6.283f/Blades+now*(2.4f+1.2f*h1);
                float r0=vortexRadius*Mathf.Lerp(1.15f,.35f,tighten)*(.6f+.5f*h2);
                int n=12;
                for(int i=0;i<n;i++)
                {
                    float s=i/(n-1f);
                    float a=a0+s*(1.6f+1.4f*h1);                     // curved blade along the spiral
                    float r=r0*(1f-.55f*s);
                    float y=bulge*vortexRadius*.9f*Mathf.Sin(Mathf.PI*.5f*(1f-r/Mathf.Max(.01f,r0)))+.1f+s*bulge*1.5f;
                    pts[i]=vortexAt+new Vector3(Mathf.Cos(a)*r,y,Mathf.Sin(a)*r);
                    wid[i]=vortexRadius*(.05f+.07f*h2)*Mathf.Sin(Mathf.PI*s);
                }
                Color pale=new Color(.92f,.92f,.95f,.9f*fade);
                Strip(n,eye,pale,.6f);
            }
            vortex.Clear();
            if(v.Count==0)return;
            vortex.SetVertices(v);vortex.SetColors(c);vortex.SetTriangles(t,0,true);
            Graphics.DrawMesh(vortex,Matrix4x4.identity,vortexMat,layer);
        }

        private void Strip(int n,Vector3 eye,Color core,float rimShade)
        {
            int first=v.Count;
            Color edge=new Color(core.r*rimShade,core.g*rimShade,core.b*rimShade,core.a);
            for(int i=0;i<n;i++)
            {
                Vector3 tan=pts[Mathf.Min(n-1,i+1)]-pts[Mathf.Max(0,i-1)];
                Vector3 side=Vector3.Cross(tan,eye-pts[i]);
                if(side.sqrMagnitude<1e-8f)side=Vector3.up;
                side=side.normalized*wid[i]*.5f;
                v.Add(pts[i]+side);v.Add(pts[i]);v.Add(pts[i]-side);c.Add(edge);c.Add(core);c.Add(edge);
                if(i==0)continue;
                int a=first+(i-1)*3;
                t.Add(a);t.Add(a+3);t.Add(a+1);t.Add(a+1);t.Add(a+3);t.Add(a+4);
                t.Add(a+1);t.Add(a+4);t.Add(a+2);t.Add(a+2);t.Add(a+4);t.Add(a+5);
            }
        }
        private void Blob(Vector3 at,float r,Vector3 eye)
        {
            if(r<.02f)return;
            Vector3 f=(eye-at).normalized,u=Vector3.Cross(f,Vector3.right);if(u.sqrMagnitude<.01f)u=Vector3.up;u.Normalize();
            Vector3 s=Vector3.Cross(f,u);
            int first=v.Count;v.Add(at);c.Add(Color.black);
            const int Seg=14;
            for(int i=0;i<Seg;i++)
            {
                float a=i*6.283f/Seg;float rr=r*(.75f+.5f*ShrineDomainShared.Hash(i,first));   // ragged rim
                v.Add(at+(u*Mathf.Cos(a)+s*Mathf.Sin(a))*rr);c.Add(Color.black);
            }
            for(int i=0;i<Seg;i++){t.Add(first);t.Add(first+1+i);t.Add(first+1+(i+1)%Seg);}
        }

        internal void Destroy()
        {
            ExitVoid();
            if(ink)Object.Destroy(ink);if(vortex)Object.Destroy(vortex);if(dome)Object.Destroy(dome);ink=vortex=dome=null;
            if(shell)Object.Destroy(shell);shell=null;
            if(inkMat)ShrineDomainShared.ReleaseMaterial(inkMat);if(vortexMat)ShrineDomainShared.ReleaseMaterial(vortexMat);inkMat=vortexMat=null;
        }
    }
}
