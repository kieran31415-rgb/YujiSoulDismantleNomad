using System;
using System.Collections.Generic;
using CleaveNomad;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// The World Cutting Slash (BOOK &gt; Shrine's Appearance &gt; World Cutting Slash): the Karate hand sign held past
    /// its 2.5s maximum through the second charge (the chant: Scale of the Dragon, Recoil, Twin Meteors) to 5s, then
    /// released. In the manga it is Dismantle with its target widened from a person to the space itself, so it is
    /// built to read as something other than a bigger Dismantle:
    ///  - nothing flies: the cut exists at once across the whole space in front of you (a 160 degree fan, 120m out)
    ///    along the line of your hand (level for a flat hand, vertical for a hand on its side);
    ///  - two beats: a silent hairline first splits your view from edge to edge (you are looking along the cut, so it
    ///    is one line across everything), then 0.2s later it tears open into a black void with white edges, cracks
    ///    run off it through the air, and everything on it is cut in the same instant;
    ///  - it passes through everything: every wall, floor and body the plane crosses gets one continuous clean cut;
    ///  - nothing survives it: every creature it crosses is killed and cut in two where the plane passed.
    /// </summary>
    internal sealed class ShrineWorldSlash : MonoBehaviour
    {
        private const float Range=120f,HalfAngle=80f,StartAt=1.4f;
        private const float SplitAt=.04f,Life=.65f,Rush=.35f;
        private const int Rays=56;
        private Vector3 origin,forward,axis,normal;
        private float born;
        private bool split;
        // R64: a band is one plane of the Waffle (parallel rays across halfWidth either side, not a fan); quiet ones
        // make no sound of their own (the Waffle plays it once).
        private bool band,quiet;
        private float halfWidth;
        private const int BandRays=61;
        private RagdollHand hand;
        private static readonly RaycastHit[] Hits=new RaycastHit[8];

        internal static void Launch(Vector3 eye,Vector3 travel,Vector3 aim,RagdollHand hand)
        {
            if(!ShrineRuntime.DismantleOn || travel.sqrMagnitude<.25f)return;
            travel.Normalize();
            Vector3 a=Vector3.ProjectOnPlane(aim,travel);
            if(a.sqrMagnitude<.04f)a=Vector3.Cross(Vector3.up,travel);
            if(a.sqrMagnitude<.01f)a=Vector3.Cross(travel,Vector3.forward);
            a.Normalize();
            var go=new GameObject("SHRINE World Cutting Slash");
            go.transform.position=eye;
            var w=go.AddComponent<ShrineWorldSlash>();
            w.origin=eye;w.forward=travel;w.axis=a;w.normal=Vector3.Cross(travel,a).normalized;
            w.born=Time.unscaledTime;w.hand=hand;
            w.Prepare();
            ShrineVfx.WorldRelease(eye+travel*.6f,travel,a,hand);
            Debug.Log("[SHRINE] World Cutting Slash released: plane through the eye, cut line "+a.ToString("F2")+", forward "+travel.ToString("F2"));
        }

        private void Prepare(){}

        // ---- R64: the Waffle -------------------------------------------------------------------------------
        /// <summary>Spacing of the Waffle's cuts (the size of each hole) and half its 60m width and height.</summary>
        internal const float WaffleSpacing=1.5f,WaffleHalf=30f;
        /// <summary>The World Cutting Slash expanded into a 60x60m grid: World Cutting Slashes 1.5m apart in both
        /// directions (along the line of your hand and square to it), each a 60m-wide flat band of the same cut,
        /// running 120m out from your eyes. They open over about a quarter of a second, centre first, so a Quest
        /// is never asked to do all eighty in one frame.</summary>
        internal static void LaunchWaffle(Vector3 eye,Vector3 travel,Vector3 aim,RagdollHand hand)
        {
            if(!ShrineRuntime.DismantleOn || travel.sqrMagnitude<.25f)return;
            travel.Normalize();
            Vector3 a=Vector3.ProjectOnPlane(aim,travel);
            if(a.sqrMagnitude<.04f)a=Vector3.Cross(Vector3.up,travel);
            if(a.sqrMagnitude<.01f)a=Vector3.Cross(travel,Vector3.forward);
            a.Normalize();
            Vector3 n=Vector3.Cross(travel,a).normalized;
            ShrineVfx.WorldRelease(eye+travel*.6f,travel,a,hand);
            int steps=Mathf.RoundToInt(WaffleHalf/WaffleSpacing);
            var offsets=new List<float>();
            for(int i=0;i<=steps;i++){offsets.Add(i*WaffleSpacing);if(i>0)offsets.Add(-i*WaffleSpacing);}
            int index=0;
            foreach(float o in offsets)
                for(int family=0;family<2;family++)
                {
                    // Family 0: cuts along the hand's line, stacked square to it. Family 1: the cross cuts.
                    Vector3 lineAxis=family==0?a:n,stack=family==0?n:a;
                    Band(eye+stack*o,travel,lineAxis,(index/4)*.014f,hand,index!=0);
                    index++;
                }
            Debug.Log("[SHRINE] Waffle released: "+index+" World Cutting Slashes, "+WaffleSpacing+"m apart over "+
                (WaffleHalf*2f)+"x"+(WaffleHalf*2f)+"m, forward "+travel.ToString("F2"));
        }
        private static void Band(Vector3 origin,Vector3 travel,Vector3 lineAxis,float delay,RagdollHand hand,bool quiet)
        {
            var go=new GameObject("SHRINE Waffle cut");
            go.transform.position=origin;
            var w=go.AddComponent<ShrineWorldSlash>();
            w.origin=origin;w.forward=travel;w.axis=lineAxis;w.normal=Vector3.Cross(travel,lineAxis).normalized;
            w.born=Time.unscaledTime+delay;w.hand=hand;w.band=true;w.quiet=quiet;w.halfWidth=WaffleHalf;
        }

        /// <summary>A direction in the cut plane, angle degrees off straight ahead.</summary>
        private Vector3 Ray(float degrees)
        {
            float r=degrees*Mathf.Deg2Rad;
            return forward*Mathf.Cos(r)+axis*Mathf.Sin(r);
        }

        private void LateUpdate()
        {
            float age=Time.unscaledTime-born;
            if(age>=Life || !ShrineRuntime.DismantleOn){Destroy(gameObject);return;}
            if(!split && age>=SplitAt)
            {
                split=true;
                try{Cut();}catch(Exception e){Debug.LogWarning("[SHRINE] World Cutting Slash cut: "+e);}
            }
            Draw(age);
        }

        // ---- the cut ---------------------------------------------------------------------------------------
        private void Cut()
        {
            int killed=0,scars=0;
            List<Creature> all=Creature.allActive;
            if(all!=null)
                for(int i=all.Count-1;i>=0;i--)
                {
                    Creature cr=all[i];
                    if(!cr || cr.isPlayer || !cr.gameObject.activeInHierarchy || cr.ragdoll==null)continue;
                    if(Strike(cr))killed++;
                }
            // The plane through the world: a fan of rays in the cut, every surface each one crosses (up to 8 deep)
            // gets the cut along the line where the plane meets it.
            // R52: hits from neighbouring rays on the same surface are joined into one continuous cut, and where the
            // fan's rays thin out (a floor running away from you) the cut is followed along the surface out to 120m, so
            // the line never breaks into dashes or trails off.
            bool marks=ShrineDismantleVisibility.WallCuts;
            float step=2f*HalfAngle/(150-1);
            int rays=band?0:150;   // R65: the Waffle leaves no marks on walls or floors (it would be a mess)
            float bandStep=2f*halfWidth/(BandRays-1);
            var open=new List<Chain>();var done=new List<Chain>();
            var sorted=new List<RaycastHit>(8);
            for(int k=0;k<rays;k++)
            {
                Vector3 d=band?forward:Ray(-HalfAngle+k*step);
                Vector3 from=band?origin+axis*(-halfWidth+k*bandStep)+forward*StartAt:origin+d*StartAt;
                int n=Physics.RaycastNonAlloc(from,d,Hits,Range,~0,QueryTriggerInteraction.Ignore);
                sorted.Clear();
                for(int h=0;h<n;h++)
                {
                    RaycastHit hit=Hits[h];
                    if(!hit.collider || hit.normal.sqrMagnitude<.01f)continue;
                    if(hit.collider.GetComponentInParent<Creature>())continue;
                    sorted.Add(hit);
                }
                sorted.Sort((x,y)=>x.distance.CompareTo(y.distance));
                var next=new List<Chain>();
                foreach(RaycastHit hit in sorted)
                {
                    Vector3 line=Vector3.Cross(normal,hit.normal);
                    if(line.sqrMagnitude<.01f)line=axis;
                    line.Normalize();
                    float span=band?Mathf.Clamp(bandStep*1.25f,.4f,7f):Mathf.Clamp((hit.distance+StartAt)*step*Mathf.Deg2Rad*1.25f,.4f,7f);
                    if((k+next.Count)%(band?15:5)==0)ShrineVfx.WorldScar(hit.point,hit.normal,line,span);
                    if(!marks || !ShrineTerrainScars.Scarrable(hit.collider))continue;
                    Chain join=null;
                    foreach(Chain ch in open)
                    {
                        if(ch.collider!=hit.collider || Vector3.Dot(ch.Normal,hit.normal)<.85f)continue;
                        if((ch.Last-hit.point).magnitude>45f)continue;
                        join=ch;break;
                    }
                    if(join!=null){open.Remove(join);}
                    else join=new Chain{collider=hit.collider};
                    join.points.Add(hit.point);join.normals.Add(hit.normal);join.lines.Add(line);join.spans.Add(span);
                    next.Add(join);
                }
                done.AddRange(open);open=next;
            }
            done.AddRange(open);
            foreach(Chain ch in done)scars+=Draw(ch);
            if(!quiet)ShrineVfx.WorldSplit(origin,forward,axis,normal,Range,HalfAngle,hand);
            if(!band || killed>0)Debug.Log("[SHRINE] "+(band?"Waffle cut":"World Cutting Slash")+": "+killed+" cut down, "+scars+" surface cuts");
        }

        private sealed class Chain
        {
            internal Collider collider;
            internal readonly List<Vector3> points=new List<Vector3>(),normals=new List<Vector3>(),lines=new List<Vector3>();
            internal readonly List<float> spans=new List<float>();
            internal Vector3 Last{get{return points[points.Count-1];}}
            internal Vector3 Normal{get{return normals[normals.Count-1];}}
        }
        private const float CutWidth=.06f;

        /// <summary>Draws one surface's cut: a single hit is a short gash; joined hits are one unbroken band, followed
        /// on along the surface past the last hit until it ends or reaches 120m.</summary>
        private int Draw(Chain ch)
        {
            if(ch.points.Count==1)
            {
                ShrineTerrainScars.Line(ch.points[0],ch.normals[0],ch.lines[0],ch.spans[0],.085f);
                return 1;
            }
            var pts=new List<Vector3>(ch.points);var nrm=new List<Vector3>(ch.normals);
            // The two ends: follow the cut on along the surface (mostly matters for the far end of a floor).
            Extend(pts,nrm,false);Extend(pts,nrm,true);
            for(int i=1;i<pts.Count;i++)
                ShrineTerrainScars.Ribbon(pts[i-1],pts[i],(nrm[i-1]+nrm[i]).normalized,CutWidth,i==1,i==pts.Count-1);
            return pts.Count-1;
        }

        /// <summary>Walks the line where the cut plane meets this surface outward from one end of the chain, 1.5m at a
        /// time, re-finding the surface under each step, until it runs out (an edge or a step) or reaches 120m.</summary>
        private void Extend(List<Vector3> pts,List<Vector3> nrm,bool atStart)
        {
            int last=atStart?0:pts.Count-1,prev=atStart?1:pts.Count-2;
            Vector3 p=pts[last],n=nrm[last];
            Vector3 dir=Vector3.ProjectOnPlane(p-pts[prev],normal);
            if(dir.sqrMagnitude<1e-4f)return;
            dir.Normalize();
            // Only outward: away from you (the near end is already covered by the dense near rays).
            if(Vector3.Dot(dir,p-origin)<=0f)return;
            var add=new List<Vector3>();var addN=new List<Vector3>();
            for(int s=0;s<90;s++)
            {
                Vector3 along=Vector3.Cross(normal,n);
                if(along.sqrMagnitude<.01f)break;
                along.Normalize();
                if(Vector3.Dot(along,dir)<0f)along=-along;
                Vector3 q=p+along*1.5f;
                if(Vector3.ProjectOnPlane(q-origin,normal).magnitude>Range)break;
                RaycastHit h;
                if(!Physics.Raycast(q+n*.6f,-n,out h,1.2f,~0,QueryTriggerInteraction.Ignore))break;
                if(!ShrineTerrainScars.Scarrable(h.collider) || Vector3.Dot(h.normal,n)<.8f)break;
                // Keep the point on the cut plane.
                Vector3 hp=h.point-normal*Vector3.Dot(h.point-origin,normal);
                add.Add(hp);addN.Add(h.normal);
                dir=along;p=hp;n=h.normal;
            }
            if(add.Count==0)return;
            if(atStart){add.Reverse();addN.Reverse();pts.InsertRange(0,add);nrm.InsertRange(0,addN);}
            else{pts.AddRange(add);nrm.AddRange(addN);}
        }

        /// <summary>Kills and cuts a creature if any of its body crosses the plane (in the fan, within range).</summary>
        private bool Strike(Creature cr)
        {
            Vector3 rel=cr.transform.position-origin;
            Vector3 inPlane=Vector3.ProjectOnPlane(rel,normal);
            if(inPlane.magnitude>Range+3f && !band)return false;
            if(band)
            {
                if(Mathf.Abs(Vector3.Dot(rel,axis))>halfWidth+3f)return false;
                float ahead=Vector3.Dot(rel,forward);
                if(ahead<-2f || ahead>Range+3f)return false;
            }
            else if(inPlane.sqrMagnitude>.25f && Vector3.Angle(forward,inPlane)>HalfAngle+8f)return false;
            if(Mathf.Abs(Vector3.Dot(rel,normal))>4f)return false;
            RagdollPart best=null;Collider bestCol=null;float bestGap=float.MaxValue;Vector3 bestPoint=Vector3.zero;
            foreach(RagdollPart part in cr.ragdoll.parts)
            {
                if(!part || part.isSliced || !part.colliderGroup || part.colliderGroup.colliders==null)continue;
                foreach(Collider col in part.colliderGroup.colliders)
                {
                    if(!col || !col.enabled || col.isTrigger)continue;
                    Bounds b=col.bounds;
                    Vector3 r=b.center-origin,e=b.extents;
                    float dn=Vector3.Dot(r,normal);
                    float gap=Mathf.Abs(dn)-(Mathf.Abs(normal.x)*e.x+Mathf.Abs(normal.y)*e.y+Mathf.Abs(normal.z)*e.z);
                    if(gap>.22f)continue;
                    // Prefer the trunk: a cut through the body, not a fingertip.
                    float rank=gap-(part.type==RagdollPart.Type.Torso?.3f:part.type==RagdollPart.Type.Neck?.2f:0f);
                    if(rank<bestGap){bestGap=rank;best=part;bestCol=col;bestPoint=b.center-normal*dn;}
                }
            }
            if(!bestCol)return false;
            Vector3 dirIn=Vector3.ProjectOnPlane(bestPoint-origin,normal);
            if(band || dirIn.sqrMagnitude<.01f)dirIn=forward;   // a Waffle band comes straight at them
            dirIn.Normalize();
            Vector3 line=Vector3.Cross(normal,dirIn).normalized;
            Vector3 point=bestPoint;
            try{MeshCollider mc=bestCol as MeshCollider;if(!mc || mc.convex)point=bestCol.ClosestPoint(bestPoint);}catch(Exception){}
            bool done=false;
            if(!cr.isKilled)
            {
                CleaveHitInfo info=CleaveHitBus.Create(cr,best,bestCol,point,-dirIn,line,true);
                if(info.Valid)
                {
                    info.visualLengthMultiplier=6f;info.visualThicknessMultiplier=2f;
                    ShrineFurnaceMarks.MarkDismantle(cr);
                    done=Quiet(info);
                }
            }
            else
            {
                CleaveHitInfo info=CleaveHitBus.Create(cr,best,bestCol,point,-dirIn,line,true);
                if(info.Valid)done=Quiet(info);
            }
            // Nothing survives it: if the cut could not be queued, the creature dies anyway.
            if(!cr.isKilled && !done){try{cr.Kill();}catch(Exception e){Debug.LogWarning("[SHRINE] World Cutting Slash kill: "+e.Message);}}
            ShrineVfx.WorldHit(point,-dirIn,line);
            return true;
        }

        /// <summary>R51: the kill without the on-body slash line a landed Dismantle draws.</summary>
        private static bool Quiet(CleaveHitInfo info)
        {
            bool was=CleaveHitBus.Muted;CleaveHitBus.Muted=true;
            try{return ShrineTechniqueDamage.HitAlong(info,3f,1000000f,false,true,true,ShrineAttack.None);}
            finally{CleaveHitBus.Muted=was;}
        }

        // R48: no art of its own - the preview line becomes the cut (ShrineWorldWarp.Release).
        private void Draw(float age){}

        private void OnDestroy(){}
    }
}
