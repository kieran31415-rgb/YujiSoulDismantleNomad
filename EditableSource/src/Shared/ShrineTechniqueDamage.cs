using System;
using System.Collections.Generic;
using System.Reflection;
using CleaveNomad;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// Single HP authority for SHRINE's named attacks. Native collision effects
    /// receive only an explicitly nonfatal portion of the hit. On a fatal hit
    /// Zandatsu, not an unattributed synthetic CollisionInstance, owns the kill.
    /// Every value is sampled from the existing test slider at cast time.
    /// </summary>
    internal static class ShrineTechniqueDamage
    {
        internal static float T { get { return (Mathf.Clamp(ShrineIncarnationProgress.Fingers,1,20)-1f)/19f; } }
        /// <summary>R69: finger scaling for the charged moves (hand-sign Dismantle, Strong Cleave): 20% at 1 finger up to
        /// 100% at 20, the same 1:5 spread as Karate Dismantle's. At 20 fingers they are exactly as strong as before.</summary>
        internal static float ChargedScale { get { return Mathf.Lerp(.2f,1f,T); } }
        internal static int WeakCount { get { return 10; } }
        // Per-cut barrage damage scales with fingers like every other Dismantle mode:
        // 1F ~3.6 HP/cut (36 per 10-cut barrage), 10F ~40, 20F 125.
        internal static float WeakHP { get { return Mathf.Lerp(3f,25f,T)*ShrineIncarnationProgress.Spell*ShrineIncarnationProgress.CtOutput; } }
        internal static float StrongHP { get { return Mathf.Lerp(20f,100f,T)*ShrineIncarnationProgress.Spell*ShrineIncarnationProgress.CtOutput; } }
        internal static float GripHP { get { return Mathf.Lerp(20f/3f,30f,T)*ShrineIncarnationProgress.Spell*ShrineIncarnationProgress.CtOutput; } }
        internal static float KarateHP { get { return Mathf.Lerp(30f,150f,T)*ShrineIncarnationProgress.Spell*ShrineIncarnationProgress.CtOutput; } }
        internal static float CleaveFixed { get { return Mathf.Lerp(60f,200f,T)*ShrineIncarnationProgress.Spell*ShrineIncarnationProgress.CtOutput; } }
        internal static float CleaveFraction { get { return Mathf.Lerp(.10f,.04f,T)*ShrineIncarnationProgress.Spell*ShrineIncarnationProgress.CtOutput; } }
        internal static float CleaveHP(Creature target)
        {
            return CleaveFixed+(target?Mathf.Max(0f,target.maxHealth)*CleaveFraction:0f);
        }

        private static bool warnedWrite;
        private static bool TrySetHealth(Creature creature,float desired)
        {
            if(!creature)return false;
            try
            {
                // Writable currentHealth is confirmed in the game's 1.3.2
                // SDK. Reflection allows for its property/field variants.
                const BindingFlags f=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance;
                for(Type t=creature.GetType();t!=null;t=t.BaseType)
                {
                    FieldInfo field=t.GetField("currentHealth",f);
                    if(field!=null)
                    {
                        field.SetValue(creature,Convert.ChangeType(desired,field.FieldType));
                        return true;
                    }
                    PropertyInfo p=t.GetProperty("currentHealth",f);
                    if(p!=null && p.CanWrite)
                    {
                        p.SetValue(creature,Convert.ChangeType(desired,p.PropertyType),null);
                        return true;
                    }
                }
            }
            catch(Exception e)
            {
                if(!warnedWrite){warnedWrite=true;Debug.LogWarning("[SHRINE COMBAT] Health setter: "+e.Message);}
            }
            return false;
        }

        /// <summary>Malevolent Shrine tick damage. Never uses a synthetic fatal sword
        /// collision; a lethal tick is a native no-collision Kill (same fallback as above).</summary>
        internal static bool Domain(Creature target,float hp)
        {
            if(!target || target.isPlayer || target.isKilled || hp<=0f)return false;
            float before=target.currentHealth;
            if(before<=0f || float.IsNaN(before))return false;
            if(hp>=before-.0001f)
            {
                try{target.Kill();return true;}
                catch(Exception e)
                {
                    Debug.LogWarning("[SHRINE Domain] Kill failed: "+e.Message);
                    return TrySetHealth(target,0f);
                }
            }
            return TrySetHealth(target,before-hp);
        }

        private static void Stagger(Creature target)
        {
            if(!target || target.isKilled || target.brain==null || target.brain.instance==null)return;
            try
            {
                BrainModuleHitReaction reaction=target.brain.instance.GetModule<BrainModuleHitReaction>(false);
                if(reaction!=null)reaction.SetStagger(.30f);
            }
            catch(Exception e){Debug.LogWarning("[SHRINE COMBAT] Weak stagger: "+e.Message);}
        }

        // Nominal damage is never handed to a fabricated fatal sword collision.
        // Native wound painting and exact HP damage are separate authorities.
        // `attack` selects the BOOK damage mode (Shrine > Regular / Skin Deep Only / One Shot).
        /// <summary>R63: half the length of the slash's line. When it is set, a cut that kills also cuts every other
        /// limb that line passes through (both legs, not just the one it touched first).</summary>
        private static float slashReach;
        internal static float SlashReach{get{return slashReach;}}
        internal static bool HitAlong(CleaveHitInfo hit,float reach,float nominal,bool weak,bool deep,bool showSlash=false,
            ShrineAttack attack=ShrineAttack.None)
        {
            float was=slashReach;slashReach=reach;
            try{return Hit(hit,nominal,weak,deep,showSlash,attack);}
            finally{slashReach=was;}
        }
        internal static bool Hit(CleaveHitInfo hit,float nominal,bool weak,bool deep,bool showSlash=false,
            ShrineAttack attack=ShrineAttack.None)
        {
            bool was=CleaveHitBus.Muted;
            if(attack!=ShrineAttack.None && attack!=ShrineAttack.Cleave && !ShrineDismantleVisibility.ConnectedVisual)
                CleaveHitBus.Muted=true;
            try{return HitInner(hit,nominal,weak,deep,showSlash,attack);}
            finally{CleaveHitBus.Muted=was;}
        }
        private static bool HitInner(CleaveHitInfo hit,float nominal,bool weak,bool deep,bool showSlash,
            ShrineAttack attack)
        {
            if(!hit.Valid || !hit.creature || hit.creature.isPlayer ||
               nominal<=0f || !hit.creature.gameObject.activeInHierarchy)return false;
            Creature target=hit.creature;
            int mode=ShrineAttackSettings.Mode(attack);
            if(target.isKilled)
            {
                // Corpses get the same black native cut a living enemy gets (also when the
                // Dismantle slashes are invisible in flight), then the mesh recut.
                try { CleaveNativeSwordSlash.TrySlash(ref hit,.5f,9f,2.5f,false); }
                catch(Exception e){Debug.LogWarning("[SHRINE COMBAT] Corpse wound: "+e.Message);}
                // Skin Deep: the corpse is marked, never cut apart.
                if(mode==ShrineAttackSettings.SkinDeep){if(showSlash)CleaveHitBus.Strong(hit);return true;}
                bool cut=ShrineTechniqueCutQueue.Request(hit,false);
                if(slashReach>0f)ShrineTechniqueCutQueue.AlsoCut(hit,slashReach);
                return cut;
            }
            float before=target.currentHealth;
            if(before<=0f || float.IsNaN(before))return false;
            if(mode==ShrineAttackSettings.OneShot)
            {
                // Always lethal: more than everything the target has left (and its whole pool).
                nominal=Mathf.Max(nominal,before+Mathf.Max(1f,target.maxHealth)+1f);
            }
            else if(mode==ShrineAttackSettings.SkinDeep)
            {
                // Never lethal: the target keeps at least 1 HP (or what it has, if less), so the
                // Zandatsu slice below is never requested - the cut stays on the skin.
                nominal=Mathf.Min(nominal,Mathf.Max(0f,before-1f));
                if(nominal<.0001f)
                {
                    if(weak)Stagger(target);
                    if(showSlash)CleaveHitBus.Strong(hit);
                    return true;
                }
            }
            bool lethal=nominal>=before-.0001f;
            // Quest logs show an exception in onCreatureKill/IsDoneByPlayer if
            // this synthetic sword collision is allowed to be fatal.
            float safe=lethal?Mathf.Min(.20f,Mathf.Max(0f,before-1f)):
                Mathf.Min(nominal,Mathf.Max(0f,before-.8f));
            bool wound=false;
            if(safe>=.15f)
            {
                try { wound=CleaveNativeSwordSlash.TrySlash(ref hit,safe,
                    9f,2.5f,false); } // Deep native flesh reveal even for Weak (NOT dismemberment).
                catch(Exception e){Debug.LogWarning("[SHRINE COMBAT] Native wound failed: "+e.Message);}
            }
            if(weak)Stagger(target);
            // Calculate from the HP captured immediately before this one
            // contact. No second damage event and no dependence on decal state.
            if(!lethal)
            {
                float wanted=Mathf.Max(.1f,before-nominal);
                bool corrected=target.currentHealth<=wanted+.025f || TrySetHealth(target,wanted);
                if(!corrected)return false;
                if(showSlash)CleaveHitBus.Strong(hit);   // Cleave shows its slash on every cut, not only the killing one
                Debug.Log("[SHRINE COMBAT] Nonlethal "+nominal.ToString("F2")+
                    "HP "+before.ToString("F2")+" -> "+target.currentHealth.ToString("F2")+
                    " nativeWound="+wound);
                return true;
            }
            // Zandatsu's pending mesh cut remains entitled to a living,
            // fully-skinned Creature. Reserve the last tenth of an HP for
            // its own corpse/kill phase instead of raising the Quest crash.
            if(!TrySetHealth(target,Mathf.Min(before,.1f)))
            {
                Debug.LogWarning("[SHRINE COMBAT] Cannot reserve lethal HP for mesh cut");
                return false;
            }
            // Strong emits a gigantic cinematic ribbon. Weak's existing minor
            // ribbon is sufficient even when this individual hit is lethal.
            if(!weak)CleaveHitBus.Strong(hit);
            bool accepted=ShrineTechniqueCutQueue.Request(hit,true);
            if(slashReach>0f)ShrineTechniqueCutQueue.AlsoCut(hit,slashReach);
            Debug.Log("[SHRINE COMBAT] Lethal "+nominal.ToString("F2")+
                "HP on "+target.name+"; meshRequest="+accepted+
                " (completion is asynchronous)");
            return accepted;
        }

        internal static bool Piece(Collider collider,Vector3 point,Vector3 cutAxis,Vector3 outward,
            ShrineAttack attack=ShrineAttack.None)
        {
            if(!collider)return false;
            // Skin Deep never cuts anything apart, loose pieces included.
            if(ShrineAttackSettings.IsSkinDeep(attack))return false;
            Component piece=ShrineZandatsuBridge.PieceOf(collider);
            return piece && ShrineTechniqueCutQueue.RequestPiece(piece,point,cutAxis,outward);
        }
    }

    /// <summary>Serializes Zandatsu cut requests and retries busy corpses.
    /// The bridge's TryCleave return means QUEUED, not completed.</summary>
    internal sealed class ShrineTechniqueCutQueue : MonoBehaviour
    {
        private struct Job
        {
            internal CleaveHitInfo hit;
            internal bool finish;
            internal bool afterDeath;   // R63: an extra limb on the same cut line; waits for the first cut's kill
            internal bool watch;        // R72: the cut was ACCEPTED; only waits to finish the death, never cuts again
            internal float expires,next;
            internal int retries;
        }
        // R72: Zandatsu often keeps a cut creature alive ("lives, bleeds out in N s"). The old queue read that as
        // "mesh not finished": it swallowed every later lethal hit on that enemy for 2.8s, re-sent the stale plane
        // (Zandatsu "plane missed") and then force-killed it. Now an accepted cut is never re-sent, every new hit
        // asks for its own cut, and a stale retry (its limb already cut off) is dropped.
        private const float LethalDeathDelay=2f;   // after Zandatsu has finished building the cut (~0.5s on Quest)
        private const float RetrySpacing=0f;   // R74: a refused cut is tried again the very next frame
        private const float RetryWindow=2f;
        private static ShrineTechniqueCutQueue current;
        private readonly List<Job> jobs=new List<Job>();
        private static float nextCorpseCut, nextLoosePieceCut;
        // R37: every cut is kept and done in order. Before, a corpse kept only its LATEST waiting cut (earlier ones
        // were overwritten), loose pieces kept a single waiting cut, and both were spaced 0.2-0.25s: when slashes
        // were spammed only about one in five actually cut. Now the queues are FIFO and the spacing is one frame-ish.
        private const float CorpseCutSpacing=0f;
        private const float LoosePieceSpacing=0f;
        /// <summary>R73: Zandatsu's "piece just made" wait (0.23s) runs on GAME time, so in Hyperfocus (time x0.15)
        /// a fresh piece stayed uncuttable for ~1.5s of real time. Ask for the same wait in REAL time instead.</summary>
        private static float PieceReady{get{return 0f;}}
        private const int MaxJobs=128,MaxPendingPieces=128;
        private struct PieceJob{internal Component piece;internal Vector3 at,axis,normal;internal float until;}
        private static readonly List<PieceJob> pendingPieces=new List<PieceJob>();
        private const BindingFlags All=BindingFlags.NonPublic|BindingFlags.Public|
            BindingFlags.Instance|BindingFlags.Static;

        private static ShrineTechniqueCutQueue Ensure()
        {
            if(current)return current;
            GameObject root=new GameObject("SHRINE Zandatsu Cut Queue");
            DontDestroyOnLoad(root);
            current=root.AddComponent<ShrineTechniqueCutQueue>();
            return current;
        }
        /// <summary>R63: the other limbs the same cut line passes through, each cut on the same plane once the
        /// creature is dead (aiming at the legs takes both legs off). A limb whose cut would land on the joint the
        /// first cut already goes through is skipped, so one cut is never made twice.</summary>
        internal static int AlsoCut(CleaveHitInfo first,float halfLength)
        {
            if(!first.Valid || !first.creature || first.creature.ragdoll==null || first.creature.ragdoll.parts==null)return 0;
            if(ShrineZandatsuBridge.Planes)return 0;   // R74: the augmented Zandatsu cuts every limb the plane crosses
            Vector3 n=Vector3.Cross(first.surfaceLine.normalized,first.outward.normalized);
            if(n.sqrMagnitude<1e-4f)return 0;
            n.Normalize();
            Vector3 line=Vector3.ProjectOnPlane(first.surfaceLine,n);
            if(line.sqrMagnitude<1e-4f)return 0;
            line.Normalize();
            Vector3 o=first.position;
            var chosen=new List<RagdollPart>{first.part};
            var at=new List<Vector3>{o};
            ShrineTechniqueCutQueue queue=Ensure();
            float now=Time.unscaledTime;
            int added=0;
            foreach(RagdollPart part in first.creature.ragdoll.parts)
            {
                if(added>=5)break;
                if(!part || chosen.Contains(part) || part.isSliced || !part.colliderGroup || part.colliderGroup.colliders==null)continue;
                // R65: never a second cut on the same limb chain (a limb above or below one already being cut): the
                // first cut takes the rest of that chain with it, and a second cut there only chops it into bits.
                bool sameChain=false;
                foreach(RagdollPart c in chosen)if(Related(c,part)){sameChain=true;break;}
                if(sameChain)continue;
                Collider best=null;float bestScore=float.MaxValue;Vector3 bestPoint=Vector3.zero;
                foreach(Collider col in part.colliderGroup.colliders)
                {
                    if(!col || !col.enabled || col.isTrigger)continue;
                    Vector3 cross;
                    if(!CleanCrossing(col,o,n,line,halfLength,out cross))continue;
                    float score=Mathf.Abs(Vector3.Dot(col.bounds.center-o,n));
                    if(score<bestScore){bestScore=score;best=col;bestPoint=cross;}
                }
                if(!best)continue;
                Vector3 point=bestPoint;
                CleaveHitInfo extra=CleaveHitBus.Create(first.creature,part,best,point,first.outward,first.surfaceLine,first.strong);
                if(!extra.Valid)continue;
                chosen.Add(part);at.Add(point);
                if(queue.jobs.Count>=MaxJobs)queue.jobs.RemoveAt(0);
                queue.jobs.Add(new Job{hit=extra,finish=false,afterDeath=true,expires=now+5f,next=now+.3f+.12f*added,retries=0});
                added++;
            }
            if(added>0)Debug.Log("[SHRINE COMBAT] Cut line also crosses "+added+" more limb(s) of "+first.creature.name);
            return added;
        }
        /// <summary>True if a is an ancestor or descendant of b (the same limb chain).</summary>
        private static bool Related(RagdollPart a,RagdollPart b)
        {
            for(RagdollPart p=a.parentPart;p;p=p.parentPart)if(p==b)return true;
            for(RagdollPart p=b.parentPart;p;p=p.parentPart)if(p==a)return true;
            return false;
        }
        /// <summary>R65: the plane cuts straight across this collider, through its middle stretch - not along its
        /// length (that would split a limb lengthwise into slivers) and not just grazing a joint at its end.</summary>
        private static bool CleanCrossing(Collider col,Vector3 o,Vector3 n,Vector3 line,float halfLength,out Vector3 cross)
        {
            cross=Vector3.zero;
            CapsuleCollider cap=col as CapsuleCollider;
            if(cap)
            {
                Transform t=cap.transform;
                Vector3 axis=cap.direction==0?t.right:cap.direction==1?t.up:t.forward;
                Vector3 scale=t.lossyScale;
                float axisScale=Mathf.Abs(cap.direction==0?scale.x:cap.direction==1?scale.y:scale.z);
                float radius=cap.radius*Mathf.Max(Mathf.Abs(scale.x),Mathf.Abs(scale.y),Mathf.Abs(scale.z));
                float half=Mathf.Max(cap.height*axisScale*.5f-radius,.01f);
                Vector3 c=t.TransformPoint(cap.center);
                Vector3 a=c-axis*half,b=c+axis*half;
                float da=Vector3.Dot(a-o,n),db=Vector3.Dot(b-o,n);
                if(Mathf.Abs(Vector3.Dot(axis.normalized,n))<.35f)return false;   // running along the limb
                if(da*db>0f)return false;                                          // both ends on one side
                float k=da/(da-db);
                if(k<.12f || k>.88f)return false;                                  // only grazes a joint
                cross=Vector3.Lerp(a,b,k);
            }
            else
            {
                Bounds bb=col.bounds;Vector3 r=bb.center-o,e=bb.extents;
                float dn=Vector3.Dot(r,n);
                if(Mathf.Abs(dn)>Reach(n,e)*.75f)return false;   // must pass well inside it, not clip its edge
                cross=bb.center-n*dn;
            }
            if(Mathf.Abs(Vector3.Dot(cross-o,line))>halfLength)return false;   // within the slash's length
            return true;
        }
        private static float Reach(Vector3 axis,Vector3 e)
        {return Mathf.Abs(axis.x)*e.x+Mathf.Abs(axis.y)*e.y+Mathf.Abs(axis.z)*e.z;}
        private static bool HangsLoose(RagdollPart part)
        {
            for(RagdollPart p=part.parentPart;p;p=p.parentPart)if(p.isSliced)return true;
            return false;
        }
        internal static bool Request(CleaveHitInfo hit,bool lethal)
        {
            if(!hit.Valid)return false;
            ShrineTechniqueCutQueue queue=Ensure();
            float now=Time.unscaledTime;
            if(hit.creature.isKilled && !ShrineZandatsuBridge.Planes)
            {
                // Corpse cuts are spaced a frame-ish apart; a cut that is too soon waits in line (never dropped).
                if(now<nextCorpseCut){queue.AddJob(new Job{hit=hit,expires=now+6f,next=nextCorpseCut});return true;}
                nextCorpseCut=now+CorpseCutSpacing;
            }
            bool queued=Send(hit);
            if(queued)
            {
                // Accepted: Zandatsu owns the cut now. A lethal hit only waits to make sure the enemy dies.
                if(lethal)queue.WatchDeath(hit,now);
                return true;
            }
            // Zandatsu busy (another cut on this body still building): retry THIS cut shortly.
            queue.AddJob(new Job{hit=hit,finish=lethal,expires=now+RetryWindow,next=now+RetrySpacing});
            return true;
        }
        private static bool Send(CleaveHitInfo hit)
        {
            if(!hit.part || !hit.part.ragdoll || hit.part.ragdoll.creature!=hit.creature)return false;
            try{return ShrineZandatsuBridge.TryCleave(hit.creature,hit.part,hit.position,hit.surfaceLine,hit.outward,
                Mathf.Max(2.5f,ShrineTechniqueDamage.SlashReach));}
            catch(Exception e){Debug.LogWarning("[SHRINE COMBAT] Zandatsu request: "+e.Message);return false;}
        }
        /// <summary>The limb this cut was aimed at has already been taken off (by this or an earlier cut): the
        /// plane would only miss the body, so the cut is dropped instead of re-sent.</summary>
        private static bool Stale(CleaveHitInfo hit)
        {
            return !hit.part || hit.part.isSliced || HangsLoose(hit.part);
        }
        private void AddJob(Job job)
        {
            if(jobs.Count>=MaxJobs)jobs.RemoveAt(0);
            jobs.Add(job);
        }
        private void WatchDeath(CleaveHitInfo hit,float now)
        {
            foreach(Job j in jobs)if(j.watch && j.hit.creature==hit.creature)return;   // one watcher per enemy
            AddJob(new Job{hit=hit,finish=true,watch=true,expires=now+LethalDeathDelay,next=float.MaxValue});
        }

        internal static bool RequestPiece(Component piece,Vector3 at,
            Vector3 surfaceAxis,Vector3 normal)
        {
            if(!piece || ShrineZandatsuBridge.PieceDead(piece) || !ShrineZandatsuBridge.RecutPieces)return false;
            if(ShrineZandatsuBridge.Planes)
            {
                // R74: the augmented Zandatsu queues the plane itself and cuts the piece the instant it is free.
                Vector3 o=normal.sqrMagnitude>.01f?normal.normalized:Vector3.up;
                Vector3 l=Vector3.ProjectOnPlane(surfaceAxis,o);
                if(l.sqrMagnitude<.001f)return false;
                return ShrineZandatsuBridge.CutPiece(piece,at,Vector3.Cross(l.normalized,o).normalized);
            }
            if(Time.unscaledTime<nextLoosePieceCut || !ShrineZandatsuBridge.PieceCanBeCut(piece,PieceReady))
            {
                // Wait in line: every request is kept (oldest dropped only past 128 waiting).
                Ensure();
                if(pendingPieces.Count>=MaxPendingPieces)pendingPieces.RemoveAt(0);
                pendingPieces.Add(new PieceJob{piece=piece,at=at,axis=surfaceAxis,normal=normal,until=Time.unscaledTime+6f});
                return true;
            }
            // One expensive loose-piece mesh rebuild at a time. The Quest
            // logs include 100-300+ms Zandatsu jobs, not frame-time tasks.
            nextLoosePieceCut=Time.unscaledTime+LoosePieceSpacing;
            Vector3 outward=normal.sqrMagnitude>.01f?normal.normalized:Vector3.up;
            Vector3 line=Vector3.ProjectOnPlane(surfaceAxis,outward);
            if(line.sqrMagnitude<.001f)return false;
            Vector3 plane=Vector3.Cross(line.normalized,outward);
            if(plane.sqrMagnitude<.001f)return false;
            // Vanilla Zandatsu's CutPiece schedules the actual mesh operation.
            return ShrineZandatsuBridge.CutPiece(piece,at,plane.normalized);
        }

        private void Update()
        {
            if(pendingPieces.Count>0)
            {
                float now=Time.unscaledTime;
                pendingPieces.RemoveAll(j=>!j.piece || now>j.until || ShrineZandatsuBridge.PieceDead(j.piece));
                // The first waiting cut whose piece is ready goes now (one per spacing).
                if(now>=nextLoosePieceCut)
                    for(int k=0;k<pendingPieces.Count;k++)
                    {
                        PieceJob j=pendingPieces[k];
                        if(!ShrineZandatsuBridge.PieceCanBeCut(j.piece,PieceReady))continue;
                        pendingPieces.RemoveAt(k);k--;
                        try{RequestPiece(j.piece,j.at,j.axis,j.normal);}catch(Exception e){Debug.LogWarning("[SHRINE COMBAT] Piece retry: "+e.Message);}
                        if(Time.unscaledTime<nextLoosePieceCut)break;   // spacing reached: rest next frame
                    }
            }
            for(int i=jobs.Count-1;i>=0;i--)
            {
                Job j=jobs[i];
                Creature npc=j.hit.creature;
                float now=Time.unscaledTime;
                if(!npc || !npc.gameObject.activeInHierarchy || (npc.isKilled && j.watch)){jobs.RemoveAt(i);continue;}
                if(now>=j.expires)
                {
                    jobs.RemoveAt(i);
                    // A lethal hit always kills: Zandatsu may keep a cut enemy alive to bleed out, and an enemy whose
                    // cut never landed must not stay immortal at 0.1 HP.
                    if(j.finish && !npc.isKilled && !HasWatcher(npc))
                    {
                        Debug.Log("[SHRINE COMBAT] Finishing lethal hit on "+npc.name+(j.watch?" after its cut":" (no cut landed)"));
                        try{npc.Kill();}catch(Exception ex){Debug.LogWarning("[SHRINE COMBAT] Death fallback: "+ex.Message);}
                    }
                    continue;
                }
                if(j.watch || now<j.next)continue;
                if(j.afterDeath && !npc.isKilled){j.next=now+.1f;jobs[i]=j;continue;}
                if(Stale(j.hit))
                {
                    jobs.RemoveAt(i);
                    if(j.finish)WatchDeath(j.hit,now);   // the limb is off already: just make sure the hit still kills
                    continue;
                }
                if(npc.isKilled)
                {
                    if(now<nextCorpseCut)continue;
                    nextCorpseCut=now+CorpseCutSpacing;
                }
                j.retries++;
                if(Send(j.hit))
                {
                    jobs.RemoveAt(i);
                    if(j.finish)WatchDeath(j.hit,now);
                    continue;
                }
                j.next=now+RetrySpacing;
                jobs[i]=j;
            }
        }
        private bool HasWatcher(Creature npc)
        {
            foreach(Job j in jobs)if(j.watch && j.hit.creature==npc)return true;
            return false;
        }
        private void OnDestroy(){if(current==this)current=null;}
    }
}
