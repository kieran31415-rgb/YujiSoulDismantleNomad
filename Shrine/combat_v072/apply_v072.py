"""SHRINE v0.7.2. Runs after v0.7.1 finger and Incarnation patches.
Strong: deliberate back-of-hand two-finger preview aim followed by full stroke.
Light: fresh palm-forward trigger press locks one NPC for shallow 8Hz barrage.
Held Light Cleave: ten real sword-type slashes per second (formerly six).
"""
from pathlib import Path
import sys
root=Path("Shrine/src/src")
assert (root/"Dismantle/Combat/ShrineDismantleSpell.cs").exists()
def replace_once(path, old, new):
    p=root/path
    s=p.read_text()
    assert s.count(old)==1,(path,old,s.count(old))
    p.write_text(s.replace(old,new))

spell=r'''using System;
using ThunderRoad;
using UnityEngine;
using CleaveNomad;

namespace ShrineNomad
{
    /// <summary>Deliberate per-press mode latch. Quest controller finger poses
    /// are simulated visually; back of hand faces a target for Strong aim,
    /// palm faces a target for Light barrage. Never change modes mid-press.</summary>
    public sealed class ShrineDismantleSpell : SpellCastCharge
    {
        private enum CastMode { Idle, Aiming, Barrage, Spent, Blocked }
        private CastMode mode;
        private ShrineDismantleSelectionDriver driver;
        private ShrineDismantleHandPose pose;
        private ShrineDismantleAimPreview preview;
        private RagdollHand trackedHand;
        private Creature target;
        private Collider[] barrageColliders;
        private ShrineMotion motion = new ShrineMotion();
        private bool triggerDown;
        private float lastTickTime, nextLightAt, nextStrongAt;
        private Vector3 fastStartTip;
        private CleaveHitInfo frozenCut;
        private int fastFrames;
        private int lastFrame=-1;
        // Higher than v5 0.8m/s to prevent accidental swipes during fine aim.
        private const float StrongSwingSpeed = 1.35f;
        private const float StrongSwingTravel = 0.14f;
        private const int StrongSwingFrames = 4;
        private const float LightInterval = 0.125f;
        private const float TriggerGate = 0.55f;

        public override void Load(SpellCaster caster)
        {
            base.Load(caster);
            ResetCasting();
            if (driver) UnityEngine.Object.Destroy(driver);
            if (pose) { pose.Release(); UnityEngine.Object.Destroy(pose); }
            if (preview) UnityEngine.Object.Destroy(preview.gameObject);
            if (!caster) return;
            driver=caster.gameObject.AddComponent<ShrineDismantleSelectionDriver>();
            driver.Bind(this,caster);
            pose=caster.gameObject.AddComponent<ShrineDismantleHandPose>();
            GameObject go=new GameObject("SHRINE Dismantle Aim Line");
            preview=go.AddComponent<ShrineDismantleAimPreview>();
        }
        public override void Fire(bool active) { }
        public override void FireAxis(float axis) { }
        public override void UpdateCaster() { SelectedTick(); }

        private void ResetCasting()
        {
            mode=CastMode.Idle;
            target=null;
            barrageColliders=null;
            triggerDown=false;
            fastFrames=0;
            frozenCut=default(CleaveHitInfo);
            lastTickTime=0f;
            motion.Reset();
            if (pose) pose.Release();
            if (preview) preview.Hide();
        }

        internal void SelectedTick()
        {
            if (spellCaster == null ||
                !object.ReferenceEquals(spellCaster.spellInstance,this) ||
                !ShrineRuntime.CanWeak)
            {
                ResetCasting(); return;
            }
            if (lastFrame==Time.frameCount) return;
            lastFrame=Time.frameCount;
            RagdollHand hand=spellCaster.ragdollHand;
            if (!hand || !hand.playerHand ||
                hand.playerHand.controlHand==null || hand.grabbedHandle)
            {
                ResetCasting(); return;
            }
            if (trackedHand!=hand) { ResetCasting();trackedHand=hand; }
            float now=Time.unscaledTime;
            bool pressed=hand.playerHand.controlHand.useAxis >= TriggerGate;
            if (!pressed)
            {
                ResetCasting();
                return;
            }
            // A new trigger edge is the ONLY moment light/strong is chosen.
            if (!triggerDown)
            {
                triggerDown=true;
                mode=CastMode.Blocked;
                Vector3 palm=hand.playerHand.transform.position;
                Vector3 palmFace=hand.PalmDir;
                if (palmFace.sqrMagnitude<0.5f) return;
                palmFace.Normalize();
                RaycastHit found;
                Creature npc;
                // Back of hand toward target => two-finger precision mode.
                if (TryAcquire(palm,-palmFace,out npc,out found))
                {
                    target=npc; mode=CastMode.Aiming;
                    if (preview) preview.Begin(target,found,hand);
                }
                // Palm toward target => independent light barrage mode.
                else if (TryAcquire(palm,palmFace,out npc,out found))
                {
                    target=npc; mode=CastMode.Barrage;
                    barrageColliders=target.GetComponentsInChildren<Collider>();
                    nextLightAt=now+0.20f; // genuinely held, not accidental click
                }
                motion.Reset();lastTickTime=0f;
            }
            if (mode==CastMode.Idle || mode==CastMode.Spent ||
                mode==CastMode.Blocked) return;
            if (!target || target.isKilled || target.isPlayer ||
                !target.gameObject.activeInHierarchy)
            {
                mode=CastMode.Spent;
                if (preview) preview.Hide();
                if (pose) pose.Release();
                return;
            }
            if (pose) pose.Request(hand,true,mode==CastMode.Barrage);
            if (mode==CastMode.Barrage)
            {
                // No auto-target switching, no swing or direction-based cuts.
                Vector3 look=(target.transform.position + Vector3.up*0.95f -
                              hand.playerHand.transform.position).normalized;
                if (Vector3.Dot(hand.PalmDir.normalized,look) >= 0.35f &&
                    now >= nextLightAt)
                {
                    // Claim each slot whether native hit succeeds or fails.
                    nextLightAt=now+LightInterval;
                    ShrineDismantleBarrage.TryLightSlash(target,barrageColliders);
                }
                return;
            }

            if (!ShrineRuntime.CanStrongDismantle) return;
            Vector3 point=hand.PointDir;
            if (point.sqrMagnitude<0.4f) return;
            Vector3 tip=hand.playerHand.transform.position+point.normalized*0.13f;
            float dt=lastTickTime<=0f ? 0f : now-lastTickTime;
            lastTickTime=now;
            motion.Step(tip,dt);
            // Preview updates while aiming slowly, then freezes on a *real*
            // sustained swing. That keeps the announced cut plane stable.
            bool swingSpeed=motion.Velocity.magnitude >= StrongSwingSpeed;
            if (swingSpeed)
            {
                if (fastFrames==0)
                {
                    fastStartTip=tip;
                    frozenCut=default(CleaveHitInfo);
                    if (preview) preview.TryGetImpact(out frozenCut);
                }
                fastFrames++;
            }
            else
            {
                fastFrames=0;
                frozenCut=default(CleaveHitInfo);
            }
            if (fastFrames==0 && preview) preview.Tick(hand,dt);
            if (fastFrames >= StrongSwingFrames &&
                Vector3.Distance(tip,fastStartTip)>=StrongSwingTravel &&
                now>=nextStrongAt && frozenCut.Valid &&
                frozenCut.creature==target)
            {
                // This attack uses the frozen preview's NPC/part/position/plane,
                // NEVER a new camera ray that could strike something else.
                nextStrongAt=now+0.80f;
                ShrineDismantleProjectile.TryStrongLocked(frozenCut);
                mode=CastMode.Spent; // release before another precision attack
                if (preview) preview.Hide();
                if (pose) pose.Release();
            }
        }

        private static readonly RaycastHit[] AcquireHits=new RaycastHit[96];
        private static bool TryAcquire(Vector3 palm,Vector3 facing,
            out Creature creature,out RaycastHit closestHit)
        {
            creature=null;closestHit=default(RaycastHit);
            if (facing.sqrMagnitude<0.5f) return false;
            facing.Normalize();
            // Small forgiving cone, but no lock-on to off-axis NPCs.
            int n=Physics.SphereCastNonAlloc(palm+facing*0.06f,0.16f,
                facing,AcquireHits,13f,~0,QueryTriggerInteraction.Ignore);
            float closest=float.MaxValue;
            for(int i=0;i<n;i++)
            {
                Collider c=AcquireHits[i].collider;
                if (!c) continue;
                RagdollPart part=c.GetComponentInParent<RagdollPart>();
                if (!part || !part.ragdoll || !part.ragdoll.creature ||
                    !c.GetComponentInParent<ColliderGroup>()) continue;
                Creature npc=part.ragdoll.creature;
                if (npc.isPlayer || npc.isKilled || !npc.gameObject.activeInHierarchy)
                    continue;
                if (AcquireHits[i].distance >= closest) continue;
                closest=AcquireHits[i].distance;
                creature=npc;closestHit=AcquireHits[i];
            }
            return creature!=null;
        }
        public override void Unload()
        {
            ResetCasting();
            if (pose) { UnityEngine.Object.Destroy(pose);pose=null; }
            if (preview) { UnityEngine.Object.Destroy(preview.gameObject);preview=null; }
            if (driver) { UnityEngine.Object.Destroy(driver);driver=null; }
            trackedHand=null;
            base.Unload();
        }
    }

    /// <summary>Surface-projected visualization on actual NPC ragdoll
    /// colliders. Collision surfaces approximate rather than equal skin mesh;
    /// gameplay uses exactly the central selected contact point/axis.</summary>
    internal sealed class ShrineDismantleAimPreview : MonoBehaviour
    {
        private Creature target;
        private Collider anchor;
        private Vector3 localAnchor;
        private Vector3 anchorFace;
        private float neutralYaw,neutralPitch,neutralRoll;
        private float smoothX,smoothY,smoothRoll;
        private float previewNextAt;
        private CleaveHitInfo impact;
        private readonly LineRenderer[] lines=new LineRenderer[8];
        private static readonly RaycastHit[] SurfaceHits=new RaycastHit[96];
        private Material lineMaterial;
        private bool active;
        private const int Samples=25;
        private readonly Vector3[] points=new Vector3[Samples];
        private readonly bool[] valid=new bool[Samples];

        private void Awake()
        {
            Shader shader=Shader.Find("Sprites/Default");
            if (!shader) shader=Shader.Find("Unlit/Transparent");
            if (!shader) { Debug.LogWarning("[SHRINE] No preview shader");return; }
            lineMaterial=new Material(shader);
            lineMaterial.color=new Color(0.015f,0.015f,0.015f,0.52f);
            for(int i=0;i<lines.Length;i++)
            {
                GameObject child=new GameObject("Wound preview segment "+i);
                child.transform.SetParent(transform,false);
                LineRenderer line=child.AddComponent<LineRenderer>();
                line.sharedMaterial=lineMaterial;
                line.useWorldSpace=true;
                line.startWidth=0.0035f;
                line.endWidth=0.0035f;
                line.numCornerVertices=2;
                line.numCapVertices=1;
                line.positionCount=0;
                lines[i]=line;
            }
        }
        public void Hide()
        {
            active=false;
            impact=default(CleaveHitInfo);
            for(int i=0;i<lines.Length;i++) if(lines[i]) lines[i].positionCount=0;
        }
        public void Begin(Creature creature,RaycastHit entry,RagdollHand hand)
        {
            Hide();
            if (!creature || !entry.collider || !hand) return;
            target=creature;
            anchor=entry.collider;
            localAnchor=anchor.transform.InverseTransformPoint(anchor.bounds.center);
            smoothX=smoothY=smoothRoll=0f;
            Vector3 centre=anchor.transform.TransformPoint(localAnchor);
            Vector3 toward=(centre-hand.playerHand.transform.position).normalized;
            Vector3 right=Vector3.Cross(Vector3.up,toward).normalized;
            if (right.sqrMagnitude<0.05f) right=Vector3.right;
            Vector3 up=Vector3.Cross(toward,right).normalized;
            Vector3 back=(-hand.PalmDir).normalized;
            neutralYaw=Mathf.Atan2(Vector3.Dot(back,right),
                Vector3.Dot(back,toward))*Mathf.Rad2Deg;
            neutralPitch=Mathf.Atan2(Vector3.Dot(back,up),
                Vector3.Dot(back,toward))*Mathf.Rad2Deg;
            Vector3 finger=Vector3.ProjectOnPlane(hand.PointDir,toward);
            anchorFace=finger.sqrMagnitude>0.01f ? finger.normalized : up;
            neutralRoll=Vector3.SignedAngle(up,anchorFace,toward);
            active=true;
            previewNextAt=-100f;
            Tick(hand,0.017f);
        }
        public void Tick(RagdollHand hand,float dt)
        {
            if (!active || !target || !anchor || !hand ||
                target.isKilled || !target.gameObject.activeInHierarchy)
            {
                Hide();return;
            }
            Vector3 centre=anchor.transform.TransformPoint(localAnchor);
            Vector3 toward=(centre-hand.playerHand.transform.position).normalized;
            if (toward.sqrMagnitude<0.5f) {Hide();return;}
            Vector3 right=Vector3.Cross(Vector3.up,toward).normalized;
            if (right.sqrMagnitude<0.05f) right=Vector3.right;
            Vector3 up=Vector3.Cross(toward,right).normalized;
            Vector3 back=(-hand.PalmDir).normalized;
            // Turning your hand toward yourself cancels the preview; it does
            // not silently switch to light barrage or generate a weak slash.
            if (Vector3.Dot(back,toward)<0.28f)
            {
                for(int i=0;i<lines.Length;i++) if(lines[i])lines[i].positionCount=0;
                impact=default(CleaveHitInfo);
                return;
            }
            float yaw=Mathf.Atan2(Vector3.Dot(back,right),
                Vector3.Dot(back,toward))*Mathf.Rad2Deg;
            float pitch=Mathf.Atan2(Vector3.Dot(back,up),
                Vector3.Dot(back,toward))*Mathf.Rad2Deg;
            Vector3 finger=Vector3.ProjectOnPlane(hand.PointDir,toward);
            float roll=finger.sqrMagnitude>0.01f
                ? Vector3.SignedAngle(up,finger.normalized,toward) : neutralRoll;
            float aimX=Mathf.Clamp(Mathf.DeltaAngle(neutralYaw,yaw)*0.018f,-0.48f,0.48f);
            float aimY=Mathf.Clamp(Mathf.DeltaAngle(neutralPitch,pitch)*0.023f,-0.82f,0.82f);
            float aimRoll=Mathf.DeltaAngle(neutralRoll,roll);
            float lerp=Mathf.Clamp01(Mathf.Max(dt,0.005f)*13f);
            smoothX=Mathf.Lerp(smoothX,aimX,lerp);
            smoothY=Mathf.Lerp(smoothY,aimY,lerp);
            smoothRoll=Mathf.LerpAngle(smoothRoll,aimRoll,lerp);
            if (Time.unscaledTime<previewNextAt) return;
            previewNextAt=Time.unscaledTime+0.035f;
            Vector3 mid=centre+right*smoothX+up*smoothY;
            Vector3 tangent=(right*Mathf.Cos(smoothRoll*Mathf.Deg2Rad)+
                             up*Mathf.Sin(smoothRoll*Mathf.Deg2Rad)).normalized;
            Vector3 view=(centre-CameraPosition(hand)).normalized;
            if (view.sqrMagnitude<0.5f) view=toward;
            float step=0.054f;
            int half=Samples/2;
            impact=default(CleaveHitInfo);
            int bestSample=int.MaxValue;
            for(int i=0;i<Samples;i++)
            {
                RaycastHit hit;
                Vector3 ideal=mid+tangent*((i-half)*step);
                valid[i]=FindSurface(ideal,view,out hit);
                if (!valid[i]) continue;
                points[i]=hit.point+hit.normal*0.015f;
                int err=Math.Abs(i-half);
                if (err>=bestSample) continue;
                RagdollPart part=hit.collider.GetComponentInParent<RagdollPart>();
                if (!part) continue;
                CleaveHitInfo candidate=CleaveHitBus.Create(target,part,
                    hit.collider,hit.point,hit.normal,tangent,true);
                if (!candidate.Valid) continue;
                impact=candidate;
                bestSample=err;
            }
            int segment=0;
            for(int i=0;i<Samples && segment<lines.Length;)
            {
                if (!valid[i]){i++;continue;}
                int start=i;
                while(i<Samples && valid[i] &&
                    (i==start || Vector3.Distance(points[i-1],points[i])<0.13f))
                    i++;
                int count=i-start;
                if(count<2) {if(i==start)i++;continue;}
                LineRenderer line=lines[segment++];
                line.positionCount=count;
                for(int k=0;k<count;k++) line.SetPosition(k,points[start+k]);
            }
            for(int i=segment;i<lines.Length;i++)
                if(lines[i])lines[i].positionCount=0;
        }
        private static Vector3 CameraPosition(RagdollHand hand)
        {
            Camera cam=Camera.main;
            return cam ? cam.transform.position : hand.playerHand.transform.position;
        }
        private bool FindSurface(Vector3 ideal,Vector3 look,out RaycastHit closest)
        {
            closest=default(RaycastHit);
            Ray ray=new Ray(ideal-look*1.15f,look);
            int count=Physics.RaycastNonAlloc(ray,SurfaceHits,2.3f,~0,
                QueryTriggerInteraction.Ignore);
            float min=float.MaxValue;
            for(int i=0;i<count;i++)
            {
                Collider c=SurfaceHits[i].collider;
                if (!c || !c.GetComponentInParent<ColliderGroup>())continue;
                RagdollPart part=c.GetComponentInParent<RagdollPart>();
                if (!part || !part.ragdoll || part.ragdoll.creature!=target)continue;
                if (SurfaceHits[i].distance>=min)continue;
                min=SurfaceHits[i].distance;
                closest=SurfaceHits[i];
            }
            return min<float.MaxValue;
        }
        public bool TryGetImpact(out CleaveHitInfo hit)
        {
            hit=impact;
            return active && hit.Valid && hit.creature==target;
        }
        private void OnDestroy()
        {
            if (lineMaterial) UnityEngine.Object.Destroy(lineMaterial);
        }
    }

    /// <summary>Eight real native sword hits per second on ONE locked NPC.
    /// Native blade wounds, not Zandatsu mesh cutting, so no limb severing.</summary>
    internal static class ShrineDismantleBarrage
    {
        public static bool TryLightSlash(Creature creature,Collider[] colliders)
        {
            if (!creature || creature.isKilled || colliders==null ||
                !creature.gameObject.activeInHierarchy)return false;
            for(int attempt=0;attempt<16;attempt++)
            {
                Collider c=colliders[UnityEngine.Random.Range(0,colliders.Length)];
                if(!c || !c.enabled || c.isTrigger ||
                    !c.GetComponentInParent<ColliderGroup>())continue;
                RagdollPart part=c.GetComponentInParent<RagdollPart>();
                if(!part || !part.ragdoll || part.ragdoll.creature!=creature)continue;
                Bounds bounds=c.bounds;
                Vector3 outward=UnityEngine.Random.onUnitSphere;
                Vector3 start=bounds.center+outward*(bounds.extents.magnitude+0.40f);
                RaycastHit surface;
                if(!c.Raycast(new Ray(start,-outward),out surface,
                    bounds.extents.magnitude*2f+0.85f))continue;
                Vector3 axis=Vector3.Cross(surface.normal,
                    UnityEngine.Random.onUnitSphere);
                if (axis.sqrMagnitude<0.05f)continue;
                axis.Normalize();
                CleaveHitInfo hit=CleaveHitBus.Create(creature,part,c,
                    surface.point,surface.normal,axis,false,true);
                if (!hit.Valid)continue;
                hit.visualLengthMultiplier=1.5f;
                bool landed=false;
                try
                {
                    // shortWound skips Cleave's elongated reveal effect.
                    // This is native slash damage without Zandatsu dismemberment.
                    landed=CleaveNativeSwordSlash.TrySlash(ref hit,0.75f,
                        1f,0.45f,true);
                    if(landed)
                    {
                        CleaveHitBus.Minor(hit);
                        CleaveV1Cosmetics.PlayMinorCut(hit.position);
                    }
                }
                catch(Exception e)
                {
                    Debug.LogWarning("[SHRINE] Light Dismantle hit: "+e.Message);
                }
                return landed;
            }
            return false;
        }
    }
}
'''
(root/"Dismantle/Combat/ShrineDismantleSpell.cs").write_text(spell)

