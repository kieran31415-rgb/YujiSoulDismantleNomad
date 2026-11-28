using System;
using System.Collections.Generic;
using CleaveNomad;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// Omnidirectional Dismantle (after Yuji's Soul Dismantle against Mahito, JJK Modulo ch. 22, where the whole
    /// space is sliced in every direction and everything is diced into cubes).
    /// Dismantle on BOTH hands, Grip AND Trigger held on both, both hands resting at your sides for 0.6s:
    ///  1. a wave of slashes bursts out in every direction (rings and streaks, horizontal and vertical);
    ///  2. as the wave passes, the ground is covered in a grid of cut lines (a lattice of rectangles), and
    ///     walls it reaches get rectangle grids cut into them;
    ///  3. every creature on the map is cut apart when the wave reaches it, then diced: alternating horizontal
    ///     and vertical (down) cuts through what is left, and through loose pieces nearby.
    /// No per-slash simulation: the wave is art, the grid is sampled terrain, the dicing is scheduled cuts.
    /// While both grips and triggers are held on two Dismantle hands, ordinary Dismantle casting is suppressed.
    /// </summary>
    internal static class ShrineOmniDismantle
    {
        internal const float Radius=110f,WaveSpeed=85f;
        private const float HoldSeconds=.6f,Cooldown=8f;
        private const float GripOn=.6f,TriggerOn=.55f;
        private static int frame=-1;
        private static bool suppress;
        private static float holdSince=-1f,nextAllowed,nextBuzz;

        /// <summary>From each Dismantle hand's tick: true while the two-handed stance is held (no normal casting).</summary>
        internal static bool Suppress(RagdollHand hand){Tick();return suppress;}

        private static void Tick()
        {
            if(frame==Time.frameCount)return;
            frame=Time.frameCount;
            suppress=false;
            Creature me=Player.local?Player.local.creature:null;
            if(!me || me.mana==null){holdSince=-1f;return;}
            RagdollHand left=me.handLeft,right=me.handRight;
            if(!Ready(left) || !Ready(right)){holdSince=-1f;return;}
            suppress=true;
            float now=Time.unscaledTime;
            if(!ShrineRuntime.DismantleOn || now<nextAllowed || !AtSide(left) || !AtSide(right)){holdSince=-1f;return;}
            if(holdSince<0f)holdSince=now;
            float p=(now-holdSince)/HoldSeconds;
            if(now>=nextBuzz)
            {
                nextBuzz=now+.07f;
                ShrineVfx.Haptic(left,.15f+.6f*p);ShrineVfx.Haptic(right,.15f+.6f*p);
            }
            if(p<1f)return;
            holdSince=-1f;
            nextAllowed=now+Cooldown;
            Fire(me,left,right);
        }

        private static bool Ready(RagdollHand hand)
        {
            if(!hand || hand.caster==null || !(hand.caster.spellInstance is ShrineDismantleSpell) || hand.grabbedHandle ||
               !hand.playerHand || hand.playerHand.controlHand==null)return false;
            try{return hand.playerHand.controlHand.gripAxis>=GripOn && hand.playerHand.controlHand.useAxis>=TriggerOn;}
            catch(Exception){return false;}
        }

        /// <summary>Resting at your side: well below the eyes, beside the body, not reaching forward or back.</summary>
        private static bool AtSide(RagdollHand hand)
        {
            Camera cam=Camera.main;
            if(!cam)return false;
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

        private static void Fire(Creature me,RagdollHand left,RagdollHand right)
        {
            Vector3 feet=me.transform.position;
            Vector3 chest=feet+Vector3.up*1.2f;
            ShrineVfx.Haptic(left,1f);ShrineVfx.Haptic(right,1f);
            ShrineDismantleProjectile.LaunchSound(chest,1f);
            ShrineSoundBank.Play("slash-heavy-low.wav",ShrineFurnaceSpell.ModRoot,chest,1f);
            ShrineSoundBank.Play("impact-thump.wav",ShrineFurnaceSpell.ModRoot,chest,1f);
            ShrineVfx.OmniWave(chest,Radius,WaveSpeed);
            GameObject go=new GameObject("SHRINE Omnidirectional Dismantle");
            go.AddComponent<ShrineOmniRunner>().Begin(feet,me);
            Debug.Log("[SHRINE] Omnidirectional Dismantle released ("+Radius+"m wave)");
        }
    }

    /// <summary>Runs one omnidirectional Dismantle: the ground grid, wall grids and the dicing schedule.</summary>
    internal sealed class ShrineOmniRunner : MonoBehaviour
    {
        private sealed class Victim{internal Creature creature;internal float at,next;internal int cuts;}
        private const int MaxCutsPerVictim=7,MaxPieceCuts=40,NodeBudget=160,WallRays=360;
        private const float Life=60f,Fade=6f,DiceSeconds=22f;
        private Vector3 centre;private float born;
        private float[] xs,zs;
        private int nx,nz;
        private Vector3[] node;private bool[] hit,done;
        private int[] order;private int cursor;
        private readonly List<Victim> victims=new List<Victim>();
        private readonly List<Vector3> wallPoints=new List<Vector3>(),wallNormals=new List<Vector3>();
        private readonly List<float> wallDistance=new List<float>();
        private int wallRay,wallCursor;
        private int pieceCuts;private float nextPieceSweep;
        private readonly Collider[] overlap=new Collider[64];
        // Scar mesh (static once built): chunks of up to ~60k vertices.
        private readonly List<Mesh> meshes=new List<Mesh>();
        private readonly List<Vector3> v=new List<Vector3>(8192);
        private readonly List<Color> c=new List<Color>(8192);
        private readonly List<int> t=new List<int>(12288);
        private Material mat;private bool dirty;private int rebuildFrame;

        internal void Begin(Vector3 feet,Creature me)
        {
            centre=feet;born=Time.unscaledTime;
            // Irregular line spacing (2.2-4.2m) so the lattice reads as cut rectangles, not graph paper.
            var rnd=new System.Random(Environment.TickCount);
            xs=Lines(rnd);zs=Lines(rnd);
            nx=xs.Length;nz=zs.Length;
            node=new Vector3[nx*nz];hit=new bool[nx*nz];done=new bool[nx*nz];
            order=new int[nx*nz];
            float[] dist=new float[nx*nz];
            for(int i=0;i<nx;i++)for(int j=0;j<nz;j++)
            {int k=i*nz+j;order[k]=k;dist[k]=xs[i]*xs[i]+zs[j]*zs[j];}
            Array.Sort(dist,order);
            foreach(Creature cr in Creature.allActive)
            {
                if(!cr || cr==me || cr.isPlayer || !cr.gameObject.activeInHierarchy || cr.ragdoll==null)continue;
                float d=Vector3.Distance(cr.transform.position,feet);
                victims.Add(new Victim{creature=cr,at=born+Mathf.Min(2.5f,d/ShrineOmniDismantle.WaveSpeed)});
            }
            Debug.Log("[SHRINE] Omnidirectional Dismantle: "+victims.Count+" creature(s) to dice, grid "+nx+"x"+nz);
        }
        private static float[] Lines(System.Random rnd)
        {
            List<float> l=new List<float>();
            float r=ShrineOmniDismantle.Radius;
            for(float x=-r+(float)rnd.NextDouble()*2f;x<=r;x+=2.2f+(float)rnd.NextDouble()*2f)l.Add(x);
            return l.ToArray();
        }

        private void Update()
        {
            float age=Time.unscaledTime-born;
            float wave=age*ShrineOmniDismantle.WaveSpeed;
            SampleGround(wave);
            SampleWalls(wave);
            if(age<DiceSeconds)Dice();
            if(dirty && Time.frameCount-rebuildFrame>=6){dirty=false;rebuildFrame=Time.frameCount;Rebuild();}
            if(age>Life+Fade){Destroy(gameObject);return;}
            Draw(age);
        }

        // ---- ground lattice ----
        private void SampleGround(float wave)
        {
            int budget=NodeBudget;
            float r2=ShrineOmniDismantle.Radius*ShrineOmniDismantle.Radius;
            while(cursor<order.Length && budget>0)
            {
                int k=order[cursor];
                int i=k/nz,j=k%nz;
                float d2=xs[i]*xs[i]+zs[j]*zs[j];
                if(d2>wave*wave)break;
                cursor++;budget--;
                done[k]=true;
                if(d2>r2)continue;
                RaycastHit h;
                Vector3 from=new Vector3(centre.x+xs[i],centre.y+25f,centre.z+zs[j]);
                if(Physics.Raycast(from,Vector3.down,out h,60f,~0,QueryTriggerInteraction.Ignore) &&
                   h.normal.y>.45f && ShrineCollisionResolver.IsWorld(h.collider))
                {hit[k]=true;node[k]=h.point;}
                // Join to every finished neighbour: each lattice edge is drawn once, by its later end.
                Link(k,i-1,j);Link(k,i+1,j);Link(k,i,j-1);Link(k,i,j+1);
            }
        }
        private void Link(int k,int i,int j)
        {
            if(i<0||j<0||i>=nx||j>=nz)return;
            int o=i*nz+j;
            if(!done[o] || !hit[o] || !hit[k])return;
            Vector3 a=node[k],b=node[o];
            if(Mathf.Abs(a.y-b.y)>1.2f)return;
            AddCut(a,b,Vector3.up,.055f);
        }

        // ---- walls: rectangle grids where the wave meets them ----
        private void SampleWalls(float wave)
        {
            for(int n=0;n<12 && wallRay<WallRays;n++,wallRay++)
            {
                float a=(wallRay%120)/120f*Mathf.PI*2f;
                float height=(wallRay/120)==0?.6f:(wallRay/120)==1?2.2f:4.2f;
                Vector3 dir=new Vector3(Mathf.Cos(a),0f,Mathf.Sin(a));
                RaycastHit h;
                Vector3 from=centre+Vector3.up*height;
                if(Physics.Raycast(from,dir,out h,ShrineOmniDismantle.Radius,~0,QueryTriggerInteraction.Ignore) &&
                   Mathf.Abs(h.normal.y)<.5f && ShrineCollisionResolver.IsWorld(h.collider))
                {wallPoints.Add(h.point);wallNormals.Add(h.normal);wallDistance.Add(h.distance);}
            }
            for(int k=0;k<wallPoints.Count;k++)
            {
                if(wallDistance[k]<0f || wallDistance[k]>wave)continue;
                wallDistance[k]=-1f;
                WallGrid(wallPoints[k],wallNormals[k]);
            }
        }
        private void WallGrid(Vector3 p,Vector3 n)
        {
            n.Normalize();
            Vector3 across=Vector3.Cross(Vector3.up,n);
            if(across.sqrMagnitude<.01f)return;
            across.Normalize();
            Vector3 surface=p+n*.02f;
            const int Cols=4,Rows=3;const float W=1.6f,H=1.3f;
            for(int col=0;col<=Cols;col++)
            {
                Vector3 x=across*((col-Cols*.5f)*W);
                AddCut(surface+x-Vector3.up*(Rows*.5f*H),surface+x+Vector3.up*(Rows*.5f*H),n,.05f);
            }
            for(int row=0;row<=Rows;row++)
            {
                Vector3 y=Vector3.up*((row-Rows*.5f)*H);
                AddCut(surface+y-across*(Cols*.5f*W),surface+y+across*(Cols*.5f*W),n,.05f);
            }
        }

        private void AddCut(Vector3 a,Vector3 b,Vector3 n,float width)
        {
            Vector3 lift=n*.025f;
            Color rim=ShrineDismantleVisibility.Rim(new Color(.9f,.9f,.92f,.75f));
            Color core=ShrineDismantleVisibility.Core(new Color(0f,0f,0f,.97f));
            ShrineInk.FlatQuad(v,c,t,a+lift,b+lift,width*1.8f,width*1.8f,rim,n);
            ShrineInk.FlatQuad(v,c,t,a+lift*1.2f,b+lift*1.2f,width,width,core,n);
            dirty=true;
        }
        private void Rebuild()
        {
            const int Chunk=60000;
            int chunks=(v.Count+Chunk-1)/Chunk;
            while(meshes.Count<chunks){Mesh m=new Mesh{name="SHRINE omni cuts"};m.indexFormat=UnityEngine.Rendering.IndexFormat.UInt32;meshes.Add(m);}
            for(int m=0;m<chunks;m++)
            {
                int start=m*Chunk,count=Mathf.Min(Chunk,v.Count-start);
                // Quads never straddle a chunk: 4 vertices each and Chunk is a multiple of 4.
                Mesh mesh=meshes[m];
                mesh.Clear();
                mesh.SetVertices(v.GetRange(start,count));
                mesh.SetColors(c.GetRange(start,count));
                List<int> idx=new List<int>(count/4*6);
                for(int q=0;q<count;q+=4){idx.Add(q);idx.Add(q+1);idx.Add(q+2);idx.Add(q);idx.Add(q+2);idx.Add(q+3);}
                mesh.SetTriangles(idx,0,true);
            }
        }
        private void Draw(float age)
        {
            if(meshes.Count==0)return;
            if(!mat)mat=ShrineDomainShared.MakeMaterial("SHRINE omni cuts",2461);
            if(!mat)return;
            ShrineDomainShared.SetTint(mat,new Color(1f,1f,1f,1f-Mathf.Clamp01((age-Life)/Fade)));
            foreach(Mesh m in meshes)if(m)Graphics.DrawMesh(m,Matrix4x4.identity,mat,0);
        }

        // ---- dicing ----
        private void Dice()
        {
            float now=Time.unscaledTime;
            foreach(Victim victim in victims)
            {
                Creature cr=victim.creature;
                if(!cr || !cr.gameObject.activeInHierarchy || victim.cuts>=MaxCutsPerVictim)continue;
                if(now<victim.at || now<victim.next)continue;
                victim.next=now+.35f;
                if(!ShrineRuntime.DismantleOn)continue;
                Collider col;RagdollPart part;
                if(!PickPart(cr,victim.cuts,out part,out col))continue;
                bool vertical=(victim.cuts&1)==1;
                Vector3 flat=UnityEngine.Random.onUnitSphere;flat.y=0f;
                if(flat.sqrMagnitude<.01f)flat=Vector3.forward;
                flat.Normalize();
                Vector3 line=vertical?Vector3.up:Vector3.Cross(Vector3.up,flat);
                Bounds b=col.bounds;
                Vector3 point=b.center+Vector3.Scale(b.extents,new Vector3(UnityEngine.Random.Range(-.4f,.4f),UnityEngine.Random.Range(-.4f,.4f),UnityEngine.Random.Range(-.4f,.4f)));
                CleaveHitInfo info=CleaveHitBus.Create(cr,part,col,point,flat,line,true);
                if(!info.Valid)continue;
                info.visualLengthMultiplier=3f;info.visualThicknessMultiplier=1.4f;
                ShrineFurnaceMarks.MarkDismantle(cr);
                // The first cut kills (whatever was left); every later one cuts the remains again.
                ShrineTechniqueDamage.Hit(info,cr.isKilled?1f:1e6f,false,true,true);
                victim.cuts++;
            }
            // Loose pieces round the victims get cut again too (Zandatsu paces these itself).
            if(now>=nextPieceSweep && pieceCuts<MaxPieceCuts)
            {
                nextPieceSweep=now+.3f;
                foreach(Victim victim in victims)
                {
                    if(!victim.creature || now<victim.at+.6f)continue;
                    int n=Physics.OverlapSphereNonAlloc(victim.creature.transform.position,2.5f,overlap,~0,QueryTriggerInteraction.Ignore);
                    for(int i=0;i<n && pieceCuts<MaxPieceCuts;i++)
                    {
                        Collider pc=overlap[i];overlap[i]=null;
                        if(!pc || !ShrineZandatsuBridge.IsPiece(pc))continue;
                        Vector3 axis=(pieceCuts&1)==0?Vector3.up:Vector3.Cross(Vector3.up,UnityEngine.Random.onUnitSphere);
                        if(axis.sqrMagnitude<.01f)axis=Vector3.right;
                        if(ShrineTechniqueDamage.Piece(pc,pc.bounds.center,axis.normalized,Vector3.Cross(axis,Vector3.up).sqrMagnitude>.01f?Vector3.Cross(axis,Vector3.up).normalized:Vector3.forward))
                            pieceCuts++;
                        break;
                    }
                }
            }
        }
        private static bool PickPart(Creature cr,int cut,out RagdollPart part,out Collider col)
        {
            part=null;col=null;
            List<RagdollPart> parts=cr.ragdoll.parts;
            if(parts==null || parts.Count==0)return false;
            int start=UnityEngine.Random.Range(0,parts.Count);
            for(int k=0;k<parts.Count;k++)
            {
                RagdollPart p=parts[(start+k)%parts.Count];
                if(!p || p.isSliced || !p.colliderGroup || p.colliderGroup.colliders==null)continue;
                foreach(Collider candidate in p.colliderGroup.colliders)
                    if(candidate && candidate.enabled && !candidate.isTrigger){part=p;col=candidate;return true;}
            }
            return false;
        }
    }
}
