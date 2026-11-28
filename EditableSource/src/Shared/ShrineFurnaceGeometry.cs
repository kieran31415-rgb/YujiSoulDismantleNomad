using System;
using System.Collections.Generic;
using UnityEngine;

namespace ShrineNomad
{
    // Pure geometry; also executed by the offline verification/export harness.
    // No camera billboarding, particle simulation, native calls or per-ribbon objects.
    internal sealed class ShrineFurnaceGeometry
    {
        internal const int MaxVertices=48000;
        internal readonly List<Vector3> vertices=new List<Vector3>(MaxVertices);
        internal readonly List<Color> colors=new List<Color>(MaxVertices);
        internal readonly List<int> triangles=new List<int>(MaxVertices*6);
        private readonly Vector3[] curve=new Vector3[49];
        private readonly float[] opacity=new float[49];
        private readonly float[] lanes=new float[10];
        private readonly Color[] shades=new Color[10];
        internal Vector3 origin;
        // World-space viewer position; lets flowing flame strips turn toward the eye.
        internal Vector3 eye;
        internal bool hasEye;
        internal float highlight=1f, emission=1f;
        /// <summary>Anime fire palette (regular Furnace): saturated orange body, yellow-white core,
        /// dark-red edges; still a soft gradient across the width.</summary>
        internal bool anime;
        internal int droppedRibbons;
        internal int topologyHash=17;
        private static readonly Color Deep=new Color(.718f,.227f,.043f,1f);
        private static readonly Color Orange=new Color(.961f,.416f,.047f,1f);
        private static readonly Color Gold=new Color(1f,.667f,.125f,1f);
        private static readonly Color Yellow=new Color(1f,.855f,.271f,1f);
        private static readonly Color Pale=new Color(1f,.961f,.690f,1f);
        internal static float Sin(float v){return (float)Math.Sin(v);}
        internal static float Cos(float v){return (float)Math.Cos(v);}
        internal static float Clamp(float v){return Math.Max(0f,Math.Min(1f,v));}
        internal static float Smooth(float v){v=Clamp(v);return v*v*(3f-2f*v);}
        internal void Clear(Vector3 at)
        {vertices.Clear();colors.Clear();triangles.Clear();origin=at;droppedRibbons=0;topologyHash=17;}
        internal static void Basis(Vector3 axis,out Vector3 side,out Vector3 up)
        {
            axis=axis.sqrMagnitude<.00001f?Vector3.forward:axis.normalized;
            // Continuous projected world up except close to the vertical pole.
            Vector3 reference=Math.Abs(Vector3.Dot(axis,Vector3.up))>.96f?Vector3.forward:Vector3.up;
            side=Vector3.Cross(reference,axis).normalized;
            up=Vector3.Cross(axis,side).normalized;
        }
        internal void Bezier(Vector3 a,Vector3 b,Vector3 c,Vector3 d,
            Vector3 widthAxis,float width,float time,float seed,int samples=25,
            float alpha=1f,bool pointedRoot=false,float turbulence=1f,bool filament=false)
        {
            samples=Math.Max(4,Math.Min(49,samples));
            Vector3 length=d-a;
            Vector3 depth=Vector3.Cross(length.normalized,widthAxis).normalized;
            for(int i=0;i<samples;i++)
            {
                float u=i/(float)(samples-1),v=1f-u;
                float envelope=Sin(u*(float)Math.PI);
                curve[i]=a*(v*v*v)+b*(3f*v*v*u)+c*(3f*v*u*u)+d*(u*u*u)+
                    widthAxis*(envelope*width*.14f*turbulence*(Sin(time*2.7f+seed+u*8f)+.35f*Sin(time*8.3f-seed+u*17f)))+
                    depth*(envelope*width*.23f*turbulence*Sin(time*1.8f+seed*2f+u*9f));
                opacity[i]=alpha;
            }
            Ribbon(curve,opacity,samples,widthAxis,width,time,seed,pointedRoot,filament);
        }
        // Lenticular closed cross-section. Two bowed faces, no crossed quads.
        // Golden veins are narrow geometry bands ON each face, not additive overlays.
        internal void Ribbon(Vector3[] points,float[] alphas,int count,
            Vector3 widthAxis,float width,float time,float seed,bool pointedRoot=false,bool filament=false,float[] coordinates=null)
        {
            const int Ring=20;
            if(count<2 || width<=0f)return;
            if(vertices.Count+count*Ring>MaxVertices){droppedRibbons++;return;}
            topologyHash=unchecked(topologyHash*31+count);
            int first=vertices.Count;
            Vector3 transported=widthAxis.normalized;
            for(int i=0;i<count;i++)
            {
                float u=i/(float)(count-1);
                float q=coordinates==null?u:coordinates[i]*.33f;
                Vector3 tangent=points[Math.Min(count-1,i+1)]-points[Math.Max(0,i-1)];
                if(tangent.sqrMagnitude<.0000001f)tangent=Vector3.up;
                tangent=tangent.normalized;
                Vector3 side=transported-tangent*Vector3.Dot(transported,tangent);
                if(side.sqrMagnitude<.001f)
                {Vector3 unused;Basis(tangent,out side,out unused);}
                side=side.normalized;
                if(Vector3.Dot(side,transported)<0f)side=-side;
                transported=side;
                Vector3 normal=Vector3.Cross(tangent,side).normalized;
                float env=(pointedRoot?Smooth(u*7f):.65f+.35f*Smooth(u*8f))*
                    (float)Math.Pow(Math.Max(0f,1f-u),.65f);
                // Unequal coherent lobes and small travelling teeth; endpoints remain exact.
                float lobes=.65f+.30f*Sin(q*13f+seed+time*1.7f)+.19f*Sin(q*31f-seed-time*4.1f);
                lobes=Math.Max(.17f,lobes);
                float w=width*env*lobes;
                if(i==count-1 || (pointedRoot&&i==0))w=0f;
                float lane1=-.38f+.14f*Sin(q*11f-time*3.2f+seed);
                float lane2=.35f+.13f*Sin(q*17f-time*5.1f-seed*1.7f);
                float spread1=.085f+.045f*(1f+Sin(q*19f+time*4.7f+seed));
                float spread2=.045f+.035f*(1f+Sin(q*23f-time*6.1f+seed));
                lanes[0]=-1f;lanes[1]=-.91f;lanes[2]=lane1-spread1;
                lanes[3]=lane1;lanes[4]=lane1+spread1;
                lanes[5]=lane2-spread2;lanes[6]=lane2;lanes[7]=lane2+spread2;
                lanes[8]=.92f;lanes[9]=1f;
                float hot=Clamp((Sin(q*9f-time*4.3f+seed)+.45f)*highlight);
                shades[0]=Color.Lerp(Deep,Gold,.4f+.3f*Sin(q*15f-time*2.1f+seed));
                Color body=Color.Lerp(Orange,Deep,.22f+.18f*Sin(q*16f+seed-time*1.4f));
                shades[1]=body;shades[2]=body;shades[3]=Color.Lerp(Yellow,Pale,hot);
                shades[4]=Color.Lerp(body,Gold,Clamp(Sin(q*21f-time*3.8f+seed)));shades[5]=Color.Lerp(body,Deep,.35f);shades[6]=Color.Lerp(Gold,Yellow,hot);
                shades[7]=body;shades[8]=Color.Lerp(Orange,Gold,.4f);shades[9]=Gold;
                float edgeWave=.10f*Sin(q*43f+seed+time*9.4f);
                float gain=Math.Max(.25f,Math.Min(1.3f,emission));
                for(int j=0;j<Ring;j++)
                {
                    int k=j<10?j:19-j;
                    float s=lanes[k], face=j<10?1f:-1f;
                    float edge=1f+edgeWave*Math.Abs(s*s*s);
                    Vector3 pos=points[i]+side*(s*w*edge)+normal*(face*w*.13f*(1f-s*s));
                    Color color=filament?Color.Lerp(Gold,Pale,.55f):shades[k];
                    color.r*=gain;color.g*=gain;color.b*=gain;
                    color.a=Clamp(alphas[i])*(k==0||k==9?.68f:.98f);
                    vertices.Add(pos-origin);colors.Add(color);
                }
                if(i==0)continue;
                for(int j=0;j<Ring;j++)
                {
                    int a=first+(i-1)*Ring+j,b=first+(i-1)*Ring+(j+1)%Ring;
                    int c=first+i*Ring+j,d=first+i*Ring+(j+1)%Ring;
                    triangles.Add(a);triangles.Add(c);triangles.Add(b);
                    triangles.Add(b);triangles.Add(c);triangles.Add(d);
                }
            }
        }
        // R2 flowing-flame strip: five colour lanes, single sheet (the renderer
        // draws both faces), gently lifted in the middle, turned toward the viewer
        // so a thin tongue never goes edge-on. 5 vertices per sample, not 20.
        internal void Strip(Vector3[] points,float[] widths,Color[] tints,float[] heat,
            int count,Vector3 widthAxis)
        {
            const int Lanes=5;
            if(count<2)return;
            if(vertices.Count+count*Lanes>MaxVertices){droppedRibbons++;return;}
            topologyHash=unchecked(topologyHash*31+count*7+3);
            int first=vertices.Count;
            Vector3 transported=widthAxis.sqrMagnitude<.0001f?Vector3.right:widthAxis.normalized;
            for(int i=0;i<count;i++)
            {
                Vector3 tangent=points[Math.Min(count-1,i+1)]-points[Math.Max(0,i-1)];
                if(tangent.sqrMagnitude<.0000001f)tangent=Vector3.up;
                tangent=tangent.normalized;
                Vector3 side=transported-tangent*Vector3.Dot(transported,tangent);
                if(side.sqrMagnitude<.001f)
                {Vector3 unused;Basis(tangent,out side,out unused);}
                side=side.normalized;
                if(Vector3.Dot(side,transported)<0f)side=-side;
                transported=side;
                Vector3 facing=side;
                if(hasEye)
                {
                    Vector3 toEye=eye-points[i];
                    Vector3 viewSide=Vector3.Cross(tangent,toEye);
                    if(viewSide.sqrMagnitude>.000004f)
                    {
                        viewSide=viewSide.normalized;
                        if(Vector3.Dot(viewSide,side)<0f)viewSide=-viewSide;
                        Vector3 mixed=side*.35f+viewSide*.65f;
                        if(mixed.sqrMagnitude>.0001f)facing=mixed.normalized;
                    }
                }
                Vector3 lift=Vector3.Cross(tangent,facing).normalized;
                float w=Math.Max(0f,widths[i]);
                if(i==0||i==count-1)w*=.35f;
                Color baseColor=tints[i];
                float h=Clamp(heat[i]);
                Color edge=new Color(baseColor.r*.80f,baseColor.g*.58f,baseColor.b*.50f,baseColor.a*.22f);
                Color mid=new Color(baseColor.r*.94f,baseColor.g*.88f,baseColor.b*.80f,baseColor.a*.82f);
                Color centre=Color.Lerp(baseColor,Pale,h*.55f);centre.a=baseColor.a;
                if(anime)
                {
                    float a=baseColor.a;
                    // Stronger separation between the bands: a deep red rim, a saturated orange body and a
                    // core that only goes white-hot at the very hottest, so a flame reads red -> orange ->
                    // gold -> white instead of one yellow mass.
                    edge=new Color(.58f,.055f,.015f,a*.85f);                                  // deep red rim
                    mid=Color.Lerp(new Color(.93f,.22f,.02f,a),new Color(1f,.50f,.06f,a),h);  // saturated orange
                    centre=Color.Lerp(new Color(1f,.70f,.16f,a),new Color(1f,.95f,.74f,a),Mathf.Pow(h,1.4f));
                }
                for(int j=0;j<Lanes;j++)
                {
                    float s=(j-2)*.5f;
                    Vector3 pos=points[i]+facing*(s*w)+lift*(w*.10f*(1f-s*s));
                    Color c=j==2?centre:(j==1||j==3)?mid:edge;
                    vertices.Add(pos-origin);colors.Add(c);
                }
                if(i==0)continue;
                for(int j=0;j<Lanes-1;j++)
                {
                    int a=first+(i-1)*Lanes+j,b=a+1;
                    int c2=first+i*Lanes+j,d=c2+1;
                    triangles.Add(a);triangles.Add(c2);triangles.Add(b);
                    triangles.Add(b);triangles.Add(c2);triangles.Add(d);
                }
            }
        }
        // Soft camera-facing glow disc: bright core fading to a transparent rim.
        internal void Disc(Vector3 centre,Vector3 toward,float radius,Color core,Color rim,float alpha)
        {
            const int Seg=12;
            if(radius<=.001f || alpha<=.01f)return;
            if(vertices.Count+1+Seg*2>MaxVertices){droppedRibbons++;return;}
            topologyHash=unchecked(topologyHash*31+1001);
            Vector3 facing=hasEye?(eye-centre):toward;
            if(facing.sqrMagnitude<.0001f)facing=Vector3.up;
            Vector3 u,v;Basis(facing,out u,out v);
            int first=vertices.Count;
            Color c0=core;c0.a=Clamp(alpha);
            vertices.Add(centre-origin);colors.Add(c0);
            Color c1=Color.Lerp(core,rim,.65f);c1.a=Clamp(alpha*.78f);
            Color c2=rim;c2.a=0f;
            for(int k=0;k<Seg;k++)
            {
                float a=k/(float)Seg*6.2831853f;
                Vector3 dir=u*Cos(a)+v*Sin(a);
                vertices.Add(centre+dir*(radius*.55f)-origin);colors.Add(c1);
            }
            for(int k=0;k<Seg;k++)
            {
                float a=k/(float)Seg*6.2831853f;
                Vector3 dir=u*Cos(a)+v*Sin(a);
                vertices.Add(centre+dir*radius-origin);colors.Add(c2);
            }
            for(int k=0;k<Seg;k++)
            {
                int n=(k+1)%Seg;
                int i1=first+1+k,i2=first+1+n,o1=first+1+Seg+k,o2=first+1+Seg+n;
                triangles.Add(first);triangles.Add(i1);triangles.Add(i2);
                triangles.Add(i1);triangles.Add(o1);triangles.Add(i2);
                triangles.Add(i2);triangles.Add(o1);triangles.Add(o2);
            }
        }
        internal void Arrow(Vector3 tip,Vector3 axis,Vector3 up,float time,float formation,
            float scale,float headLength,float spread,float ribbonWidth,int branches,int samples)
        {
            int firstVertex=vertices.Count;
            axis=axis.normalized;
            up=(up-axis*Vector3.Dot(up,axis)).normalized;
            Vector3 side=Vector3.Cross(axis,up).normalized;
            float length=headLength*scale;
            float height=spread*scale*(.45f+.55f*Smooth(formation));
            // The tip is an invariant world point, independent of scale or animation.
            Bezier(tip-axis*length,tip-axis*length*.72f+up*.025f,
                tip-axis*length*.25f,tip,up,ribbonWidth*scale*.8f,time,1.1f,samples,1f,true);
            branches=Math.Max(3,Math.Min(9,branches));
            for(int k=0;k<branches;k++)
            {
                bool upper=k%3!=2;
                float band=(k/3)/2f;
                float sign=upper?1f:-1f;
                float h=height*sign*(upper?(.7f+.32f*band):(.44f+.16f*band));
                float reach=length*(.43f+.10f*(k%3)+.09f*band);
                Vector3 depth=side*((k%3-1)*.055f*scale);
                Vector3 root=tip-axis*(length*(.012f+.035f*(k%3)));
                Vector3 end=tip-axis*(reach+.10f*Sin(time*1.6f+k))+up*h+depth;
                // Root converges into the wedge; upper curtain curls back then forward.
                Vector3 b=tip-axis*(length*.28f)+up*(h*.30f)+depth;
                Vector3 c=tip-axis*(reach+length*.25f)+up*(h*1.18f)+depth;
                float w=ribbonWidth*scale*(upper?1f:.7f)*(1f-.17f*band);
                Bezier(root,b,c,end,up,w,time,k*2.71f+3,samples,1f,true);
                if(k<4)
                {
                    // 53.7-55.1: small split tongues break the upper/lower curtain.
                    Vector3 split=root*.216f+b*.432f+c*.288f+end*.064f;
                    Vector3 splitEnd=end-axis*(.08f+.035f*(k%2))+up*(h*.16f);
                    Bezier(split,split+up*h*.32f-axis*.09f,splitEnd+axis*.07f,splitEnd,
                        up,w*.42f,time,31f+k,samples,1f,true);
                    Vector3 hook=end-axis*.06f+up*sign*.065f;
                    Bezier(root+axis*.015f,b+up*h*.15f,c+axis*.10f,hook,
                        side*.3f+up,.012f*scale,time,16f+k,samples,1f,true,.5f,true);
                }
            }
            // Small depth-facing tongues keep the curtain substantial from
            // above/below. This volume is a VR extrapolation of the 2D reference.
            for(int k=0;k<2;k++)
            {
                float sign=k==0?1f:-1f;
                Vector3 reach=side*(sign*.14f*scale);
                Bezier(tip-axis*length*.05f,tip-axis*length*.42f+reach,
                    tip-axis*length*.9f+reach+up*(k==0?.06f:-.035f)*scale,
                    tip-axis*length*.82f+reach*.8f,side,.042f*scale,
                    time,52f+k*3f,samples,1f,true);
            }
            // A bent ribbon's cross-section can otherwise protrude ahead of
            // its Bezier endpoint. Collapse the final 3.5cm into the SAME tip
            // used by swept collision, regardless of scale, turbulence or roll.
            for(int i=firstVertex;i<vertices.Count;i++)
            {
                Vector3 p=vertices[i]+origin-tip;
                float along=Vector3.Dot(p,axis);
                if(along<=-.035f)continue;
                Vector3 lateral=p-axis*along;
                vertices[i]=tip-origin+axis*Math.Min(0f,along)+lateral*Clamp(-along/.035f);
            }
        }
    }
}