# One validated frozen preview hit; bypass a second BoxCast that could cut
# another NPC or shift its position/angle away from the preview.
p=root/"Dismantle/Combat/ShrineDismantleProjectile.cs"
s=p.read_text()
needle="        private void AttemptImpact(RaycastHit hit)\n"
assert s.count(needle)==1
s=s.replace(needle,r'''        public static bool TryStrongLocked(CleaveHitInfo info)
        {
            if (!ShrineRuntime.CanStrongDismantle || !info.Valid ||
                !info.creature || info.creature.isKilled ||
                info.creature.isPlayer || !info.collider ||
                !info.collider.GetComponentInParent<ColliderGroup>() ||
                !info.part || !info.part.ragdoll ||
                info.part.ragdoll.creature!=info.creature) return false;
            info.visualLengthMultiplier=1.5f;
            try
            {
                CleaveHitBus.Strong(info);
                CleaveV1Cosmetics.PlayCut(info.position);
            }
            catch(Exception e)
            {
                Debug.LogWarning("[SHRINE] Locked cut visual: "+e.Message);
            }
            try
            {
                return ZandatsuScript.TryCleave(info.creature,info.part,
                    info.position,info.surfaceLine,info.outward);
            }
            catch(Exception e)
            {
                Debug.LogWarning("[SHRINE] Locked cut failed: "+e.Message);
                return false;
            }
        }

'''+needle)
p.write_text(s)

