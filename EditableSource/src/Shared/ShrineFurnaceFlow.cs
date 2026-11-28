using System;
using UnityEngine;

namespace ShrineNomad
{
    // R2 "living flame" generator. Everything here is a pure function of
    // (shape, time): no per-flame state, no allocation, deterministic.
    //
    // A tongue is a flame lick that is BORN at its root, TRAVELS along a
    // slowly writhing path while heat drains out of it, and DIES at its tip.
    // Because the visible segment slides along the path (instead of a fixed
    // ribbon wobbling in place) the fire reads as flowing, not as vibrating.
    internal static class ShrineFurnaceFlow
    {
        internal const int TongueSamples=14;
        private static readonly Vector3[] pts=new Vector3[24];
        private static readonly float[] wid=new float[24];
        private static readonly Color[] col=new Color[24];
        private static readonly float[] core=new float[24];

        private static readonly Color Deep=new Color(.62f,.16f,.03f,1f);
        private static readonly Color Orange=new Color(.961f,.416f,.047f,1f);
        private static readonly Color Gold=new Color(1f,.667f,.125f,1f);
        private static readonly Color Yellow=new Color(1f,.855f,.271f,1f);
        private static readonly Color Pale=new Color(1f,.961f,.690f,1f);

        internal static float Frac(float v){return v-(float)Math.Floor(v);}
        internal static float Sin(float v){return (float)Math.Sin(v);}
        internal static float Cos(float v){return (float)Math.Cos(v);}
        internal static float Clamp(float v){return Math.Max(0f,Math.Min(1f,v));}
        internal static float Smooth(float v){v=Clamp(v);return v*v*(3f-2f*v);}
        // Cheap deterministic pseudo-random in [0,1) from an integer seed.
        internal static float Hash(int n)
        {
            unchecked{n=(n<<13)^n;n=n*(n*n*15731+789221)+1376312589;}
            return ((n&0x7fffffff)/2147483648f);
        }

        // Fire palette indexed by heat: 1 = white-yellow core, 0 = dying red.
        internal static Color Heat(float h,float gain)
        {
            // More of the ramp is spent in deep red and orange: the fire used to sit mostly in
            // gold/yellow, so it read as one yellow mass with little variation across a flame.
            h=(float)Math.Pow(Clamp(h),1.35f);Color c;
            if(h>.80f)c=Color.Lerp(Yellow,Pale,(h-.80f)/.20f);
            else if(h>.55f)c=Color.Lerp(Gold,Yellow,(h-.55f)/.25f);
            else if(h>.28f)c=Color.Lerp(Orange,Gold,(h-.28f)/.27f);
            else c=Color.Lerp(Deep,Orange,h/.28f);
            // Brightness without washing the hue out: multiplying past 1 clipped red first, which
            // turned every bright part yellow. Scale the channels together instead of clipping them.
            c.r*=gain;c.g*=gain;c.b*=gain;
            float peak=Math.Max(c.r,Math.Max(c.g,c.b));
            if(peak>1f){c.r/=peak;c.g/=peak;c.b/=peak;}
            c.a=1f;return c;
        }

        // Path of a tongue at parameter u in [0,1] (0 root, 1 tip).
        // Lateral swing grows with distance and TRAVELS outward with time.
        private static Vector3 Path(Vector3 root,Vector3 dir,Vector3 sideA,Vector3 sideB,
            float length,float swing,float rise,float curl,float u,float now,float seed,float speed)
        {
            float g=(float)Math.Pow(u,1.25f);
            float a=Sin(u*6.1f-now*speed+seed)+.45f*Sin(u*11.3f-now*speed*1.7f+seed*2.3f);
            float b=Sin(u*5.2f-now*speed*.83f+seed*1.7f);
            // Curl bends the whole tongue toward sideA as it ages (hooked flame tips).
            return root+dir*(length*u)+Vector3.up*(rise*u*u)+
                sideA*(swing*g*a+curl*u*u)+sideB*(swing*.7f*g*b);
        }

