using UnityEngine;
using System.Collections.Generic;

namespace ShrineNomad
{
    /// <summary>
    /// The domain's continuous Dismantle strokes, filling the whole barrier in every direction.
    ///
    /// The old field rebuilt one giant mesh from every visible slash each frame (thousands of
    /// strokes x 16 vertices on the CPU, plus three camera ray tests each), so it lagged, and its
    /// shrine-occlusion test culled a ~20 m bubble around the shrine, which sits 7 m behind the
    /// player: slashes only showed in front of you.
    ///
    /// Now: a ring of pre-built batch meshes, each holding a few hundred strokes at fixed world
    /// positions. Batches flash in a staggered cycle; each is drawn with ONE DrawMesh and faded
    /// through a MaterialPropertyBlock, so per-frame cost is a handful of draw calls. A batch is
    /// regenerated with fresh random strokes right after it fades (at most one per frame), so the
    /// pattern never repeats. Strokes are spread 360 degrees around the player with extra density
    /// near the camera, and only strokes that would pass through the shrine model are skipped.
    /// </summary>
    internal sealed class ShrineDomainSlashField
    {
        private const int Batches=20;
        // R76: cuts hold for several anime drawings (measured on the Shibuya Furnace clip) instead of a 0.15 s blink;
        // the count per batch drops to 70% so about the same number are on screen at once.
        private const float Cycle=.60f;          // every batch flashes once per cycle
        private const float PopIn=.02f;
        private const float HoldUntil=.20f;
        private const float Visible=.30f;        // ~10 batches visible at any moment
        private static readonly int ColorId=Shader.PropertyToID("_Color");

        private readonly Mesh[] meshes=new Mesh[Batches];
        private readonly int[] builtPass=new int[Batches];
        private readonly MaterialPropertyBlock block=new MaterialPropertyBlock();
        private readonly List<Vector3> vertices=new List<Vector3>(8192);
        private readonly List<Color> colors=new List<Color>(8192);
        private readonly List<int> indices=new List<int>(24576);
        private Material material;
        private readonly ShrineDomainCutChunks chunks=new ShrineDomainCutChunks();
        private Vector3 centre,shrineCentre;
        private bool built,hasShrine;
        private int seedBase;

        internal void Build()
        {
            if(built)return;
            for(int i=0;i<Batches;i++)
            {
                meshes[i]=new Mesh{name="SHRINE slash batch "+i};
                meshes[i].MarkDynamic();
                builtPass[i]=int.MinValue;
            }
            material=ShrineDomainShared.MakeMaterial("SHRINE slash batch",3150);
            seedBase=System.Environment.TickCount;
            built=true;
        }
        internal void SetCentre(Vector3 c){centre=c;}
        internal void SetShrine(Vector3 at)
        {
            shrineCentre=at;hasShrine=true;
            // A new domain: every batch is rebuilt around the new centre on its next flash.
            for(int i=0;i<Batches;i++)builtPass[i]=int.MinValue;
        }

        private static int StrokesPerBatch
        {
            get
            {
                // long strokes only: far fewer (overdraw). High VFX: 30% denser.
                int strokes=Mathf.Clamp(Mathf.RoundToInt(80f+ShrineDomainConfig.Radius*.45f),90,170);
                return ShrineVfx.IsHigh?Mathf.RoundToInt(strokes*1.3f):strokes;
            }
        }

        private float Rand(ref uint state)
        {
            state^=state<<13;state^=state>>17;state^=state<<5;
            return (state&0xFFFFFF)/16777216f;
        }

        /// <summary>True when a stroke would cut through the shrine model itself.</summary>
        private bool HitsShrine(Vector3 a,Vector3 b)
        {
            if(!hasShrine)return false;
            float footprint=ShrineDomainModel.Footprint*.92f;
            float top=shrineCentre.y+ShrineDomainModel.Footprint*2.2f;
            if(Mathf.Min(a.y,b.y)>top)return false;
            Vector2 p=new Vector2(shrineCentre.x,shrineCentre.z);
            Vector2 x=new Vector2(a.x,a.z),d=new Vector2(b.x-a.x,b.z-a.z);
            float len=d.sqrMagnitude;
            float t=len>.00001f?Mathf.Clamp01(Vector2.Dot(p-x,d)/len):0f;
            return (p-(x+d*t)).sqrMagnitude<footprint*footprint;
        }

