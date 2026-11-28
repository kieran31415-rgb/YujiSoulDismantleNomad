using System;
using System.Collections.Generic;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// Nose bleed straight from the game's own flesh-bleed effect (the Catalog effect the game
    /// itself plays on cut flesh), not the Cleave mod's emitter. A fresh drip is re-emitted
    /// every 0.25s at the CURRENT face position, so it keeps following the head as you move
    /// and turn instead of staying where it was first spawned.
    /// </summary>
    internal sealed class ShrineNoseBleed:MonoBehaviour
    {
        private static ShrineNoseBleed current;
        private EffectData data;
        private float endsAt,intensity,nextDrip;
        private readonly List<EffectInstance> drips=new List<EffectInstance>();
        private readonly List<float> dripEnds=new List<float>();

        internal static bool Start(Creature creature,float seconds,float intensity)
        {
            if(!creature)return false;
            if(!current)current=creature.gameObject.AddComponent<ShrineNoseBleed>();
            current.Begin(seconds,intensity);
            return current.data!=null;
        }
        private void Begin(float seconds,float strength)
        {
            if(data==null)
            {
                try
                {
                    data=Catalog.GetData<EffectData>("SliceFleshChild");
                    if(data==null)data=Catalog.GetData<EffectData>("SliceFleshParent");
                }
                catch(Exception e){Debug.LogWarning("[SHRINE] Nose bleed effect lookup: "+e.Message);}
            }
            intensity=Mathf.Max(intensity,strength);
            endsAt=Mathf.Max(endsAt,Time.unscaledTime+seconds);
            nextDrip=0f;
        }
        private void Update()
        {
            float now=Time.unscaledTime;
            for(int i=drips.Count-1;i>=0;i--)
                if(now>=dripEnds[i]){Release(drips[i]);drips.RemoveAt(i);dripEnds.RemoveAt(i);}
            if(now>=endsAt)
            {
                if(drips.Count==0){intensity=0f;}
                return;
            }
            if(data==null||now<nextDrip)return;
            nextDrip=now+.25f;
            Creature c=Player.local?Player.local.creature:null;
            if(!c||c.isKilled||!c.centerEyes)return;
            try
            {
                Transform eyes=c.centerEyes;
                Vector3 pos=eyes.position+eyes.forward*.08f-eyes.up*.085f;
                Quaternion rot=Quaternion.LookRotation((eyes.forward*.35f-eyes.up).normalized,eyes.right);
                EffectInstance fx=data.Spawn(pos,rot,eyes,null,true,null,false,.65f,.55f);
                if(fx==null)return;
                fx.source=c;
                fx.SetIntensity(Mathf.Clamp(intensity,.05f,1f));
                fx.Play();
                drips.Add(fx);dripEnds.Add(now+.7f);
            }
            catch(Exception e){Debug.LogWarning("[SHRINE] Nose bleed drip: "+e.Message);}
        }
        private static void Release(EffectInstance fx)
        {
            if(fx==null)return;
            try{fx.End(false,-1f);}catch(Exception){}
        }
        private void OnDestroy(){foreach(EffectInstance fx in drips)Release(fx);drips.Clear();}
    }
}
