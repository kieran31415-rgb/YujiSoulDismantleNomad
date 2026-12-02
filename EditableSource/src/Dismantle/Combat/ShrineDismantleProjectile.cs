using System;
using System.Collections.Generic;
using ThunderRoad;
using UnityEngine;
using CleaveNomad;

namespace ShrineNomad
{
    internal enum ShrineDismantleFlightKind
    {
        InvisibleWeak,
        VisibleWeak,
        KarateMesh,
        InvisibleKarateMesh
    }

    /// <summary>One moving slash, one authoritative impact; no fake HP-only
    /// damage or arbitrary dismemberment fallback. Compiled against the
    /// same Cleave/Zandatsu APIs as the recovered 1.10 branch.</summary>
    public sealed class ShrineDismantleProjectile : MonoBehaviour
    {
        private const float LifeSeconds = 5.0f; // full distant Weak trajectory
        private const int WeakPoolLimit=64; // prevent hundreds of 5-second pooled Quest GameObjects
        private static readonly Stack<ShrineDismantleProjectile> WeakPool=
            new Stack<ShrineDismantleProjectile>(WeakPoolLimit);
        private Vector3 forward;
        private Vector3 cutAxis;
        private Vector3 previous;
        private Vector3 origin;
        private float speed;
        private float expiry;
        private float weakLastPhysicsAt, weakNextPhysicsAt;
        private static float nextBlockedLog,nextLaunchSound;
        private bool strong;
        private float attackDamage;
        private ShrineDismantleFlightKind kind;
        private ShrineAttack attack=ShrineAttack.WeakDismantle;
        private ShrineDismantleFlightVisual flyingArt;

        // Preserve existing callers; new modes use explicit typed entrypoints.
        public static void Spawn(Vector3 start, Vector3 direction, Vector3 cut,
            bool isStrong)
        {
            if(isStrong)SpawnKarate(start,direction,cut);
            else SpawnWeak(start,direction,cut);
        }

