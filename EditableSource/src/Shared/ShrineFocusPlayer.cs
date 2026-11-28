using System;
using System.Collections.Generic;
using System.Reflection;
using ThunderRoad;
using ThunderRoad.Skill.SpellPower;
using UnityEngine;
namespace ShrineNomad
{
    // Experimental local time compensation. World time and enemy bodies are never written.
    // Runs FIRST in every physics step: velocities, drags, speed modifiers and joint drives are
    // re-encoded for the new time scale before Locomotion and the hand links use them. Running
    // last (the old order) let the game's 0.03 -> 0.5 timeScale jump on Hyperfocus exit go
    // through one physics step with the old 1100x multipliers still applied: the exit fling.
    [DefaultExecutionOrder(-10000)]
    internal sealed class ShrineFocusPlayer : MonoBehaviour
    {
        internal Creature Owner {get;private set;}
        private Locomotion loco;
        private SpellPowerSlowTime focus;
        private bool engaged;
        // Update the existing native Hyperfocus handlers. Never register a
        // separate handler: that would keep slow motion alive after release.
        private static readonly FieldInfo handlersField=typeof(SpellPowerSlowTime).GetField(
            "handlers",BindingFlags.Instance|BindingFlags.NonPublic);
        private readonly Dictionary<object,float> originalScales=new Dictionary<object,float>();
        private SpellPowerSlowTime tunedPower;
        private void RestoreHyperfocusScale()
        {
            if(tunedPower!=null && handlersField!=null)
            {
                var handlers=handlersField.GetValue(tunedPower) as Dictionary<object,(float,bool,bool)>;
                if(handlers!=null)foreach(var pair in originalScales)
                {
                    (float,bool,bool) entry;
                    if(handlers.TryGetValue(pair.Key,out entry))
                        tunedPower.AddHandler(pair.Key,pair.Value,entry.Item2,entry.Item3);
                }
            }
            originalScales.Clear();
            RestoreExitScale();
            tunedPower=null;
        }
        // The game's exit from slow motion ramps from SpellPowerSlowTime.scale (0.5) back to 1: that is the
        // ordinary slow motion that kept running after Hyperfocus ended. While a Hyperfocus handler is active
        // the ramp starts at 1 instead, so time simply returns to normal.
        private float originalExitScale=-1f;
        private void RestoreExitScale()
        {
            if(tunedPower!=null && originalExitScale>=0f)
            {try{tunedPower.scale=originalExitScale;}catch(Exception){}}
            originalExitScale=-1f;
        }
        private void SetExitScaleNormal(SpellPowerSlowTime power)
        {
            if(originalExitScale<0f){originalExitScale=power.scale;}
            power.scale=1f;
        }
        private void TuneHyperfocusScale()
        {
            // Braindamaged (burnout): no Hyperfocus buff at all, the game's own scale applies.
            if(!Owner || !ShrineRuntime.IsActive || Owner.isKilled || Owner.mana==null || ShrineRestoration.Burnout)
            {RestoreHyperfocusScale();return;}
            var power=Owner.mana.GetPowerSlowTime();
            if(power!=tunedPower){RestoreHyperfocusScale();tunedPower=power;}
            if(power==null || handlersField==null)return;
            var handlers=handlersField.GetValue(power) as Dictionary<object,(float,bool,bool)>;
            if(handlers==null)return;
            foreach(var key in new List<object>(originalScales.Keys))
                if(!handlers.ContainsKey(key))originalScales.Remove(key);
            bool anyFocus=false;
            foreach(var pair in handlers)if(pair.Value.Item3){anyFocus=true;break;}
            if(anyFocus)SetExitScaleNormal(power);
            else RestoreExitScale();
            foreach(var pair in new List<KeyValuePair<object,(float,bool,bool)>>(handlers))
            {
                if(!pair.Value.Item3)continue;
                if(!originalScales.ContainsKey(pair.Key))originalScales[pair.Key]=pair.Value.Item1;
                power.AddHandler(pair.Key,ShrineIncarnationProgress.HyperfocusWorldTimeScale,
                    pair.Value.Item2,true);
            }
        }
        private float previousScale=1f, previousFall=1f, oldTurn, oldAir;
        // Highest real (player-clock) speeds seen recently; used only to stop an exit fling.
        private float recentHorizontal, recentUp;
        private static float encodedScale=1f, encodedFall=1f;
        private readonly List<Rigidbody> bodies=new List<Rigidbody>();
        private readonly List<JointState> joints=new List<JointState>();
        private readonly Dictionary<Rigidbody,Vector2> drags=new Dictionary<Rigidbody,Vector2>();
        private readonly Dictionary<Component,object> animModes=new Dictionary<Component,object>();
        private static readonly FieldInfo snapTime=typeof(Locomotion).GetField("snapTurnTime",BindingFlags.Instance|BindingFlags.NonPublic);
        private static readonly FieldInfo jumpTime=typeof(Locomotion).GetField("jumpTime",BindingFlags.Instance|BindingFlags.NonPublic);
        private sealed class JointState
        {
            internal ConfigurableJoint joint;
            internal JointDrive x,y,z,ax,ayz,slerp;
            internal JointDrive lx,ly,lz,lax,layz,lslerp;
        }
        internal void Bind(Creature owner)
        {
            if(Owner!=owner){Restore();RestoreHyperfocusScale();}
            Owner=owner;
        }
        // Use the exact native Hyperfocus skill state, even during entry ramp.
        internal static bool IsHyperfocusActive(Creature creature)
        {
            if(!creature || creature.mana==null)return false;
            SpellPowerSlowTime power=creature.mana.GetPowerSlowTime();
            return power!=null && power.hyperFocusSkill!=null &&
                power.hyperFocusSkill.IsActive;
        }
        private void Update(){TuneHyperfocusScale();Refresh();}
        private bool Wanted()
        {
            if(!Owner || Owner.isKilled || !ShrineRuntime.IsActive || ShrineRestoration.Burnout)return false;
            focus=Owner.mana==null?null:Owner.mana.GetPowerSlowTime();
            if(focus==null)return false;
            bool active=focus.hyperFocusSkill!=null && focus.hyperFocusSkill.IsActive;
            bool hyperScale=false;
            try
            {
                var target=focus.GetTargetScale();
                hyperScale=target.Item3 && Time.timeScale<.999f;
            }
            catch(Exception) { }
            // Detect the actual Hyperfocus time handler and leave ordinary slow time alone.
            // Compensation ends the moment Hyperfocus does: the game's exit ramp starts by
            // jumping straight to half speed, and riding it with the slow-motion encoding is
            // what flung the player.
            return (active || hyperScale) && Time.timeScale<.999f;
        }
        private void Refresh()
        {
            bool wanted=Wanted();
            if(!wanted)
            {
                if(engaged)
                    Debug.Log("[SHRINE] Hyperfocus ended: timeScale="+Time.timeScale.ToString("F3")+
                        ", skillActive="+IsHyperfocusActive(Owner)+", fingers="+ShrineIncarnationProgress.Fingers+
                        ", burnout="+ShrineRestoration.Burnout);
                Restore();return;
            }
            var current=Player.local && Player.local.creature==Owner?Player.local.locomotion:Owner.currentLocomotion;
            if(!current)return;
            if(engaged && current!=loco)Restore();
            if(!engaged)
            {
                loco=current;
                // Remove only the vanilla Hyperfocus entries, preserving SHRINE/other mods.
                loco.RemoveSpeedModifier(focus);loco.RemovePhysicModifier(focus);
                Owner.RemoveJointForceMultiplier(focus);
                oldTurn=loco.turnSpeed;oldAir=loco.horizontalAirSpeed;
                bodies.Clear();drags.Clear();joints.Clear();
                AddBody(loco.physicBody==null?null:loco.physicBody.rigidBody);
                foreach(var rb in Owner.GetComponentsInChildren<Rigidbody>(true))AddBody(rb);
                if(Player.local)foreach(var rb in Player.local.GetComponentsInChildren<Rigidbody>(true))AddBody(rb);
                var seen=new HashSet<ConfigurableJoint>();
                foreach(var rb in bodies)
                    foreach(var j in rb.GetComponents<ConfigurableJoint>())
                        if(seen.Add(j))joints.Add(new JointState{joint=j,x=j.xDrive,y=j.yDrive,z=j.zDrive,
                            ax=j.angularXDrive,ayz=j.angularYZDrive,slerp=j.slerpDrive,
                            lx=j.xDrive,ly=j.yDrive,lz=j.zDrive,lax=j.angularXDrive,layz=j.angularYZDrive,lslerp=j.slerpDrive});
                foreach(var c in Owner.GetComponentsInChildren<Component>(true))
                {
                    if(!c || c.GetType().FullName!="UnityEngine.Animator")continue;
                    var property=c.GetType().GetProperty("updateMode");
                    if(property==null)continue;
                    animModes[c]=property.GetValue(c,null);
                    property.SetValue(c,Enum.ToObject(property.PropertyType,2),null); // UnscaledTime
                }
                engaged=true;
                Debug.Log("[SHRINE] HYPERFOCUS DRIVER ENTERED: incarnation active, timeScale="+
                    Time.timeScale.ToString("F3")+", hyperScale="+
                    (focus.hyperFocusSkill!=null && focus.hyperFocusSkill.IsActive));
            }
            loco.RemoveSpeedModifier(focus);loco.RemovePhysicModifier(focus);
            Owner.RemoveJointForceMultiplier(focus);
            if(IsHyperfocusActive(Owner))Owner.AddJointForceMultiplier(this,10000f,10000f);
            else Owner.RemoveJointForceMultiplier(this);
            ShrineFocusTime.Compensating=true;
        }
        private void AddBody(Rigidbody rb)
        {
            if(!rb || bodies.Contains(rb))return;
            // Do not include carried items or NPCs parented beneath the player.
            if(rb.GetComponentInParent<Item>())return;
            var creature=rb.GetComponentInParent<Creature>();
            if(creature && creature!=Owner)return;
            bodies.Add(rb);drags[rb]=new Vector2(rb.drag,rb.angularDrag);
        }
        // Short guard after leaving Hyperfocus: no speed gain the player did not make.
        private float guardUntil=-1f,guardH,guardUp;
        private void FixedUpdate()
        {
            Refresh();
            if(!engaged){ExitGuard();return;}
            if(Time.timeScale<=0f)return;
            float s=Mathf.Clamp(Time.timeScale,.01f,1f);
            float rate=1f/s;
            var root=loco.physicBody.rigidBody;
            // Descent uses half of the player's local clock. Blend as Hyperfocus ramps.
            float targetFall=IsHyperfocusActive(Owner) && root && !loco.isGrounded && root.velocity.y<0f ?
                Mathf.Lerp(1f,.5f,Mathf.InverseLerp(1f,ShrineIncarnationProgress.HyperfocusWorldTimeScale,s)):1f;
            float fall=!IsHyperfocusActive(Owner) || (root && root.velocity.y>0f) ? 1f : Mathf.MoveTowards(previousFall,targetFall,Time.fixedUnscaledDeltaTime*8f);
            // Re-encode velocities only as scale changes; do not repeatedly multiply them.
            foreach(var rb in bodies)
            {
                if(!rb || rb.isKinematic)continue;
                Vector3 v=rb.velocity*(previousScale/s);
                v.y*=fall/previousFall;
                rb.velocity=v;rb.angularVelocity*=previousScale/s;
                Vector2 drag=drags[rb];
                if(rb==root)drag.x=(loco.isGrounded?loco.groundDrag:loco.flyDrag);
                rb.drag=drag.x*rate;rb.angularDrag=drag.y*rate;
                float gravityWeight=rb.useGravity?1f:0f;
                if(rb==root)gravityWeight+=loco.customGravity;
                if(gravityWeight!=0f)rb.AddForce(Physics.gravity*(gravityWeight*(fall*fall*rate*rate-1f)),ForceMode.Acceleration);
                // Vertical drag follows the descent clock; horizontal drag stays full speed.
                if(fall<1f)rb.AddForce(Vector3.up*(rb.velocity.y*drag.x*rate*(1f-fall)),ForceMode.Acceleration);
            }
            // Native locomotion applies velocity increments proportional to scaled timestep.
            // inverse-square restores real acceleration; drag uses inverse scale.
            float force=rate*rate;
            loco.SetSpeedModifier(this,force,force,force,force,force,force);
            loco.turnSpeed=oldTurn*(loco.turnSnapDirection!=0f && loco.turnSmoothDirection==0f?1f:rate);
            if(snapTime!=null)snapTime.SetValue(loco,(float)snapTime.GetValue(loco)-(Time.fixedUnscaledDeltaTime-Time.fixedDeltaTime));
            loco.horizontalAirSpeed=oldAir*force*ShrineIncarnationProgress.HyperfocusAirAcceleration;
            // Grab joints can be created after Hyperfocus began.
            foreach(var rb in bodies)
            {
                if(!rb)continue;
                foreach(var joint in rb.GetComponents<ConfigurableJoint>())
                {
                    if(joints.Exists(state=>state.joint==joint))continue;
                    joints.Add(new JointState{joint=joint,x=joint.xDrive,y=joint.yDrive,z=joint.zDrive,
                        ax=joint.angularXDrive,ayz=joint.angularYZDrive,slerp=joint.slerpDrive,
                        lx=joint.xDrive,ly=joint.yDrive,lz=joint.zDrive,lax=joint.angularXDrive,
                        layz=joint.angularYZDrive,lslerp=joint.slerpDrive});
                }
            }
            foreach(var j in joints)
            {
                if(!j.joint)continue;
                Tune(ref j.x,ref j.lx,j.joint.xDrive,force,rate);j.joint.xDrive=j.lx;
                Tune(ref j.y,ref j.ly,j.joint.yDrive,force,rate);j.joint.yDrive=j.ly;
                Tune(ref j.z,ref j.lz,j.joint.zDrive,force,rate);j.joint.zDrive=j.lz;
                Tune(ref j.ax,ref j.lax,j.joint.angularXDrive,force,rate);j.joint.angularXDrive=j.lax;
                Tune(ref j.ayz,ref j.layz,j.joint.angularYZDrive,force,rate);j.joint.angularYZDrive=j.layz;
                Tune(ref j.slerp,ref j.lslerp,j.joint.slerpDrive,force,rate);j.joint.slerpDrive=j.lslerp;
            }
            if(loco.isJumping && jumpTime!=null)
                jumpTime.SetValue(loco,Mathf.Max(0f,(float)jumpTime.GetValue(loco)-(Time.fixedUnscaledDeltaTime-Time.fixedDeltaTime)));
            if(root && !root.isKinematic)
            {
                Vector3 rv=root.velocity;
                float real=new Vector2(rv.x,rv.z).magnitude*s;
                recentHorizontal=Mathf.Max(recentHorizontal*.985f,real);
                recentUp=Mathf.Max(recentUp*.985f,Mathf.Max(0f,rv.y*s/Mathf.Max(.01f,fall)));
            }
            // Kick animation timers and hand open/close speed run on the player's clock.
            ShrineFocusSpeedScaler.Apply(Owner,s);
            previousScale=s;encodedScale=s;encodedFall=fall;previousFall=fall;
        }
        private void ExitGuard()
        {
            if(guardUntil<0f)return;
            if(Time.unscaledTime>guardUntil || !loco || loco.physicBody==null){guardUntil=-1f;return;}
            Rigidbody root=loco.physicBody.rigidBody;
            if(!root || root.isKinematic || loco.isJumping)return;
            Vector3 v=root.velocity;
            Vector2 h=new Vector2(v.x,v.z);
            if(h.magnitude>guardH*1.05f){h=h.normalized*guardH;v.x=h.x;v.z=h.y;}
            if(v.y>guardUp*1.05f)v.y=guardUp;
            root.velocity=v;
        }
        private static void Tune(ref JointDrive original,ref JointDrive last,JointDrive current,float force,float rate)
        {
            // Native pose/attachment refreshes may replace drives. Capture those fresh values.
            if(!current.Equals(last))original=current;
            last=original;last.positionSpring*=force;last.positionDamper*=rate;
            if(last.maximumForce<float.MaxValue/force)last.maximumForce*=force;
        }
        internal static float EncodeVertical(float velocity)
        {return ShrineFocusTime.Compensating && Time.timeScale>0f ? velocity*encodedFall/encodedScale:velocity;}
        private void Restore()
        {
            if(!engaged)return;
            if(Owner)Owner.RemoveJointForceMultiplier(this);
            foreach(var rb in bodies)
            {
                if(!rb)continue;
                if(!rb.isKinematic)
                {
                    Vector3 v=rb.velocity*previousScale;v.y/=previousFall;
                    rb.velocity=v;rb.angularVelocity*=previousScale;
                }
                Vector2 d=drags[rb];rb.drag=d.x;rb.angularDrag=d.y;
                // The drag captured on entry may be the GROUND value; restoring it while
                // airborne made the fall crawl. Use the live locomotion drag for the root body.
                if(loco && loco.physicBody!=null && rb==loco.physicBody.rigidBody)
                    rb.drag=loco.isGrounded?loco.groundDrag:loco.flyDrag;
            }
            // Fling guard: never leave Hyperfocus faster than the speed reached inside it.
            if(loco && loco.physicBody!=null && loco.physicBody.rigidBody && !loco.physicBody.rigidBody.isKinematic)
            {
                Rigidbody root=loco.physicBody.rigidBody;
                Vector3 v=root.velocity;
                float hCap=Mathf.Max(recentHorizontal*1.1f,3f);
                Vector2 h=new Vector2(v.x,v.z);
                if(h.magnitude>hCap){h=h.normalized*hCap;v.x=h.x;v.z=h.y;}
                float upCap=Mathf.Max(recentUp*1.1f,2f);
                if(v.y>upCap)v.y=upCap;
                root.velocity=v;
                // R7 exit guard (this is what fixed the fling): for 0.4s no speed gain beyond the exit speed.
                guardH=Mathf.Max(new Vector2(v.x,v.z).magnitude,hCap);guardUp=Mathf.Max(v.y,upCap);
                guardUntil=Time.unscaledTime+.4f;
            }
            // Other player bodies (hands, held parts) leave at no more than a brisk swing.
            foreach(var rb in bodies)
                if(rb && !rb.isKinematic && rb.velocity.sqrMagnitude>12f*12f)rb.velocity=rb.velocity.normalized*12f;
            recentHorizontal=recentUp=0f;
            ShrineFocusSpeedScaler.Restore();
            foreach(var j in joints)if(j.joint)
            {j.joint.xDrive=j.x;j.joint.yDrive=j.y;j.joint.zDrive=j.z;j.joint.angularXDrive=j.ax;j.joint.angularYZDrive=j.ayz;j.joint.slerpDrive=j.slerp;}
            joints.Clear();
            // The snapshot above can be stale for the hand links (e.g. taken in the air, restored
            // on the ground): have the game rebuild them from its live state, or the hands lag
            // the controllers and the arms stretch until something is grabbed.
            ShrineHandLinkRepair.Refresh(Owner);
            foreach(var pair in animModes)if(pair.Key)
                pair.Key.GetType().GetProperty("updateMode").SetValue(pair.Key,pair.Value,null);
            animModes.Clear();
            if(loco){loco.RemoveSpeedModifier(this);loco.turnSpeed=oldTurn;loco.horizontalAirSpeed=oldAir;}
            engaged=false;encodedScale=encodedFall=1f;previousScale=previousFall=1f;ShrineFocusTime.Compensating=false;
            if(Owner && !Owner.isKilled && focus!=null && focus.hyperFocusSkill!=null && focus.hyperFocusSkill.IsActive)
                focus.BuffPlayer();
            Debug.Log("[SHRINE] HYPERFOCUS DRIVER RESTORED");
        }
        private void OnDisable(){Restore();RestoreHyperfocusScale();}
        private void OnDestroy(){Restore();RestoreHyperfocusScale();}
    }
}
