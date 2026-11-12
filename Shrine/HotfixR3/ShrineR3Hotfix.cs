using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using ThunderRoad;
using ThunderRoad.Skill.SpellPower;
using UnityEngine;

namespace ShrineR3Repair
{
    // The v0.8.88 R3 checkpoint only shipped a DLL, not matching editable source.
    // This narrow companion assembly preserves the original R3 DLL and assets.
    public static class TestFingers
    {
        [ModOptionCategory("SHRINE", 0)]
        [ModOption("Fallen Fingers (TEST)","Original 1–20 finger slider. Finger eating is disabled in this checkpoint.")]
        [ModOptionIntValues(1,20,1)]
        [ModOptionSlider]
        [ModOptionOrder(1)]
        public static int FingerCount = 20;
    }

    public sealed class R3CompatibilityRepair : ThunderScript
    {
        private const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Static |
            BindingFlags.Public | BindingFlags.NonPublic;
        private static readonly object HyperLiftKey = new object();
        private static readonly Harmony Hooks = new Harmony("shrine.r3.hotfix.2026.11");
        private static Assembly original;
        private static Type fingerSettings, runtime, focus;
        private static bool hooksReady, hooksAttempted;
        private Creature liftCreature;
        private bool extraLift;
        private float nextCheck;

        public override void ScriptLoaded(ModManager.ModData data)
        {
            base.ScriptLoaded(data);
            TryInstallHooks();
            Debug.Log("[SHRINE R3 HOTFIX] Loaded: native wheel icon positions, 1–20 finger slider, body-swap toggle isolation, x5 Hyperfocus lift.");
        }

        private static Type Find(string name)
        {
            if(original==null)
            {
                foreach(Assembly a in AppDomain.CurrentDomain.GetAssemblies())
                {
                    if(a.GetName().Name=="ShrineNomad"){original=a;break;}
                }
            }
            return original==null?null:original.GetType("ShrineNomad."+name,false);
        }
        private static object Member(object owner,string name)
        {
            if(owner==null)return null;
            Type type=owner as Type ?? owner.GetType();
            object target=owner is Type?null:owner;
            for(Type t=type;t!=null;t=t.BaseType)
            {
                try
                {
                    FieldInfo field=t.GetField(name,Flags|BindingFlags.DeclaredOnly);
                    if(field!=null)return field.GetValue(target);
                    PropertyInfo prop=t.GetProperty(name,Flags|BindingFlags.DeclaredOnly);
                    if(prop!=null)return prop.GetValue(target,null);
                }catch(Exception){}
            }
            return null;
        }
        private static bool Flag(string name)
        {
            return Member(fingerSettings,name) is bool v && v;
        }
        private static bool Incarnated()
        {
            object flag=Member(runtime,"IsActive");
            return flag is bool v && v;
        }
        private static void PatchGetter(Type type,string name,string patch)
        {
            if(type==null)return;
            MethodInfo getter=type.GetMethod("get_"+name,Flags);
            if(getter==null)return;
            MethodInfo pre=typeof(R3CompatibilityRepair).GetMethod(patch,Flags);
            if(pre==null)return;
            Hooks.Patch(getter,prefix:new HarmonyMethod(pre));
            Debug.Log("[SHRINE R3 HOTFIX] Hook "+type.Name+".get_"+name);
        }
        private static void PatchMethod(Type type,string name,string patch)
        {
            if(type==null)return;
            foreach(MethodInfo method in type.GetMethods(Flags))
            {
                if(method.Name!=name)continue;
                MethodInfo pre=typeof(R3CompatibilityRepair).GetMethod(patch,Flags);
                if(pre==null)continue;
                Hooks.Patch(method,prefix:new HarmonyMethod(pre));
                Debug.Log("[SHRINE R3 HOTFIX] Hook "+type.Name+"."+name);
            }
        }
        private static void PatchWheel(string name)
        {
            Type type=Find(name);
            if(type==null)return;
            MethodInfo update=type.GetMethod("ScriptUpdate",Flags);
            MethodInfo postfix=typeof(R3CompatibilityRepair).GetMethod("FixWheelAfterUpdate",Flags);
            if(update==null || postfix==null)return;
            Hooks.Patch(update,postfix:new HarmonyMethod(postfix));
            Debug.Log("[SHRINE R3 HOTFIX] Repair wheel "+name);
        }
        private static void TryInstallHooks()
        {
            if(hooksReady)return;
            if(Find("ShrineFingerSettings")==null)return; // other assembly might load later
            if(hooksAttempted)return;
            hooksAttempted=true;
            fingerSettings=Find("ShrineFingerSettings");
            runtime=Find("ShrineRuntime");
            focus=Find("ShrineFocusPlayer");
            try
            {
                PatchGetter(fingerSettings,"FingerCount","TestFingerCount");
                PatchGetter(fingerSettings,"IncarnationAvailable","MakeFallenAvailable");
                PatchGetter(Find("ShrineFingerCollection"),"Consumed","DisableConsumptionGate");
                PatchGetter(Find("ShrinePermanentIncarnation"),"CanExtract","LimitBodySwap");
                PatchMethod(Find("ShrineFingerCollection"),"RegisterConsumedFinger","BlockConsumption");
                PatchMethod(Find("ShrineFingerEdible"),"ConsumeDue","BlockConsumption");
                foreach(string name in new[]{
                    "ShrineFurnaceWheelIcon","ShrineSoulTransferWheelIcon",
                    "ShrineDismantleWheelIcon","ShrineFallenWheelIcon","CleaveV1KnifeWheelIcon"})
                    PatchWheel(name);
                hooksReady=true;
            }
            catch(Exception error)
            {
                // No per-frame spam. A patch failure must not break the original R3 mod.
                Debug.LogWarning("[SHRINE R3 HOTFIX] Hook install failed: "+error.GetBaseException().Message);
            }
        }

