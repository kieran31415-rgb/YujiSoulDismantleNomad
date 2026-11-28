using ThunderRoad;
using UnityEngine;
namespace ShrineNomad
{
    // Cursed Technique Restoration. Select it on a hand and pull the spell
    // trigger once: ShrineRestoration.Cast does the rest. No charge, no throw.
    public sealed class ShrineTechniqueRestorationSpell : SpellCastCharge
    {
        private ShrineTechniqueRestorationDriver driver;
        private bool wasDown;
        private int lastFrame=-1;
        public override void Load(SpellCaster caster)
        {
            base.Load(caster);
            if(driver)Object.Destroy(driver);
            if(caster)
            {
                driver=caster.gameObject.AddComponent<ShrineTechniqueRestorationDriver>();
                driver.Bind(this,caster);
            }
            wasDown=false;
        }
        public override void Fire(bool active){}
        public override void FireAxis(float axis){}
        public override void UpdateCaster(){SelectedTick();}
        internal void SelectedTick()
        {
            if(!spellCaster || !object.ReferenceEquals(spellCaster.spellInstance,this)){wasDown=false;return;}
            if(lastFrame==Time.frameCount)return;lastFrame=Time.frameCount;
            RagdollHand hand=spellCaster.ragdollHand;
            if(!hand || !hand.playerHand || hand.playerHand.controlHand==null)return;
            bool down=hand.playerHand.controlHand.useAxis>=.78f && !hand.grabbedHandle && !ShrineInputGuard.Blocked(hand);
            if(down && !wasDown)
            {
                Creature user=Player.local?Player.local.creature:null;
                bool ok=ShrineRestoration.Cast(user);
                try{hand.playerHand.controlHand.HapticShort(ok?.9f:.2f);}catch{}
            }
            wasDown=down;
        }
        public override void Unload()
        {
            if(driver)Object.Destroy(driver);
            driver=null;wasDown=false;
            base.Unload();
        }
    }
    public sealed class ShrineTechniqueRestorationDriver:MonoBehaviour
    {
        private ShrineTechniqueRestorationSpell spell;private SpellCaster caster;
        internal void Bind(ShrineTechniqueRestorationSpell s,SpellCaster c){spell=s;caster=c;}
        private void Update(){if(spell!=null&&caster)spell.SelectedTick();}
    }
}
