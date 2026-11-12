#!/usr/bin/env python3
"""Guarded v0.8.87 Hyperfocus/finger scaling changes, applied after v0.8.86."""
from pathlib import Path
p=Path("SHRINE_v0885_USER_SOURCE/src")
def change(name,old,new):
    path=p/name
    raw=path.read_text()
    n=raw.count(old)
    if n!=1:raise RuntimeError("Unexpected source anchor: "+name+" count="+str(n)+" "+old[:70])
    path.write_text(raw.replace(old,new))
prog="Shared/ShrineIncarnationProgress.cs"
change(prog,
    'internal static float AirHopHeightScale { get { return 2f; } } // vs actual v0.8.85 hop height',
    '''internal static float AirHopHeightScale { get { return Mathf.Lerp(2f,5f,T); } } // 1F 2x -> 20F 5x of original v0.8.85 height
        internal static float HyperfocusAirHopBonus { get { return 2f; } } // Hyperfocus doubles base Incarnation air-hop height
        internal static float HyperfocusAirAcceleration { get { return 1.5f; } } // relative to Incarnation
        internal static float HyperfocusThrowImpulse { get { return 2f; } } // relative to Incarnation
        internal static float HyperfocusPunchDamage { get { return 3f; } } // only native closed-fist extra HP damage
        internal static float HyperfocusWorldTimeScale { get { return Mathf.Lerp(.15f,.03f,T); } } // linear 1F->20F
        internal static float HyperfocusPunchExponent { get { return .65f; } }
        internal static float HyperfocusPunchFactor
        {
            get { return Mathf.Pow(1f/Mathf.Max(.01f,Time.timeScale),HyperfocusPunchExponent); }
        }''')
air="Shared/ShrineIncarnationAirJumps.cs"
change(air,
    'oldPeak*ShrineIncarnationProgress.AirHopHeightScale,',
    '''oldPeak*ShrineIncarnationProgress.AirHopHeightScale*
                (ShrineFocusPlayer.IsHyperfocusActive(owner) ?
                 ShrineIncarnationProgress.HyperfocusAirHopBonus : 1f),''')
change(air,
    '"F, upward speed "+',
    '"F, height factor "+(ShrineIncarnationProgress.AirHopHeightScale*(ShrineFocusPlayer.IsHyperfocusActive(owner)?ShrineIncarnationProgress.HyperfocusAirHopBonus:1f)).ToString("F2")+", upward speed "+')
physical="Shared/ShrinePhysicalContact.cs"
change(physical,
    'float maxVelocity,float knockbackMultiplier=1f)',
    'float maxVelocity,float knockbackMultiplier=1f,float damageMultiplier=1f)')
change(physical,
    'float extraDamage=Mathf.Min(1200f,baseline*bonus);',
    'float extraDamage=Mathf.Min(1200f,baseline*bonus)*Mathf.Max(1f,damageMultiplier);')
change(physical,
    'Mathf.Clamp(knockbackMultiplier,1f,5f);',
    'Mathf.Max(1f,knockbackMultiplier); // Hyperfocus adds sublinear time-compensation, no artificial speed cap')
punch="Shared/ShrineFallenPunchImpulse.cs"
change(punch,
    '''if(ShrinePhysicalContact.Apply(player,hit,scale,speed,15f,
                ShrineIncarnationProgress.PunchKnockback))''',
    '''bool hyper=ShrineFocusPlayer.IsHyperfocusActive(player);
            float knockback=ShrineIncarnationProgress.PunchKnockback*
                (hyper?ShrineIncarnationProgress.HyperfocusPunchFactor:1f);
            float damage=hyper?ShrineIncarnationProgress.HyperfocusPunchDamage:1f;
            if(ShrinePhysicalContact.Apply(player,hit,scale,speed,15f,
                knockback,damage))''')
focus="Shared/ShrineFocusPlayer.cs"
change(focus,
    'private bool engaged;',
    '''private bool engaged;
        private object tunedSkill;
        private MemberInfo tunedTimeMember;
        private float unmodifiedTimeScale;
        private bool warnedTimeScale;
        private const BindingFlags TimeMembers=BindingFlags.Instance|BindingFlags.Public|BindingFlags.NonPublic;
        private static MemberInfo FindTimeMember(Type type)
        {
            // Quest versions expose HyperFocusSkill.TimeScale differently.
            PropertyInfo property=type.GetProperty("TimeScale",TimeMembers);
            if(property!=null && property.PropertyType==typeof(float) &&
               property.CanRead && property.CanWrite)return property;
            string[] names={"timeScale","_timeScale","<TimeScale>k__BackingField",
                            "slowTimeScale","hyperFocusTimeScale"};
            for(Type current=type;current!=null;current=current.BaseType)
                foreach(string name in names)
                {
                    FieldInfo field=current.GetField(name,TimeMembers);
                    if(field!=null && field.FieldType==typeof(float) && !field.IsInitOnly)
                        return field;
                }
            return null;
        }
        private static float ReadTime(object skill,MemberInfo member)
        {
            PropertyInfo p=member as PropertyInfo;
            return p!=null?(float)p.GetValue(skill,null):(float)((FieldInfo)member).GetValue(skill);
        }
        private static void WriteTime(object skill,MemberInfo member,float value)
        {
            PropertyInfo p=member as PropertyInfo;
            if(p!=null)p.SetValue(skill,value,null);
            else ((FieldInfo)member).SetValue(skill,value);
        }
        private void RestoreHyperfocusScale()
        {
            if(tunedSkill!=null && tunedTimeMember!=null)
                try{WriteTime(tunedSkill,tunedTimeMember,unmodifiedTimeScale);}
                catch(Exception e){Debug.LogWarning("[SHRINE] Hyperfocus time restore: "+e.Message);}
            tunedSkill=null;tunedTimeMember=null;
        }
        private void TuneHyperfocusScale()
        {
            if(!Owner || Owner.isKilled || !ShrineRuntime.IsActive ||
               Owner.mana==null)
            {RestoreHyperfocusScale();return;}
            SpellPowerSlowTime slow=Owner.mana.GetPowerSlowTime();
            object skill=slow==null?null:slow.hyperFocusSkill;
            if(skill==null){RestoreHyperfocusScale();return;}
            if(!ReferenceEquals(skill,tunedSkill))
            {
                RestoreHyperfocusScale();
                tunedSkill=skill;
                tunedTimeMember=FindTimeMember(skill.GetType());
                if(tunedTimeMember==null)
                {
                    if(!warnedTimeScale)
                    {
                        warnedTimeScale=true;
                        Debug.LogWarning("[SHRINE] Hyperfocus TimeScale is not writable on this SDK; retaining native slow motion.");
                    }
                    return;
                }
                try{unmodifiedTimeScale=ReadTime(skill,tunedTimeMember);}
                catch(Exception e)
                {
                    Debug.LogWarning("[SHRINE] Hyperfocus time read: "+e.Message);
                    tunedTimeMember=null;return;
                }
            }
            if(tunedTimeMember!=null)
            {
                try{WriteTime(skill,tunedTimeMember,
                    ShrineIncarnationProgress.HyperfocusWorldTimeScale);}
                catch(Exception e)
                {
                    if(!warnedTimeScale)
                    {warnedTimeScale=true;Debug.LogWarning("[SHRINE] Hyperfocus time write: "+e.Message);}
                }
            }
        }''')
