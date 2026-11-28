using ThunderRoad;
using UnityEngine;
namespace ShrineNomad
{
    // Dedicated five-second Soul Transfer spell. This only ARMS extraction.
    // The player must physically grip and rip their RIGHT index finger with
    // the LEFT hand. No old both-trigger shortcut remains.
    public sealed class ShrineSoulTransferSpell : SpellCastCharge
    {
        private ShrineSoulTransferDriver driver;
        private ShrineFallenOpenHandPose relaxedPose;
        private float startedAt=-1f,nextPulse;
        private bool armedThisHold;
        private bool selectedLeft;
        private int lastFrame=-1;
        public override void Load(SpellCaster caster)
        {
            base.Load(caster);
            if(driver)Object.Destroy(driver);
            if(caster)
            {
                driver=caster.gameObject.AddComponent<ShrineSoulTransferDriver>();
                driver.Bind(this,caster);
                if(caster.ragdollHand)
                {
                    relaxedPose=caster.ragdollHand.GetComponent<ShrineFallenOpenHandPose>();
                    if(!relaxedPose)relaxedPose=caster.ragdollHand.gameObject.AddComponent<ShrineFallenOpenHandPose>();
                }
            }
            startedAt=-1f;armedThisHold=false;
        }
        public override void Fire(bool active){}
        public override void FireAxis(float axis){}
        public override void UpdateCaster(){SelectedTick();}
        internal void SelectedTick()
        {
            if(!spellCaster || !object.ReferenceEquals(spellCaster.spellInstance,this))
            {
                ShrinePermanentIncarnation.ReleaseCharge();
                if(relaxedPose)relaxedPose.Release();
                startedAt=-1f;armedThisHold=false;return;
            }
            if(lastFrame==Time.frameCount)return;lastFrame=Time.frameCount;
            RagdollHand hand=spellCaster.ragdollHand;
            if(!hand || !hand.playerHand || hand.playerHand.controlHand==null)return;
            selectedLeft=hand.side.ToString()=="Left";
            if(!ShrineRuntime.IsActive || !ShrinePermanentIncarnation.CanExtract || hand.grabbedHandle || ShrineInputGuard.Blocked(hand))
            {
                ShrinePermanentIncarnation.ReleaseCharge();
                if(relaxedPose)relaxedPose.Release();
                startedAt=-1f;armedThisHold=false;return;
            }
            float axis=hand.playerHand.controlHand.useAxis;
            if(relaxedPose)relaxedPose.Request(hand,axis>=.78f && !hand.grabbedHandle);
            if(axis<.78f)
            {
                ShrinePermanentIncarnation.ChargeFinger(hand,selectedLeft,0f);
                startedAt=-1f;armedThisHold=false;return;
            }
            float now=Time.unscaledTime;
            if(startedAt<0f){startedAt=now;nextPulse=now;}
            // Only the index finger of THIS spell-casting hand darkens.
            ShrinePermanentIncarnation.ChargeFinger(hand,selectedLeft,
                Mathf.Clamp01((now-startedAt)/5f));
            if(now>=nextPulse)
            {
                nextPulse=now+.24f;
                float strength=.12f+.30f*Mathf.Clamp01((now-startedAt)/5f);
                try{hand.playerHand.controlHand.HapticShort(strength);}catch{}
            }
            if(!armedThisHold && now-startedAt>=5f)
            {
                armedThisHold=ShrinePermanentIncarnation.ArmExtraction(selectedLeft);
                try{hand.playerHand.controlHand.HapticShort(.85f);}catch{}
            }
        }
        public override void Unload()
        {
            if(driver)Object.Destroy(driver);
            if(relaxedPose)relaxedPose.Release();
            ShrinePermanentIncarnation.ReleaseCharge();
            driver=null;startedAt=-1f;armedThisHold=false;
            base.Unload();
        }
    }
    public sealed class ShrineSoulTransferDriver:MonoBehaviour
    {
        private ShrineSoulTransferSpell spell;private SpellCaster caster;
        internal void Bind(ShrineSoulTransferSpell s,SpellCaster c){spell=s;caster=c;}
        private void Update(){if(spell!=null&&caster)spell.SelectedTick();}
    }
}