        private void Rebuild(int batch,int pass,Vector3 eye)
        {
            uint state=(uint)(seedBase^(batch*7919+pass*104729+1))|1u;
            float radius=ShrineDomainConfig.Radius;
            // Normal density is 75% of the full field; holding the two-Dismantle sign restores 100%.
            int count=Mathf.RoundToInt(StrokesPerBatch*1.40f*(ShrineDomainController.SignHeld?1f:.75f));
            vertices.Clear();colors.Clear();indices.Clear();
            Vector3 eyeFlat=new Vector3(eye.x,centre.y,eye.z);
            for(int s=0,attempts=0;s<count && attempts<count*3;attempts++)
            {
                // Three bands so a 200m domain is filled all the way out: 45% close around you (above
                // and below too, so an airborne shrine is surrounded), 30% mid-range, 25% far - far ones
                // fewer per square metre but longer and wider so they still read.
                float band=Rand(ref state);
                int tier=band<.45f?0:band<.75f?1:2;
                bool near=tier==0;
                float rMin=tier==0?0f:tier==1?Mathf.Min(26f,radius*.5f):Mathf.Min(80f,radius*.75f);
                float rMax=tier==0?Mathf.Min(26f,radius):tier==1?Mathf.Min(80f,radius):radius;
                float r=Mathf.Sqrt(Mathf.Lerp(rMin*rMin,rMax*rMax,Rand(ref state)));
                float theta=Rand(ref state)*Mathf.PI*2f;
                Vector3 origin=near?new Vector3(eye.x,eye.y,eye.z):centre;
                Vector3 at=origin+new Vector3(Mathf.Cos(theta)*r,0f,Mathf.Sin(theta)*r);
                Vector3 off=at-centre;off.y=0f;
                if(off.sqrMagnitude>radius*radius)continue;
                at.y=near?eye.y+Mathf.Lerp(-7f,12f,Rand(ref state))
                         :centre.y+Mathf.Lerp(-.12f,.32f,Rand(ref state))*Mathf.Min(radius,120f);
                // Fully random orientation (any angle, not just near-horizontal sweeps), and a mixed
                // length distribution: many short nicks, some long clean sweeps.
                Vector3 dir=new Vector3(Rand(ref state)*2f-1f,(Rand(ref state)*2f-1f)*.9f,Rand(ref state)*2f-1f);
                if(dir.sqrMagnitude<.05f)dir=Vector3.right;
                dir.Normalize();
                // Only the long clean sweeps (the short nicks and mid strokes are gone).
                float length=Mathf.Lerp(10f,20f,Rand(ref state))
                    *(tier==0?1f:tier==1?1.6f:2.6f);
                float width=Mathf.Lerp(.011f,.032f,Rand(ref state))*(tier==0?1f:tier==1?1.8f:3.2f)*Mathf.Lerp(.7f,1.2f,length/20f);   // thin cuts
                Rand(ref state);float bend=0f;   // R76: every cut is a straight line (the draw keeps the random sequence)
                Vector3 a=at-dir*(length*.5f),b=at+dir*(length*.5f);
                if(HitsShrine(a,b))continue;
                AddStroke(at,dir,length,width,bend,Rand(ref state));
                s++;
            }
            Mesh m=meshes[batch];
            m.Clear();
            if(vertices.Count>0)
            {
                m.indexFormat=vertices.Count>65000?UnityEngine.Rendering.IndexFormat.UInt32:UnityEngine.Rendering.IndexFormat.UInt16;
                m.SetVertices(vertices);m.SetColors(colors);m.SetTriangles(indices,0,true);
            }
            builtPass[batch]=pass;
        }

