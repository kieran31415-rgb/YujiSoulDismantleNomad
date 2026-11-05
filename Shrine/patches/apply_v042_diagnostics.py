#!/usr/bin/env python3
"""Apply v0.4.2 consumption/audio diagnostics over v0.4.1 source."""
from pathlib import Path
import sys
root=Path(sys.argv[1]) if len(sys.argv)>1 else Path("Shrine/src")
def edit(name, changes):
 p=root/name;s=p.read_text()
 for old,new in changes:
  if s.count(old)!=1:raise RuntimeError(f"{name}: expected one anchor, got {s.count(old)}: {old[:70]}")
  s=s.replace(old,new,1)
 p.write_text(s)
edit("ShrineFingerEdible.cs",[
 ("using ThunderRoad;","using System;\nusing ThunderRoad;"),
 ('''            if (item != null && !string.IsNullOrEmpty(ShrineRuntime.ModRoot))
                ShrineFingerVisual.Apply(item,System.IO.Path.Combine(ShrineRuntime.ModRoot,"Assets/Shrine_Sukuna_Finger.obj"));''',
 '''            if (item == null) return;
            try {
                string root=ShrineRuntime.ModRoot;
                if (!string.IsNullOrEmpty(root))
                    ShrineFingerVisual.Apply(item,System.IO.Path.Combine(root,"Assets/Shrine_Sukuna_Finger.obj"));
            } catch(Exception e) { Debug.LogWarning("[SHRINE] Finger visual on load: "+e.Message); }
            Debug.Log("[SHRINE] Finger item loaded id="+item.itemId);'''),
 ('''            if (!item || !mouthRelay || Player.local == null ||
                Player.local.creature == null ||
                Player.local.creature.mouthRelay != mouthRelay) return;
            ShrineFingerConsumed flag = item.GetComponent<ShrineFingerConsumed>();
            if (flag && flag.consumed) return;
            if (flag == null) flag = item.gameObject.AddComponent<ShrineFingerConsumed>();
            if (!ShrineRuntime.RegisterConsumedFinger()) return;
            flag.consumed = true;
            item.Despawn();''',
 '''            try {
                if (!item) { Debug.LogWarning("[SHRINE] OnMouthTouch: item null"); return; }
                if (!mouthRelay) { Debug.LogWarning("[SHRINE] OnMouthTouch: mouthRelay null"); return; }
                if (Player.local==null || Player.local.creature==null)
                { Debug.LogWarning("[SHRINE] OnMouthTouch: player creature missing"); return; }
                if (Player.local.creature.mouthRelay != mouthRelay) return;
                ShrineFingerConsumed flag=item.GetComponent<ShrineFingerConsumed>();
                if (flag && flag.consumed) { Debug.Log("[SHRINE] OnMouthTouch: already consumed"); return; }
                if (flag==null) flag=item.gameObject.AddComponent<ShrineFingerConsumed>();
                bool registered=ShrineRuntime.RegisterConsumedFinger();
                if (!registered) {
                    bool cap=ShrineRuntime.FingerCount>=ShrineProgression.MaxFingers;
                    Debug.LogWarning("[SHRINE] OnMouthTouch: registration rejected; "+(cap?"at cap":"finger preserved"));
                    if (!cap) return;
                } else Debug.Log("[SHRINE] OnMouthTouch: finger registered successfully");
                flag.consumed=true;
                try { item.Despawn(); }
                catch(Exception e) {
                    Debug.LogWarning("[SHRINE] item.Despawn failed: "+e.Message);
                    if (item) UnityEngine.Object.Destroy(item.gameObject);
                }
            } catch(Exception e) { Debug.LogError("[SHRINE] OnMouthTouch exception: "+e); }''')])