        internal static void SpawnWeak(Vector3 start,Vector3 direction,Vector3 cut)
        { SpawnWeak(start,direction,cut,ShrineTechniqueDamage.WeakHP); }
        internal static void SpawnWeak(Vector3 start,Vector3 direction,Vector3 cut,float hp)
        {
            SpawnKind(start,direction,cut,
                ShrineDismantleVisibility.VisibleInFlight ?
                    ShrineDismantleFlightKind.VisibleWeak :
                    ShrineDismantleFlightKind.InvisibleWeak,hp);
        }
        // One direct NPC contact along the camera's centre line. The same
        // validated part receives mesh cutting AND the invisible cut decal.
        // Never damage through world geometry or select a target off-axis.
        internal static bool TryKarateGazeImpact(Vector3 start,
            Vector3 direction,Vector3 cut)
        {
            if(!ShrineRuntime.DismantleOn ||
               direction.sqrMagnitude<.5f)return false;
            direction.Normalize();
            // Aim assist: the exact gaze ray first, then rings of rays widening
            // from it (about 1.5 to 8 degrees). The closest-to-gaze creature wins,
            // so a chop lands on what the player is looking at even if the ray
            // slips past a thin limb or a moving target.
            Vector3 side=Vector3.Cross(direction,Vector3.up);
            if(side.sqrMagnitude<.01f)side=Vector3.Cross(direction,Vector3.right);
            side.Normalize();
            Vector3 upAxis=Vector3.Cross(side,direction).normalized;
            ShrineCollisionResolver.Hit hit=ShrineCollisionResolver.Trace(
                start,direction,110f,.12f,.025f,true,0f,default(Vector3),true);
            float[] rings={1.5f,3f,5f,8f};
            for(int r=0;r<rings.Length && hit.kind!=ShrineCollisionResolver.Kind.Creature;r++)
                for(int k=0;k<8;k++)
                {
                    float a=k*Mathf.PI*.25f;
                    Vector3 assisted=(Quaternion.AngleAxis(Mathf.Sin(a)*rings[r],side)*
                        Quaternion.AngleAxis(Mathf.Cos(a)*rings[r],upAxis))*direction;
                    ShrineCollisionResolver.Hit candidate=ShrineCollisionResolver.Trace(
                        start,assisted,110f,.12f,.025f,true);
                    if(candidate.kind!=ShrineCollisionResolver.Kind.Creature)continue;
                    hit=candidate;direction=assisted.normalized;break;
                }
            if(hit.kind==ShrineCollisionResolver.Kind.DetachedPiece)
            {
                // A loose piece of the dead: cut it again along the chop.
                ShrineTechniqueDamage.Piece(hit.collider,hit.point,cut,hit.normal.sqrMagnitude>.01f?hit.normal:-direction,ShrineAttack.KarateDismantle);
                CleaveV1Cosmetics.PlayCut(hit.point);
                ShrineVfx.StrikeSound(hit.point);
                return true;
            }
            if(hit.kind!=ShrineCollisionResolver.Kind.Creature)return false;
            Creature npc=hit.creature;
            RagdollPart part=hit.part;
            Collider physical=hit.collider;
            Vector3 contact=hit.point;
            Vector3 normal=-direction;
            Vector3 surface=Vector3.ProjectOnPlane(cut,normal);
            if(surface.sqrMagnitude<.01f)surface=Vector3.Cross(normal,Vector3.up);
            if(surface.sqrMagnitude<.01f)surface=Vector3.Cross(normal,Vector3.right);
            if(surface.sqrMagnitude<.01f)return false;
            CleaveHitInfo resolved=CleaveHitBus.Create(npc,part,physical,
                contact,normal,surface.normalized,true);
            if(!resolved.Valid)return false;
            resolved.visualLengthMultiplier=2.25f;
            resolved.visualThicknessMultiplier=1.5f;
            if(ShrineDismantleVisibility.ConnectedVisual)CleaveHitBus.Strong(resolved);
            ShrineFurnaceMarks.MarkDismantle(resolved.creature);
            ShrineTechniqueDamage.HitAlong(resolved,.6f,ShrineTechniqueDamage.KarateHP,false,true,false,ShrineAttack.KarateDismantle);
            CleaveV1Cosmetics.PlayCut(resolved.position);
            ShrineVfx.StrikeSound(resolved.position);
            Debug.Log("[SHRINE] Karate DISTANT native ragdoll hit "+npc.name+
                " part="+part.name+" metres="+
                Vector3.Distance(start,contact).ToString("F1"));
            return true;
        }

        private const float WeakVolume=.5f,KarateVolume=1f;
        private const float LaunchClipSeconds=.35f;private const int MaxLaunchVoices=10;
        private static readonly System.Collections.Generic.Queue<float> launchVoices=new System.Collections.Generic.Queue<float>();
        internal static void LaunchSound(Vector3 at,float volume)
        {
            float now=Time.unscaledTime;
            while(launchVoices.Count>0 && now-launchVoices.Peek()>LaunchClipSeconds)launchVoices.Dequeue();
            if(launchVoices.Count>=MaxLaunchVoices && volume<KarateVolume)return;
            launchVoices.Enqueue(now);
            ShrineSoundBank.Play("dismantle-launch.wav",ShrineFurnaceSpell.ModRoot,at,volume);
        }
        internal static void SpawnKarate(Vector3 start,Vector3 direction,Vector3 cut)
        {
            SpawnKind(start,direction,cut,
                ShrineDismantleVisibility.VisibleInFlight ?
                    ShrineDismantleFlightKind.KarateMesh :
                    ShrineDismantleFlightKind.InvisibleKarateMesh);
        }
        private static void SpawnKind(Vector3 start,Vector3 direction,Vector3 cut,
            ShrineDismantleFlightKind style,float hp=0f)
        {
            bool cutting=style==ShrineDismantleFlightKind.KarateMesh ||
                style==ShrineDismantleFlightKind.InvisibleKarateMesh;
            if(!ShrineRuntime.DismantleOn)
                return;
            if(direction.sqrMagnitude<.4f || cut.sqrMagnitude<.05f)return;
            ShrineDismantleProjectile projectile=null;
            if(!cutting)
            {
                while(WeakPool.Count>0 && !projectile)
                {
                    ShrineDismantleProjectile old=WeakPool.Pop();
                    if(old && old.gameObject && !old.gameObject.activeSelf)
                        projectile=old;
                }
            }
            GameObject go;
            if(projectile)go=projectile.gameObject;
            else
            {
                go=new GameObject(cutting ? "SHRINE Flying Karate Mesh Cut" :
                    "SHRINE Moving Weak Dismantle");
                projectile=go.AddComponent<ShrineDismantleProjectile>();
            }
            go.transform.position=start;
            projectile.Begin(start,direction.normalized,cut.normalized,style,hp);
            // Launch sound (the R11 cut from your clip, made heavier). Karate louder than the weak barrage;
            // weak ones overlap.
            // R49: the Dismantle launch sound plays at launch again; only the slicing sound waits for contact.
            LaunchSound(start,cutting?KarateVolume:WeakVolume);
            go.SetActive(true);
        }

