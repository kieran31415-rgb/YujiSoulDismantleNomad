using System;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// Cursed Technique Restoration state machine.
    ///   use 1: restores the technique, no bleed
    ///   use 2,3,4: minor nose bleed
    ///   use 5: major nose bleed (3x heavier, 2x longer) + BURNOUT for 5 minutes
    ///          (every stat, domain included, at 1/3 of fingers; healing 8x slower;
    ///          nothing is disabled; reverts on its own)
    /// The count resets to 0 after 3 minutes (real time) without a restoration.
    /// </summary>
    internal static class ShrineRestoration
    {
        internal const float ResetPause=180f;
        internal const float BurnoutSeconds=300f;
        internal const float MinorSeconds=9f, MinorIntensity=.22f;
        internal const float MajorSeconds=MinorSeconds*2f, MajorIntensity=MinorIntensity*3f;
        private static float lastCastReal=-10f;
        private static int count;
        private static float lastEvent=-1e9f, burnoutUntil=-1f;
        internal static int Count { get { return count; } }
        internal static bool Burnout { get { return burnoutUntil>0f && ShrineFocusTime.Now<burnoutUntil; } }
        /// <summary>Stat and healing penalties apply while burned out.</summary>
        internal static bool Penalised { get { return Burnout; } }
        /// <summary>Kept for callers; a domain no longer affects the restoration count.</summary>
        internal static void NoteDomain(){}
        internal static void Reset(){count=0;lastEvent=-1e9f;burnoutUntil=-1f;}

        /// <summary>Called every frame from the ability gate.</summary>
        private static string saveId;
        /// <summary>Burnout (and the use count) belongs to one save file: it survives level loads but is
        /// cleared when a different character/save is loaded. It is never written to disk.</summary>
        private static void CheckSave()
        {
            string id=null;
            try{id=Player.characterData!=null?Player.characterData.ID:null;}catch(Exception){}
            if(string.IsNullOrEmpty(id))return;
            if(saveId==null){saveId=id;return;}
            if(id==saveId)return;
            saveId=id;
            if(count>0 || burnoutUntil>0f)
            {
                Reset();ShrineDomainController.SetCooldown(0f);
                Debug.Log("[SHRINE] Different save loaded: Technique Restoration count and burnout cleared");
            }
        }
        internal static void Tick()
        {
            CheckSave();
            if(burnoutUntil>0f && ShrineFocusTime.Now>=burnoutUntil)
            {
                burnoutUntil=-1f;count=0;lastEvent=-1e9f;
                Debug.Log("[SHRINE] Burnout over: stats, healing and abilities restored");
            }
            // Three real minutes without a restoration: the back-to-back count starts over.
            // Real time (not the focus clock) so slow motion or pauses cannot stretch it.
            if(count>0 && !Burnout && Time.unscaledTime-lastEvent>=ResetPause)
            {
                count=0;
                Debug.Log("[SHRINE] Technique Restoration count reset (3 minutes without a use)");
            }
        }

        internal static bool Cast(Creature user)
        {
            if(!user || !ShrineRuntime.IsActive || !ShrineRestorationSettings.Enabled)return false;
            // One pull = one use (the log showed uses 1 and 2 registering 30ms apart).
            if(Time.unscaledTime-lastCastReal<.8f)return false;
            lastCastReal=Time.unscaledTime;
            if(Burnout)
            {
                // Already burned out: it still brings Shrine/Furnace/Cleave back after a
                // domain, but adds no use, bleed or extra penalty.
                ShrineDomainLockout.Reset();
                return true;
            }
            float now=ShrineFocusTime.Now;
            if(Time.unscaledTime-lastEvent>=ResetPause)count=0;
            count++;lastEvent=Time.unscaledTime;
            // The technique itself comes back: no burnout cooldown, no post-domain lockout.
            ShrineDomainLockout.Reset();
            ShrineDomainController.SetCooldown(0f);
            Debug.Log("[SHRINE] Technique Restoration use "+count+"/5");
            if(count>=5)
            {
                ShrineNoseBleed.Start(user,MajorSeconds,MajorIntensity);
                burnoutUntil=now+BurnoutSeconds; // braindamage: stats /3, healing /8, vanilla Hyperfocus, NO domain
                ShrineDomainController.SetCooldown(BurnoutSeconds);
                Debug.Log("[SHRINE] BURNOUT for "+BurnoutSeconds.ToString("F0")+"s");
            }
            else if(count>=2)
                ShrineNoseBleed.Start(user,MinorSeconds,MinorIntensity);
            return true;
        }
    }
}