        // One flowing flame lick. period = seconds for a full birth-to-death trip.
        internal static void Tongue(ShrineFurnaceGeometry geo,Vector3 root,Vector3 dir,
            float length,float width,float period,float phase,float seed,float now,
            float swing,float rise,float curl,float segment,float intensity,float gain,int samples)
        {
            if(length<=.002f || width<=.0005f || intensity<=.01f)return;
            samples=Math.Max(5,Math.Min(24,samples));
            dir=dir.sqrMagnitude<.0001f?Vector3.up:dir.normalized;
            Vector3 sideA,sideB;ShrineFurnaceGeometry.Basis(dir,out sideA,out sideB);
            float age=Frac(now/Math.Max(.1f,period)+phase);
            // Head races ahead, tail follows: segment length is a fraction of the path.
            float head=age*(1f+segment),tail=head-segment;
            float h0=Math.Max(0f,tail),h1=Math.Min(1f,head);
            if(h1-h0<.02f)return;
            // Born bright, grows, fades as it dies at the far end.
            float life=Smooth(age*5f)*(1f-Smooth((age-.78f)/.22f));
            for(int i=0;i<samples;i++)
            {
                float v=i/(float)(samples-1);
                float u=h0+(h1-h0)*v;
                pts[i]=Path(root,dir,sideA,sideB,length,swing,rise,curl,u,now,seed,3.1f);
                // Pointed leading tip, soft tail, no blunt cut at the root.
                float env=(float)Math.Pow(Math.Max(0f,Math.Sin(Math.PI*Math.Pow(v,.72f))),.85f);
                float rootTaper=Smooth(u/.10f);
                float flicker=.80f+.20f*Sin(u*23f-now*9f+seed*3f);
                wid[i]=width*env*(.35f+.65f*rootTaper)*flicker*(.55f+.45f*(1f-u));
                float heat=Clamp(1.05f-u*1.1f-(1f-v)*.12f);
                float alpha=Clamp((1f-(float)Math.Pow(u,3f))*life*intensity*.96f);
                Color c=Heat(heat,gain);c.a=alpha;col[i]=c;
                core[i]=Clamp(heat*1.15f-.15f);
            }
            geo.Strip(pts,wid,col,core,samples,sideA);
        }

        // Palm ignition (reference 37.7-39s): licks sprout across the palm and
        // fingers, curling upward. strength 0..1 grows count AND length.
        internal static void Ignition(ShrineFurnaceGeometry geo,Vector3 at,Vector3 normal,
            Vector3 across,Vector3 fingers,float now,float strength,float gain,int samples)
        {
            strength=Clamp(strength);
            fingers=Vector3.ProjectOnPlane(fingers,normal);
            fingers=fingers.sqrMagnitude<.01f?Vector3.Cross(normal,across).normalized:fingers.normalized;
            const int N=13;
            float grown=strength*N;
            // Soft light pooled in the palm so the fire looks lit from within.
            geo.Disc(at+normal*.03f,normal,.075f*(.5f+.5f*strength),Heat(.78f,gain),Heat(.34f,gain),.50f*strength);
            for(int k=0;k<N;k++)
            {
                float gate=Smooth(grown-k);
                if(gate<=.01f)continue;
                float r=Hash(k*7+3);
                float lateral=(k/(float)(N-1)-.5f)*2f;
                // Roots cover the palm and creep up toward the fingers.
                Vector3 root=at+across*(lateral*.035f)+fingers*(.01f+.045f*Hash(k*13+1));
                Vector3 dir=(normal*.78f+Vector3.up*.34f+across*(lateral*.34f)+
                    fingers*(.12f*(r-.4f))).normalized;
                float length=(.14f+.20f*r)*(.35f+.65f*strength)*gate;
                float width=(.026f+.016f*r)*(.55f+.45f*strength);
                Tongue(geo,root,dir,length,width,.85f+.55f*Hash(k*5+9),Hash(k*3+2),
                    k*2.37f+1f,now,.035f+.03f*r,.07f*r,(Hash(k*11+4)-.5f)*.14f,
                    .46f,gate,gain,samples);
            }
        }

