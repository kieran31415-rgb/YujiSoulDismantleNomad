using System.Collections.Generic;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// Line-art helpers that append ink strokes and scissors to a caller's vertex/colour/index lists.
    /// "Eye" strokes face the viewer (for things in the air or on bodies); "flat" strokes lie on a surface
    /// (the Scissor Spiderweb on the floor). Colours go through the Slash Colour setting.
    /// </summary>
    internal static class ShrineInk
    {
        /// <summary>A quad from a to b, width w, lying in the plane with normal n.</summary>
        internal static void FlatQuad(List<Vector3> v,List<Color> c,List<int> t,Vector3 a,Vector3 b,float wa,float wb,Color col,Vector3 n)
        {
            Vector3 dir=b-a;
            if(dir.sqrMagnitude<1e-8f)return;
            Vector3 side=Vector3.Cross(n,dir);
            if(side.sqrMagnitude<1e-10f)return;
            side.Normalize();
            int i=v.Count;
            v.Add(a+side*wa*.5f);v.Add(a-side*wa*.5f);v.Add(b-side*wb*.5f);v.Add(b+side*wb*.5f);
            c.Add(col);c.Add(col);c.Add(col);c.Add(col);
            t.Add(i);t.Add(i+1);t.Add(i+2);t.Add(i);t.Add(i+2);t.Add(i+3);
        }
        /// <summary>A quad from a to b, width w, turned to face the eye.</summary>
        internal static void EyeQuad(List<Vector3> v,List<Color> c,List<int> t,Vector3 a,Vector3 b,float wa,float wb,Color col,Vector3 eye)
        {
            Vector3 dir=b-a;
            if(dir.sqrMagnitude<1e-8f)return;
            Vector3 n=eye-(a+b)*.5f;
            if(n.sqrMagnitude<1e-8f)return;
            FlatQuad(v,c,t,a,b,wa,wb,col,n.normalized);
        }

        /// <summary>
        /// Line-art scissors: two blades pointing along fwd from the pivot, two looped handles behind it.
        /// snip 0..1 opens and closes the blades. When flat, they lie in the plane whose normal is up;
        /// otherwise they face the eye. Drawn as a white outline under a black core (or only `fill` when
        /// outline is false).
        /// </summary>
        internal static void Scissors(List<Vector3> v,List<Color> c,List<int> t,Vector3 pivot,Vector3 fwd,Vector3 up,
            float size,float snip,bool flat,Vector3 eye,Color fill,Color outline,bool drawOutline,int ringSegments=6,
            float stroke=0f)
        {
            if(fwd.sqrMagnitude<1e-6f || up.sqrMagnitude<1e-6f)return;
            fwd.Normalize();up.Normalize();
            Vector3 side=Vector3.Cross(up,fwd);
            if(side.sqrMagnitude<1e-6f)return;
            side.Normalize();
            float open=Mathf.Lerp(.08f,.42f,Mathf.Clamp01(snip));
            // stroke > 0: fixed line widths (blade width in metres) whatever the glyph size, matching the
            // thin scissors drawn on enemies.
            float blade=stroke>0f?stroke:size*.075f,arm=stroke>0f?stroke*.82f:size*.05f,ring=stroke>0f?stroke*.73f:size*.045f;
            for(int pass=drawOutline?0:1;pass<2;pass++)
            {
                bool rim=pass==0;
                Color col=rim?outline:fill;
                float grow=rim?1.9f:1f;
                for(int k=-1;k<=1;k+=2)
                {
                    Vector3 bladeDir=(fwd*Mathf.Cos(open)+side*k*Mathf.Sin(open)).normalized;
                    Vector3 tip=pivot+bladeDir*size;
                    Seg(v,c,t,pivot,tip,blade*grow,rim?blade*.6f:0f,col,flat,up,eye);
                    Vector3 handleDir=(-fwd*Mathf.Cos(open)+side*k*Mathf.Sin(open)*1.6f).normalized;
                    Vector3 ringCentre=pivot+handleDir*size*.55f;
                    float r=size*.18f;
                    Seg(v,c,t,pivot,ringCentre-handleDir*r,arm*grow,arm*grow,col,flat,up,eye);
                    int n=Mathf.Max(4,ringSegments);
                    for(int q=0;q<n;q++)
                    {
                        float a0=q/(float)n*Mathf.PI*2f,a1=(q+1)/(float)n*Mathf.PI*2f;
                        Vector3 p0=ringCentre+(handleDir*Mathf.Cos(a0)+side*Mathf.Sin(a0))*r;
                        Vector3 p1=ringCentre+(handleDir*Mathf.Cos(a1)+side*Mathf.Sin(a1))*r;
                        Seg(v,c,t,p0,p1,ring*grow,ring*grow,col,flat,up,eye);
                    }
                }
            }
        }
        private static void Seg(List<Vector3> v,List<Color> c,List<int> t,Vector3 a,Vector3 b,float wa,float wb,Color col,bool flat,Vector3 up,Vector3 eye)
        {
            if(flat)FlatQuad(v,c,t,a,b,wa,wb,col,up);
            else EyeQuad(v,c,t,a,b,wa,wb,col,eye);
        }
    }
}
