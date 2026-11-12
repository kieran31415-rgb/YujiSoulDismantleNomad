#!/usr/bin/env python3
"""Replace persistent 3000 slash mesh with a compact, continuous, shrine-safe barrage."""
from pathlib import Path
p=Path("SHRINE_v0885_USER_SOURCE/src")
cfg=p/"Domain/ShrineDomainConfig.cs"
s=cfg.read_text()
a="""internal const int SlashChunks=24, SlashesPerChunk=125; // 3000 slashes in the air
        internal const float SlashCycle=2.6f;       // seconds one chunk of cuts stays in the air before it is re-cut elsewhere"""
b="""internal const int SlashChunks=80, SlashesPerChunk=1; // ~25-35 simultaneous cuts, not 3000 persistent cuts
        internal const float SlashCycle=.36f;      // new cuts stream in continuously (roughly 220/s)
        internal const float SlashVisibleSeconds=.16f; // fast slash -> fade, never a hanging web"""
assert s.count(a)==1
cfg.write_text(s.replace(a,b))
controller=p/"Domain/ShrineDomainController.cs"
s=controller.read_text()
a="""shrineCentre.y=Mathf.Abs(groundY-centre.y)>6f?centre.y:groundY;
            Vector3 toPlayer"""
b="""shrineCentre.y=Mathf.Abs(groundY-centre.y)>6f?centre.y:groundY;
            slashes.SetShrine(shrineCentre);
            Vector3 toPlayer"""