# Optional short reveal for light barrage: default behaviour of Cleave and
# old Dismantle is preserved byte-for-byte when the new arg is omitted.
native="Cleave/Combat/CleaveNativeSwordSlash.cs"
replace_once(native,
'''float woundLengthMultiplier, float bleedingSeconds)
        {
            if (current == null || !hit.Valid) return false;
            return current.Apply(ref hit, damage, woundLengthMultiplier,
                bleedingSeconds);''',
'''float woundLengthMultiplier, float bleedingSeconds,
            bool shortWound = false)
        {
            if (current == null || !hit.Valid) return false;
            return current.Apply(ref hit, damage, woundLengthMultiplier,
                bleedingSeconds, shortWound);''')
replace_once(native,
'''float woundLengthMultiplier, float bleedingSeconds)
        {
            if (!hit.Valid || hit.creature.isKilled) return false;''',
'''float woundLengthMultiplier, float bleedingSeconds, bool shortWound)
        {
            if (!hit.Valid || hit.creature.isKilled) return false;''')
replace_once(native,
'''if (longer != null)
                {
                    EffectInstance elongated''',
'''if (longer != null && !shortWound)
                {
                    EffectInstance elongated''')
replace_once(native,
'''if (!revealed && !initializationWarned)''',
'''if (!revealed && !shortWound && !initializationWarned)''')

