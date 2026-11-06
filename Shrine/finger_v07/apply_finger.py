from pathlib import Path
import re
root=Path("Shrine/src/src")
shared=root/"Shared"
original=Path("Shrine/finger_v07_saved")
assert (original/"ShrineFingerVisual.cs").is_file(), "Finger visual missing from restored historical source"
(shared/"ShrineFingerVisual.cs").write_text((original/"ShrineFingerVisual.cs").read_text())

runtime=shared/"ShrineRuntime.cs"
s=runtime.read_text()
needle="   public static bool IsActive { get; private set; }"
assert s.count(needle)==1
s=s.replace(needle,'''   private const string FingerKey="SHRINE.v07.Fingers.Test";
   public static string ModRoot { get; set; }
   public static int FingerCount { get { return UnityEngine.Mathf.Clamp(UnityEngine.PlayerPrefs.GetInt(FingerKey,0),0,20); } }
   public static bool RegisterConsumedFinger() {
     int before=FingerCount;
     if(before>=20) return false;
     UnityEngine.PlayerPrefs.SetInt(FingerKey,before+1);
     UnityEngine.PlayerPrefs.Save();
     UnityEngine.Debug.Log("[SHRINE FINGERS] Consumed "+before+" -> "+(before+1));
     return true;
   }
'''+needle)
runtime.write_text(s)

grant=shared/"ShrineCombatTestGrant.cs"
s=grant.read_text()
s=s.replace("modRoot=modData.fullPath;","modRoot=modData.fullPath; ShrineRuntime.ModRoot=modRoot;")
needle='     if(!grantedIncarnation)grantedIncarnation=Grant("ShrineIncarnation");'
assert s.count(needle)==1
s=s.replace(needle,'''     if(ShrineRuntime.FingerCount<=0) {
       if(grantedIncarnation) Remove("ShrineIncarnation");
       grantedIncarnation=false;
       if(ShrineRuntime.IsActive) ShrineRuntime.Reset();
     } else if(!grantedIncarnation) grantedIncarnation=Grant("ShrineIncarnation");''')
grant.write_text(s)

# The previously Quest-displayed model importer is reused verbatim.
# The game's edible module handles the hold-to-eat timer; only count after player-mouth callback.
(shared/"ShrineFingerEdible.cs").write_text("""using System;
using ThunderRoad;
using UnityEngine;
namespace ShrineNomad {
 [Serializable]
 public sealed class ShrineFingerEdible : ItemModuleEdible {
   public override void OnItemLoaded(Item item) {
     base.OnItemLoaded(item);
     if(!item) return;
     try {
       string root=ShrineRuntime.ModRoot;
       if(!string.IsNullOrEmpty(root))
         ShrineFingerVisual.Apply(item,System.IO.Path.Combine(root,"Assets/Shrine_Sukuna_Finger.obj"));
     } catch(Exception e){Debug.LogWarning("[SHRINE FINGERS] Visual: "+e.Message);}
   }
   public override void OnMouthTouch(Item item, CreatureMouthRelay relay) {
     try {
       if(!item || !relay || Player.local==null || Player.local.creature==null ||
           Player.local.creature.mouthRelay!=relay) return;
       ShrineFingerConsumed flag=item.GetComponent<ShrineFingerConsumed>();
       if(flag!=null && flag.consumed) return;
       if(flag==null) flag=item.gameObject.AddComponent<ShrineFingerConsumed>();
       if(!ShrineRuntime.RegisterConsumedFinger()) {
         Debug.Log("[SHRINE FINGERS] At 20 fingers; item not consumed");
         return;
       }
       flag.consumed=true;
       item.Despawn();
     } catch(Exception e) { Debug.LogError("[SHRINE FINGERS] Consume: "+e); }
   }
 }
 internal sealed class ShrineFingerConsumed : MonoBehaviour { public bool consumed; }
}
""")
assert "RegisterConsumedFinger" in (shared/"ShrineFingerEdible.cs").read_text()
print("v0.7: persistent 0-20 test counter, consumption, retained Quest finger visual and finger-gated The Fallen")