        private void Begin(Vector3 start,Vector3 direction,Vector3 cut,
            ShrineDismantleFlightKind attackKind,float hp)
        {
            kind=attackKind;
            attackDamage=hp>0f?hp:ShrineTechniqueDamage.KarateHP;
            strong=attackKind==ShrineDismantleFlightKind.KarateMesh ||
                attackKind==ShrineDismantleFlightKind.InvisibleKarateMesh;
            attack=strong ? ShrineAttack.KarateDismantle : ShrineAttack.WeakDismantle;
            forward=direction;
            cutAxis=Vector3.ProjectOnPlane(cut,direction).normalized;
            if(cutAxis.sqrMagnitude<.05f)
            {
                cutAxis=Vector3.ProjectOnPlane(Vector3.up,direction);
                if(cutAxis.sqrMagnitude<.05f)
                    cutAxis=Vector3.Cross(direction,Vector3.right);
                cutAxis.Normalize();
            }
            previous=start;
            origin=start;
            passedThrough=null;
            impactSounded=false;
            speed=(strong?32f:46f)*ShrineDismantleVisibility.SpeedScale;   // R10 speeds x Visuals > Dismantle Speed (default 150%)
            expiry=ShrineNomad.ShrineFocusTime.Now+LifeSeconds;
            weakLastPhysicsAt=ShrineNomad.ShrineFocusTime.Now;
            weakNextPhysicsAt=ShrineNomad.ShrineFocusTime.Now+
                UnityEngine.Random.Range(0f,.016f);
            if(kind==ShrineDismantleFlightKind.VisibleWeak ||
               kind==ShrineDismantleFlightKind.KarateMesh)
            {
                if(!flyingArt)
                    flyingArt=gameObject.AddComponent<ShrineDismantleFlightVisual>();
                flyingArt.Configure(strong,forward,cutAxis);
            }
            else if(flyingArt) flyingArt.Hide();
        }

        private Creature passedThrough;
        private bool impactSounded;
        private void Retire()
        {
            if(strong || !ShrineRuntime.DismantleOn ||
                WeakPool.Count>=WeakPoolLimit)
            {
                Destroy(gameObject);
                return;
            }
            gameObject.SetActive(false);
            WeakPool.Push(this);
        }

