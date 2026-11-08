using System;
using System.Collections.Generic;
using System.Reflection;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// Prevent the actual two spell wheels from turning with the HMD while
    /// they are OPEN. Do not touch player hand/rig transforms or hidden wheels.
    /// This complements the three icon overlays' fixed initial facing.
    /// </summary>
    public sealed class ShrineWheelWorldLock : ThunderScript
    {
        private GameObject driver;
        public override void ScriptLoaded(ModManager.ModData data)
        {
            base.ScriptLoaded(data);
            if (driver) UnityEngine.Object.Destroy(driver);
            driver=new GameObject("SHRINE world-stationary spell wheel");
            driver.AddComponent<ShrineWorldWheelDriver>();
            UnityEngine.Object.DontDestroyOnLoad(driver);
        }
        public override void ScriptUnload()
        {
            if(driver) UnityEngine.Object.Destroy(driver);
            driver=null;
            base.ScriptUnload();
        }
    }

    internal sealed class ShrineWorldWheelDriver : MonoBehaviour
    {
        private sealed class Anchor
        {
            internal WheelMenuSpell wheel;
            internal Vector3 position;
            internal Quaternion rotation;
        }
        private readonly Dictionary<int,Anchor> active =
            new Dictionary<int,Anchor>();
        private readonly HashSet<int> seen=new HashSet<int>();
        private static readonly BindingFlags Flags=BindingFlags.Instance|
            BindingFlags.Public|BindingFlags.NonPublic;
        private bool warned;

        private static bool IsShown(WheelMenuSpell wheel)
        {
            if(!wheel || !wheel.isActiveAndEnabled)return false;
            Type t=wheel.GetType();
            while(t!=null)
            {
                FieldInfo f=t.GetField("isShown",Flags);
                if(f!=null && f.FieldType==typeof(bool))
                    return (bool)f.GetValue(wheel);
                PropertyInfo p=t.GetProperty("isShown",Flags);
                if(p!=null && p.PropertyType==typeof(bool) &&
                    p.GetIndexParameters().Length==0)
                    return (bool)p.GetValue(wheel,null);
                t=t.BaseType;
            }
            return false;
        }

        private static bool SafeToAnchor(WheelMenuSpell wheel)
        {
            if(!wheel)return false;
            Transform t=wheel.transform;
            if(!t)return false;
            // Some mod UIs install menu behaviour on the XR root itself.
            // Anchoring one of those roots would freeze hands or head.
            Camera camera=Camera.main;
            if(camera && (camera.transform==t ||
                camera.transform.IsChildOf(t)))return false;
            Creature user=Player.local==null?null:Player.local.creature;
            if(user && (user.transform==t ||
                user.transform.IsChildOf(t) ||
                (user.handLeft && user.handLeft.transform==t) ||
                (user.handRight && user.handRight.transform==t)))
                return false;
            return true;
        }

        private void LateUpdate()
        {
            WheelMenuSpell[] wheels=ShrineWheelScan.Get();
            seen.Clear();
            for(int i=0;i<wheels.Length;i++)
            {
                WheelMenuSpell wheel=wheels[i];
                if(!wheel)continue;
                int id=wheel.GetInstanceID();
                seen.Add(id);
                try
                {
                    if(!IsShown(wheel) || !SafeToAnchor(wheel))
                    {
                        active.Remove(id);
                        continue;
                    }
                    Anchor anchor;
                    if(!active.TryGetValue(id,out anchor) || anchor.wheel!=wheel)
                    {
                        active[id]=new Anchor {
                            wheel=wheel,
                            position=wheel.transform.position,
                            rotation=wheel.transform.rotation
                        };
                        Debug.Log("[SHRINE] Spell wheel world-locked until release");
                    }
                    else
                    {
                        // Preserve native local wheel scaling/selection.
                        // Only head-driven position and rotation are frozen.
                        wheel.transform.position=anchor.position;
                        wheel.transform.rotation=anchor.rotation;
                    }
                }
                catch(Exception e)
                {
                    active.Remove(id);
                    if(!warned)
                    {
                        warned=true;
                        Debug.LogWarning("[SHRINE] Wheel world-lock disabled: "+
                            e.Message);
                    }
                }
            }
            if(active.Count==0)return;
            List<int> expired=null;
            foreach(KeyValuePair<int,Anchor> pair in active)
                if(!seen.Contains(pair.Key) || !pair.Value.wheel)
                {
                    if(expired==null)expired=new List<int>();
                    expired.Add(pair.Key);
                }
            if(expired!=null)
                foreach(int id in expired)active.Remove(id);
        }

        private void OnDestroy() {active.Clear();}
    }
}
