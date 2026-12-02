using ThunderRoad;
using UnityEngine;
namespace ShrineNomad {
 public sealed class ShrineIncarnationSpell : SpellCastCharge {
   private ShrineIncarnationSelectionDriver driver; private ShrineFallenOpenHandPose pose;
   private bool wasDown,armed=true; private float previousDistance=10f,lastToggle=-10f; private int lastFrame=-1;
   public override void Load(SpellCaster caster) {
     base.Load(caster); if(!caster)return;
     if(driver)Object.Destroy(driver);if(pose){pose.Release();Object.Destroy(pose);}
     wasDown=false;armed=true;previousDistance=10f;
     driver=caster.gameObject.AddComponent<ShrineIncarnationSelectionDriver>();driver.Bind(this,caster);
     pose=caster.gameObject.AddComponent<ShrineFallenOpenHandPose>();
   }
   public override void Fire(bool active) {}
   public override void FireAxis(float axis) {}
   public override void UpdateCaster() {SelectedTick();}
   internal void SelectedTick() {
     if(spellCaster==null || !object.ReferenceEquals(spellCaster.spellInstance,this)) {
       wasDown=false;armed=true;previousDistance=10f;if(pose)pose.Release();return;
     }
     if(lastFrame==Time.frameCount)return;lastFrame=Time.frameCount;
     RagdollHand hand=spellCaster.ragdollHand;
     if(!hand||!hand.playerHand||hand.playerHand.controlHand==null)return;
     if(pose)pose.Request(hand,!hand.grabbedHandle);
     // Same rule as the other techniques: wheel selection, a held item or telekinesis blocks the toggle.
     if(ShrineInputGuard.Blocked(hand)){wasDown=hand.playerHand.controlHand.useAxis>0.24f;previousDistance=10f;armed=true;return;}
     float axis=Mathf.Clamp01(hand.playerHand.controlHand.useAxis);
     bool down=axis>=0.72f;float now=Time.unscaledTime;
     if(down && !wasDown && now-lastToggle>0.8f)Toggle(now);
     wasDown=axis>0.24f;
     Camera cam=Camera.main;
     if(!cam||hand.grabbedHandle){previousDistance=10f;armed=true;return;}
     Vector3 toFace=cam.transform.position-hand.playerHand.transform.position;
     float distance=toFace.magnitude;
     bool facing=distance>0.001f && hand.PalmDir.sqrMagnitude>0.25f &&
       Vector3.Dot(hand.PalmDir.normalized,toFace.normalized)>0.5f;
     if(distance>0.32f)armed=true;
     if(armed&&facing&&distance<0.19f&&previousDistance>distance+0.008f&&now-lastToggle>0.8f){Toggle(now);armed=false;}
     previousDistance=distance;
   }
   private void Toggle(float now){lastToggle=now;ShrineRuntime.ToggleIncarnation();}
   public override void Unload(){if(pose){pose.Release();Object.Destroy(pose);}if(driver)Object.Destroy(driver);pose=null;driver=null;base.Unload();}
 }
 public sealed class ShrineIncarnationSelectionDriver:MonoBehaviour {
   private ShrineIncarnationSpell spell;private SpellCaster caster;
   internal void Bind(ShrineIncarnationSpell value,SpellCaster sc){spell=value;caster=sc;}
   private void Update(){if(spell!=null&&caster)spell.SelectedTick();}
 }
}