        private void Update()
        {
            if (!ShrineRuntime.DismantleOn)
            { Retire(); return; }
            if (ShrineNomad.ShrineFocusTime.Now > expiry) { Retire(); return; }
            // The 10x-denser Weak barrage would be expensive if EACH
            // projectile BoxCast ran at 72Hz. Weak projectiles instead
            // accumulate travelled distance and cast at ~17Hz (or 12Hz
            // during an FPS dip). Swept BoxCast retains accurate travel
            // through terrain and enemy surfaces without tunnelling.
            float elapsed=ShrineNomad.ShrineFocusTime.Delta;
            if(!strong)
            {
                float now=ShrineNomad.ShrineFocusTime.Now;
                if(now<weakNextPhysicsAt)return;
                elapsed=now-weakLastPhysicsAt;
                weakLastPhysicsAt=now;
                weakNextPhysicsAt=now+
                    (Time.smoothDeltaTime>.03f ? .034f : .016f);
            }
            float distance=speed*Mathf.Clamp(elapsed,0f,
                strong ? .05f : .11f);
            float width=strong?1.20f:.775f;
            ShrineCollisionResolver.Hit hit=ShrineCollisionResolver.Trace(
                previous,forward,distance,.19f,.035f,true,
                width,cutAxis,true,passedThrough);
            if(strong && hit.kind!=ShrineCollisionResolver.Kind.Miss && hit.kind!=ShrineCollisionResolver.Kind.Overflow && !impactSounded)
            {impactSounded=true;ShrineVfx.StrikeSound(hit.point);}
            if(hit.kind==ShrineCollisionResolver.Kind.Creature)
            {
                Creature victim=hit.creature;
                AttemptImpactResolved(hit.creature,hit.part,hit.collider,
                    hit.point,hit.normal);
                // A Dismantle that kills goes on through the body at half damage: the enemy behind, then the wall.
                if(victim && (victim.isKilled || victim.currentHealth<=.11f) && attackDamage>1f)
                {
                    passedThrough=victim;
                    attackDamage*=.5f;
                    previous=hit.point+forward*.05f;
                    transform.position=previous;
                    return;
                }
                Retire();return;
            }
            if(hit.kind==ShrineCollisionResolver.Kind.DetachedPiece)
            {
                ShrineTechniqueDamage.Piece(hit.collider,hit.point,cutAxis,
                    hit.normal.sqrMagnitude>.01f?hit.normal:-forward,attack);
                Retire();return;
            }
            if(hit.kind==ShrineCollisionResolver.Kind.World ||
               hit.kind==ShrineCollisionResolver.Kind.Overflow)
            {
                // The slash leaves its own outline in the wall: same length and thickness.
                // Wherever the slash lands (walls and floor): one cut where it hits. It never runs along the
                // floor. Behind the "Dismantle Surface Cuts" option (default on).
                if(ShrineDismantleVisibility.WallCuts && hit.kind==ShrineCollisionResolver.Kind.World &&
                   hit.normal.sqrMagnitude>.01f && ShrineTerrainScars.Scarrable(hit.collider))
                    ShrineTerrainScars.Line(hit.point,hit.normal,cutAxis,strong?4.35f:1.75f,strong?.05f:.028f);
                // Visual Intensity: dust, chips and sparks where the slash strikes the world.
                if(hit.kind==ShrineCollisionResolver.Kind.World && hit.normal.sqrMagnitude>.01f)
                    ShrineVfx.SurfaceCut(hit.point,hit.normal,cutAxis,strong?4.35f:1.75f);
                if(hit.kind==ShrineCollisionResolver.Kind.World &&
                   Time.unscaledTime>nextBlockedLog)
                {
                    nextBlockedLog=Time.unscaledTime+1.5f;
                    Debug.Log("[SHRINE Collision] Dismantle blocked by "+
                        (hit.collider?hit.collider.name:"world")+
                        " after "+Vector3.Distance(origin,previous).ToString("F1")+"m");
                }
                Retire();return;
            }
            Vector3 from=previous;
            previous += forward * distance;
            transform.position = previous;
            // High VFX: after-images and shed sparks behind a slash you can see.
            if(flyingArt && (kind==ShrineDismantleFlightKind.VisibleWeak || kind==ShrineDismantleFlightKind.KarateMesh))
                ShrineVfx.Flight(from,previous,cutAxis,flyingArt.Length,strong);
        }

