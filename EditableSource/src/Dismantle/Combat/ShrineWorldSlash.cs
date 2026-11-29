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
            bool marks=ShrineDismantleVisibility.WallCuts;
            float step=2f*HalfAngle/(150-1);
            for(int k=0;k<150;k++)
            {
                Vector3 d=Ray(-HalfAngle+k*step);
                Vector3 from=origin+d*StartAt;
                int n=Physics.RaycastNonAlloc(from,d,Hits,Range,~0,QueryTriggerInteraction.Ignore);
                for(int h=0;h<n;h++)
                {
                    RaycastHit hit=Hits[h];
                    if(!hit.collider || hit.normal.sqrMagnitude<.01f)continue;
                    if(hit.collider.GetComponentInParent<Creature>())continue;
                    Vector3 line=Vector3.Cross(normal,hit.normal);
                    if(line.sqrMagnitude<.01f)line=axis;
                    line.Normalize();
                    float span=Mathf.Clamp((hit.distance+StartAt)*step*Mathf.Deg2Rad*1.25f,.4f,7f);
                    if(marks && ShrineTerrainScars.Scarrable(hit.collider)){ShrineTerrainScars.Line(hit.point,hit.normal,line,span,.085f);scars++;}
                    if((k+h)%5==0)ShrineVfx.WorldScar(hit.point,hit.normal,line,span);
                }
            }
            ShrineVfx.WorldSplit(origin,forward,axis,normal,Range,HalfAngle,hand);
            Debug.Log("[SHRINE] World Cutting Slash: "+killed+" cut down, "+scars+" surface cuts");
        }

        /// <summary>Kills and cuts a creature if any of its body crosses the plane (in the fan, within range).</summary>
        private bool Strike(Creature cr)
        {
            Vector3 rel=cr.transform.position-origin;
            Vector3 inPlane=Vector3.ProjectOnPlane(rel,normal);
            if(inPlane.magnitude>Range+3f)return false;
            if(inPlane.sqrMagnitude>.25f && Vector3.Angle(forward,inPlane)>HalfAngle+8f)return false;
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
            if(dirIn.sqrMagnitude<.01f)dirIn=forward;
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
                    done=ShrineTechniqueDamage.Hit(info,1000000f,false,true,true,ShrineAttack.None);
                }
            }
            else
            {
                CleaveHitInfo info=CleaveHitBus.Create(cr,best,bestCol,point,-dirIn,line,true);
                if(info.Valid)done=ShrineTechniqueDamage.Hit(info,1000000f,false,true,true,ShrineAttack.None);
            }
            // Nothing survives it: if the cut could not be queued, the creature dies anyway.
            if(!cr.isKilled && !done){try{cr.Kill();}catch(Exception e){Debug.LogWarning("[SHRINE] World Cutting Slash kill: "+e.Message);}}
            ShrineVfx.WorldHit(point,-dirIn,line);
            return true;
        }

        // ---- the look (R47) -----------------------------------------------------------------------------------
        // One solid blade (black core, white edge - the Dismantle art, scaled up) that appears instantly across the
        // whole field of view along the cut and rushes out to the end of its reach while it fades.
        private ShrineHandSignVisual blade;
        private float startDistance=4f;
        private void Draw(float age)
        {
            if(!blade)
            {
                var g=new GameObject("SHRINE World Cutting Slash blade");
                g.transform.SetParent(transform,false);
                blade=g.AddComponent<ShrineHandSignVisual>();
                blade.Configure(axis,forward);
            }
            float k=Mathf.Clamp01(age/Rush);
            float ease=1f-(1f-k)*(1f-k)*(1f-k);
            float d=Mathf.Lerp(startDistance,Range,ease);
            float width=Mathf.Min(320f,2f*d*Mathf.Tan(72f*Mathf.Deg2Rad));
            float fade=1f-Mathf.InverseLerp(.18f,Life,age);
            blade.transform.position=origin+forward*d;
            blade.Tick(origin+forward*d,width,fade,.3f*d);
        }

        private void OnDestroy(){}
    }
}