        // Braided column between the two palms (reference 41-42.5s).
        // `span` is the real hand distance; strands thin as it stretches and
        // fatten into a spindle as the hands return. Highlights flow bottom->top.
        internal static void Pillar(ShrineFurnaceGeometry geo,Vector3 bottom,Vector3 top,
            float now,float charge,float compact,float flare,float gain,int samples)
        {
            Vector3 axis=top-bottom;float span=axis.magnitude;
            if(span<.02f)return;
            Vector3 dir=axis/span;Vector3 sideA,sideB;ShrineFurnaceGeometry.Basis(dir,out sideA,out sideB);
            const int Strands=7;
            samples=Math.Max(8,Math.Min(24,samples));
            float spin=now*2.1f;
            float baseRadius=Mathf.Lerp(.034f,.082f,compact)*(1f+.25f*flare);
            for(int k=0;k<Strands;k++)
            {
                float r=Hash(k*17+5);
                float theta0=k*(6.2832f/Strands);
                float twist=(2.4f+1.3f*r)*(1f-.35f*compact);
                float dirSign=(k%2==0)?1f:-1f;
                for(int i=0;i<samples;i++)
                {
                    float s=i/(float)(samples-1);
                    float theta=theta0+spin*dirSign*(.8f+.4f*r)+s*twist*dirSign*3.1416f;
                    // Spindle envelope: waist at the hands, belly mid-column. Ends stay
                    // anchored on the REAL palm points at every span.
                    float belly=(float)Math.Pow(Math.Max(0f,Sin(s*3.14159f)),.55f);
                    float wob=1f+.22f*Sin(s*9f-now*6f+k*1.9f)+.10f*Sin(s*21f-now*11f+k);
                    float rad=baseRadius*belly*wob*(.65f+.35f*r);
                    Vector3 swirl=sideA*(Cos(theta)*rad)+sideB*(Sin(theta)*rad);
                    // Slow axial surge so the braid visibly flows hand-to-hand.
                    float surge=.015f*Sin(s*7f-now*5f+k)*belly;
                    pts[i]=bottom+dir*(span*s+surge)+swirl;
                    float ends=Smooth(s/.10f)*Smooth((1f-s)/.10f);
                    float bandFlow=Sin(s*15f-now*7.5f*dirSign+k*2.1f);
                    wid[i]=(.011f+.010f*r+.006f*charge)*(.8f+.4f*compact)*(.35f+.65f*ends)*
                        (.75f+.25f*bandFlow);
                    float heat=Clamp(.52f+.34f*bandFlow+.18f*belly+.25f*flare-.12f*(1f-charge));
                    Color c=Heat(heat,gain);c.a=Clamp(.92f*(.30f+.70f*ends));col[i]=c;
                    core[i]=Clamp(heat*1.1f-.1f);
                }
                geo.Strip(pts,wid,col,core,samples,sideA);
            }
            // Flame shed off both ends and up the column: the pillar breathes.
            int shed=4;
            for(int k=0;k<shed;k++)
            {
                float f=(k+.5f)/shed;
                Vector3 root=Vector3.Lerp(bottom,top,.12f+.76f*Hash(k*29+7));
                float ang=Hash(k*31+2)*6.2832f+now*.7f;
                Vector3 outward=(sideA*Cos(ang)+sideB*Sin(ang)).normalized;
                Vector3 d=(outward*.8f+dir*(k%2==0?.5f:-.5f)).normalized;
                Tongue(geo,root+outward*baseRadius*.6f,d,.11f+.10f*compact,.012f,
                    .6f+.3f*Hash(k+40),Hash(k*9+1),k*3.3f,now,.025f,.02f,
                    (Hash(k*7+3)-.5f)*.08f,.5f,.55f+.45f*charge,gain,10);
            }
        }

        // Compressed Fuga orb (reference 39-40.5s and 42.5s+): a white-hot
        // core, bands of fire orbiting on tilted planes, and streamers whipping
        // outward and swirling round the axis.
        internal static void Orb(ShrineFurnaceGeometry geo,Vector3 centre,Vector3 axis,
            float now,float radius,float energy,float flare,float gain,int samples,Vector3 eye)
        {
            if(radius<.01f || energy<=.02f)return;
            axis=axis.sqrMagnitude<.0001f?Vector3.up:axis.normalized;
            Vector3 sideA,sideB;ShrineFurnaceGeometry.Basis(axis,out sideA,out sideB);
            radius*=1f+.30f*flare+.04f*Sin(now*13f);
            // Hot core disc facing the viewer, soft rim.
            geo.Disc(centre,eye,radius*.78f,Heat(1f,gain),Heat(.62f,gain),energy);
            // Orbit bands: rings around the core on different planes, spinning.
            const int Bands=5;
            samples=Math.Max(10,Math.Min(24,samples));
            for(int k=0;k<Bands;k++)
            {
                float r=Hash(k*19+4);
                float tilt=k*(3.1416f/Bands)+.4f*Sin(now*.9f+k);
                Vector3 u=sideA*Cos(tilt)+axis*Sin(tilt);
                Vector3 v=sideB*Cos(tilt*.7f+1f)+Vector3.Cross(u,sideB)*Sin(tilt*.7f+1f);
                v=Vector3.ProjectOnPlane(v,u).normalized;
                float dirSign=(k%2==0)?1f:-1f;
                float arc=2.6f+.8f*r;                       // each band covers part of a turn
                float start=now*(3.2f+1.6f*r)*dirSign+k*1.9f;
                for(int i=0;i<samples;i++)
                {
                    float s=i/(float)(samples-1);
                    float a=start+(s-.5f)*arc*dirSign;
                    float rr=radius*(.92f+.10f*Sin(a*2f+now*5f));
                    pts[i]=centre+u*(Cos(a)*rr)+v*(Sin(a)*rr);
                    float env=(float)Math.Sin(Math.PI*s);
                    wid[i]=radius*(.17f+.07f*r)*env;
                    float heat=Clamp(.80f-.45f*s*(dirSign>0?1f:0f)-.25f*(1f-s)*(dirSign>0?0f:1f)+.2f*flare);
                    Color c=Heat(heat,gain);c.a=Clamp(energy*.95f*(.25f+.75f*env));col[i]=c;
                    core[i]=Clamp(heat);
                }
                geo.Strip(pts,wid,col,core,samples,u);
            }
            // Streamers: tongues thrown off the surface that whip round the axis.
            const int Streams=9;
            for(int k=0;k<Streams;k++)
            {
                float r=Hash(k*23+6);
                float ang=k*(6.2832f/Streams)+r*.8f+now*.35f;
                float lat=(Hash(k*41+9)-.5f)*1.7f;
                Vector3 radial=(sideA*Cos(ang)+sideB*Sin(ang)).normalized;
                Vector3 outward=(radial*Cos(lat)+axis*Sin(lat)).normalized;
                Vector3 tangent=Vector3.Cross(axis,radial).normalized;
                // Throw outward, then swing tangentially (the whip in the reference).
                Vector3 d=(outward*.85f+tangent*.55f).normalized;
                float length=(.16f+.26f*r)*(.5f+.5f*energy)*(1f+.5f*flare);
                Tongue(geo,centre+outward*radius*.85f,d,length,.016f+.010f*r,
                    .55f+.35f*r,Hash(k*5+8),k*2.9f+r,now,.05f+.04f*r,.03f,
                    (r-.5f)*.22f,.42f,energy,gain,TongueSamples);
            }
        }