        // R76: a finer lens - long needle tips, a full straight belly - 9 stations instead of 7.
        private static readonly float[] StrokeU={0f,.05f,.15f,.30f,.5f,.70f,.85f,.95f,1f};
        private static readonly float[] StrokeW={0f,.22f,.60f,.90f,1f,.90f,.60f,.22f,0f};
        /// <summary>A lens-shaped blade-cut on a slight arc: solid black core, thin white rim, needle
        /// tips. Two crossed planes so it reads from any side; the belly sits off-centre per stroke.</summary>
        private void AddStroke(Vector3 at,Vector3 direction,float length,float width,float bend,float skew)
        {
            Vector3 normal=Vector3.Cross(direction,Vector3.up);
            if(normal.sqrMagnitude<.01f)normal=Vector3.Cross(direction,Vector3.right);
            normal.Normalize();
            Vector3 cross=Vector3.Cross(direction,normal).normalized;
            float shift=(skew-.5f)*.3f;
            int n=StrokeU.Length;
            for(int plane=0;plane<2;plane++)
            {
                Vector3 side=plane==0?normal:cross;
                // R76: both planes bend the SAME way. Before, plane 0 bowed along `cross` and plane 1 along `normal`,
                // so one stroke showed as two arcs bowing apart - a sideways "()" eye shape - from most angles.
                Vector3 bendDir=cross;
                for(int layer=0;layer<2;layer++)
                {
                    bool core=layer==1;
                    float w=core?width*.76f:width;
                    float scale=core?.985f:1f;
                    // Open domain: black cuts with a thin white rim. Closed domain (black chamber):
                    // white cuts with a thin dark rim so they read against the dark.
                    // Same look in the closed domain as in the open one (was pure white there), through the
                    // "Slash Colour" visual setting.
                    Color mid=core?ShrineDismantleVisibility.Core(new Color(0f,0f,0f,1f))
                                  :ShrineDismantleVisibility.Rim(new Color(.96f,.97f,1f,.92f));
                    // R76: a hairline's rim was wider than its own black core, so far cuts read pale; the rim now
                    // fades on thin cuts (they read black, like the anime's lattice) and stays crisp on thick ones.
                    if(!core)mid.a*=Mathf.Lerp(.25f,1f,Mathf.Clamp01((width-.012f)/.03f));
                    int first=vertices.Count;
                    for(int i=0;i<n;i++)
                    {
                        float u=Mathf.Clamp01(StrokeU[i]+(i>0&&i<n-1?shift*(1f-Mathf.Abs(StrokeU[i]*2f-1f)):0f));
                        float x=(u-.5f)*length*scale;
                        float arc=(1f-(2f*u-1f)*(2f*u-1f))*bend;
                        Vector3 p=at+direction*x+bendDir*arc;
                        float half=w*StrokeW[i];
                        Color c=mid;if(i==0||i==n-1)c.a=0f;
                        vertices.Add(p+side*half);vertices.Add(p-side*half);
                        colors.Add(c);colors.Add(c);
                        if(i==0)continue;
                        int a0=first+(i-1)*2;
                        indices.Add(a0);indices.Add(a0+2);indices.Add(a0+1);
                        indices.Add(a0+1);indices.Add(a0+2);indices.Add(a0+3);
                    }
                }
            }
        }

        internal void Draw(float elapsed,float fade)
        {
            if(!built || !material || fade<=.003f)return;
            float ramp=Mathf.Clamp01(elapsed/ShrineDomainConfig.SlashRampSeconds);
            Camera camera=Camera.main;
            Vector3 eye=camera?camera.transform.position:centre;
            try{chunks.Draw(elapsed,fade*ramp,eye);}
            catch(System.Exception e){if(!chunkError){chunkError=true;Debug.LogError("[SHRINE Domain] cut chunks failed: "+e);}}
            bool rebuilt=false;
            int active=Mathf.Max(1,Mathf.CeilToInt(ramp*Batches));
            for(int b=0;b<Batches;b++)
            {
                if(b>=active)continue;
                float clock=elapsed+b*(Cycle/Batches);
                int pass=Mathf.FloorToInt(clock/Cycle);
                float age=clock-pass*Cycle;
                // Fresh strokes for this flash: built while the batch is dark, one batch per frame.
                if(builtPass[b]!=pass)
                {
                    if((rebuilt || (Time.frameCount&1)==1) && builtPass[b]!=int.MinValue)continue;   // at most one rebuild every other frame   // show next frame instead
                    Rebuild(b,pass,eye);rebuilt=true;
                }
                if(age>=Visible)continue;
                float alpha=Mathf.Clamp01(age/PopIn);
                if(age>HoldUntil)alpha*=1f-ShrineDomainShared.Smooth((age-HoldUntil)/(Visible-HoldUntil));
                alpha*=fade;
                if(alpha<.015f)continue;
                block.SetColor(ColorId,new Color(1f,1f,1f,alpha));
                Graphics.DrawMesh(meshes[b],Matrix4x4.identity,material,0,null,0,block,false,false);
            }
        }

        private bool chunkError;
        internal void Destroy()
        {
            chunks.Destroy();
            for(int i=0;i<Batches;i++)if(meshes[i]){Object.Destroy(meshes[i]);meshes[i]=null;}
            if(material){ShrineDomainShared.ReleaseMaterial(material);material=null;}
            built=false;hasShrine=false;
        }
    }
}
