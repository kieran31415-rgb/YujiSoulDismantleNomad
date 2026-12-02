using System;
using System.Collections.Generic;
using ThunderRoad;
using ThunderRoad.Skill.Spell;
using UnityEngine;

namespace ShrineNomad
{
    // Instance-only native modifiers. No Catalog mutation, no multiplying prior
    // frames' values, and each handler is removed when Fallen/body ownership ends.
    internal sealed class ShrineSpellScaling
    {
        private Mana mana;
        private readonly HashSet<SpellData> spells=new HashSet<SpellData>();
        private readonly Dictionary<SpellData,float> rawScale=new Dictionary<SpellData,float>();
        private readonly Dictionary<SpellCastLightning,float> lightningOriginalPush=
            new Dictionary<SpellCastLightning,float>();
        private static readonly Modifier[] channels={Modifier.Range,Modifier.Duration,
            Modifier.Intensity,Modifier.Efficiency,Modifier.Speed,Modifier.ChargeSpeed};
        private float nextCheck;
        private struct GravityState{internal Vector2 level;internal float minCharge,maxForce,dual;}
        private readonly Dictionary<SpellCastGravity,GravityState> gravityOriginal=new Dictionary<SpellCastGravity,GravityState>();
        private readonly HashSet<SpellCastLightning> lightningHooked=new HashSet<SpellCastLightning>();
        private readonly HashSet<SpellCastLightning> spraying=new HashSet<SpellCastLightning>();
        private readonly Dictionary<Creature,float> lastBolt=new Dictionary<Creature,float>();
        private void SprayOn(SpellCastLightning s){spraying.Add(s);}
        private void SprayOff(SpellCastLightning s){spraying.Remove(s);}
        /// <summary>Fallen lightning knockback: a THROWN bolt hurls its target (ragdolled and driven
        /// back, scaling with fingers); a held spray only nudges, at most every 0.35s per creature.</summary>
        private void BoltHit(SpellCastLightning spell,ColliderGroup group,Vector3 position,Vector3 normal,Vector3 velocity,
            float intensity,ColliderGroup source,HashSet<ThunderEntity> seen)
        {
            try
            {
                if(!ShrineRuntime.IsActive || !group)return;
                RagdollPart part=group.GetComponentInParent<RagdollPart>();
                Creature c=part&&part.ragdoll?part.ragdoll.creature:null;
                if(!c || c.isPlayer || c.ragdoll==null)return;
                float now=Time.unscaledTime,last;
                if(lastBolt.TryGetValue(c,out last) && now-last<.35f)return;
                lastBolt[c]=now;
                if(lastBolt.Count>64)lastBolt.Clear();
                Vector3 dir=velocity.sqrMagnitude>.01f?velocity.normalized:(c.transform.position-position).normalized;
                dir=(dir+Vector3.up*.25f).normalized;
                float t=(ShrineIncarnationProgress.Fingers-1f)/19f;
                bool thrown=!spraying.Contains(spell);
                c.TryPush(Creature.PushType.Magic,dir,thrown?3:1);
                if(!thrown)return;
                if(!c.isKilled)c.ragdoll.SetState(Ragdoll.State.Destabilized);
                float speed=Mathf.Lerp(5f,16f,t);
                foreach(RagdollPart p in c.ragdoll.parts)
                    if(p && p.physicBody!=null && !p.physicBody.isKinematic)
                        p.physicBody.AddForce(dir*speed,ForceMode.VelocityChange);
            }
            catch(System.Exception){}
        }
        internal void Update(Creature owner)
        {
            if(mana!=owner.mana)
            {
                Reset();mana=owner.mana;if(!mana)return;
                mana.OnSpellLoadEvent+=SafeLoad;mana.OnSpellUnloadEvent+=Unload;
            }
            if(!mana){ShrineHeatwaveHold.Reset();return;}
            // The visual sustain gesture needs every VR frame. Keep expensive
            // catalog discovery and modifier work on their existing 250ms cadence.
            ShrineNativeFireTuning.Tick(owner);
            if(Time.unscaledTime<nextCheck)return;
            nextCheck=Time.unscaledTime+.25f;
            Guard("focus cost",null,()=>ShrineFocusCost.Apply(owner));
            // R72: one spell from another mod that cannot take modifiers used to throw here every 250ms, which
            // also stopped every Fallen step after it (log AHPK2R: 326x "Fallen stats unavailable").
            if(mana.casterLeft){SafeLoad(mana.casterLeft.spellInstance,mana.casterLeft);SafeLoad(mana.casterLeft.telekinesis,mana.casterLeft);}
            if(mana.casterRight){SafeLoad(mana.casterRight.spellInstance,mana.casterRight);SafeLoad(mana.casterRight.telekinesis,mana.casterRight);}
            SafeLoad(mana.mergeInstance,null);
            Guard("fire tuning",null,()=>ShrineNativeFireTuning.Apply());
        }
        private readonly HashSet<SpellData> refused=new HashSet<SpellData>();
        private static readonly HashSet<string> reported=new HashSet<string>();
        private void SafeLoad(SpellData spell,SpellCaster caster)
        {
            if(spell==null || refused.Contains(spell))return;
            if(!Guard("spell "+spell.id+" ("+spell.GetType().Name+")",spell,()=>Load(spell,caster)))refused.Add(spell);
        }
        private static bool Guard(string what,SpellData spell,Action step)
        {
            try{step();return true;}
            catch(Exception e)
            {
                if(reported.Add(what))Debug.LogWarning("[SHRINE] Fallen spell scaling skipped "+what+": "+e);
                return false;
            }
        }
        private void Load(SpellData spell,SpellCaster caster)
        {
            if(spell==null)return;
            spells.Add(spell);
            if(spell.modifiers==null || spell.multipliers==null)spell.SetupModifiers();
            float factor=ShrineIncarnationProgress.NativeSpell;
            foreach(Modifier channel in channels)spell.AddModifier(this,channel,factor);
            // These native fields do NOT consult the corresponding modifiers.
            // Lightning damage already uses Intensity, so do not scale it twice.
            float old; if(!rawScale.TryGetValue(spell,out old))old=1f;
            float ratio=factor/old;
            if(spell is SpellCastLightning lightning)
            {
                float baseForce;
                if(!lightningOriginalPush.TryGetValue(lightning,out baseForce))
                {
                    baseForce=lightning.boltPushForce;
                    lightningOriginalPush.Add(lightning,baseForce);
                }
                // 4x more lightning knockback than spell stat scaling alone.
                // Restore the EXACT original value on unload, not a quotient,
                // so repeated loading never compounds the force.
                lightning.boltPushForce=Mathf.Max(3f,baseForce)*factor*4f;
                if(lightningHooked.Add(lightning))
                {
                    lightning.OnBoltHitColliderGroupEvent+=BoltHit;
                    lightning.OnSprayLoopEvent+=SprayOn;
                    lightning.OnSprayStopEvent+=SprayOff;
                }
            }
            if(spell is SpellCastGravity gravity && !gravityOriginal.ContainsKey(gravity))
            {
                // Consistent push: every creature in the cone gets the full push level, no
                // minimum charge and no distance falloff, scaled with fingers.
                gravityOriginal[gravity]=new GravityState{level=gravity.pushLevel,minCharge=gravity.minChargeToPushCreature,
                    maxForce=gravity.pushMaxForce,dual=gravity.dualPushLevelReduction};
                int level=Mathf.Clamp(Mathf.RoundToInt(gravity.pushLevel.y),1,3);
                gravity.pushLevel=new Vector2(level,level);
                gravity.minChargeToPushCreature=0f;
                gravity.dualPushLevelReduction=0f;
                gravity.pushMaxForce=Mathf.Max(gravity.pushMaxForce,10f)*Mathf.Lerp(1.2f,2.5f,(ShrineIncarnationProgress.Fingers-1f)/19f);
            }
            if(spell is SpellCastProjectile projectile)projectile.projectileVelocity*=ratio;
            rawScale[spell]=factor;
        }
        private void Unload(SpellData spell,SpellCaster caster)
        {
            if(spell==null || !spells.Remove(spell))return;
            if(spell.modifiers!=null)spell.RemoveModifiers(this);
            float old;
            if(rawScale.TryGetValue(spell,out old))
            {
                if(spell is SpellCastLightning lightning)
                {
                    float baseForce;
                    if(lightningOriginalPush.TryGetValue(lightning,out baseForce))
                    { lightning.boltPushForce=baseForce;lightningOriginalPush.Remove(lightning); }
                }
                if(spell is SpellCastProjectile projectile)projectile.projectileVelocity/=old;
                rawScale.Remove(spell);
            }
            if(spell is SpellCastLightning hooked && lightningHooked.Remove(hooked))
            {
                hooked.OnBoltHitColliderGroupEvent-=BoltHit;hooked.OnSprayLoopEvent-=SprayOn;hooked.OnSprayStopEvent-=SprayOff;
                spraying.Remove(hooked);
            }
            GravityState g;
            if(spell is SpellCastGravity gravity && gravityOriginal.TryGetValue(gravity,out g))
            {
                gravity.pushLevel=g.level;gravity.minChargeToPushCreature=g.minCharge;
                gravity.pushMaxForce=g.maxForce;gravity.dualPushLevelReduction=g.dual;
                gravityOriginal.Remove(gravity);
            }
        }
        internal void Reset()
        {
            if(mana){mana.OnSpellLoadEvent-=SafeLoad;mana.OnSpellUnloadEvent-=Unload;}
            if(spells.Count>0)foreach(SpellData spell in new List<SpellData>(spells))Unload(spell,null);
            mana=null;nextCheck=0f;refused.Clear();
            ShrineFocusCost.Restore();
            ShrineNativeFireTuning.Restore();
        }
    }
}
