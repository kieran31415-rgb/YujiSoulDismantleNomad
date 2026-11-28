using System;
using System.Collections.Generic;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// Cube execution (R37): Dismantle selected, hand resting at your side, look at an enemy below 120 HP and tap
    /// the trigger. A lattice of cuts flashes over them and they come apart, from the top of the head down to the
    /// legs, into hundreds of evenly sized cubes that are flung back and smeared out on the ground behind them.
    /// The cubes are not Zandatsu pieces or physics bodies (that would be hundreds of mesh cuts and rigidbodies):
    /// they are one light mesh simulated here, with no blood or bleeding effects, so it does not lag.
    /// </summary>
    internal static class ShrineCubeExecution
    {
        internal const float HealthLimit=120f;
        private const float Cube=.065f;       // cube edge in metres
        private const int MaxCubes=900;

        /// <summary>Called on a Dismantle trigger press. True if it executed someone (the press is used up).</summary>
        internal static bool TryExecute(RagdollHand hand)
        {
            if(!hand || !ShrineRuntime.DismantleOn || !AtSide(hand))return false;
            Creature target=LookedAt();
            if(!target || target.isKilled || target.currentHealth>=HealthLimit)return false;
            Execute(target,hand);
            return true;
        }

        /// <summary>Hand resting at your side: well below the eyes, beside the body, not reaching forward.</summary>
        internal static bool AtSide(RagdollHand hand)
        {
            Camera cam=Camera.main;
            if(!cam || !hand)return false;
            Vector3 head=cam.transform.position;
            Vector3 fwd=Vector3.ProjectOnPlane(cam.transform.forward,Vector3.up);
            if(fwd.sqrMagnitude<.01f)fwd=Vector3.ProjectOnPlane(-cam.transform.up,Vector3.up);
            fwd.Normalize();
            Vector3 right=Vector3.Cross(Vector3.up,fwd);
            Vector3 rel=hand.transform.position-head;
            if(-rel.y<.45f)return false;
            Vector3 flat=Vector3.ProjectOnPlane(rel,Vector3.up);
            float f=Vector3.Dot(flat,fwd),s=Mathf.Abs(Vector3.Dot(flat,right));
            return f>-.4f && f<.38f && s>.06f && s<.75f;
        }

        /// <summary>The living creature you are looking at (the gaze ray, then rings up to about 6 degrees out).</summary>
        private static Creature LookedAt()
        {
            Camera eye=Camera.main;
            if(!eye)return null;
            Vector3 start=eye.transform.position+eye.transform.forward*.05f,dir=eye.transform.forward;
            ShrineCollisionResolver.Hit hit=ShrineCollisionResolver.Trace(start,dir,120f,.12f,.025f,true);
            if(hit.kind==ShrineCollisionResolver.Kind.Creature && hit.creature && !hit.creature.isPlayer)return hit.creature;
            Vector3 side=Vector3.Cross(dir,Vector3.up);
            if(side.sqrMagnitude<.01f)side=Vector3.right;
            side.Normalize();
            Vector3 up=Vector3.Cross(side,dir).normalized;
            foreach(float ring in new[]{2f,4f,6f})
                for(int k=0;k<8;k++)
                {
                    float a=k*Mathf.PI*.25f;
                    Vector3 d=(Quaternion.AngleAxis(Mathf.Sin(a)*ring,side)*Quaternion.AngleAxis(Mathf.Cos(a)*ring,up))*dir;
                    hit=ShrineCollisionResolver.Trace(start,d,120f,.12f,.025f,true);
                    if(hit.kind==ShrineCollisionResolver.Kind.Creature && hit.creature && !hit.creature.isPlayer)return hit.creature;
                }
            return null;
        }

        private static readonly List<Collider> body=new List<Collider>(48);
        private static void Execute(Creature target,RagdollHand hand)
        {
            // The body's volume, from its own ragdoll colliders.
            body.Clear();
            Bounds all=new Bounds(target.transform.position,Vector3.zero);bool any=false;
            foreach(RagdollPart part in target.ragdoll.parts)
            {
                if(!part || part.isSliced || !part.colliderGroup || part.colliderGroup.colliders==null)continue;
                foreach(Collider c in part.colliderGroup.colliders)
                {
                    if(!c || !c.enabled || c.isTrigger)continue;
                    MeshCollider m=c as MeshCollider;
                    if(m && !m.convex)continue;
                    body.Add(c);
                    if(any)all.Encapsulate(c.bounds);else{all=c.bounds;any=true;}
                }
            }
            if(!any)return;
            Vector3 player=Player.local&&Player.local.creature?Player.local.creature.transform.position:all.center-Vector3.forward;
            Vector3 back=Vector3.ProjectOnPlane(all.center-player,Vector3.up);
            if(back.sqrMagnitude<.01f)back=Vector3.forward;
            back.Normalize();
            Vector3 right=Vector3.Cross(Vector3.up,back);
            Color skin=new Color(.78f,.6f,.5f,1f),hair=new Color(.15f,.1f,.08f,1f);
            try{skin=target.GetColor(Creature.ColorModifier.Skin);hair=target.GetColor(Creature.ColorModifier.Hair);}catch(Exception){}
            Color flesh=new Color(.55f,.06f,.07f,1f);
            // A grid aligned to the line between you and them, filled wherever it lies inside the body.
            List<ShrineCubeField.Piece> cubes=new List<ShrineCubeField.Piece>(512);
            float top=all.max.y,bottom=all.min.y,height=Mathf.Max(.2f,top-bottom);
            float half=Mathf.Max(all.extents.x,all.extents.z)+Cube;
            float step=Cube;
            // Coarser grid for unusually large bodies so the cube count stays bounded.
            float volume=all.size.x*all.size.y*all.size.z;
            if(volume/(step*step*step)>MaxCubes*6)step=Mathf.Pow(volume/(MaxCubes*6),1f/3f);
            for(float y=bottom+step*.5f;y<top;y+=step)
                for(float u=-half;u<=half;u+=step)
                    for(float w=-half;w<=half;w+=step)
                    {
                        if(cubes.Count>=MaxCubes)break;
                        Vector3 p=new Vector3(all.center.x,y,all.center.z)+right*u+back*w;
                        float surface;
                        if(!Inside(p,step,out surface))continue;
                        bool outer=surface<step*1.1f;
                        float headTop=Mathf.InverseLerp(top-.12f,top,y);
                        Color col=outer?Color.Lerp(skin,hair,headTop>0f?.9f:0f):flesh;
                        col*=UnityEngine.Random.Range(.88f,1.06f);col.a=1f;
                        // From the top of the head down: higher cubes come away first.
                        float delay=(top-y)/height*.4f;
                        Vector3 vel=back*UnityEngine.Random.Range(2.5f,7.5f)+right*UnityEngine.Random.Range(-1.2f,1.2f)+
                            Vector3.up*UnityEngine.Random.Range(.3f,2.4f);
                        cubes.Add(new ShrineCubeField.Piece{pos=p,vel=vel,rot=Quaternion.LookRotation(back),
                            spin=UnityEngine.Random.onUnitSphere*UnityEngine.Random.Range(180f,720f),delay=delay,color=col,size=step*.94f});
                    }
            if(cubes.Count==0)return;
            ShrineVfx.Caster(hand);
            ShrineVfx.Haptic(hand,1f);
            ShrineVfx.DiceLattice(new Vector3(all.center.x,bottom,all.center.z),right,-back,height,half*2f,step*3f);
            ShrineDismantleProjectile.LaunchSound(all.center,1f);
            ShrineSoundBank.Play("slash-heavy-low.wav",ShrineFurnaceSpell.ModRoot,all.center,1f);
            ShrineFurnaceMarks.MarkDismantle(target);
            GameObject go=new GameObject("SHRINE cube execution");
            go.AddComponent<ShrineCubeField>().Begin(cubes);
            // The body itself is gone: killed (so it counts) and despawned, never cut or bled.
            try{target.Kill();}catch(Exception e){Debug.LogWarning("[SHRINE] Cube execution kill: "+e.Message);}
            try{target.Hide(true);}catch(Exception){}
            try{target.Despawn(.05f);}catch(Exception e){Debug.LogWarning("[SHRINE] Cube execution despawn: "+e.Message);}
            Debug.Log("[SHRINE] Cube execution: "+target.name+" into "+cubes.Count+" cubes");
        }

        /// <summary>Inside any body collider; `surface` is roughly the distance to the nearest skin.</summary>
        private static bool Inside(Vector3 p,float step,out float surface)
        {
            surface=float.MaxValue;
            bool inside=false;
            foreach(Collider c in body)
            {
                if(!c.bounds.Contains(p))continue;
                Vector3 cp;
                try{cp=c.ClosestPoint(p);}catch(Exception){continue;}
                if((cp-p).sqrMagnitude>1e-8f)continue;
                inside=true;
                // Distance to this collider's surface: probe outward along its bounds' axes.
                Bounds b=c.bounds;
                float d=Mathf.Min(Mathf.Min(b.max.x-p.x,p.x-b.min.x),Mathf.Min(b.max.z-p.z,p.z-b.min.z));
                surface=Mathf.Min(surface,d);
            }
            return inside;
        }
    }

    /// <summary>The cubes of one execution: one mesh, simulated and drawn here. They hang in place for an
    /// instant, then fall away top to bottom, fly back, land and slide out into a smear, and fade after 25s.</summary>
    internal sealed class ShrineCubeField : MonoBehaviour
    {
        internal struct Piece
        {
            internal Vector3 pos,vel,spin;internal Quaternion rot;internal float delay,size,groundY;
            internal Color color;internal bool landed,grounded,rested;
        }
        private Piece[] pieces;private float born;
        private Mesh mesh;private static Material mat;
        private Vector3[] verts;private Color[] cols;private int[] tris;
        private static readonly Vector3[] Corner={
            new Vector3(-1,-1,-1),new Vector3(1,-1,-1),new Vector3(1,1,-1),new Vector3(-1,1,-1),
            new Vector3(-1,-1,1),new Vector3(1,-1,1),new Vector3(1,1,1),new Vector3(-1,1,1)};
        // Six faces (4 corners each, outward winding) and their light level, baked into vertex colour.
        private static readonly int[][] Faces={new[]{0,3,2,1},new[]{4,5,6,7},new[]{0,4,7,3},new[]{1,2,6,5},new[]{3,7,6,2},new[]{0,1,5,4}};
        private static readonly float[] Shade={.72f,.62f,.8f,.68f,1f,.45f};
        private const float Life=25f,Fade=3f;

        internal void Begin(List<Piece> list)
        {
            pieces=list.ToArray();born=Time.unscaledTime;
            RaycastHit h;
            for(int i=0;i<pieces.Length;i++)
            {
                // Where it will come down: probe the ground under its likely landing spot.
                Vector3 land=pieces[i].pos+new Vector3(pieces[i].vel.x,0f,pieces[i].vel.z)*.45f;
                pieces[i].groundY=Physics.Raycast(land+Vector3.up*2f,Vector3.down,out h,8f,~0,QueryTriggerInteraction.Ignore) &&
                    ShrineCollisionResolver.IsWorld(h.collider) ? h.point.y : pieces[i].pos.y-1.8f;
            }
            int n=pieces.Length;
            verts=new Vector3[n*24];cols=new Color[n*24];tris=new int[n*36];
            for(int i=0;i<n;i++)
                for(int f=0;f<6;f++)
                {
                    int v=i*24+f*4,t=i*36+f*6;
                    tris[t]=v;tris[t+1]=v+1;tris[t+2]=v+2;tris[t+3]=v;tris[t+4]=v+2;tris[t+5]=v+3;
                }
            mesh=new Mesh{name="SHRINE cubes",indexFormat=UnityEngine.Rendering.IndexFormat.UInt32};
            mesh.MarkDynamic();
            Build(1f);
            mesh.triangles=tris;
        }

        private void Update()
        {
            float age=Time.unscaledTime-born;
            if(age>Life+Fade){Destroy(gameObject);return;}
            float dt=Mathf.Clamp(ShrineFocusTime.Delta,0f,.05f);
            bool moving=false;
            for(int i=0;i<pieces.Length;i++)
            {
                Piece p=pieces[i];
                if(p.rested||age<p.delay){if(!p.rested)moving=true;continue;}
                moving=true;
                if(!p.grounded)
                {
                    p.vel+=Vector3.down*9.8f*dt;
                    p.pos+=p.vel*dt;
                    p.rot=Quaternion.AngleAxis(p.spin.magnitude*dt,p.spin.normalized)*p.rot;
                    if(p.pos.y-p.size*.5f<=p.groundY)
                    {
                        p.pos.y=p.groundY+p.size*.5f;
                        p.grounded=true;
                        p.vel.y=0f;
                        p.spin*=.25f;
                    }
                }
                else
                {
                    // Sliding out along the ground behind them: the smear.
                    p.pos+=p.vel*dt;
                    p.vel*=Mathf.Exp(-3.2f*dt);
                    p.rot=Quaternion.AngleAxis(p.spin.magnitude*dt,p.spin.normalized)*p.rot;
                    p.spin*=Mathf.Exp(-4f*dt);
                    if(p.vel.sqrMagnitude<.0025f){p.rested=true;}
                }
                pieces[i]=p;
            }
            float alpha=1f-Mathf.Clamp01((age-Life)/Fade);
            if(moving || age>Life)Build(alpha);
            if(!mat)mat=ShrineDomainShared.MakeMaterial("SHRINE cubes",2455);
            if(mat)Graphics.DrawMesh(mesh,Matrix4x4.identity,mat,0);
        }

        private void Build(float alpha)
        {
            for(int i=0;i<pieces.Length;i++)
            {
                Piece p=pieces[i];
                float h=p.size*.5f;
                for(int f=0;f<6;f++)
                {
                    Color c=p.color*Shade[f];c.a=alpha;
                    for(int k=0;k<4;k++)
                    {
                        int v=i*24+f*4+k;
                        verts[v]=p.pos+p.rot*(Corner[Faces[f][k]]*h);
                        cols[v]=c;
                    }
                }
            }
            mesh.vertices=verts;mesh.colors=cols;
            mesh.RecalculateBounds();
        }
        private void OnDestroy(){if(mesh)Destroy(mesh);}
    }
}