        // Whipping fire lash (reference: the long jagged ribbons thrown off Sukuna's hands):
        // follows `path`, kinked into sharp zig-zags whose amplitude grows toward the free end
        // and crawls along it, cel-banded like the rest. `age01` 0 = fresh/thick, 1 = burnt out.
        private static readonly Vector3[] lashPts=new Vector3[24];
        internal static void Lash(ShrineFurnaceGeometry geo,Vector3[] path,int n,float width,float now,
            float seed,float amplitude,float intensity,float gain)
        {
            if(n<3 || intensity<=.02f)return;
            int m=Math.Min(24,n);
            for(int i=0;i<m;i++)
            {
                float f=i/(float)(m-1)*(n-1);
                int k=(int)f;float t=f-k;
                lashPts[i]=k>=n-1?path[n-1]:Vector3.Lerp(path[k],path[k+1],t);
            }
            Vector3 up=Vector3.up;
            for(int i=0;i<m;i++)
            {
                float u=i/(float)(m-1);
                Vector3 tan=lashPts[Math.Min(m-1,i+1)]-lashPts[Math.Max(0,i-1)];
                if(tan.sqrMagnitude<1e-8f)tan=Vector3.forward;
                tan.Normalize();
                Vector3 side=Vector3.Cross(tan,up);
                if(side.sqrMagnitude<.01f)side=Vector3.Cross(tan,Vector3.right);
                side.Normalize();
                Vector3 bin=Vector3.Cross(tan,side);
                // Saw-tooth kinks travelling along the lash.
                float ph=u*7.5f+seed-now*3.2f;
                float saw=Frac(ph);float zig=(saw<.5f?saw*4f-1f:3f-saw*4f);
                float zig2=Sin(u*13f+seed*1.7f+now*5f);
                float amp=amplitude*(.25f+.75f*u);
                pts[i]=lashPts[i]+side*(zig*amp)+bin*(zig2*amp*.45f);
                float env=(float)Math.Pow(Math.Max(0f,Math.Sin(Math.PI*Math.Pow(u,.65f))),.6f);
                wid[i]=width*env*(.75f+.25f*Sin(u*29f+seed*3f-now*8f));
                float heat=Clamp(.95f-.75f*u+.15f*zig2);
                Color c=Heat(heat,gain);c.a=Clamp(intensity*(1f-.55f*u*u));col[i]=c;
                core[i]=heat;
            }
            geo.Strip(pts,wid,col,core,m,Vector3.up);
        }

        // Streamers trailing back from an arrow head / held orb along -axis.
        internal static void Wake(ShrineFurnaceGeometry geo,Vector3 tip,Vector3 axis,Vector3 up,
            float now,float scale,float intensity,float gain,int count)
        {
            axis=axis.normalized;Vector3 side=Vector3.Cross(axis,up).normalized;
            for(int k=0;k<count;k++)
            {
                float r=Hash(k*37+11);
                float h=((k/(float)Math.Max(1,count-1))-.5f)*2f;
                Vector3 root=tip-axis*(.04f+.10f*r)+up*(h*.07f*scale)+side*((r-.5f)*.05f*scale);
                Vector3 d=(-axis+up*(h*.30f)+side*((r-.5f)*.25f)).normalized;
                Tongue(geo,root,d,(.22f+.22f*r)*scale,.020f*scale,.40f+.25f*r,Hash(k*13+5),
                    k*2.1f+r,now,.035f*scale,.01f,(h*.5f)*.08f,.5f,intensity,gain,TongueSamples);
            }
        }
    }
}