edit("ShrineRuntime.cs",[
 ('''            if (current==null || current.state==null || current.state.Fingers>=20) return false;
            int before=current.state.Fingers;
            if (!current.state.ConsumeFinger()) return false;
            if (before==0)
            {
                // Consume once; never replay on fingers 2..20 or after reload.
                if (!current.developerMode) PlayerPrefs.SetInt(FirstPlayedKey,1);
                current.firstAudioStarted=false;
                current.StartFirstFingerAudio();
            }
            current.Persist();
            Debug.Log("[SHRINE] Finger consumed: " + current.state.Fingers);
            return true;''',
 '''            if (current==null) { Debug.LogWarning("[SHRINE] RegisterConsumedFinger: runtime null"); return false; }
            if (current.state==null) { Debug.LogWarning("[SHRINE] RegisterConsumedFinger: state null"); return false; }
            if (current.state.Fingers>=ShrineProgression.MaxFingers) {
                Debug.Log("[SHRINE] RegisterConsumedFinger: max fingers"); return false;
            }
            int before=current.state.Fingers;
            if (!current.state.ConsumeFinger()) {
                Debug.LogWarning("[SHRINE] RegisterConsumedFinger: ConsumeFinger returned false"); return false;
            }
            Debug.Log("[SHRINE] Finger consumed: "+before+" -> "+current.state.Fingers+
                " (awakening="+current.state.Awakening+", remaining="+current.state.RemainingSeconds.ToString("F1")+"s)");
            if (before==0) {
                current.firstAudioStarted=false;
                current.StartFirstFingerAudio();
                if (!current.developerMode) PlayerPrefs.SetInt(FirstPlayedKey,1);
            }
            current.Persist();
            try { current.UpdateShrineSpellOwnership(); }
            catch(Exception e) { Debug.LogWarning("[SHRINE] Immediate ownership pass: "+e.Message); }
            current.nextCleaveSync=Time.unscaledTime+0.35f;
            return true;'''),
 ('''            if (firstAudioStarted) return;
            EnsureAudio();
            if (audio) { audio.PlayAwakening(); firstAudioStarted=true; }''',
 '''            if (firstAudioStarted) { Debug.Log("[SHRINE] Heartbeat already started"); return; }
            EnsureAudio();
            if (audio==null) { Debug.LogWarning("[SHRINE] Heartbeat: no audio component"); return; }
            if (!audio.HasAwakeningClip) { Debug.LogWarning("[SHRINE] Heartbeat: WAV failed to load"); return; }
            audio.PlayAwakening();
            firstAudioStarted=true;
            Debug.Log("[SHRINE] Awakening heartbeat requested; isPlaying="+audio.IsPlaying);'''),
 ('''            Creature p=Player.local==null ? null : Player.local.creature;
            if (!p) return;
            if (audio && audio.gameObject != p.gameObject) { UnityEngine.Object.Destroy(audio); audio=null; }
            if (!audio)
            {
                audio=p.gameObject.AddComponent<ShrineWaveAudio>();
                audio.Init(modPath);
            }''',
 '''            Creature p=Player.local==null ? null : Player.local.creature;
            if (!p) { Debug.LogWarning("[SHRINE] EnsureAudio: no player creature"); return; }
            if (audio && audio.gameObject != p.gameObject) { UnityEngine.Object.Destroy(audio); audio=null; }
            if (!audio) {
                audio=p.gameObject.AddComponent<ShrineWaveAudio>();
                audio.Init(modPath);
                Debug.Log("[SHRINE] Audio attached; available="+audio.Available);
            }''')])
edit("ShrineWaveAudio.cs",[
 ('''        internal bool Available { get { return audioSource != null; } }''',
 '''        internal bool Available { get { return audioSource != null; } }
        internal bool HasAwakeningClip { get { return awakening != null; } }
        internal bool IsPlaying { get { return audioSource != null && audioSource.isPlaying; } }'''),
 ('''            awakening = ReadWav(Path.Combine(modPath, "Sounds/SHRINE_heartbeat_approved_8s.wav"));
            whoosh = ReadWav(Path.Combine(modPath, "Sounds/SHRINE_airhop_whoosh.wav"));''',
 '''            string path=Path.Combine(modPath,"Sounds/SHRINE_heartbeat_approved_8s.wav");
            awakening=ReadWav(path);
            whoosh=ReadWav(Path.Combine(modPath,"Sounds/SHRINE_airhop_whoosh.wav"));
            Debug.Log("[SHRINE] Audio init: awakeningClip="+(awakening!=null)+
                " whooshClip="+(whoosh!=null)+" path="+path);'''),
 ('''        internal void PlayAwakening() { if (audioSource && awakening) audioSource.PlayOneShot(awakening, 1f); }''',
 '''        internal void PlayAwakening() {
            if (!audioSource) { Debug.LogWarning("[SHRINE] PlayAwakening: AudioSource missing"); return; }
            if (!awakening) { Debug.LogWarning("[SHRINE] PlayAwakening: clip missing"); return; }
            audioSource.PlayOneShot(awakening,1f);
            Debug.Log("[SHRINE] PlayAwakening: isPlaying="+audioSource.isPlaying+
                " clipLength="+awakening.length.ToString("F2"));
        }''')])
print("v0.4.2 diagnostics applied")