change(focus,
    '''if(Owner!=owner)Restore();
            Owner=owner;''',
    '''if(Owner!=owner){Restore();RestoreHyperfocusScale();}
            Owner=owner;''')
change(focus,
    'private void Update(){Refresh();}',
    'private void Update(){TuneHyperfocusScale();Refresh();}')
change(focus,
    'loco.horizontalAirSpeed=oldAir*force;',
    'loco.horizontalAirSpeed=oldAir*force*ShrineIncarnationProgress.HyperfocusAirAcceleration;')
change(focus,
    '''private void OnDisable(){Restore();}
        private void OnDestroy(){Restore();}''',
    '''private void OnDisable(){Restore();RestoreHyperfocusScale();}
        private void OnDestroy(){Restore();RestoreHyperfocusScale();}''')
stats="Shared/ShrineFallenStats.cs"
change(stats,
    'private ShrineFocusPlayer focusPhysics;',
    'private ShrineFocusPlayer focusPhysics;\n        private ShrineFocusThrow focusThrow;')
change(stats,
    '''focusPhysics.Bind(creature);
            }
            // Only verified closed-fist collisions''',
    '''focusPhysics.Bind(creature);
            }
            if(!focusThrow)
            {
                focusThrow=creature.gameObject.AddComponent<ShrineFocusThrow>();
                focusThrow.Bind(creature);
            }
            // Only verified closed-fist collisions''')
change(stats,
    '''if(focusPhysics)UnityEngine.Object.Destroy(focusPhysics);
            focusPhysics=null;''',
    '''if(focusPhysics)UnityEngine.Object.Destroy(focusPhysics);
            focusPhysics=null;
            if(focusThrow)UnityEngine.Object.Destroy(focusThrow);
            focusThrow=null;''')
(p/"Shared/ShrineFocusThrow.cs").write_text(r'''using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>Extra release momentum in Hyperfocus only. Does not alter NPC time.</summary>
    internal sealed class ShrineFocusThrow : MonoBehaviour
    {
        private Creature owner;
        private Handle heldLeft,heldRight;
        private Rigidbody bodyLeft,bodyRight;
        internal void Bind(Creature creature){owner=creature;heldLeft=heldRight=null;bodyLeft=bodyRight=null;}
        private void Update()
        {
            if(!owner || !ShrineRuntime.IsActive || owner.isKilled)
            {heldLeft=heldRight=null;bodyLeft=bodyRight=null;return;}
            Track(owner.handLeft,ref heldLeft,ref bodyLeft);
            Track(owner.handRight,ref heldRight,ref bodyRight);
        }
        private static void Track(RagdollHand hand,ref Handle held,ref Rigidbody body)
        {
            Handle now=hand?hand.grabbedHandle:null;
            if(now)
            {
                if(now!=held)
                {
                    held=now;
                    body=now.GetComponentInParent<Rigidbody>();
                    if(!body)
                    {
                        RagdollPart part=now.GetComponentInParent<RagdollPart>();
                        if(part && part.physicBody!=null)
                            body=part.physicBody.rigidBody;
                    }
                }
                return;
            }
            if(held && body && !body.isKinematic &&
               ShrineFocusPlayer.IsHyperfocusActive(Player.local?Player.local.creature:null) &&
               hand && hand.playerHand!=null && hand.playerHand.controlHand!=null)
            {
                Vector3 release=hand.playerHand.controlHand.GetHandVelocity();
                if(release.sqrMagnitude>2.25f)
                    body.AddForce(release*(ShrineIncarnationProgress.HyperfocusThrowImpulse-1f),
                        ForceMode.VelocityChange);
            }
            held=null;body=null;
        }
        private void OnDisable(){heldLeft=heldRight=null;bodyLeft=bodyRight=null;}
    }
}
''')
print("Hyperfocus/finger scaling changes installed; now",len(list(p.rglob("*.cs"))),"C# files.")
