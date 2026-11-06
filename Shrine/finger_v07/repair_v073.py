from pathlib import Path
root=Path("Shrine/src/src/Shared")
p=root/"ShrineRuntime.cs"
s=p.read_text()
start=s.index('   private static string CharacterFingerKey() {')
end=s.index('   private static object ReadMember(',start)
replacement='''   private static string CharacterFingerKey() {
     var player=ThunderRoad.Player.local;
     if(player==null)return null;
     object data=null;
     // Find actual persistent save data, including nesting through character
     // manager; v0.7.1 only tried four guessed direct Player members.
     string[] roots={"characterData","playerCharacterData","currentCharacterData",
       "characterSaveData","character","currentCharacter","saveData",
       "playerData","characterManager","characterSelection"};
     foreach(string member in roots) {
       object candidate=ReadMember(player,member);
       if(candidate==null)continue;
       data=FindCharacterData(candidate,0);
       if(data!=null)break;
     }
     if(data==null && player.creature!=null)
       data=FindCharacterData(player.creature,0);
     if(data==null) {
       if(lastResolvedKey!="MISSING") {
         UnityEngine.Debug.LogWarning("[SHRINE FINGERS] No persistent PlayerCharacterData; finger NOT consumed. Please provide Quest log.");
         lastResolvedKey="MISSING";
       }
       return null;
     }
     foreach(string member in new[]{"id","Id","ID","saveId","saveID","characterId",
       "characterID","guid","Guid","characterGuid","saveGuid","fileName","filename"}) {
       object value=ReadMember(data,member);
       if(value==null)continue;
       string identity=value.ToString();
       if(System.String.IsNullOrEmpty(identity) || identity=="0")continue;
       string key=FingerPrefix+System.Convert.ToBase64String(
         System.Text.Encoding.UTF8.GetBytes(identity)).TrimEnd('=').Replace('+','-').Replace('/','_');
       if(key!=lastResolvedKey) {
         UnityEngine.Debug.Log("[SHRINE FINGERS] Character key resolved; saved count="+
           UnityEngine.PlayerPrefs.GetInt(key,0));
         lastResolvedKey=key;
       }
       return key;
     }
     if(lastResolvedKey!="MISSING_ID") {
       UnityEngine.Debug.LogWarning("[SHRINE FINGERS] PlayerCharacterData found but no persistent ID; finger NOT consumed.");
       lastResolvedKey="MISSING_ID";
     }
     return null;
   }
   private static object FindCharacterData(object obj,int depth) {
     if(obj==null || depth>3)return null;
     var t=obj.GetType();
     if(t.Name.IndexOf("PlayerCharacterData",System.StringComparison.OrdinalIgnoreCase)>=0)
       return obj;
     foreach(string member in new[]{"characterData","playerCharacterData",
       "currentCharacterData","characterSaveData","data","saveData",
       "character","currentCharacter","playerData","characterManager"}) {
       object next=ReadMember(obj,member);
       if(next==null || System.Object.ReferenceEquals(next,obj))continue;
       if(next.GetType().IsPrimitive || next is string)continue;
       object found=FindCharacterData(next,depth+1);
       if(found!=null)return found;
     }
     return null;
   }
'''
s=s[:start]+replacement+s[end:]
p.write_text(s)
p=root/"ShrineFingerEdible.cs"
s=p.read_text()
start=s.index('   public override void OnMouthTouch(')
end=s.index('\n }\n internal sealed class ShrineFingerConsumed',start)
s=s[:start]+'''   public override void OnMouthTouch(Item item, CreatureMouthRelay relay) {
     // This is invoked only after the game's edible mouth-contact detection.
     // The old strict relay reference-equality check could silently reject
     // legitimate player mouth contacts on Quest. Never use proximity alone.
     try {
       if(!item || Player.local==null || Player.local.creature==null)return;
       if(relay==null) {
         Debug.LogWarning("[SHRINE FINGERS] Mouth callback had no relay");
         return;
       }
       ShrineFingerConsumed flag=item.GetComponent<ShrineFingerConsumed>();
       if(flag!=null && flag.consumed)return;
       // Check whether the relay belongs to the local player, not whether
       // the game happened to expose the same wrapper reference instance.
       if(Player.local.creature.mouthRelay!=relay &&
          !relay.transform.IsChildOf(Player.local.creature.transform)) {
         Debug.LogWarning("[SHRINE FINGERS] Rejected non-player mouth relay");
         return;
       }
       if(!ShrineRuntime.RegisterConsumedFinger()) {
         Debug.LogWarning("[SHRINE FINGERS] Mouth detected but count not saved (20/20 or missing save ID)");
         return;
       }
       if(flag==null)flag=item.gameObject.AddComponent<ShrineFingerConsumed>();
       flag.consumed=true;
       Debug.Log("[SHRINE FINGERS] Mouth contact accepted; item despawning");
       item.Despawn();
     } catch(Exception e) { Debug.LogError("[SHRINE FINGERS] Consume: "+e); }
   }'''+s[end:]
p.write_text(s)
print("v0.7.3: expanded save identity resolution and relaxed mouth relay instance check; fail-closed diagnostics")