# Repeated weak Cleave now has greater frequency than the light barrage.
replace_once("Cleave/Combat/CleaveSpell.cs",
             "public float minorInterval = 1f / 6f;",
             "public float minorInterval = 1f / 10f;")
replace_once("Cleave/Combat/CleaveMinor.cs",
             "public float slashIntervalSeconds = 1f / 6f;",
             "public float slashIntervalSeconds = 1f / 10f;")
replace_once("Cleave/Combat/CleaveMinor.cs",
             "Mathf.Clamp(slashIntervalSeconds, 1f / 6f, 0.75f)",
             "Mathf.Clamp(slashIntervalSeconds, 1f / 10f, 0.75f)")
replace_once("Cleave/Combat/CleaveMinor.cs",
             "up to six native slashes per second",
             "up to ten native slashes per second")
replace_once("Cleave/Combat/CleaveMinor.cs",
             "bypasses the six-per-second rate limit.",
             "bypasses the ten-per-second rate limit.")
assert "TryStrongLocked" in (root/"Dismantle/Combat/ShrineDismantleProjectile.cs").read_text()
assert "LightInterval = 0.125f" in spell
assert "1f / 10f" in (root/"Cleave/Combat/CleaveSpell.cs").read_text()
print("SHRINE 0.7.2: dual Dismantle modes, body projection, locked mesh cut, 8Hz native barrage, 10Hz Light Cleave")