assert s.count(a)==1
controller.write_text(s.replace(a,b))
(p/"Domain/ShrineDomainSlashField.cs").write_text(r'''using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// Fast, continuously renewed airborne Dismantle strokes. Each stroke occupies its
    /// own tiny mesh, is visible for ~0.16s, and is replaced in a staggered stream.
    /// Model-sized geometric exclusion AND camera-space shrine occlusion keep the
    /// physical Malevolent Shrine readable even with a transparent Quest shader.
    /// </summary>
    internal sealed class ShrineDomainSlashField
    {
        private readonly Mesh[] chunks=new Mesh[ShrineDomainConfig.SlashChunks];
        private readonly Material[] mats=new Material[ShrineDomainConfig.SlashChunks];
        private readonly Vector3[] starts=new Vector3[ShrineDomainConfig.SlashChunks];
        private readonly Vector3[] ends=new Vector3[ShrineDomainConfig.SlashChunks];
        private Vector3 centre,shrineCentre;
        private bool built,hasShrine;
        private const float Region=44f;
        private const float PopIn=.016f;
        private const float HoldUntil=.055f;

        internal void Build()
        {
            if(built)return;
            for(int c=0;c<chunks.Length;c++)
            {
                const int seedStride=7919;
                int seed=c*seedStride+137;
                // sqrt distribution spreads short-lived cuts evenly through the arena.
                float radius=Region*Mathf.Sqrt(ShrineDomainShared.Hash(seed,1));
                float theta=ShrineDomainShared.Hash(seed,2)*Mathf.PI*2f;
                float height=.25f+Mathf.Pow(ShrineDomainShared.Hash(seed,3),1.3f)*19f;
                Vector3 at=new Vector3(Mathf.Cos(theta)*radius,height,Mathf.Sin(theta)*radius);
                float tilt=(ShrineDomainShared.Hash(seed,4)-.5f)*2.6f;
                float yaw=ShrineDomainShared.Hash(seed,5)*Mathf.PI*2f;
                Vector3 direction=new Vector3(Mathf.Cos(yaw)*Mathf.Cos(tilt),
                    Mathf.Sin(tilt),Mathf.Sin(yaw)*Mathf.Cos(tilt)).normalized;
                // A rapid 2-8 m incision rather than a 26 m-wide screen-filling line.
                float length=Mathf.Lerp(2f,8f,ShrineDomainShared.Hash(seed,6));
                float width=Mathf.Lerp(.018f,.038f,ShrineDomainShared.Hash(seed,7));
                starts[c]=at-direction*(length*.5f);
                ends[c]=at+direction*(length*.5f);
                Vector3 normal=Vector3.Cross(direction,Vector3.up);
                if(normal.sqrMagnitude<.01f)normal=Vector3.Cross(direction,Vector3.right);
                normal.Normalize();
                Vector3 cross=Vector3.Cross(direction,normal).normalized;
                Vector3[] v=new Vector3[16];
                Color[] colors=new Color[16];
                int[] triangles=new int[48];
                Vector3 midpoint=at+direction*(length*.08f);
                for(int plane=0;plane<2;plane++)
                {
                    Vector3 n=plane==0?normal:cross;
                    for(int layer=0;layer<2;layer++)
                    {
                        int i=plane*8+layer*4;
                        bool core=layer==1;
                        float w=core?width*.62f:width;
                        float half=core?length*.49f:length*.5f;
                        v[i]=at-direction*half;v[i+1]=midpoint+n*w;
                        v[i+2]=midpoint-n*w;v[i+3]=at+direction*half;
                        Color center=core?new Color(.012f,.012f,.015f,1f):
                            new Color(.97f,.98f,1f,1f);
                        Color tip=new Color(center.r,center.g,center.b,0f);
                        colors[i]=tip;colors[i+1]=center;colors[i+2]=center;colors[i+3]=tip;
                        int offset=plane*24+layer*12;
                        triangles[offset]=i;triangles[offset+1]=i+1;triangles[offset+2]=i+2;
                        triangles[offset+3]=i+3;triangles[offset+4]=i+2;triangles[offset+5]=i+1;
                        triangles[offset+6]=i+2;triangles[offset+7]=i+1;triangles[offset+8]=i;
                        triangles[offset+9]=i+1;triangles[offset+10]=i+2;triangles[offset+11]=i+3;
                    }
                }
                Mesh mesh=new Mesh{name="SHRINE streaming slash "+c};
                mesh.vertices=v;mesh.colors=colors;mesh.triangles=triangles;
                mesh.RecalculateBounds();
                chunks[c]=mesh;
                mats[c]=ShrineDomainShared.MakeMaterial("SHRINE streaming slash "+c,3150);
            }
            built=true;
        }
        internal void SetCentre(Vector3 c){centre=c;}
        internal void SetShrine(Vector3 at){shrineCentre=at;hasShrine=true;}

        private static float DistanceSquaredToSegmentXZ(Vector3 point,Vector3 a,Vector3 b)
        {
            Vector2 p=new Vector2(point.x,point.z);
            Vector2 x=new Vector2(a.x,a.z);
            Vector2 delta=new Vector2(b.x-a.x,b.z-a.z);
            float d=delta.sqrMagnitude;
            float t=d>.00001f?Mathf.Clamp01(Vector2.Dot(p-x,delta)/d):0f;
            return (p-(x+delta*t)).sqrMagnitude;
        }

        // Test a line of sight against the complete projected footprint, not just
        // the exact mesh depth. This deliberately reserves a clear silhouette even
        // if a stroke would otherwise render in front of a transparent model.
        private bool ObscuresShrine(Vector3 eye,Vector3 sample)
        {
            Vector3 ray=sample-eye;
            float length2=ray.sqrMagnitude;
            if(length2<.001f)return false;
            Vector3 target=shrineCentre+Vector3.up*9f;
            float projected=Vector3.Dot(target-eye,ray)/length2;
            if(projected<=0f)return false;
            Vector3 at=eye+ray*projected;
            Vector2 diff=new Vector2(at.x-shrineCentre.x,at.z-shrineCentre.z);
            float projectedRadius=ShrineDomainModel.Footprint*1.06f;
            return diff.sqrMagnitude<projectedRadius*projectedRadius &&
                   at.y>=shrineCentre.y-2f && at.y<=shrineCentre.y+22f;
        }

        private bool SafeToRender(Vector3 start,Vector3 end)
        {
            if(!hasShrine)return true;
            // Model is ~32m across. Keep every part of every 2-8m stroke clear.
            float avoid=ShrineDomainModel.Footprint*1.17f;
            if(DistanceSquaredToSegmentXZ(shrineCentre,start,end)<avoid*avoid)
                return false;
            Camera cam=Camera.main;
            if(!cam)return true;
            Vector3 eye=cam.transform.position;
            // The camera moves every frame, so visibility must be reevaluated.
            return !ObscuresShrine(eye,start) &&
                   !ObscuresShrine(eye,(start+end)*.5f) &&
                   !ObscuresShrine(eye,end);
        }

        internal void Draw(float elapsed,float fade)
        {
            if(!built || fade<=.003f)return;
            float ramp=Mathf.Clamp01(elapsed/ShrineDomainConfig.SlashRampSeconds);
            float cycle=ShrineDomainConfig.SlashCycle;
            int count=chunks.Length;
            for(int c=0;c<count;c++)
            {
                if(!chunks[c] || mats[c]==null || (c+1)>ramp*count)continue;
                float clock=elapsed+c*(cycle/count);
                int pass=Mathf.FloorToInt(clock/cycle);
                float age=clock-pass*cycle;
                if(age>=ShrineDomainConfig.SlashVisibleSeconds)continue;
                if(ShrineDomainShared.Hash(pass,c*5+1)<.06f)continue;
                float alpha=Mathf.Clamp01(age/PopIn);
                if(age>HoldUntil)
                    alpha*=1f-ShrineDomainShared.Smooth((age-HoldUntil)/
                        (ShrineDomainConfig.SlashVisibleSeconds-HoldUntil));
                alpha*=fade;
                if(alpha<.015f)continue;
                Quaternion rot=Quaternion.Euler(
                    (ShrineDomainShared.Hash(pass,c*3+3)-.5f)*58f,
                    ShrineDomainShared.Hash(pass,c*3+2)*360f,
                    (ShrineDomainShared.Hash(pass,c*3+4)-.5f)*58f);
                Vector3 shift=new Vector3(
                    (ShrineDomainShared.Hash(pass,c*7+5)-.5f)*28f,
                    (ShrineDomainShared.Hash(pass,c*7+6)-.5f)*.4f,
                    (ShrineDomainShared.Hash(pass,c*7+7)-.5f)*28f);
                Matrix4x4 matrix=Matrix4x4.TRS(centre+shift,rot,Vector3.one);
                Vector3 a=matrix.MultiplyPoint3x4(starts[c]);
                Vector3 b=matrix.MultiplyPoint3x4(ends[c]);
                if(!SafeToRender(a,b))continue;
                Color tint=Color.white;tint.a=alpha;mats[c].color=tint;
                Graphics.DrawMesh(chunks[c],matrix,mats[c],0);
            }
        }
        internal void Destroy()
        {
            for(int i=0;i<chunks.Length;i++)
            {
                if(chunks[i])Object.Destroy(chunks[i]);
                if(mats[i])ShrineDomainShared.ReleaseMaterial(mats[i]);
            }
            built=false;hasShrine=false;
        }
    }
}
''')
print("Barrage reduced to 80 short-life cut meshes; shrine physical and camera silhouette are protected.")