        private static bool TestFingerCount(ref int __result)
        {
            __result=Mathf.Clamp(TestFingers.FingerCount,1,20);
            return false;
        }
        private static bool DisableConsumptionGate(ref int __result)
        {
            // The original 1–20 test slider has no physical consumption cap.
            __result=20;
            return false;
        }
        private static bool MakeFallenAvailable(ref bool __result)
        {
            // The Fallen spell must remain usable even when body swapping is disabled.
            __result=true;
            return false;
        }
        private static bool LimitBodySwap(ref bool __result)
        {
            // Do not override genuine ritual eligibility when the setting is OFF.
            if(!Flag("DisableIncarnation"))return true;
            __result=false;
            return false;
        }
        private static bool BlockConsumption(){return false;}

        private static void FixOverlay(object instance,string overlayName,string orbName)
        {
            GameObject overlay=Member(instance,overlayName) as GameObject;
            Transform orb=Member(instance,orbName) as Transform;
            if(!overlay || !overlay.activeInHierarchy || !orb)return;
            Camera camera=Camera.main;
            if(!camera)return;
            Vector3 facing=camera.transform.position-orb.position;
            if(facing.sqrMagnitude<.001f)return;
            // Original icon renderer used InverseTransformVector and TransformPoint:
            // parent scale can distort the offset. Use world-space metres instead.
            Vector3 correct=orb.position+facing.normalized*.04f;
            if((overlay.transform.position-correct).sqrMagnitude>.000001f)
                overlay.transform.position=correct;
        }
        private static void FixWheelAfterUpdate(object __instance)
        {
            try
            {
                FixOverlay(__instance,"overlay","targetOrb");
                FixOverlay(__instance,"secondOverlay","secondTargetOrb");
            }
            catch(Exception){}
        }

        public override void ScriptUpdate()
        {
            base.ScriptUpdate();
            if(!hooksReady)TryInstallHooks();
            if(Time.unscaledTime<nextCheck)return;
            nextCheck=Time.unscaledTime+.10f;
            Creature player=Player.local?Player.local.creature:null;
            bool hyper=false;
            if(player && player.mana!=null)
            {
                try
                {
                    SpellPowerSlowTime slow=player.mana.GetPowerSlowTime();
                    hyper=slow!=null && slow.hyperFocusSkill!=null &&
                        slow.hyperFocusSkill.IsActive;
                }catch(Exception){}
            }
            bool want=player && Incarnated() && hyper;
            if(extraLift && (player!=liftCreature || !want))
            {
                RemoveExtraLift(liftCreature);
                extraLift=false;
            }
            if(want && !extraLift)
            {
                liftCreature=player;
                extraLift=SetExtraLift(player);
            }
        }
        private static void Refresh(Creature creature)
        {
            if(!creature)return;
            foreach(MethodInfo method in creature.GetType().GetMethods(Flags))
                if(method.Name=="RefreshJointForceMultipliers" &&
                   method.GetParameters().Length==0)
                {
                    method.Invoke(creature,null);
                    return;
                }
        }
        private static bool SetExtraLift(Creature creature)
        {
            if(!creature)return false;
            try
            {
                foreach(MethodInfo m in creature.GetType().GetMethods(Flags))
                {
                    if(m.Name!="AddJointForceMultiplier")continue;
                    ParameterInfo[] pars=m.GetParameters();
                    if(pars.Length<2 || pars[0].ParameterType!=typeof(object))continue;
                    object[] args=new object[pars.Length];
                    args[0]=HyperLiftKey;
                    bool valid=true;
                    for(int i=1;i<pars.Length;i++)
                    {
                        if(pars[i].ParameterType==typeof(float))args[i]=5f;
                        else if(pars[i].HasDefaultValue)args[i]=pars[i].DefaultValue;
                        else valid=false;
                    }
                    if(!valid)continue;
                    object result=m.Invoke(creature,args);
                    if(result is bool b && !b)continue;
                    Refresh(creature);
                    Debug.Log("[SHRINE R3 HOTFIX] Hyperfocus extra lifting x5 enabled");
                    return true;
                }
            }
            catch(Exception e)
            {
                Debug.LogWarning("[SHRINE R3 HOTFIX] Extra lifting unavailable: "+e.GetBaseException().Message);
            }
            return false;
        }
        private static void RemoveExtraLift(Creature creature)
        {
            if(!creature)return;
            try
            {
                foreach(MethodInfo m in creature.GetType().GetMethods(Flags))
                    if(m.Name=="RemoveJointForceMultiplier" &&
                       m.GetParameters().Length==1 &&
                       m.GetParameters()[0].ParameterType==typeof(object))
                    {m.Invoke(creature,new object[]{HyperLiftKey});break;}
                Refresh(creature);
                Debug.Log("[SHRINE R3 HOTFIX] Hyperfocus extra lifting removed");
            }
            catch(Exception e)
            {
                Debug.LogWarning("[SHRINE R3 HOTFIX] Lift cleanup: "+e.GetBaseException().Message);
            }
        }
        public override void ScriptUnload()
        {
            if(extraLift)RemoveExtraLift(liftCreature);
            extraLift=false;liftCreature=null;
            // Harmony hooks are process-scoped; retained until game shutdown.
            hooksReady=false;hooksAttempted=false;
            base.ScriptUnload();
        }
    }
}