        public static bool TryStrongLocked(CleaveHitInfo info)
        { return TryStrongLocked(info,.60f,true); }
        public static bool TryStrongLocked(CleaveHitInfo info,
            float legacyFraction,bool movement)
        {
            // The historical 20% / 60% selectors still identify the same
            // grip and movement paths. Their old max-HP fractions no longer
            // determine damage, and their input gestures are untouched.
            if(!ShrineRuntime.DismantleOn || !info.Valid ||
               !info.creature || info.creature.isPlayer ||
               !info.collider || !info.part || !info.part.ragdoll ||
               info.part.ragdoll.creature!=info.creature)return false;
            // Visual distinction is restrained; HP and Zandatsu are unchanged.
            info.visualLengthMultiplier=movement?4.5f:3f;   // strong +50%
            info.visualThicknessMultiplier=movement?1.0f:.9f;   // preview cut thinner (was 1.605/1.44)
            if(ShrineDismantleVisibility.ConnectedVisual)CleaveHitBus.Strong(info);
            CleaveV1Cosmetics.PlayCut(info.position);
            ShrineFurnaceMarks.MarkDismantle(info.creature);
            return ShrineTechniqueDamage.HitAlong(info,.6f,movement ? ShrineTechniqueDamage.StrongHP : ShrineTechniqueDamage.GripHP,
                false,true,false,movement ? ShrineAttack.StrongDismantle : ShrineAttack.GripCut);
        }

        private void AttemptImpactResolved(Creature target,RagdollPart part,
            Collider targetCollider,Vector3 point,Vector3 incomingNormal)
        {
            if(!target || !part || !targetCollider ||
                !target.gameObject.activeInHierarchy)return;
            Vector3 surfaceNormal = incomingNormal.normalized;
            Vector3 surfaceAxis = Vector3.ProjectOnPlane(cutAxis, surfaceNormal);
            if(surfaceAxis.sqrMagnitude<.025f)
                surfaceAxis=Vector3.Cross(surfaceNormal,forward);
            if(surfaceAxis.sqrMagnitude<.025f)
                surfaceAxis=Vector3.Cross(surfaceNormal,Vector3.up);
            if(surfaceAxis.sqrMagnitude<.025f)
                surfaceAxis=Vector3.Cross(surfaceNormal,Vector3.right);
            surfaceAxis.Normalize();
            // No second target is damaged by this projectile.
            CleaveHitInfo info = CleaveHitBus.Create(target, part,
                targetCollider, point, surfaceNormal, surfaceAxis, strong);
            if (!info.Valid) return;
            info.visualLengthMultiplier = strong ? 3f : 1.5f;
            info.visualThicknessMultiplier = 1.5f;
            if(kind==ShrineDismantleFlightKind.KarateMesh ||
               kind==ShrineDismantleFlightKind.InvisibleKarateMesh)
            {
                if(!ShrineDismantleVisibility.ConnectedVisual){}
                else if(kind==ShrineDismantleFlightKind.InvisibleKarateMesh)
                    CleaveHitBus.Strong(info);
                else ShrineVfx.OnStrong(info,true);   // visible flight art draws no hit ribbon; the impact effects still play
                ShrineFurnaceMarks.MarkDismantle(info.creature);
                ShrineTechniqueDamage.HitAlong(info,.6f,attackDamage,false,true,false,attack);   // R63: every limb on the line
                CleaveV1Cosmetics.PlayCut(info.position);
                return;
            }
            // One projectile, one actual HP hit. Only the original invisible
            // mode sends an on-target ribbon; visible mode has its flight art.
            if(kind==ShrineDismantleFlightKind.InvisibleWeak && ShrineDismantleVisibility.ConnectedVisual)
                CleaveHitBus.Minor(info);
            // Detached corpses can still request Zandatsu, but do not layer
            // the 'strong' slash cosmetics on already-dead meshes.
            if(!target.isKilled)CleaveV1Cosmetics.PlayMinorCut(point);
            if(ShrineDismantleVisibility.ConnectedVisual)ShrineVfx.WeakHit(info.position,info.outward,info.surfaceLine,!target.isKilled);
            ShrineFurnaceMarks.MarkDismantle(info.creature);
            ShrineTechniqueDamage.Hit(info,attackDamage,true,false,false,attack);
        }

    }
}
