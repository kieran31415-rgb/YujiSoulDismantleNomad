using System;
using System.Reflection;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// A real world-space swept fire arrow. The original Furnace graphics
    /// continue moving with the projectile after leaving the hand. Only
    /// actual physical ragdoll contacts can set a target on fire.
    /// </summary>
    internal sealed class ShrineFurnaceArrow : MonoBehaviour
    {
        internal static ShrineFurnaceArrow Live;
        private Vector3 direction,previous,launchOrigin;
        private float born;
        private float spellScale=1f;
        private ShrineFurnaceVisuals fire;
        private const float Speed=36f,Life=6f; // consistent long-range physical flight
        // The visible fire tip sits ~.35m ahead of DrawArrow's centre.
        // Physical swept detection is therefore centred at that TIP, not
        // on the invisible back half of the shaft.
        private const float HeadOffset=.35f;
        private const float NpcRadius=.39f,WorldRadius=.075f;

        internal static void Launch(Vector3 from,Vector3 toward,Vector3 visualUp)
        {
            if(toward.sqrMagnitude<.25f)return;
            GameObject go=new GameObject("SHRINE Furnace launched fire arrow");
            ShrineFurnaceArrow projectile=go.AddComponent<ShrineFurnaceArrow>();
            Live=projectile;
            projectile.direction=toward.normalized;
            projectile.previous=from;
            projectile.launchOrigin=from;
            projectile.born=ShrineNomad.ShrineFocusTime.Now;
            projectile.spellScale=ShrineIncarnationProgress.Spell*ShrineIncarnationProgress.CtOutput;
            go.transform.position=from;
            GameObject effects=new GameObject("SHRINE Furnace arrow flames");
            effects.transform.SetParent(go.transform,false);
            projectile.fire=effects.AddComponent<ShrineFurnaceVisuals>();
            projectile.fire.Initialize();
            projectile.fire.SetArrowUp(visualUp);
            projectile.fire.DrawArrow(from,projectile.direction,ShrineNomad.ShrineFocusTime.Now);
            Debug.Log("[SHRINE] Furnace arrow SPAWN "+from.ToString("F2")+
                " direction="+projectile.direction.ToString("F2"));
        }

        private void Update()
        {
            float age=ShrineNomad.ShrineFocusTime.Now-born;
            if(age>Life)
            {
                Debug.Log("[SHRINE] Furnace arrow EXPIRED after "+
                    Vector3.Distance(launchOrigin,previous).ToString("F1")+
                    "m without registered NPC contact");
                Destroy(gameObject);return;
            }
            float distance=Speed*spellScale*Mathf.Clamp(ShrineNomad.ShrineFocusTime.Delta,0f,.065f);
            if(distance<=0f)return;
            Vector3 start=previous+direction*HeadOffset;
            ShrineCollisionResolver.Hit hit=ShrineCollisionResolver.Trace(
                start,direction,distance,NpcRadius,WorldRadius,false);
            if(hit.kind==ShrineCollisionResolver.Kind.Creature)
            {
                Vector3 at=hit.point;
                transform.position=previous+direction*hit.distance;
                ShrineVfx.FireBurst(at,direction);
                try
                {
                    ShrineFurnaceBurn.IgniteBase(hit.creature,hit.part,hit.collider,at);
                    Debug.Log("[SHRINE] Furnace arrow HIT "+hit.creature.name+
                        " part="+hit.part.name+" at "+
                        Vector3.Distance(launchOrigin,at).ToString("F1")+"m; burn started");
                }
                catch(Exception e)
                {
                    Debug.LogError("[SHRINE] Furnace arrow hit callback failed: "+e);
                }
                Destroy(gameObject);return;
            }
            if(hit.kind==ShrineCollisionResolver.Kind.World ||
               hit.kind==ShrineCollisionResolver.Kind.Overflow)
            {
                Vector3 at=start+direction*Mathf.Max(0f,hit.distance);
                transform.position=at;
                ShrineVfx.FireBurst(at,direction);
                Debug.Log("[SHRINE] Furnace arrow BLOCKED by "+
                    (hit.collider?hit.collider.name:"physics overflow")+
                    " at "+Vector3.Distance(launchOrigin,at).ToString("F1")+"m");
                Destroy(gameObject);return;
            }
            previous+=direction*distance;
            transform.position=previous;
            if(fire)
            {
                fire.DrawArrow(previous,direction,ShrineNomad.ShrineFocusTime.Now);
                fire.DrawTrail(previous-direction*.36f,ShrineNomad.ShrineFocusTime.Now,false);
            }
        }
    }

    /// <summary>
    /// Uses the BASE GAME Burning status. No Shrine-created flames, delayed
    /// counterfeit fire damage, or custom knockdown. On Quest, status owns its
    /// own flames, animation, damage ticks, and extinguishing behaviour.
    /// </summary>
    internal sealed class ShrineFurnaceBurn : MonoBehaviour
    {
        internal const float KillBelowHealth=2000f;
        internal const float BurnSeconds=4f;
        private Creature burning;private float extinguishAt=-1f,healthFloor;

        /// <summary>Base Furnace arrow: always ignites (native fire). Below 2000 HP the
        /// target is killed outright; at or above it they survive and the fire is put
        /// out after a few seconds. The domain blast does NOT use this (it vaporises).</summary>
        internal static void IgniteBase(Creature creature,RagdollPart hitPart,Collider hitCollider,Vector3 position)
        {
            if(!creature || creature.isPlayer || creature.isKilled)return;
            bool lethal=true; // Furnace kills and burns regardless of HP (restored)
            // Survivors get a short, cooler burn (native duration was 6s x spell strength = 30s at 20F,
            // which burned everything to death regardless of HP).
            if(lethal)Ignite(creature,hitPart,hitCollider,position);
            else Ignite(creature,hitPart,hitCollider,position,BurnSeconds,.55f);
            if(lethal)
            {
                try{if(!creature.isKilled)creature.Kill();}
                catch(Exception e){Debug.LogWarning("[SHRINE] Furnace kill: "+e.GetBaseException().Message);}
                return;
            }
            ShrineFurnaceBurn timer=creature.GetComponent<ShrineFurnaceBurn>();
            if(!timer)timer=creature.gameObject.AddComponent<ShrineFurnaceBurn>();
            timer.burning=creature;timer.extinguishAt=ShrineNomad.ShrineFocusTime.Now+BurnSeconds;
            timer.healthFloor=Mathf.Max(1f,creature.currentHealth*.5f);
        }
        private void Update()
        {
            if(extinguishAt<0f)return;
            if(!burning||burning.isKilled){extinguishAt=-1f;return;}
            // Above the kill threshold the fire must never finish them off: keep them above half
            // their health while the (shortened) burn runs.
            if(burning.currentHealth<healthFloor)
            {
                try
                {
                    foreach(MethodInfo m in burning.GetType().GetMethods(All))
                    {
                        if(m.Name!="Heal")continue;
                        ParameterInfo[] ps=m.GetParameters();
                        if(ps.Length==0||ps[0].ParameterType!=typeof(float))continue;
                        object[] args=new object[ps.Length];args[0]=healthFloor-burning.currentHealth;
                        for(int i=1;i<ps.Length;i++)args[i]=ps[i].HasDefaultValue?ps[i].DefaultValue:
                            (ps[i].ParameterType==typeof(Creature)?(object)burning:
                             ps[i].ParameterType.IsValueType?Activator.CreateInstance(ps[i].ParameterType):null);
                        m.Invoke(burning,args);break;
                    }
                }
                catch(Exception){}
            }
            if(ShrineNomad.ShrineFocusTime.Now<extinguishAt)return;
            extinguishAt=-1f;
            Extinguish(burning);
        }
        /// <summary>Puts out the native Burning status. Reflection, because the SDK's removal
        /// member names differ between builds; tries each known shape, never throws.</summary>
        private static void Extinguish(Creature creature)
        {
            try
            {
                StatusData data=Catalog.GetData<StatusData>("Burning");
                if(data==null)data=Catalog.GetData<StatusData>("Ignition");
                StatusManager manager=StatusManager.Instance;
                if(data==null||manager==null)return;
                IStatus current;
                if(!manager.TryGetStatus(creature,data,out current)||current==null)return;
                Type type=current.GetType();
                PropertyInfo heat=type.GetProperty("Heat",All);
                if(heat!=null&&heat.CanWrite)heat.SetValue(current,0f,null);
                foreach(string name in new[]{"Extinguish","Remove","Cancel","Stop","End"})
                {
                    MethodInfo m=type.GetMethod(name,All,null,Type.EmptyTypes,null);
                    if(m==null)continue;
                    m.Invoke(current,null);return;
                }
                foreach(MethodInfo m in manager.GetType().GetMethods(All))
                {
                    if(m.Name!="Remove"&&m.Name!="RemoveStatus"&&m.Name!="Cancel")continue;
                    ParameterInfo[] ps=m.GetParameters();
                    if(ps.Length<2||!ps[0].ParameterType.IsAssignableFrom(typeof(Creature))||
                       !ps[1].ParameterType.IsAssignableFrom(typeof(StatusData)))continue;
                    object[] args=new object[ps.Length];args[0]=creature;args[1]=data;
                    for(int i=2;i<ps.Length;i++)args[i]=ps[i].HasDefaultValue?ps[i].DefaultValue:
                        (ps[i].ParameterType.IsValueType?Activator.CreateInstance(ps[i].ParameterType):null);
                    m.Invoke(manager,args);return;
                }
                Debug.LogWarning("[SHRINE] Furnace: no Burning removal member found; fire will burn out natively");
            }
            catch(Exception e){Debug.LogWarning("[SHRINE] Furnace extinguish: "+e.GetBaseException().Message);}
        }
        private static readonly BindingFlags All=BindingFlags.Public|
            BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static;
        private static bool warned;
        internal static void Ignite(Creature creature,RagdollPart hitPart,
            Collider hitCollider,Vector3 position,float durationSeconds=-1f,float heatFraction=1f)
        {
            if(!creature || creature.isPlayer || creature.isKilled)return;
            try
            {
                StatusData data=Catalog.GetData<StatusData>("Burning");
                if(data==null)data=Catalog.GetData<StatusData>("Ignition");
                if(data==null)
                {
                    if(!warned){warned=true;Debug.LogWarning(
                        "[SHRINE] Base-game Burning/Ignition status unavailable. No fake fire applied.");}
                    return;
                }
                StatusManager manager=StatusManager.Instance;
                if(manager==null)return;
                // Real game status: effects, heat, death, and reaction belong
                // entirely to ThunderRoad's Burning implementation.
                manager.Inflict(creature,data,creature,
                    durationSeconds>0f?durationSeconds:6f*ShrineIncarnationProgress.Spell,
                    ShrineIncarnationProgress.Spell,true);
                IStatus current;
                if(manager.TryGetStatus(creature,data,out current) && current!=null)
                {
                    // The native status may begin with too little heat. Raise
                    // its own Heat to its engine maximum and call Ignite()
                    // rather than adding a cosmetic fire on top of it.
                    Type type=current.GetType();
                    PropertyInfo max=type.GetProperty("MaxHeat",All);
                    PropertyInfo heat=type.GetProperty("Heat",All);
                    float maxHeat=max!=null?Convert.ToSingle(max.GetValue(current,null)):100f;
                    if(heat!=null&&heat.CanWrite)heat.SetValue(current,maxHeat*heatFraction,null);
                    MethodInfo ignite=type.GetMethod("Ignite",All);
                    if(ignite!=null && ignite.GetParameters().Length==0)
                        ignite.Invoke(current,null);
                    Debug.Log("[SHRINE] Furnace NATIVE Burning status applied to "+creature.name+
                        " heat="+maxHeat.ToString("F1")+" status="+data.id);
                }
                else if(!warned)
                {
                    warned=true;
                    Debug.LogWarning("[SHRINE] Base-game Burning status rejected on "+creature.name);
                }
            }
            catch(Exception ex)
            {
                if(!warned){warned=true;Debug.LogWarning(
                    "[SHRINE] Native Burning failed (no custom fallback): "+
                    ex.GetBaseException().Message);}
            }
        }
    }
}
