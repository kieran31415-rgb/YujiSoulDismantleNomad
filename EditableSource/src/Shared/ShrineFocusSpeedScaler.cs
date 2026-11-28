using System;
using System.Collections.Generic;
using System.Reflection;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// While Hyperfocus slows the world, the player's own kick animation timers and
    /// hand open/close (finger) speeds would be slowed with it. This scales those
    /// native numbers by the time scale so they run on the player's clock.
    /// Reflection by field name keeps it safe across SDK builds; any field that is
    /// not found is skipped. Originals are always restored.
    /// </summary>
    internal static class ShrineFocusSpeedScaler
    {
        private sealed class Slot{internal object target;internal FieldInfo field;internal float original;internal bool inverse;}
        private static readonly List<Slot> slots=new List<Slot>();
        private static Creature bound;
        private static bool logged;
        private static readonly string[] KickDurations={"kickExtendDuration","kickReturnDuration","kickStayDuration"};
        private static readonly string[] HandSpeeds={"openCloseSpeed","fingerSpeed","ragdollDataFingerSpeed"};
        private const BindingFlags Flags=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.DeclaredOnly;

        internal static void Apply(Creature owner,float scale)
        {
            if(!owner)return;
            scale=Mathf.Clamp(scale,.01f,1f);
            if(bound!=owner||slots.Count==0){Restore();Collect(owner);}
            foreach(Slot slot in slots)
            {
                try{slot.field.SetValue(slot.target,slot.original*(slot.inverse?1f/scale:scale));}
                catch(Exception){}
            }
        }
        internal static void Restore()
        {
            foreach(Slot slot in slots)
            {
                try{slot.field.SetValue(slot.target,slot.original);}catch(Exception){}
            }
            slots.Clear();bound=null;
        }
        private static void Collect(Creature owner)
        {
            bound=owner;
            Player p=Player.local;
            if(p!=null && p.creature==owner)
            {
                Add(p.footLeft,KickDurations,false);Add(p.footRight,KickDurations,false);
            }
            // The finger close/open speed the pose code really uses: creature.data.ragdollData.fingerSpeed,
            // multiplied by game-scaled delta time. Scaled up by 1/slow-down it closes at normal speed.
            try{if(owner.data!=null && owner.data.ragdollData!=null)Add(owner.data.ragdollData,new[]{"fingerSpeed"},true);}
            catch(Exception){}
            foreach(RagdollHand hand in new RagdollHand[]{owner.handLeft,owner.handRight})
            {
                if(!hand)continue;
                Add(hand,HandSpeeds,true);Add(hand.poser,HandSpeeds,true);
                AddMatching(hand);AddMatching(hand.poser);
                if(hand.playerHand!=null)
                {
                    Add(hand.playerHand,HandSpeeds,true);Add(hand.playerHand.controlHand,HandSpeeds,true);
                    AddMatching(hand.playerHand);AddMatching(hand.playerHand.controlHand);
                }
            }
            if(!logged)
            {
                logged=true;
                int hands=0;
                foreach(Slot s in slots)if(s.inverse)hands++;
                Debug.Log("[SHRINE] Hyperfocus speed scaler found "+slots.Count+" fields ("+hands+" hand/finger)");
                foreach(Slot s in slots)
                    Debug.Log("[SHRINE]   scaled "+s.target.GetType().Name+"."+s.field.Name+"="+s.original+(s.inverse?" (hand)":" (kick)"));
            }
        }
        // Finger/pose/grip/open/close speed-like floats, found by name, so hand closing keeps
        // its normal real-time speed even if the exact native field name differs by build.
        private static readonly string[] Speedy={"speed","lerp","rate"};
        private static readonly string[] Handy={"finger","pose","grip","open","close","curl"};
        private static void AddMatching(object target)
        {
            if(target==null)return;
            for(Type t=target.GetType();t!=null && t!=typeof(object) && t.Namespace!="UnityEngine";t=t.BaseType)
                foreach(FieldInfo f in t.GetFields(Flags))
                {
                    if(f.FieldType!=typeof(float)||f.IsLiteral||f.IsInitOnly)continue;
                    string n=f.Name.ToLowerInvariant();
                    bool speedy=false,handy=false;
                    foreach(string s in Speedy)if(n.Contains(s)){speedy=true;break;}
                    foreach(string h in Handy)if(n.Contains(h)){handy=true;break;}
                    if(!speedy||!handy)continue;
                    float v=(float)f.GetValue(target);
                    if(v<=0f||v>1000f)continue;
                    bool dup=false;
                    foreach(Slot s in slots)if(s.target==target&&s.field==f){dup=true;break;}
                    if(!dup)slots.Add(new Slot{target=target,field=f,original=v,inverse=true});
                }
        }
        private static void Add(object target,string[] names,bool inverse)
        {
            if(target==null)return;
            for(Type t=target.GetType();t!=null && t!=typeof(object);t=t.BaseType)
                foreach(string name in names)
                {
                    FieldInfo f=t.GetField(name,Flags);
                    if(f==null||f.FieldType!=typeof(float))continue;
                    bool dup=false;
                    foreach(Slot s in slots)if(s.target==target&&s.field==f){dup=true;break;}
                    if(dup)continue;
                    slots.Add(new Slot{target=target,field=f,original=(float)f.GetValue(target),inverse=inverse});
                }
        }
    }
}
