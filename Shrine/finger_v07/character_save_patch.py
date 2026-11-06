from pathlib import Path
root=Path("Shrine/src/src/Shared")
p=root/"ShrineRuntime.cs"
s=p.read_text()
a=s.index('   private const string FingerKey=')
b=s.index('   public static bool IsActive',a)
s=s[:a]+'''   // v0.7.1 deliberately does not migrate the old global test count.
   // Fail closed if the active character's persistent save ID is unavailable:
   // never attribute fingers to a different character or a shared PlayerPrefs key.
   private const string FingerPrefix="SHRINE.v071.CharacterFingers.";
   private static string lastResolvedKey;
   public static string ModRoot { get; set; }
   public static int FingerCount {
     get {
       string key=CharacterFingerKey();
       return key==null ? 0 : UnityEngine.Mathf.Clamp(UnityEngine.PlayerPrefs.GetInt(key,0),0,20);
     }
   }
   public static bool RegisterConsumedFinger() {
     string key=CharacterFingerKey();
     if(key==null) {
       UnityEngine.Debug.LogWarning("[SHRINE FINGERS] No character save identity: refusing consumption");
       return false;
     }
     int before=UnityEngine.Mathf.Clamp(UnityEngine.PlayerPrefs.GetInt(key,0),0,20);
     if(before>=20)return false;
     UnityEngine.PlayerPrefs.SetInt(key,before+1);
     UnityEngine.PlayerPrefs.Save();
     UnityEngine.Debug.Log("[SHRINE FINGERS] Character "+key+" consumed "+before+" -> "+(before+1));
     return true;
   }
   private static string CharacterFingerKey() {
     var player=ThunderRoad.Player.local;
     if(player==null)return null;
     object data=null;
     // The game's persistent character save object, NOT the CreatureData template.
     foreach(string member in new[]{"characterData","playerCharacterData","currentCharacterData","characterSaveData"}) {
       data=ReadMember(player,member);
       if(data!=null && data.GetType().Name.IndexOf("PlayerCharacterData",System.StringComparison.OrdinalIgnoreCase)>=0)break;
       data=null;
     }
     if(data==null && player.creature!=null) {
       foreach(string member in new[]{"playerCharacterData","characterData"}) {
         data=ReadMember(player.creature,member);
         if(data!=null && data.GetType().Name.IndexOf("PlayerCharacterData",System.StringComparison.OrdinalIgnoreCase)>=0)break;
         data=null;
       }
     }
     if(data==null) {
       if(lastResolvedKey!="MISSING") {
         UnityEngine.Debug.LogWarning("[SHRINE FINGERS] PlayerCharacterData unavailable; no global fallback");
         lastResolvedKey="MISSING";
       }
       return null;
     }
     foreach(string member in new[]{"id","Id","ID","saveId","saveID","characterId","guid","Guid"}) {
       object value=ReadMember(data,member);
       if(value==null)continue;
       string identity=value.ToString();
       if(System.String.IsNullOrEmpty(identity))continue;
       string key=FingerPrefix+System.Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(identity))
         .TrimEnd('=').Replace('+','-').Replace('/','_');
       if(key!=lastResolvedKey) {
         UnityEngine.Debug.Log("[SHRINE FINGERS] Character-specific save bound; count="+
           UnityEngine.PlayerPrefs.GetInt(key,0));
         lastResolvedKey=key;
       }
       return key;
     }
     if(lastResolvedKey!="MISSING_ID") {
       UnityEngine.Debug.LogWarning("[SHRINE FINGERS] Character save has no persistent ID; no global fallback");
       lastResolvedKey="MISSING_ID";
     }
     return null;
   }
   private static object ReadMember(object target,string name) {
     if(target==null)return null;
     try {
       var type=target.GetType();
       const System.Reflection.BindingFlags flags=System.Reflection.BindingFlags.Instance |
         System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic;
       var prop=type.GetProperty(name,flags);
       if(prop!=null && prop.GetIndexParameters().Length==0)return prop.GetValue(target,null);
       var field=type.GetField(name,flags);
       if(field!=null)return field.GetValue(target);
     } catch(System.Exception e) {
       UnityEngine.Debug.LogWarning("[SHRINE FINGERS] Character identity lookup: "+e.Message);
     }
     return null;
   }
'''+s[b:]
p.write_text(s)
assert 'SHRINE.v071.CharacterFingers.' in s
assert 'SHRINE.v07.Fingers.Test' not in s
print("v0.7.1 character-specific keys, no global fallback, clean test counter")
