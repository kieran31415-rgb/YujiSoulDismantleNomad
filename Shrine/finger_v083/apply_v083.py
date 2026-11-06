"""Restore functional finger progression on top of current combat and icons."""
from pathlib import Path
import shutil, json
def source():
    root=Path("Shrine/src/src")
    shared=root/"Shared"
    saved=Path("Shrine/finger_v083_saved")
    for name in ("ShrineFingerVisual.cs","ShrineFingerEdible.cs","ShrineRuntime.cs"):
        assert (saved/name).exists(),f"Missing pre-combat finger implementation: {name}"
        shutil.copy2(saved/name,shared/name)
    runtime=shared/"ShrineRuntime.cs"
    s=runtime.read_text()
    assert "CharacterFingerKey()" in s and "RegisterConsumedFinger()" in s
    assert "SHRINE.v071.CharacterFingers." in s
    # Preserve character-bound progress. If the game's character save identity
    # cannot be found on standalone Quest, use a clearly logged profile fallback
    # rather than silently refuse to consume the item forever.
    s=s.replace('''       return null;
         }
         foreach(string member in new[]{"id"''','''       return ProfileFallbackKey();
         }
         foreach(string member in new[]{"id"''')
    needle='''     return null;
       }
       private static object FindCharacterData('''
    assert needle in s
    s=s.replace(needle,'''     return ProfileFallbackKey();
       }
       private static string ProfileFallbackKey() {
         const string key="SHRINE.v083.ProfileFingers";
         if(lastResolvedKey!=key) {
           UnityEngine.Debug.LogWarning("[SHRINE FINGERS] Quest character save ID unavailable; using device-profile progression for this test, not per-character saves");
           lastResolvedKey=key;
         }
         return key;
       }
       private static object FindCharacterData(''')
    assert '   public static bool IsActive { get; private set; }' in s
    s=s.replace('''   public static bool CanWeak { get { return IsActive; } }''','''   public static bool CanWeak { get { return IsActive && FingerCount>0; } }''')
    s=s.replace('''   public static bool CanStrong { get { return IsActive; } }''','''   public static bool CanStrong { get { return IsActive && FingerCount>0; } }''')
    s=s.replace('''   public static bool CanStrongDismantle { get { return IsActive; } }''','''   public static bool CanStrongDismantle { get { return IsActive && FingerCount>0; } }''')
    assert "IsActive=!IsActive;" in s
    s=s.replace("IsActive=!IsActive;","if(FingerCount<1) { UnityEngine.Debug.LogWarning(\"[SHRINE FINGERS] One finger required for Incarnation\"); return; } IsActive=!IsActive;")
    needle="   public static bool IsActive { get; private set; }"
    s=s.replace(needle,'''   public static float FingerProgress {
         get { return UnityEngine.Mathf.Clamp01((FingerCount-1)/19f); }
       }
       public static float MovementMultiplier {
         get { return FingerCount<1 ? 1f : UnityEngine.Mathf.Lerp(1.20f,1.75f,FingerProgress); }
       }
       public static float LiftingMultiplier {
         get { return FingerCount<1 ? 1f : UnityEngine.Mathf.Lerp(10f,200f,FingerProgress); }
       }
       public static float StrikingMultiplier {
         get { return FingerCount<1 ? 1f : UnityEngine.Mathf.Lerp(2f,7.5f,FingerProgress); }
       }
       public static float RegenerationSeconds {
         get { return UnityEngine.Mathf.Lerp(8f,1.5f,FingerProgress); }
       }
    '''+needle)
    runtime.write_text(s)
    # Original edible uses on-mouth callback, one-use flag and despawn. It is not
    # replaced by proximity-eating, which would consume items accidentally.
    edible=(shared/"ShrineFingerEdible.cs").read_text()
    assert "OnMouthTouch" in edible and "RegisterConsumedFinger" in edible
    assert "ShrineFingerVisual.Apply" in edible
    gate=shared/"ShrineAbilityGate.cs"
    g=gate.read_text()
    assert 'modRoot = modData != null ? modData.fullPath : null;' in g
    g=g.replace('modRoot = modData != null ? modData.fullPath : null;',
                'modRoot = modData != null ? modData.fullPath : null;\n            ShrineRuntime.ModRoot = modRoot;')
    assert '            bool active = ShrineRuntime.IsActive;' in g
    g=g.replace('''            bool active = ShrineRuntime.IsActive;''','''            int fingers = ShrineRuntime.FingerCount;
                if (fingers < 1 && ShrineRuntime.IsActive) ShrineRuntime.Reset();
                bool active = ShrineRuntime.IsActive && fingers > 0;''')
    assert '            AddSkill("ShrineIncarnation");' in g
    g=g.replace('''            AddSkill("ShrineIncarnation");''','''            if (fingers > 0) AddSkill("ShrineIncarnation");
                else RemoveSkill("ShrineIncarnation");''')
    gate.write_text(g)
    # Powers are runtime-only, character-specific when its identity is available.
    assert (shared/"ShrineIncarnationEffects.cs").is_file()
    print("Finger consumption, 0-20 saved count, finger-locked Fallen and stat curves restored")


def catalog():
    root=Path("build/Shrine")
    finger=json.loads(Path("Shrine/patches/Item_ShrineSukunaFinger_FULL.json").read_text())
    mods=[m for m in finger["modules"] if "ShrineFingerEdible" in m.get("$type","")]
    assert len(mods)==1
    mods[0]["consumeTime"]=0.45
    finger["description"]="Hold at your mouth to consume one of 20 Sukuna fingers. The Fallen unlocks at 1."
    (root/"Items/Item_ShrineFinger.json").write_text(json.dumps(finger,indent=2)+"\n")
    for p in (root/"Spells").glob("*.json"):
        data=json.loads(p.read_text())
        data["isDefaultSkill"]=False
        if data["id"]=="ShrineIncarnation":
            data["castDescription"]="Requires 1 eaten Sukuna finger. Incarnation grants Cleave, Dismantle and scaling regeneration/strength."
        p.write_text(json.dumps(data,indent=2)+"\n")
    assert len(list((root/"Items").glob("*.json")))==4
    print("Finger consumable in catalog, all spells progress-gated (no default unlocks)")
if __name__=="__main__":
    import sys
    assert sys.argv[1] in ("source","catalog")
    if sys.argv[1]=="source":source()
    else:catalog()
