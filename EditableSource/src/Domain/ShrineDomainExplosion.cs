using System;
using System.Collections.Generic;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>The Furnace ignition blast: a white-hot shell sweeps out across the
    /// domain. Everything it reaches is set alight and erased (vaporised) as the wavefront
    /// passes, ordered by distance, so the destruction visibly rolls outward.</summary>
    internal sealed class ShrineDomainExplosion
    {
        private Vector3 centre;     // domain centre: the kill wave and its shells
        private Vector3 epi;        // visual epicentre on the ground, ahead of the player
        private float S=45f;        // visual scale (base radius clamped 12..45, grows proportionally above 100m)
        private float start;
        private Material shell;
        private readonly MaterialPropertyBlock block=new MaterialPropertyBlock();
        private Mesh ringQuad,fx;
        private readonly List<Vector3> fv=new List<Vector3>(8192);
        private readonly List<Color> fc=new List<Color>(8192);
        private readonly List<int> ft=new List<int>(16384);
        private readonly Vector3[] rp=new Vector3[32];
        private readonly float[] rw=new float[32];
        private readonly Color[] rcol=new Color[32];
        private bool eyeValid;private Vector3 eye;
        private readonly List<Creature> queue=new List<Creature>();
        private readonly List<float> dist=new List<float>();
        private readonly List<Vein> veins=new List<Vein>();
        private readonly List<Curve> petals=new List<Curve>(),ribbons=new List<Curve>(),strands=new List<Curve>(),lines=new List<Curve>();
        private int next;
        internal const float ExpandSeconds=1.8f;
        /// <summary>How far ahead of the player (fraction of blast radius, clamped 6..13 m) the fire column stands,
        /// so the player watches it like the reference clip instead of standing inside it. 0 = on the player.</summary>
        internal const float EpicentreForward=.30f;
        internal bool Running{get;private set;}
        internal float Elapsed{get{return ShrineNomad.ShrineFocusTime.Now-start;}}
        /// <summary>0..1 sustained orange screen wash (fades out over the last 3 s).</summary>
        internal float Wash{get;private set;}
        /// <summary>0 until the last 2.5 s, then 0..1: fades embers and the warm light.</summary>
        internal float Fade{get;private set;}

        private sealed class Vein{internal Vector3[] p;internal float width,delay,seed;}
        private sealed class Curve{internal Vector3 dir,nrm;internal float len,hgt,width,delay,seed,bend,startFrac;}

        internal void Begin(Vector3 where){Begin(where,Vector3.zero);}
        internal void Begin(Vector3 where,Vector3 forward)
        {
            centre=where;start=ShrineNomad.ShrineFocusTime.Now;Running=true;next=0;Wash=0f;Fade=0f;
            queue.Clear();dist.Clear();
            if(shell==null)shell=ShrineDomainShared.MakeMaterial("SHRINE blast shell",3200);
            S=Mathf.Clamp(ShrineDomainConfig.BlastRadius,12f,45f)*Mathf.Max(1f,ShrineDomainConfig.BlastRadius/100f);
            forward.y=0f;
            bool hasFwd=forward.sqrMagnitude>.01f;
            if(hasFwd)forward.Normalize();
            float offset=hasFwd?Mathf.Clamp(S*EpicentreForward,6f,13f):0f;
            Vector3 p=where+(hasFwd?forward*offset:Vector3.zero);
            float groundY=where.y-1f;
            try
            {
                RaycastHit hit;
                if(Physics.Raycast(new Vector3(p.x,where.y+.5f,p.z),Vector3.down,out hit,8f,~0,QueryTriggerInteraction.Ignore)&&
                   ShrineCollisionResolver.IsWorld(hit.collider))groundY=hit.point.y;
            }
            catch(Exception){}
            epi=new Vector3(p.x,groundY,p.z);
            BuildShapes();
            List<Creature> all=new List<Creature>();
            try{all.AddRange(Creature.allActive);}catch(Exception){}
            foreach(Creature c in all)
            {
                if(!c||c.isPlayer)continue;
                float d=Vector3.Distance(c.transform.position,centre);
                if(d>ShrineDomainConfig.BlastRadius)continue;
                int at=0;while(at<dist.Count&&dist[at]<d)at++;
                queue.Insert(at,c);dist.Insert(at,d);
            }
        }
        private float nextSweep;private readonly List<Creature> sweep=new List<Creature>();
        internal float Radius(){return ShrineDomainConfig.BlastRadius*ShrineDomainShared.EaseOutCubic(Elapsed/ExpandSeconds);}

        /// <summary>Returns 0..1 flash strength for the screen wash.</summary>
        internal float Update()
        {
            if(!Running)return 0f;
            float t=Elapsed;
            float r=Radius();
            // Wavefront reaches creatures: ignite, kill, erase.
            while(next<queue.Count&&dist[next]<=r)
            {
                Creature c=queue[next++];
                if(!c)continue;
                try
                {
                    if(!c.isKilled)ShrineFurnaceBurn.Ignite(c,null,null,c.transform.position);
                    if(!c.isKilled)c.Kill();
                }
                catch(Exception e){Debug.LogWarning("[SHRINE Domain] Blast kill: "+e.Message);}
                ShrineDomainVanish.Begin(c);
            }
            // Without exception: anyone/anything that reached the wave since the start (late spawns,
            // corpses, cut pieces, every loose or enemy-held object) is erased too.
            if(Time.unscaledTime>=nextSweep && r>.5f)
            {
                nextSweep=Time.unscaledTime+.2f;
                sweep.Clear();
                try{sweep.AddRange(Creature.allActive);}catch(Exception){}
                foreach(Creature c in sweep)
                {
                    if(!c||c.isPlayer||ShrineDomainVanish.Handled(c))continue;
                    if((c.transform.position-centre).sqrMagnitude>r*r)continue;
                    try{if(!c.isKilled)c.Kill();}catch(Exception){}
                    ShrineDomainVanish.Begin(c);
                }
                ShrineDomainPieces.Scan(centre,r,true,true);
            }
            float total=ShrineDomainConfig.ExplosionSeconds;
            Wash=ShrineDomainShared.Smooth(t/.6f)*(1f-ShrineDomainShared.Smooth((t-(total-3f))/3f));
            Fade=ShrineDomainShared.Smooth((t-(total-2.5f))/2.5f);
            Draw(t,r);
            return Mathf.Clamp01(1f-t/.55f);
        }

        // ------------------------------------------------------------------ shapes
        private static Vector3 Horizontal(float yaw){return new Vector3(Mathf.Sin(yaw),0f,Mathf.Cos(yaw));}
        private static float Rf(System.Random r){return (float)r.NextDouble();}
        private static Vein MakeVein(System.Random rnd,Vector3 from,float yaw,int n,float step,float width,float delay)
        {
            Vein v=new Vein();v.p=new Vector3[n];v.width=width;v.delay=delay;v.seed=Rf(rnd)*20f;
            Vector3 pos=from;float heading=yaw;
            for(int i=0;i<n;i++)
            {
                v.p[i]=pos;
                heading+=(Rf(rnd)-.5f)*.7f;
                pos+=Horizontal(heading)*step*(.75f+.5f*Rf(rnd));
            }
            return v;
        }
        private static Curve MakeCurve(System.Random rnd,Vector3 dir,float len,float hgt,float width,float delay,float bend,float startFrac)
        {
            Curve c=new Curve();
            c.dir=dir.normalized;c.len=len;c.hgt=hgt;c.width=width;c.delay=delay;c.bend=bend;c.startFrac=startFrac;
            Vector3 n=Vector3.Cross(c.dir,Vector3.up);
            if(n.sqrMagnitude<.01f)n=Vector3.Cross(c.dir,Vector3.right);
            c.nrm=n.normalized;c.seed=Rf(rnd)*20f;
            return c;
        }
        private void BuildShapes()
        {
            System.Random rnd=new System.Random(unchecked(Environment.TickCount*31+17));
            float k=Mathf.Max(.5f,S/45f);
            float R=Mathf.Max(8f,ShrineDomainConfig.Radius);
            veins.Clear();petals.Clear();ribbons.Clear();strands.Clear();lines.Clear();
            // Ground fire veins: yellow lava cracks racing across the floor, with side branches.
            const int Main=16;
            for(int i=0;i<Main;i++)
            {
                float yaw=(i+Rf(rnd)*.7f)/Main*Mathf.PI*2f;
                Vein v=MakeVein(rnd,Vector3.zero,yaw,14,R*.95f/13f,(.9f+.6f*Rf(rnd))*k,0f);
                veins.Add(v);
                for(int b=0;b<2;b++)
                {
                    int at=3+rnd.Next(0,7);
                    float by=yaw+(Rf(rnd)*.9f+.4f)*(rnd.Next(0,2)==0?-1f:1f);
                    veins.Add(MakeVein(rnd,v.p[at],by,8,R*.60f/7f,v.width*.6f,at/13f*.85f));
                }
            }
            // Red petals blooming round the fireball.
            for(int i=0;i<14;i++)
            {
                float r1=Rf(rnd),r2=Rf(rnd);
                float yaw=(i+Rf(rnd)*.6f)/14f*Mathf.PI*2f;
                petals.Add(MakeCurve(rnd,Horizontal(yaw),S*(.40f+.35f*r1),S*(.22f+.30f*r2),(1.1f+1.3f*r1)*k*1.5f,.25f*r2,S*.15f*(r1-.5f),0f));
            }
            // Red tendrils curling off the column.
            for(int i=0;i<22;i++)
            {
                float r1=Rf(rnd),r2=Rf(rnd),r3=Rf(rnd);
                ribbons.Add(MakeCurve(rnd,Horizontal(Rf(rnd)*Mathf.PI*2f),S*(.30f+.35f*r1),S*(.10f+.30f*r2),(.8f+1.0f*r3)*k,.15f*i/22f,S*.12f*(r1-.5f),.55f+.45f*r2));
            }
            // Thin pale strands.
            for(int i=0;i<24;i++)
            {
                float r1=Rf(rnd),r2=Rf(rnd);
                strands.Add(MakeCurve(rnd,Horizontal(Rf(rnd)*Mathf.PI*2f),S*(.8f+.7f*r1),S*(.5f+.6f*r2),(.12f+.10f*r1)*Mathf.Max(.6f,k),r2*.8f,S*.3f*(r1-.5f),.2f+.7f*r2));
            }
            // Long thin curved lines radiating through the sky.
            for(int i=0;i<30;i++)
            {
                float r1=Rf(rnd),r2=Rf(rnd),r3=Rf(rnd),r4=Rf(rnd);
                float yaw=Rf(rnd)*Mathf.PI*2f,pitch=Mathf.Lerp(-.25f,1.0f,r1);
                Vector3 d=new Vector3(Mathf.Cos(pitch)*Mathf.Sin(yaw),Mathf.Sin(pitch),Mathf.Cos(pitch)*Mathf.Cos(yaw));
                lines.Add(MakeCurve(rnd,d,S*(1.4f+1.4f*r2),0f,(.22f+.25f*r3)*Mathf.Max(.7f,k),r4*1.2f,S*.5f*(r3-.5f),.45f+.5f*r1));
            }
        }
        private static Vector3 Arc(Vector3 origin,Curve c,float s)
        {
            return origin+c.dir*(c.len*s)+Vector3.up*(c.hgt*(1.6f*s-1.1f*s*s))+c.nrm*(c.bend*Mathf.Sin(Mathf.PI*s));
        }

        // ------------------------------------------------------------------ strip builder
        /// <summary>Turns rp/rw/rcol (n points, rw = half width) into a soft-edged three-vertex-wide strip.
        /// ground=true lays it flat on the floor; otherwise it faces the player's eye.</summary>
        private void AddStrip(int n,bool ground,float edge)
        {
            if(n<2)return;
            int baseIndex=fv.Count;
            for(int i=0;i<n;i++)
            {
                Vector3 tan=i==0?rp[1]-rp[0]:(i==n-1?rp[n-1]-rp[n-2]:rp[i+1]-rp[i-1]);
                if(tan.sqrMagnitude<1e-8f)tan=Vector3.up;
                tan.Normalize();
                Vector3 reference=ground?Vector3.up:(eyeValid?(eye-rp[i]):Vector3.up);
                Vector3 side=Vector3.Cross(tan,reference);
                if(side.sqrMagnitude<1e-6f)side=Vector3.Cross(tan,Vector3.right);
                if(side.sqrMagnitude<1e-6f)side=Vector3.Cross(tan,Vector3.forward);
                side.Normalize();
                Vector3 o=side*rw[i];
                Color col=rcol[i],soft=col;soft.a*=edge;
                fv.Add(rp[i]-o);fc.Add(soft);
                fv.Add(rp[i]);fc.Add(col);
                fv.Add(rp[i]+o);fc.Add(soft);
            }
            for(int i=0;i<n-1;i++)
            {
                int a=baseIndex+i*3,b=a+3;
                ft.Add(a);ft.Add(a+1);ft.Add(b);
                ft.Add(a+1);ft.Add(b+1);ft.Add(b);
                ft.Add(a+1);ft.Add(a+2);ft.Add(b+1);
                ft.Add(a+2);ft.Add(b+2);ft.Add(b+1);
            }
        }
        private void AddArc(Vector3 origin,Curve c,float s0,float s1,float wMax,Color a,Color b,int segs,float edge)
        {
            if(s1-s0<.02f)return;
            if(segs>30)segs=30;
            int n=segs+1;
            for(int i=0;i<n;i++)
            {
                float u=i/(float)segs;
                rp[i]=Arc(origin,c,Mathf.Lerp(s0,s1,u));
                float sn=Mathf.Max(0f,Mathf.Sin(Mathf.PI*Mathf.Pow(u,.8f)));
                rw[i]=wMax*Mathf.Pow(sn,.7f);
                rcol[i]=Color.Lerp(a,b,u);
            }
            AddStrip(n,false,edge);
        }

        // ------------------------------------------------------------------ drawing
        private void Draw(float t,float r)
        {
            if(shell==null)return;
            // Visuals were authored for a 10s sequence; play that whole timeline
            // inside the (shorter) nuke-bomb length so the VFX end with the sound.
            float total=ShrineDomainConfig.BlastLegacySeconds;
            t*=total/Mathf.Max(.5f,ShrineDomainConfig.ExplosionSeconds);
            float fade=1f-ShrineDomainShared.Smooth((t-(total-2.2f))/2f);
            if(fade<=.01f||r<.05f)return;
            Camera cam=Camera.main;eyeValid=cam;if(cam)eye=cam.transform.position;

            // Fire as light: nested additive shells with view-angle fade (no solid spheres).
            if(fireMat==null)fireMat=ShrineAdditive.Make("SHRINE blast fire",3150);
            shells.Begin();
            Vector3 eyeP=eyeValid?eye:centre+Vector3.up*2f;
            float inner=1f-ShrineDomainShared.Smooth((t-1f)/1.6f);
            // The expanding wave: a big rim-lit shell of heat sweeping outward.
            if(inner>.01f)
            {
                shells.Shell(centre+Vector3.up*(r*.25f),Vector3.one*r*.72f,.9f,.35f*inner*fade,1f,.04f,t,eyeP);
                shells.Shell(centre+Vector3.up*(r*.3f),Vector3.one*r*.9f,.5f,.30f*inner*fade,1f,.05f,t,eyeP);
            }
            float dusk=ShrineDomainShared.Smooth((t-6.5f)/3f);
            shells.Shell(centre+Vector3.up*(r*.35f),Vector3.one*r,Mathf.Lerp(.35f,.05f,dusk),.22f*fade,1f,.03f,t,eyeP);
            // Ground shockwave.
            if(ringQuad==null)ringQuad=ShrineDomainShared.Quad;
            float ring=1f-ShrineDomainShared.Smooth((t-1.2f)/1.6f);
            if(ring>.01f)
                Paint(ringQuad,Matrix4x4.TRS(new Vector3(centre.x,epi.y+.08f,centre.z),Quaternion.Euler(90f,0f,0f),Vector3.one*r*2.2f),
                    new Color(1f,.7f,.25f,.8f*ring*fade),ShrineDomainShared.Radial);

            // Core fireball: 4 nested shells, white-hot inside to dark red outside, wobbling.
            float coreGrow=ShrineDomainShared.EaseOutCubic(t/.6f);
            float coreFade=1f-ShrineDomainShared.Smooth((t-1.6f)/1.4f);
            Vector3 cp=epi+Vector3.up*(S*.09f);
            if(coreFade>.01f)
            {
                float cr=S*.12f*coreGrow;
                shells.Shell(cp,Vector3.one*cr*.55f,1f,.95f*coreFade*fade,.35f,.06f,t,eyeP);
                shells.Shell(cp,Vector3.one*cr*1.0f,.8f,.7f*coreFade*fade,.8f,.09f,t*1.2f,eyeP);
                shells.Shell(cp,Vector3.one*cr*1.6f,.55f,.55f*coreFade*fade,1f,.12f,t*.9f,eyeP);
                shells.Shell(cp,Vector3.one*cr*2.4f,.25f,.4f*coreFade*fade,1f,.15f,t*1.1f,eyeP);
            }
            // Column: rises, then thins to a bright beam; 3 nested elongated shells.
            float rise=ShrineDomainShared.EaseOutCubic((t-.5f)/2.4f);
            float thin=ShrineDomainShared.Smooth((t-4.6f)/2.4f);
            float colH=S*1.7f*rise;
            if(colH>.5f)
            {
                float girth=Mathf.Lerp(S*.085f,S*.012f+.25f,thin);
                Vector3 mid=epi+Vector3.up*colH*.5f;
                shells.Shell(mid,new Vector3(girth*.6f,colH*.5f,girth*.6f),1f,.9f*fade,.4f,.05f,t*1.3f,eyeP);
                shells.Shell(mid,new Vector3(girth*1.2f,colH*.52f,girth*1.2f),.7f,.6f*fade,.9f,.08f,t,eyeP);
                shells.Shell(mid,new Vector3(girth*2.2f,colH*.55f,girth*2.2f),.35f,.4f*fade*(1f-.5f*thin),1f,.12f,t*.8f,eyeP);
                Paint(ringQuad,Matrix4x4.TRS(epi+Vector3.up*.1f,Quaternion.Euler(90f,0f,0f),Vector3.one*S*.9f),
                    new Color(1f,.6f,.15f,.7f*fade*(1f-.6f*thin)),ShrineDomainShared.Radial);
            }
            shells.Draw(fireMat,new Bounds(epi+Vector3.up*S,Vector3.one*Mathf.Max(S*6f,r*3f)));
            // Embers: thrown out hard at the flash, then a steady stream off the column.
            float dtE=Mathf.Max(0f,t-lastEmberT);lastEmberT=t;
            if(t<.6f)embers.Emit(cp,S*.6f,12,t,S*.05f);
            else if(colH>.5f && fade>.2f)embers.Emit(epi+Vector3.up*colH*UnityEngine.Random.value,S*.15f,3,t,S*.06f);
            embers.Draw(fireMat,t,dtE,eyeP,fade);

            DrawDetail(t,fade,colH);

            // Strips: everything curved or thin.
            fv.Clear();fc.Clear();ft.Clear();
            AddVeins(t,fade);
            AddPetals(t,fade);
            AddRibbons(t,fade,colH);
            AddStrands(t,fade,colH);
            AddBeam(t,fade);
            AddSkyLines(t,fade);
            if(fv.Count>0)
            {
                if(fx==null){fx=new Mesh{name="SHRINE blast fx"};fx.MarkDynamic();}
                fx.Clear(false);
                fx.SetVertices(fv);fx.SetColors(fc);fx.SetTriangles(ft,0,false);
                fx.bounds=new Bounds(epi+Vector3.up*S,Vector3.one*S*6f);
                Paint(fx,Matrix4x4.identity,Color.white,null);
            }
        }
        // ---- detail layer on the original design: pressure, light rays, volumetric fire at the column
        private readonly ShrineFireShells shells=new ShrineFireShells();
        private readonly ShrineEmbers embers=new ShrineEmbers();
        private Material fireMat;private float lastEmberT;
        private ShrineFurnaceGeometry detail;
        private Mesh detailMesh;
        private readonly Vector3[] dp=new Vector3[12];
        private readonly float[] dw=new float[12],dh=new float[12];
        private readonly Color[] dc=new Color[12];
        private void DrawDetail(float t,float fade,float colH)
        {
            if(detail==null)detail=new ShrineFurnaceGeometry();
            detail.Clear(Vector3.zero);detail.hasEye=eyeValid;detail.eye=eye;detail.emission=1.15f;
            Vector3 core=epi+Vector3.up*(S*.09f);
            // 1) Pressure: for the first instant, streaks of light rush INTO the core before it bursts.
            float pull=1f-ShrineDomainShared.Smooth(t/.45f);
            if(pull>.01f)
                for(int k=0;k<18;k++)
                {
                    float h1=ShrineFurnaceFlow.Hash(k*13+1),h2=ShrineFurnaceFlow.Hash(k*7+5);
                    Vector3 d=new Vector3(h1-.5f,(h2-.2f)*.8f,ShrineFurnaceFlow.Hash(k*3+9)-.5f).normalized;
                    float reach=S*(.35f+.4f*h2)*pull;
                    for(int i=0;i<6;i++){float u=i/5f;dp[i]=core+d*(reach*(.15f+u));dw[i]=S*.006f*(1f-u);
                        Color c=ShrineFurnaceFlow.Heat(1f-u*.6f,1.2f);c.a=pull*fade*(1f-u*.5f);dc[i]=c;dh[i]=1f-u;}
                    detail.Strip(dp,dw,dc,dh,6,Vector3.up);
                }
            // 2) Light rays: long thin pale beams bursting from the core with the flash, then fading.
            float rays=ShrineDomainShared.Smooth((t-.25f)/.25f)*(1f-ShrineDomainShared.Smooth((t-1.4f)/1.2f));
            if(rays>.01f)
                for(int k=0;k<14;k++)
                {
                    float a=k*6.2832f/14f+ShrineFurnaceFlow.Hash(k*17+3)*.35f;
                    float el=.1f+.9f*ShrineFurnaceFlow.Hash(k*5+11);
                    Vector3 d=new Vector3(Mathf.Cos(a)*Mathf.Cos(el),Mathf.Sin(el),Mathf.Sin(a)*Mathf.Cos(el));
                    float len=S*(1.1f+.8f*ShrineFurnaceFlow.Hash(k*29+7));
                    for(int i=0;i<6;i++){float u=i/5f;dp[i]=core+d*len*u;dw[i]=S*.014f*Mathf.Sin(Mathf.PI*Mathf.Max(.08f,u));
                        Color c=new Color(1f,.93f,.7f,rays*fade*(1f-u)*.75f);dc[i]=c;dh[i]=1f;}
                    detail.Strip(dp,dw,dc,dh,6,Vector3.up);
                }
            // 3) Volume: wide, soft, overlapping tongues of fire wrapping the column base and climbing it.
            float wrap=ShrineDomainShared.Smooth((t-.6f)/.8f)*(1f-ShrineDomainShared.Smooth((t-6.8f)/1.8f));
            if(wrap>.01f && colH>.5f)
                for(int k=0;k<16;k++)
                {
                    float a=k*6.2832f/16f+t*.4f;
                    Vector3 o=new Vector3(Mathf.Cos(a),0f,Mathf.Sin(a));
                    Vector3 root=epi+o*S*.07f;
                    Vector3 dir=(Vector3.up*2.2f+o*.5f).normalized;
                    ShrineFurnaceFlow.Tongue(detail,root,dir,colH*(.35f+.35f*ShrineFurnaceFlow.Hash(k*7+2)),S*.075f,
                        1.4f+.4f*ShrineFurnaceFlow.Hash(k),ShrineFurnaceFlow.Hash(k*3+1),k*2.1f,t,S*.04f,0f,0f,.8f,wrap*fade*.8f,1.15f,12);
                }
            if(detail.vertices.Count==0)return;
            if(detailMesh==null){detailMesh=new Mesh{name="SHRINE blast detail",indexFormat=UnityEngine.Rendering.IndexFormat.UInt32};detailMesh.MarkDynamic();}
            detailMesh.Clear(false);
            detailMesh.SetVertices(detail.vertices);detailMesh.SetColors(detail.colors);detailMesh.SetTriangles(detail.triangles,0,false);
            detailMesh.bounds=new Bounds(epi+Vector3.up*S,Vector3.one*S*6f);
            Paint(detailMesh,Matrix4x4.identity,Color.white,null);
        }
        private Vector3 VeinPoint(Vector3 p){return new Vector3(epi.x+p.x,epi.y+.22f,epi.z+p.z);}
        private void AddVeins(float t,float fade)
        {
            float grow=ShrineDomainShared.EaseOutCubic(t/2.4f);
            float f=fade*(1f-ShrineDomainShared.Smooth((t-4.2f)/3.2f));
            if(grow<=.001f||f<=.01f)return;
            float cool=ShrineDomainShared.Smooth((t-1.5f)/3f);
            for(int vi=0;vi<veins.Count;vi++)
            {
                Vein v=veins[vi];
                float g=Mathf.Clamp01((grow-v.delay)/Mathf.Max(.05f,1f-v.delay));
                if(g<=.001f)continue;
                int len=v.p.Length;
                float fp=g*(len-1);
                int whole=Mathf.Min((int)fp,len-2);
                float fr=fp-whole;
                int n=0;
                for(int i=0;i<=whole;i++){rp[n]=VeinPoint(v.p[i]);n++;}
                if(fr>.02f){rp[n]=Vector3.Lerp(VeinPoint(v.p[whole]),VeinPoint(v.p[whole+1]),fr);n++;}
                if(n<2)continue;
                for(int pass=0;pass<2;pass++)
                {
                    bool core=pass==1;
                    for(int i=0;i<n;i++)
                    {
                        float u=i/(float)(n-1);
                        float w=v.width*(1.1f-.8f*u)*(.88f+.12f*Mathf.Sin(t*11f+i*1.7f+v.seed));
                        rw[i]=core?w*.42f:w;
                        rcol[i]=core?new Color(1f,Mathf.Lerp(.95f,.62f,cool),Mathf.Lerp(.5f,.12f,cool),.95f*f)
                                    :new Color(1f,Mathf.Lerp(.42f,.22f,cool),.04f,.62f*f*(1f-.45f*u));
                    }
                    AddStrip(n,true,core?.3f:0f);
                }
            }
        }
        private void AddPetals(float t,float fade)
        {
            float f=fade*(1f-ShrineDomainShared.Smooth((t-5f)/2.6f));
            if(f<=.01f)return;
            Vector3 core=epi+Vector3.up*(S*.09f);
            for(int i=0;i<petals.Count;i++)
            {
                Curve c=petals[i];
                float s1=ShrineDomainShared.EaseOutCubic((t-.1f-c.delay)/1.3f);
                float s0=Mathf.Min(ShrineDomainShared.Smooth((t-2.2f-c.delay)/3f)*.9f,s1-.05f);
                if(s1<=.04f)continue;
                AddArc(core,c,s0,s1,c.width,new Color(1f,.55f,.12f,.9f*f),new Color(.85f,.07f,.03f,.8f*f),12,0f);
                AddArc(core,c,s0,s1,c.width*.4f,new Color(1f,.85f,.35f,.9f*f),new Color(1f,.4f,.1f,.6f*f),12,.3f);
            }
        }
        private void AddRibbons(float t,float fade,float colH)
        {
            float f=fade*(1f-ShrineDomainShared.Smooth((t-6.8f)/2f));
            if(f<=.01f||colH<1f)return;
            for(int i=0;i<ribbons.Count;i++)
            {
                Curve c=ribbons[i];
                float s1=ShrineDomainShared.EaseOutCubic((t-.9f-c.delay)/1.8f);
                float s0=Mathf.Min(ShrineDomainShared.Smooth((t-4.2f-c.delay)/3f)*.9f,s1-.05f);
                if(s1<=.04f)continue;
                Vector3 origin=epi+Vector3.up*(colH*c.startFrac);
                AddArc(origin,c,s0,s1,c.width,new Color(.95f,.18f,.05f,.85f*f),new Color(.9f,.30f,.06f,.5f*f),12,0f);
            }
        }
        private void AddStrands(float t,float fade,float colH)
        {
            float f=fade*(1f-ShrineDomainShared.Smooth((t-7.5f)/2f));
            if(f<=.01f||colH<1f)return;
            for(int i=0;i<strands.Count;i++)
            {
                Curve c=strands[i];
                float s1=ShrineDomainShared.EaseOutCubic((t-1.6f-c.delay*2f)/2.6f);
                float s0=Mathf.Min(ShrineDomainShared.Smooth((t-5f-c.delay)/3f)*.9f,s1-.05f);
                if(s1<=.04f)continue;
                Vector3 origin=epi+Vector3.up*(colH*c.startFrac);
                AddArc(origin,c,s0,s1,c.width,new Color(1f,.88f,.92f,.55f*f),new Color(1f,.6f,.4f,.10f*f),14,.2f);
            }
        }
        private void AddBeam(float t,float fade)
        {
            float a=ShrineDomainShared.Smooth((t-4.2f)/1.4f)*fade;
            if(a<=.01f)return;
            float k=Mathf.Max(.5f,S/45f);
            float h=S*2.4f;
            const int n=10;
            for(int pass=0;pass<2;pass++)
            {
                bool core=pass==1;
                for(int i=0;i<n;i++)
                {
                    float u=i/(float)(n-1);
                    rp[i]=epi+Vector3.up*(u*h);
                    float flick=.85f+.15f*Mathf.Sin(t*23f+u*9f);
                    rw[i]=(core?.30f:1.1f)*k*flick*(1f-.55f*u);
                    rcol[i]=core?new Color(1f,.97f,.70f,a):new Color(1f,.55f,.10f,.55f*a*(1f-.5f*u));
                }
                AddStrip(n,false,core?.4f:0f);
            }
        }
        private void AddSkyLines(float t,float fade)
        {
            if(fade<=.01f||t<4.5f)return;
            for(int i=0;i<lines.Count;i++)
            {
                Curve c=lines[i];
                float s1=ShrineDomainShared.EaseOutCubic((t-4.5f-c.delay)/2.2f);
                float s0=Mathf.Min(ShrineDomainShared.Smooth((t-7.2f-c.delay*.4f)/2f)*.97f,s1-.05f);
                if(s1<=.03f)continue;
                Vector3 origin=epi+Vector3.up*(S*(.35f+1.0f*c.startFrac));
                Color col=(i%3==0)?new Color(1f,.35f,.08f,.85f*fade):new Color(1f,.92f,.50f,.95f*fade);
                Color tip=col;tip.a*=.25f;
                AddArc(origin,c,s0,s1,c.width,col,tip,16,0f);
            }
        }
        /// <summary>Graphics.DrawMesh resolves material values at render time, so changing shell.color
        /// between calls would make every shell take the LAST colour. Each draw carries its own block.</summary>
        private void Paint(Mesh mesh,Matrix4x4 m,Color c,Texture tex)
        {
            block.Clear();
            block.SetColor("_Color",c);
            block.SetTexture("_MainTex",tex?tex:Texture2D.whiteTexture);
            Graphics.DrawMesh(mesh,m,shell,0,null,0,block);
        }
        internal void Stop()
        {
            Running=false;queue.Clear();dist.Clear();
            veins.Clear();petals.Clear();ribbons.Clear();strands.Clear();lines.Clear();
            if(fx){UnityEngine.Object.Destroy(fx);}
            if(detailMesh){UnityEngine.Object.Destroy(detailMesh);detailMesh=null;}
            shells.Destroy();embers.Destroy();lastEmberT=0f;
            fx=null;
        }
    }
}
