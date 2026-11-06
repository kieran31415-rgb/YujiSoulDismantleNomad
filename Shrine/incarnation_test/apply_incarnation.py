from pathlib import Path
import re
root=Path("Shrine/src/src")
shared=root/"Shared"; effects=root/"Dismantle/Effects"
runtime=shared/"ShrineRuntime.cs"
runtime.write_text("""namespace ShrineNomad {
 internal static class ShrineRuntime {
   public static bool IsActive { get; private set; }
   public static bool CanWeak { get { return IsActive; } }
   public static bool CanStrong { get { return IsActive; } }
   public static bool CanStrongDismantle { get { return IsActive; } }
   public static void ToggleIncarnation() { IsActive=!IsActive; UnityEngine.Debug.Log("[SHRINE FALLEN] "+(IsActive?"ON":"OFF")); }
   public static void Reset() { IsActive=false; }
 }
}
""")
(shared/"ShrineCombatTestGrant.cs").write_text("""using System;
using ThunderRoad;
using UnityEngine;
namespace ShrineNomad {
 public sealed class ShrineCombatTestGrant : ThunderScript {
   private Creature player; private float nextSync,nextIcons;
   private bool grantedIncarnation,grantedCleave,grantedDismantle; private bool? previous;
   private string modRoot;
   public override void ScriptLoaded(ModManager.ModData modData) { base.ScriptLoaded(modData); ShrineRuntime.Reset(); modRoot=modData.fullPath; }
   public override void ScriptUpdate() {
     base.ScriptUpdate();
     if(Time.unscaledTime>=nextIcons) { nextIcons=Time.unscaledTime+2f; ShrineSpellIcons.Apply(modRoot); }
     Creature current=Player.local==null?null:Player.local.creature;
     if(player!=current) { player=current; ShrineRuntime.Reset(); grantedIncarnation=grantedCleave=grantedDismantle=false; previous=null; nextSync=0f; }
     if(!player || Time.unscaledTime<nextSync)return;
     nextSync=Time.unscaledTime+0.35f;
     if(!grantedIncarnation)grantedIncarnation=Grant("ShrineIncarnation");
     bool active=ShrineRuntime.IsActive;
     if(previous!=active) {
       previous=active;
       if(!active) { Remove("CleaveNomad");Remove("ShrineDismantle");grantedCleave=grantedDismantle=false; }
     }
     if(active) {
       if(!grantedCleave)grantedCleave=Grant("CleaveNomad");
       if(!grantedDismantle)grantedDismantle=Grant("ShrineDismantle");
     }
   }
   private bool Grant(string id) { try { return player.TryAddSkill(id); } catch(Exception e) {Debug.LogWarning("[SHRINE FALLEN] Grant "+id+": "+e.Message);return false;} }
   private void Remove(string id) { try {player.TryRemoveSkill(id);}catch(Exception e){Debug.LogWarning("[SHRINE FALLEN] Remove "+id+": "+e.Message);} }
 }
}
""")
(shared/"ShrineIncarnationSpell.cs").write_text("""using ThunderRoad;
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
""")
# Reuse v5 known-working hand pose implementation; fully relaxed rather than index curl.
p=(root/"Cleave/Hand/CleaveCastingHandPose.cs").read_text()
p=p.replace("namespace CleaveNomad","namespace ShrineNomad").replace("CleaveCastingHandPose","ShrineFallenOpenHandPose")
p=re.sub(r'0\.(?:16|13|065|18)f \* blend','0f * blend',p)
(shared/"ShrineFallenOpenHandPose.cs").write_text(p)
# Reuse Quest-tested icon mesh renderer and tested correction for reverse-U mapping.
p=(effects/"ShrineDismantleWheelIcon.cs").read_text()
p=p.replace("ShrineDismantleWheelIcon","ShrineFallenWheelIcon")
p=p.replace("Dismantle","Fallen").replace("dismantle","fallen")
p=p.replace('displayed=="Fallen" || displayed=="Fallen (Weak / Strong)"','displayed=="The Fallen"')
p=p.replace('return id=="ShrineFallen" || id=="SpellShrineFallen";','return id=="ShrineIncarnation" || id=="SpellShrineIncarnation";')
p=re.sub(r'\s*if \(!ShrineRuntime.CanWeak\)\s*\{[^{}]*?return;\s*\}', '',p, count=1)
(effects/"ShrineFallenWheelIcon.cs").write_text(p)
p=(shared/"ShrineSpellIcons.cs").read_text()
p=p.replace("private static Sprite cleave, dismantle;","private static Sprite cleave, dismantle, fallen;")
p=p.replace("private static bool loggedCleave, loggedDismantle;","private static bool loggedCleave, loggedDismantle, loggedFallen;")
p=p.replace("private static bool errorCleave, errorDismantle;","private static bool errorCleave, errorDismantle, errorFallen;")
p=p.replace('Register("SpellCleaveNomad", cleave, ref loggedCleave);','if(!fallen) fallen=Load(root,"Fallen",ref errorFallen);\n            Register("SpellShrineIncarnation",fallen,ref loggedFallen);\n            Register("SpellCleaveNomad", cleave, ref loggedCleave);')
(shared/"ShrineSpellIcons.cs").write_text(p)
assert (shared/"ShrineIncarnationSpell.cs").is_file()
print("Applied Incarnation gating and spell source to v5")
