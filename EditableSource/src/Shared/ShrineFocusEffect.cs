using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using ThunderRoad;
namespace ShrineNomad
{
    // Attach only to effects spawned by SHRINE, never all effects on an enemy.
    internal sealed class ShrineFocusEffect : MonoBehaviour
    {
        private EffectDecal decal;
        private float nextFade;
        private static readonly MethodInfo fade=typeof(EffectDecal).GetMethod("UpdateLifeTime",BindingFlags.NonPublic|BindingFlags.Instance);
        private readonly List<ParticleState> particles=new List<ParticleState>();
        private sealed class ParticleState
        {
            internal Component component;
            internal PropertyInfo main,unscaled;
            internal bool original;
        }
        internal static void Track(EffectInstance instance)
        {
            if(instance==null || instance.effects==null)return;
            foreach(var effect in instance.effects)
            {
                if(!effect)continue;
                var clock=effect.GetComponent<ShrineFocusEffect>();
                if(!clock)clock=effect.gameObject.AddComponent<ShrineFocusEffect>();
                clock.Setup(effect);
            }
        }
        private void Setup(Effect effect)
        {
            RestoreParticles();particles.Clear();decal=effect as EffectDecal;
            nextFade=ShrineFocusTime.Now;
            foreach(var c in effect.GetComponentsInChildren<Component>(true))
            {
                if(!c || c.GetType().FullName!="UnityEngine.ParticleSystem")continue;
                var main=c.GetType().GetProperty("main");
                if(main==null)continue;
                var module=main.GetValue(c,null);
                var unscaled=module.GetType().GetProperty("useUnscaledTime");
                if(unscaled==null)continue;
                particles.Add(new ParticleState{component=c,main=main,unscaled=unscaled,original=(bool)unscaled.GetValue(module,null)});
            }
            enabled=true;
        }
        private void Update()
        {
            bool active=ShrineFocusTime.Compensating && Time.timeScale>0f;
            foreach(var p in particles)
            {
                if(!p.component)continue;
                var m=p.main.GetValue(p.component,null);
                bool wanted=active||p.original;
                if((bool)p.unscaled.GetValue(m,null)!=wanted)p.unscaled.SetValue(m,wanted,null);
            }
            if(!decal || !active)return;
            decal.playTime-=Mathf.Max(0f,ShrineFocusTime.Delta-Time.deltaTime);
            if(ShrineFocusTime.Now>=nextFade)
            {
                nextFade=ShrineFocusTime.Now+Mathf.Max(.001f,decal.fadeRefreshSpeed);
                if(decal.step==Effect.Step.Start || decal.step==Effect.Step.End)fade?.Invoke(decal,null);
            }
        }
        private void RestoreParticles()
        {
            foreach(var p in particles)if(p.component)
                p.unscaled.SetValue(p.main.GetValue(p.component,null),p.original,null);
        }
        private void OnDisable(){RestoreParticles();}
        private void OnDestroy(){RestoreParticles();}
    }
}
