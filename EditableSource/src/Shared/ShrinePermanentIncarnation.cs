using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    // Native possession exchanges control of two distinct Creature instances.
    // The original body remains in the world with an independent native brain.
    // The save is scoped to PlayerSaveData.ID and is committed only after a verified swap.
    internal sealed class ShrinePermanentIncarnation
    {
        [Serializable]
        private sealed class Identity
        {
            public string ethnicity;
            public string[] wardrobes;
            public string creatureId;
            public float height;
            public Color[] colors;
        }
        [Serializable]
        private sealed class SoulRecord
        {
            public int schema=2;
            public bool complete;
            public string characterId;
            public Identity vessel;
            public Identity original;
        }
        private static readonly BindingFlags Flags=BindingFlags.Public|BindingFlags.NonPublic|BindingFlags.Instance|BindingFlags.Static;
        private const float MouthHold=.75f;
        private const float MouthRadius=.135f;
        private const string FingerPrefab="DaggerCommon";
        private bool extractionLeft;
        private SkinnedMeshRenderer chargingFinger;
        private Mesh chargingMesh;
        private Material chargingMaterial;
        private float chargeOpacity, chargeTarget, chargeLastTick;
        private static ShrinePermanentIncarnation current;
        private readonly Dictionary<SkinnedMeshRenderer,Mesh> originalFingerMeshes=new Dictionary<SkinnedMeshRenderer,Mesh>();
        private readonly List<Mesh> removedFingerMeshes=new List<Mesh>();
        private string characterId,saveFile;
        private SoulRecord record;
        private bool appearanceApplied,invalidRecord;
        private bool playerStateChecked;
        private float repairHandsAt=-1f;
        private float nextWearAudit, nextAppearanceRefresh, wardrobeStableSince;
        private string wardrobeSeen, wardrobeSaved;
        private bool wardrobeMonitoring;
        private Creature player;
        private Item finger;
        private float swallowSince=-1f, retryTime;
        private float armedUntil=-1f, pullStart=-1f;
        private Vector3 graspStart;
        private float nextRipPulse;
        internal static bool RecordCompleted { get { return current!=null && current.record!=null && current.record.complete; } }
        /// <summary>A completed incarnation only takes effect while the sandbox option is on.</summary>
        internal static bool HasCompleted { get { return RecordCompleted && ShrineFingerSettings.PermanentLockAllowed && !current.released; } }
        // R68: Incarnation > Reset lifts the lock for this character (a marker file next to its record).
        private bool released;
        private string ReleasedFile { get { return saveFile==null?null:saveFile+".released"; } }
        internal static void RequestReset()
        {
            if(current==null || current.record==null || !current.record.complete || current.saveFile==null)
            {Debug.Log("[SHRINE Soul] Reset: this character is not incarnated - nothing to lift");return;}
            try{File.WriteAllText(current.ReleasedFile,"released");}
            catch(Exception e){Debug.LogWarning("[SHRINE Soul] Reset marker: "+e.Message);}
            current.released=true;
            Debug.Log("[SHRINE Soul] Reset: the permanent Fallen lock is lifted for this character (body kept); The Fallen can be turned off again");
        }
        /// <summary>A completed incarnation blocks another one, unless Unlimited Incarnation is on.</summary>
        private bool Locked { get { return record!=null && record.complete && !ShrineFingerSettings.UnlimitedIncarnation; } }
        // The markings draw in AFTER the black screen lifts (they used to run mostly inside the blackout).
        internal static bool Transitioning { get { return current!=null && current.transitioning; } }
        internal static bool TransferFadeActive { get { return current!=null && (current.transitioning || (current.fadeStartedAt>0f && Time.unscaledTime-current.fadeStartedAt<3f)); } }
        internal static float TransferFadeAlpha { get { return current==null?1f:current.transitioning?0f:current.fadeStartedAt<0f?1f:Mathf.Clamp01((Time.unscaledTime-current.fadeStartedAt)/3f); } }
        private float fadeStartedAt=-1f;
        internal static bool CanExtract { get { return current!=null && (!RecordCompleted || ShrineFingerSettings.UnlimitedIncarnation) && ShrineRuntime.IsActive && !current.invalidRecord && ShrineFingerSettings.IncarnationAvailable && !current.transitioning && current.finger==null; } }
        internal static bool ArmExtraction(bool left)
        {
            if(!CanExtract)return false;
            current.extractionLeft=left;
            current.armedUntil=Time.unscaledTime+16f;
            current.pullStart=-1f;
            current.chargeTarget=1f;
            Debug.Log("[SHRINE Soul] Five-second Soul spell complete. Grip the "+
                (left?"LEFT":"RIGHT")+" index with your other hand and PULL.");
            return true;
        }
        internal static void ChargeFinger(RagdollHand hand,bool left,float alpha)
        {
            if(current==null || !CanExtract || !hand || !hand.creature)return;
            current.SetCharge(hand.creature,left,alpha);
        }
        internal static void ReleaseCharge()
        {
            if(current!=null && Time.unscaledTime>=current.armedUntil)
                current.chargeTarget=0f;
        }
        private Creature mouthCandidate;
        private bool spawning,transitioning;
        private GameObject fingerModel;
        private ShrineSoulDriver driver;
        private int reportedErrors;
        private static bool loggedMissingKey;

        private static CharacterSelection selection;
        private static string selectedKey;
        private static Creature selectedBody;
        private static SoulRecord selectedRecord;
        private static bool selectedAppearanceApplied;
        private static ShrineFallenMarkings selectionInk;
        private static float nextSelectionScan;
        internal static void TickSelection(string modRoot)
        {
            if(Time.unscaledTime<nextSelectionScan)return;
            nextSelectionScan=Time.unscaledTime+.25f;
            if(!selection)
            {
                // R60: a scene-wide search - while there is no character selection (all of gameplay) it ran 4 times a
                // second for the whole session; now once a second until one exists.
                selection=UnityEngine.Object.FindObjectOfType<CharacterSelection>();
                if(!selection)nextSelectionScan=Time.unscaledTime+1f;
            }
            var slot=selection ? selection.characterSlot : null;
            string key=slot!=null && slot.characterData!=null ? slot.characterData.ID.ToString() : null;
            Creature body=slot!=null ? slot.currentCreature : null;
            if(key!=selectedKey || body!=selectedBody)
            {
                if(selectionInk!=null)selectionInk.Reset();
                selectionInk=null;selectedRecord=null;selectedKey=key;selectedBody=body;selectedAppearanceApplied=false;
                if(!String.IsNullOrEmpty(key))
                    selectedRecord=LoadRecord(Path.Combine(Application.persistentDataPath,
                        "SHRINE_PermanentIncarnation",key+".soul"),key);
                if(selectedRecord!=null)selectionInk=new ShrineFallenMarkings();
            }
            if(selectedRecord==null || !body || body.hidden || !body.loaded ||
               body.equipment.GetPendingApparelLoading()>0)return;
            if(!selectedAppearanceApplied)
            {ApplyColorsAndHeight(body,selectedRecord.vessel);selectedAppearanceApplied=true;}
            selectionInk.SetActive(body,modRoot,true);
        }

        internal static void StartSession()
        {
            if(current!=null)current.Cleanup();
            current=new ShrinePermanentIncarnation();
        }
        internal static void StopSession()
        {
            if(current!=null)current.Cleanup();
            if(selectionInk!=null)selectionInk.Reset();
            selectionInk=null;selection=null;selectedKey=null;selectedBody=null;
            current=null;
        }
        internal static void Tick(Creature activePlayer)
        {
            if(current==null)current=new ShrinePermanentIncarnation();
            current.Update(activePlayer);
        }
        private void Update(Creature activePlayer)
        {
            if(!activePlayer || Player.local==null || transitioning)return;
            TickCharge();
            string key=SaveKey();
            if(String.IsNullOrEmpty(key))
            {
                if(!loggedMissingKey){loggedMissingKey=true;Debug.LogWarning("[SHRINE Soul] No unique player save ID; ritual disabled to protect other characters.");}
                return;
            }
            if(characterId!=key)
            {
                CleanupFinger();
                characterId=key;
                saveFile=Path.Combine(Application.persistentDataPath,"SHRINE_PermanentIncarnation",characterId+".soul");
                record=LoadRecord(saveFile,characterId);
                // Character-specific outfit changes are separate from the
                // one-time identity record. Never reset or overwrite identity.
                if(record!=null && record.complete && record.vessel!=null)
                {
                    string[] worn=LoadWardrobeOverride(characterId);
                    if(worn!=null)record.vessel.wardrobes=worn;
                }
                wardrobeSeen=wardrobeSaved=null;
                wardrobeMonitoring=false;
                invalidRecord=File.Exists(saveFile)&&record==null;
                released=File.Exists(saveFile+".released");
                player=null;
                Debug.Log("[SHRINE Soul] Loaded incarnation state complete="+(record!=null&&record.complete));
            }
            if(player!=activePlayer)
            {
                player=activePlayer;
                playerStateChecked=false;repairHandsAt=Time.unscaledTime+1f;
                appearanceApplied=false;
                wardrobeMonitoring=false;
                if(record!=null&&record.complete)retryTime=Time.unscaledTime+1f;
            }
            if(record!=null&&record.complete)
            {
                if(!playerStateChecked && player.loaded && player.equipment.GetPendingApparelLoading()==0)
                {
                    playerStateChecked=true; // never compound a partial migration on retry
                    RepairLegacyPlayerState(player);
                }
                if(repairHandsAt>=0f && Time.unscaledTime>=repairHandsAt && player.loaded &&
                    player.equipment.GetPendingApparelLoading()==0)
                {RestorePlayerHandMeshes(player);repairHandsAt=-1f;}
                if(!appearanceApplied && Time.unscaledTime>=retryTime)
                {
                    retryTime=Time.unscaledTime+3f;
                    if(record.schema>=2 && player.loaded && player.equipment.GetPendingApparelLoading()==0)
                    {
                        ApplyColorsAndHeight(player,record.vessel);
                        appearanceApplied=true;
                    }
                    else if(record.schema==1)
                        appearanceApplied=record.vessel!=null&&ApplyIdentity(player,record.vessel,true);
                    if(!appearanceApplied)Warn("Saved vessel appearance not yet loaded; retrying");
                    else
                    {
                        wardrobeMonitoring=true;
                        nextWearAudit=Time.unscaledTime+5f;
                        wardrobeSeen=wardrobeSaved=WardrobeSignature(player);
                    }
                }
                if(appearanceApplied && wardrobeMonitoring)MonitorWardrobe();
                if(!ShrineFingerSettings.UnlimitedIncarnation)return;   // Unlimited: the finger can be torn out again
            }
            if(invalidRecord)return; // A corrupt old record must not allow reincarnation.
            if(!ShrineFingerSettings.IncarnationAvailable)return;
            if(finger && !spawning && finger.gameObject.activeInHierarchy)
            {
                if(Time.unscaledTime>=retryTime)DetectSwallow(activePlayer);
            }
            else if(!spawning && Time.unscaledTime>=retryTime && Time.unscaledTime<armedUntil)
            {
                DetectExtraction(activePlayer);
            }
        }
        // The original hand mesh itself is never recoloured wholesale;
        // a tiny, skinned index-finger-only overlay follows its existing
        // bones. Releasing early reverses over ~2.3 seconds.
        private void SetCharge(Creature owner,bool left,float alpha)
        {
            if(Time.unscaledTime<armedUntil && extractionLeft!=left)return;
            if(chargingFinger && extractionLeft!=left)DestroyCharge();
            extractionLeft=left;
            chargeLastTick=Time.unscaledTime;
            chargeTarget=Mathf.Clamp01(alpha);
            if(!chargingFinger && chargeTarget>.01f)
                BuildChargeOverlay(owner,left);
        }
        private void TickCharge()
        {
            if(!chargingFinger)return;
            if(Time.unscaledTime>=armedUntil && Time.unscaledTime-chargeLastTick>.14f)
                chargeTarget=0f;
            if(Time.unscaledTime<armedUntil)chargeTarget=1f;
            float speed=chargeTarget>chargeOpacity?1f/5f:1f/2.3f;
            chargeOpacity=Mathf.MoveTowards(chargeOpacity,chargeTarget,
                Time.unscaledDeltaTime*speed);
            if(chargingMaterial)
            {
                Color c=new Color(.008f,.007f,.012f,chargeOpacity*.97f);
                chargingMaterial.color=c;
                if(chargingMaterial.HasProperty("_Color"))
                    chargingMaterial.SetColor("_Color",c);
                if(chargingMaterial.HasProperty("_BaseColor"))
                    chargingMaterial.SetColor("_BaseColor",c);
            }
            if(chargeOpacity<=0f && chargeTarget<=0f)DestroyCharge();
        }
        private void BuildChargeOverlay(Creature owner,bool left)
        {
            try
            {
                Shader shader=FindQuestVisualShader();
                if(!shader)return;
                foreach(SkinnedMeshRenderer src in owner.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    if(!src || !src.sharedMesh || !src.enabled)continue;
                    Transform[] bones=src.bones;
                    if(bones==null||bones.Length==0)continue;
                    HashSet<int> chosen=IndexBones(owner,left,bones);
                    if(chosen.Count==0)continue;
                    BoneWeight[] weights=src.sharedMesh.boneWeights;
                    if(weights==null || weights.Length==0)continue;
                    var tris=new List<int>();
                    int[] all=src.sharedMesh.triangles;
                    for(int i=0;i+2<all.Length;i+=3)
                    {
                        bool keep=true;
                        for(int j=0;j<3;j++)
                        {
                            BoneWeight w=weights[all[i+j]];
                            float value=(chosen.Contains(w.boneIndex0)?w.weight0:0f)+
                                (chosen.Contains(w.boneIndex1)?w.weight1:0f)+
                                (chosen.Contains(w.boneIndex2)?w.weight2:0f)+
                                (chosen.Contains(w.boneIndex3)?w.weight3:0f);
                            if(value<=.5f){keep=false;break;}
                        }
                        if(keep){tris.Add(all[i]);tris.Add(all[i+1]);tris.Add(all[i+2]);}
                    }
                    if(tris.Count<24)continue;
                    chargingMesh=UnityEngine.Object.Instantiate(src.sharedMesh);
                    chargingMesh.name="SHRINE Charged Native Index";
                    chargingMesh.triangles=tris.ToArray();
                    Vector3[] vertices=chargingMesh.vertices;
                    Vector3[] normals=chargingMesh.normals;
                    if(normals.Length==vertices.Length)
                    {
                        for(int i=0;i<vertices.Length;i++)
                            vertices[i]+=normals[i]*.0012f;
                        chargingMesh.vertices=vertices;
                    }
                    GameObject root=new GameObject("SHRINE Native Finger Darkening");
                    root.transform.SetParent(src.transform,false);
                    chargingFinger=root.AddComponent<SkinnedMeshRenderer>();
                    chargingFinger.sharedMesh=chargingMesh;
                    chargingFinger.bones=bones;
                    chargingFinger.rootBone=src.rootBone;
                    chargingFinger.localBounds=src.localBounds;
                    chargingFinger.updateWhenOffscreen=true;
                    chargingMaterial=new Material(shader);
                    chargingMaterial.name="SHRINE Quest Finger Charge";
                    chargingFinger.sharedMaterial=chargingMaterial;
                    chargeOpacity=0f;
                    Debug.Log("[SHRINE Soul] Native "+(left?"left":"right")+
                        " index gradual darkening overlay ready ("+(tris.Count/3)+" triangles)");
                    return;
                }
                Warn("Native index geometry unavailable: not replacing it with a fake finger");
            }
            catch(Exception ex){Warn("Finger darkening setup: "+ex.Message);DestroyCharge();}
        }
        private void DestroyCharge()
        {
            if(chargingFinger)UnityEngine.Object.Destroy(chargingFinger.gameObject);
            if(chargingMesh)UnityEngine.Object.Destroy(chargingMesh);
            if(chargingMaterial)UnityEngine.Object.Destroy(chargingMaterial);
            chargingFinger=null;chargingMesh=null;chargingMaterial=null;
            chargeOpacity=0f;chargeTarget=0f;
        }

        private static string SaveKey()
        {
            try
            {
                object data=Member(Player.local,"characterData");
                object id=Member(data,"ID");
                string result=id==null?null:id.ToString();
                // Never use a shared fallback name; mixing characters breaks irreversibility.
                Guid guid;
                return Guid.TryParse(result,out guid)?guid.ToString("D"):null;
            }
            catch{return null;}
        }
        // Bounded binary record avoids depending on Unity JSONSerializeModule on Quest.
        // Each character has an independent file, committed by an atomic same-folder move.
        private static byte[] WriteSoul(SoulRecord state)
        {
            using(var ms=new MemoryStream())
            using(var writer=new BinaryWriter(ms,System.Text.Encoding.UTF8,true))
            {
                writer.Write("SHRINE_SOUL_V1");
                writer.Write(state.schema);
                writer.Write(state.complete);
                writer.Write(state.characterId??"");
                WriteIdentity(writer,state.vessel);
                WriteIdentity(writer,state.original);
                writer.Flush();
                if(ms.Length>65536)throw new InvalidDataException("Incarnation save exceeds size limit");
                return ms.ToArray();
            }
        }
        private static void WriteIdentity(BinaryWriter writer,Identity identity)
        {
            writer.Write(identity!=null);
            if(identity==null)return;
            writer.Write(identity.ethnicity??"");
            writer.Write(identity.creatureId??"");
            string[] items=identity.wardrobes??new string[0];
            if(items.Length>128)throw new InvalidDataException("Too many wardrobe entries");
            writer.Write(items.Length);
            foreach(string item in items)writer.Write(item??"");
            writer.Write(identity.height);
            foreach(Color color in identity.colors ?? new Color[6])
            {writer.Write(color.r);writer.Write(color.g);writer.Write(color.b);writer.Write(color.a);}
        }
        private static SoulRecord ReadSoul(string path)
        {
            byte[] bytes=File.ReadAllBytes(path);
            if(bytes.Length>65536||bytes.Length<20)throw new InvalidDataException("Unexpected incarnation record size");
            using(var ms=new MemoryStream(bytes,false))
            using(var reader=new BinaryReader(ms,System.Text.Encoding.UTF8,true))
            {
                if(reader.ReadString()!="SHRINE_SOUL_V1")throw new InvalidDataException("Unrecognized incarnation record");
                SoulRecord result=new SoulRecord();
                result.schema=reader.ReadInt32();result.complete=reader.ReadBoolean();
                result.characterId=reader.ReadString();
                result.vessel=ReadIdentity(reader,result.schema);result.original=ReadIdentity(reader,result.schema);
                if(ms.Position!=ms.Length)throw new InvalidDataException("Trailing incarnation record bytes");
                return result;
            }
        }
        private static Identity ReadIdentity(BinaryReader reader,int schema)
        {
            if(!reader.ReadBoolean())return null;
            Identity value=new Identity{ethnicity=reader.ReadString(),creatureId=reader.ReadString()};
            int count=reader.ReadInt32();
            if(count<0||count>128)throw new InvalidDataException("Invalid wardrobe entry count");
            value.wardrobes=new string[count];
            for(int i=0;i<count;i++)value.wardrobes[i]=reader.ReadString();
            if(schema>=2)
            {
                value.height=reader.ReadSingle();value.colors=new Color[6];
                for(int i=0;i<6;i++)value.colors[i]=new Color(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());
            }
            return value;
        }

        private static SoulRecord LoadRecord(string path,string key)
        {
            try
            {
                if(!File.Exists(path))return null;
                SoulRecord state=ReadSoul(path);
                if(state==null||(state.schema<1 || state.schema>2)||!state.complete||state.characterId!=key||state.vessel==null)
                    throw new InvalidDataException("Incarnation record invalid; refusing shared or incomplete save");
                return state;
            }
            catch(Exception ex){Debug.LogError("[SHRINE Soul] Cannot load permanent incarnation: "+ex.Message);return null;}
        }
        private Vector3 IndexTip(Creature p)
        {
            if(!p)return Vector3.zero;
            RagdollHand selected=extractionLeft?p.handLeft:p.handRight;
            if(!selected)return Vector3.zero;
            Transform best=null;
            foreach(SkinnedMeshRenderer mesh in p.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                foreach(Transform bone in mesh.bones)
                {
                    if(!bone)continue;
                    string key=bone.name.ToLowerInvariant();
                    if(key.Contains("index") && (IsIndexBone(key,extractionLeft) ||
                        mesh.name.ToLowerInvariant().Contains(extractionLeft?"left":"right")))
                    {
                        if(best==null || key.Contains("distal") || key.EndsWith("3") || key.EndsWith("03"))best=bone;
                    }
                }
            if(best)return best.position;
            return selected.transform.position+selected.PointDir.normalized*.075f;
        }
        private void DetectExtraction(Creature p)
        {
            RagdollHand pulling=extractionLeft?p.handRight:p.handLeft;
            RagdollHand pulled=extractionLeft?p.handLeft:p.handRight;
            if(!pulling || !pulled || !pulling.playerHand ||
               pulling.playerHand.controlHand==null || pulling.grabbedHandle ||
               pulled.grabbedHandle){pullStart=-1f;return;}
            Vector3 tip=IndexTip(p);
            Vector3 palm=pulling.palmCollider?pulling.palmCollider.bounds.center:pulling.transform.position;
            bool grip=pulling.playerHand.controlHand.gripAxis>.72f;
            if(!grip){pullStart=-1f;return;}
            if(pullStart<0f)
            {
                // Gripping one's own still-attached index is the FIRST phase;
                // merely touching the fingertip must never spawn a loose item.
                if(Vector3.Distance(palm,tip)>.11f)return;
                graspStart=palm;pullStart=Time.unscaledTime;
                nextRipPulse=0f;
                Debug.Log("[SHRINE Soul] Finger seized while still attached; keep GRIP held and pull away");
                try{pulling.playerHand.controlHand.HapticShort(.26f);}catch{}
                return;
            }
            float separation=Vector3.Distance(palm,tip);
            if(Time.unscaledTime>=nextRipPulse)
            {
                // Resistance is conveyed through haptics, not by forcing the
                // VR controller/hand to disobey tracking.
                nextRipPulse=Time.unscaledTime+.14f;
                try{pulling.playerHand.controlHand.HapticShort(Mathf.Lerp(.12f,.48f,Mathf.Clamp01(separation/.21f)));}catch{}
            }
            if(Time.unscaledTime-pullStart>.08f && separation>.19f &&
               Vector3.Distance(palm,graspStart)>.14f)
            {
                pullStart=-1f;
                // Do NOT hide the index or disarm extraction yet. Both happen
                // only after the detached native item is actually held.
                SpawnCursedFinger(tip,p,pulling);
            }
        }
        private void SpawnCursedFinger(Vector3 at,Creature owner,RagdollHand pulling)
        {
            if(spawning || finger || Locked)return;
            ItemData prefab=Catalog.GetData<ItemData>(FingerPrefab);
            if(prefab==null){Warn("Grabbable finger base prefab missing: "+FingerPrefab);retryTime=Time.unscaledTime+4f;return;}
            spawning=true;
            bool side=extractionLeft;
            try
            {
                prefab.SpawnAsync(item=>
                {
                    if(item==null || player!=owner || Locked)
                    {if(item)item.Despawn();spawning=false;return;}
                    try
                    {
                        finger=item; // Owned immediately so unload cleans up pending async grabs.
                        item.transform.localScale=Vector3.one*.17f;
                        foreach(Renderer r in item.GetComponentsInChildren<Renderer>(true))r.enabled=false;
                        // DaggerCommon supplies native grip handles, but its
                        // blade colliders/Damagers must NOT become a weapon.
                        // Restrict the changes to THIS spawned cursed finger;
                        // never mutate the shared DaggerCommon catalog prefab.
                        // Not a weapon at all: disabling the Damagers left them registered on the collision
                        // handlers, so the finger still cut people. Remove them from every handler and destroy
                        // them; the colliders stay solid (contacts only, no clipping through the map).
                        foreach(CollisionHandler ch in item.collisionHandlers)
                        {
                            if(ch==null)continue;
                            ch.damagers.Clear();
                        }
                        foreach(Damager d in item.GetComponentsInChildren<Damager>(true))
                            if(d)UnityEngine.Object.Destroy(d);
                        if(item.physicBody!=null && item.physicBody.rigidBody)
                            item.physicBody.rigidBody.collisionDetectionMode=CollisionDetectionMode.ContinuousDynamic;
                        int harmlessColliders=0;
                        foreach(Collider c in item.GetComponentsInChildren<Collider>(true))
                        {
                            if(!c)continue;
                            // Preserve the native Handle's contact detector,
                            // but make every blade/body collision a trigger.
                            if(c.GetComponentInParent<Handle>()!=null)continue;
                            // Solid (it can be dropped, hit and bounce) but harmless: damagers are off.
                            c.isTrigger=false;
                            harmlessColliders++;
                        }
                        Debug.Log("[SHRINE Soul] Cursed finger: "+harmlessColliders+" solid colliders, damagers removed (contacts only)");
                        fingerModel=MakeFingerModel(item.transform,owner,side);
                        if(!fingerModel || !item.GetComponentInChildren<Handle>())
                            throw new InvalidOperationException("Native finger mesh/handle unavailable");
                        if(driver==null)
                        {
                            GameObject host=new GameObject("SHRINE_SoulTransfer_Transaction");
                            UnityEngine.Object.DontDestroyOnLoad(host);
                            driver=host.AddComponent<ShrineSoulDriver>();
                        }
                        driver.StartCoroutine(CompletePhysicalRip(item,owner,pulling));
                    }
                    catch(Exception ex)
                    {
                        Warn("Finger rip setup failed; native finger remains attached: "+ex);
                        if(finger==item)finger=null;
                        if(fingerModel){UnityEngine.Object.Destroy(fingerModel);fingerModel=null;}
                        item.Despawn();spawning=false;retryTime=Time.unscaledTime+.45f;
                    }
                },at,Quaternion.identity);
            }
            catch(Exception ex)
            {
                spawning=false;
                Warn("Finger item could not spawn: "+ex.Message);
                retryTime=Time.unscaledTime+1f;
            }
        }
        private IEnumerator CompletePhysicalRip(Item item,Creature owner,RagdollHand pulling)
        {
            // The spawned item is a *continuation* of the user's grip, not an
            // item thrown on the ground. It becomes detached ONLY when the
            // opposite hand is proven to be holding its native Handle.
            Handle handle=item?item.GetComponentInChildren<Handle>():null;
            Rigidbody body=item?item.GetComponentInChildren<Rigidbody>():null;
            bool originalGravity=body?body.useGravity:true;
            bool held=false;
            if(body)
            {
                body.velocity=Vector3.zero;body.angularVelocity=Vector3.zero;
                body.useGravity=false;body.isKinematic=true;
            }
            for(int attempt=0;attempt<8;attempt++)
            {
                if(!item || !owner || player!=owner || !pulling || !pulling.playerHand ||
                   pulling.playerHand.controlHand==null ||
                   pulling.playerHand.controlHand.gripAxis<.65f || pulling.grabbedHandle ||
                   Locked)break;
                try
                {
                    Vector3 gripPoint=pulling.palmCollider?pulling.palmCollider.bounds.center:pulling.transform.position;
                    item.transform.SetPositionAndRotation(gripPoint,pulling.transform.rotation);
                    if(body)
                    {
                        body.isKinematic=false;
                        body.velocity=Vector3.zero;body.angularVelocity=Vector3.zero;
                    }
                    Physics.SyncTransforms();
                    pulling.Grab(handle);
                    held=pulling.grabbedHandle && pulling.grabbedHandle.item==item;
                    if(held)break;
                }
                catch(Exception e){if(attempt==7)Warn("Native finger grip failed: "+e.Message);}
                if(body)body.isKinematic=true;
                yield return new WaitForFixedUpdate();
            }
            if(held && item && player==owner)
            {
                if(body)body.useGravity=originalGravity;
                item.DisallowDespawn=true;
                CompressIndex(owner);
                DestroyCharge();
                armedUntil=-1f;
                spawning=false;
                try{pulling.playerHand.controlHand.HapticShort(.9f);}catch{}
                Debug.Log("[SHRINE Soul] Physical rip CONFIRMED: finger detached directly into opposite hand, not dropped.");
                ShrineFeedVideo.Preload(ShrineFurnaceSpell.ModRoot);
            }
            else
            {
                // Never hide the player's finger or leave a loose cursed item
                // when the actual native grab fails. Hold/retry the gesture.
                if(body){body.isKinematic=false;body.useGravity=originalGravity;}
                if(item)
                {
                    if(pulling && pulling.grabbedHandle && pulling.grabbedHandle.item==item)
                        pulling.UnGrab(false);
                    item.DisallowDespawn=false;item.Despawn();
                }
                if(finger==item)finger=null;
                if(fingerModel){UnityEngine.Object.Destroy(fingerModel);fingerModel=null;}
                spawning=false;
                retryTime=Time.unscaledTime+.5f;
                Debug.LogWarning("[SHRINE Soul] Rip cancelled: opposite hand did not retain native grip; finger stays attached.");
            }
        }
        private static Shader FindQuestVisualShader()
        {
            // v0.8.60's Furnace uses this path successfully on Quest 3.
            Shader shader=Shader.Find("Sprites/Default");
            if(!shader)shader=Shader.Find("Universal Render Pipeline/Particles/Unlit");
            if(!shader)shader=Shader.Find("Universal Render Pipeline/Unlit");
            return shader;
        }
        private static HashSet<int> IndexBones(Creature owner,bool left,Transform[] bones)
        {
            var chosen=new HashSet<int>();
            RagdollHand hand=left?owner.handLeft:owner.handRight;
            if(!hand)return chosen;
            Transform[] finger={hand.fingerIndex.proximal.mesh,hand.fingerIndex.intermediate.mesh,hand.fingerIndex.distal.mesh};
            for(int i=0;i<bones.Length;i++)
                foreach(Transform bone in finger)
                    if(bone && bones[i] && (bones[i]==bone || bones[i].name==bone.name))
                    {chosen.Add(i);break;}
            return chosen;
        }
        private static bool IsIndexBone(string name,bool left)
        {
            string k=name.ToLowerInvariant();
            return k.Contains("index") && (left?
                (k.Contains("left")||k.EndsWith("_l")||k.StartsWith("l_")):
                (k.Contains("right")||k.EndsWith("_r")||k.StartsWith("r_")));
        }
        private static GameObject MakeFingerModel(Transform item,Creature owner,bool left)
        {
            // Extract the REAL in-game hand's skinned triangles using bone weights.
            // No procedurally constructed Sukuna capsules or fake nail rings.
            foreach(SkinnedMeshRenderer source in owner.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if(!source || !source.sharedMesh || !source.enabled)continue;
                var skinBones=source.bones;
                if(skinBones==null || skinBones.Length==0)continue;
                var chosen=IndexBones(owner,left,skinBones);
                if(chosen.Count==0)continue;
                Mesh baked=new Mesh();
                try
                {
                    source.BakeMesh(baked);
                    if(baked.vertexCount<20 || baked.vertexCount>200000)continue;
                    BoneWeight[] weights=source.sharedMesh.boneWeights;
                    if(weights==null || weights.Length!=baked.vertexCount)continue;
                    bool[] keep=new bool[baked.vertexCount];
                    for(int i=0;i<keep.Length;i++)
                    {
                        BoneWeight w=weights[i];
                        float influence=(chosen.Contains(w.boneIndex0)?w.weight0:0f)+
                            (chosen.Contains(w.boneIndex1)?w.weight1:0f)+
                            (chosen.Contains(w.boneIndex2)?w.weight2:0f)+
                            (chosen.Contains(w.boneIndex3)?w.weight3:0f);
                        // Include the proximal knuckle transition, not only
                        // tip vertices with nearly pure index weighting.
                        keep[i]=influence>.5f;
                    }
                    int[] indices=baked.triangles;
                    var selected=new List<int>();
                    for(int i=0;i<indices.Length;i+=3)
                        if(keep[indices[i]] && keep[indices[i+1]] && keep[indices[i+2]])
                        {selected.Add(indices[i]);selected.Add(indices[i+1]);selected.Add(indices[i+2]);}
                    if(selected.Count<24)continue;
                    Vector3[] originalVertices=baked.vertices;
                    Vector2[] originalUv=baked.uv;
                    var remap=new Dictionary<int,int>();
                    var vertices=new List<Vector3>();var uv=new List<Vector2>();
                    var triangles=new List<int>();
                    Vector3 centre=Vector3.zero;
                    foreach(int idx in selected)
                        if(!remap.ContainsKey(idx))
                        {
                            remap[idx]=vertices.Count;
                            Vector3 world=source.transform.TransformPoint(originalVertices[idx]);
                            centre+=world;vertices.Add(world);
                            uv.Add(originalUv!=null && originalUv.Length==originalVertices.Length?originalUv[idx]:Vector2.zero);
                        }
                    centre/=Mathf.Max(1,vertices.Count);
                    for(int i=0;i<vertices.Count;i++)vertices[i]=vertices[i]-centre;
                    foreach(int idx in selected)triangles.Add(remap[idx]);
                    item.position=centre;
                    var mesh=new Mesh{name="SHRINE Native Index Finger"};
                    mesh.SetVertices(vertices);mesh.SetUVs(0,uv);mesh.SetTriangles(triangles,0);mesh.RecalculateNormals();mesh.RecalculateBounds();
                    GameObject root=new GameObject("SHRINE_NativeFinger_Black");
                    root.transform.SetParent(item,false);
                    root.transform.localPosition=Vector3.zero;
                    root.transform.localRotation=Quaternion.identity;
                    // Bake vertices were transformed to world; item is scaled
                    // to keep the existing grip colliders finger-sized.
                    root.transform.localScale=Vector3.one/Mathf.Max(.001f,item.lossyScale.x);
                    var filter=root.AddComponent<MeshFilter>();filter.sharedMesh=mesh;
                    var display=root.AddComponent<MeshRenderer>();
                    Material original=source.sharedMaterial;
                    if(!original)throw new InvalidOperationException("Native skin material missing");
                    Material black=new Material(original);
                    black.name="SHRINE Black Native Finger";
                    Color tint=new Color(.018f,.016f,.022f,1f);
                    if(black.HasProperty("_BaseColor"))black.SetColor("_BaseColor",tint);
                    if(black.HasProperty("_Color"))black.SetColor("_Color",tint);
                    black.color=tint;display.sharedMaterial=black;
                    Debug.Log("[SHRINE Soul] Real "+(left?"left":"right")+" index mesh extracted from "+source.name+
                        " triangles="+(triangles.Count/3));
                    return root;
                }
                finally{UnityEngine.Object.Destroy(baked);}
            }
            throw new InvalidOperationException("Actual index finger geometry unavailable; refusing invented model");
        }
        private void CompressIndex(Creature p)
        {
            try
            {
                foreach(SkinnedMeshRenderer skin in p.GetComponentsInChildren<SkinnedMeshRenderer>(true))
                {
                    if(!skin || !skin.sharedMesh || originalFingerMeshes.ContainsKey(skin))continue;
                    var chosen=IndexBones(p,extractionLeft,skin.bones);
                    if(chosen.Count==0)continue;
                    Mesh original=skin.sharedMesh;BoneWeight[] weights=original.boneWeights;
                    if(weights.Length!=original.vertexCount)continue;
                    bool[] remove=new bool[weights.Length];
                    for(int i=0;i<weights.Length;i++)
                    {
                        BoneWeight w=weights[i];
                        float amount=(chosen.Contains(w.boneIndex0)?w.weight0:0f)+
                            (chosen.Contains(w.boneIndex1)?w.weight1:0f)+
                            (chosen.Contains(w.boneIndex2)?w.weight2:0f)+
                            (chosen.Contains(w.boneIndex3)?w.weight3:0f);
                        remove[i]=amount>.5f;
                    }
                    Mesh edited=UnityEngine.Object.Instantiate(original);
                    for(int sub=0;sub<original.subMeshCount;sub++)
                    {
                        int[] indices=original.GetTriangles(sub);var kept=new List<int>();
                        for(int i=0;i+2<indices.Length;i+=3)
                            if(!(remove[indices[i]] && remove[indices[i+1]] && remove[indices[i+2]]))
                            {kept.Add(indices[i]);kept.Add(indices[i+1]);kept.Add(indices[i+2]);}
                        edited.SetTriangles(kept,sub);
                    }
                    ShrineFingerStump.Close(original,edited,remove);
                    originalFingerMeshes.Add(skin,original);removedFingerMeshes.Add(edited);
                    skin.sharedMesh=edited;
                }
                Debug.Log("[SHRINE Soul] Index triangles removed from "+originalFingerMeshes.Count+" native meshes");
            }
            catch(Exception ex){Warn("Whole-finger removal unavailable: "+ex.Message);}
        }
        private void RestoreFingerVisual()
        {
            foreach(var pair in originalFingerMeshes)if(pair.Key)pair.Key.sharedMesh=pair.Value;
            originalFingerMeshes.Clear();
            foreach(Mesh mesh in removedFingerMeshes)if(mesh)UnityEngine.Object.Destroy(mesh);
            removedFingerMeshes.Clear();
        }

        private void DetectSwallow(Creature p)
        {
            Creature next=null;float best=MouthRadius*MouthRadius;
            Vector3 position=finger.transform.position;
            foreach(Creature npc in Creature.allActive)
            {
                if(!ValidVessel(npc,p))continue;
                Vector3 mouth=MouthPoint(npc);
                float d=(position-mouth).sqrMagnitude;
                if(d<best){best=d;next=npc;}
            }
            if(next==null){mouthCandidate=null;swallowSince=-1f;return;}
            if(next!=mouthCandidate){mouthCandidate=next;swallowSince=Time.unscaledTime;return;}
            if(Time.unscaledTime-swallowSince<MouthHold)return;
            // Require the item actually to remain at the mouth rather than briefly sweep past.
            swallowSince=-1f;mouthCandidate=null;
            if(driver==null)
            {
                GameObject host=new GameObject("SHRINE_SoulTransfer_Transaction");
                UnityEngine.Object.DontDestroyOnLoad(host);
                driver=host.AddComponent<ShrineSoulDriver>();
            }
            transitioning=true;
            // Feeding the finger: Sukuna's line from the Mahito scene (clip 2.30s-5.05s).
            try
            {
                Camera cam=Camera.main;
                ShrineSoundBank.Play("finger-feed.wav",ShrineFurnaceSpell.ModRoot,cam?cam.transform.position:MouthPoint(next),1f);
            }
            catch(Exception ex){Warn("Finger feed sound: "+ex.Message);}
            driver.StartCoroutine(SwapSequence(p,next));
        }
        private static bool ValidVessel(Creature npc,Creature p)
        {
            if(!npc || npc==p || npc.isPlayer || npc.isKilled || !npc.loaded ||
               !npc.gameObject.activeInHierarchy || npc.data==null || npc.brain==null)return false;
            // Men and women can both be taken as vessels; other creature types fail closed.
            string gender=npc.data.gender.ToString();
            return String.Equals(gender,"Male",StringComparison.OrdinalIgnoreCase)||
                   String.Equals(gender,"Female",StringComparison.OrdinalIgnoreCase);
        }
        private static Vector3 MouthPoint(Creature npc)
        {
            if(npc.mouthRelay)
            {
                Transform t=npc.mouthRelay.transform;
                if(t)return t.position;
            }
            if(npc.centerEyes)return npc.centerEyes.position+(-npc.centerEyes.forward*.09f)+Vector3.down*.08f;
            return npc.transform.position+Vector3.up*1.53f;
        }
        private IEnumerator SwapSequence(Creature p,Creature npc)
        {
            GameObject veil=null;
            bool oldMove=true,oldTurn=true,oldJump=true;
            PlayerControl controls=PlayerControl.local;
            if(controls!=null)
            {
                oldMove=controls.moveEnabled;oldTurn=controls.turnEnabled;oldJump=controls.jumpEnabled;
                controls.moveEnabled=false;controls.turnEnabled=false;controls.jumpEnabled=false;
            }
            try
            {
                fadeStartedAt=Time.unscaledTime;
                ShrineFeedVideo.Begin(ShrineFurnaceSpell.ModRoot);
                veil=CreateBlackout();
                yield return new WaitForSecondsRealtime(1f);
                if(!ValidVessel(npc,p) || !p || Player.local.creature!=p || SaveKey()!=characterId || Locked)
                {Warn("Target invalidated during blackout. No state was committed.");yield break;}
                Identity source=CaptureIdentity(p),vessel=CaptureIdentity(npc);
                Debug.Log("[SHRINE Soul] Swallow confirmed; player identity="+
                    (source==null?"UNAVAILABLE":source.ethnicity)+" npc identity="+
                    (vessel==null?"UNAVAILABLE":vessel.ethnicity));
                if(source==null||vessel==null||String.IsNullOrEmpty(vessel.ethnicity))
                {Warn("Cannot snapshot both Manikin identities. No transfer performed.");yield break;}
                Vector3 originPosition=p.transform.position;
                Quaternion originRotation=p.transform.rotation;
                SavedCustomizationData oldCustomization=Player.characterData.customization;
                bool possessed=false;
                PlayerVitals originalVitals=PlayerVitals.Capture(p),vesselVitals=PlayerVitals.Capture(npc);
                string npcBrainId=npc.brain.instance!=null?npc.brain.instance.id:npc.data.brainId;
                // The saved player identity follows the vessel's sex.
                bool femaleVessel=String.Equals(npc.data.gender.ToString(),"Female",StringComparison.OrdinalIgnoreCase);
                string playerDataId=femaleVessel?"PlayerDefaultFemale":"PlayerDefaultMale";
                if(Catalog.GetData<CreatureData>(playerDataId,false)==null)
                    playerDataId=p.data.id.StartsWith("PlayerDefault",StringComparison.Ordinal)?p.data.id:"PlayerDefaultMale";
                int oldFaction=p.factionId,vesselFaction=npc.factionId;
                string vesselContainerId=npc.container.containerID;
                List<ContainerContent> vesselContents=npc.container.CloneContents();
                try
                {
                    // Copy only progression/non-wardrobe contents. The vessel's
                    // existing native wardrobe objects stay registered and wearable.
                    // Preserve a native character snapshot before the one-time transaction.
                    Directory.CreateDirectory(Path.GetDirectoryName(saveFile));
                    string backup=saveFile+".character-before.json";
                    if(!File.Exists(backup))File.WriteAllText(backup,Player.characterData.ToJson());
                    // The vessel's own NPC skills (e.g. melee imbue) stay subscribed to its hands otherwise:
                    // SkillMeleeImbue.OnUnGrab then threw on every release of a non-item handle (log C678DU),
                    // aborting the ungrab and glitching the hands. Unload them while it is still an NPC.
                    try{npc.UnloadSkills();}catch(Exception ex){Warn("Vessel NPC skills unload: "+ex.GetBaseException().Message);}
                    foreach(ContainerContent content in npc.container.contents.ToArray())
                    {
                        ItemContent item=content as ItemContent;
                        if(item==null || item.data==null || item.data.type!=ItemData.Type.Wardrobe)
                            npc.container.RemoveContent(content);
                    }
                    foreach(ContainerContent content in p.container.CloneContents())
                    {
                        ItemContent item=content as ItemContent;
                        if(item!=null && item.data!=null && item.data.type==ItemData.Type.Wardrobe)continue;
                        npc.container.AddContent(content);
                    }
                    npc.container.spawnOwner=Item.Owner.Player;
                    npc.container.containerID=p.container.containerID;
                    if(npc.handLeft && npc.handLeft.grabbedHandle)npc.handLeft.UnGrab(false);
                    if(npc.handRight && npc.handRight.grabbedHandle)npc.handRight.UnGrab(false);
                    ShrineAbilityGate.SuspendForBodySwitch();
                    npc.brain.Stop();
                    npc.SetCull(false);npc.Hide(false);
                    // Calibrate once, to the vessel height, BEFORE controller bindings.
                    // SetHeight after SetCreature disables/re-enables the ragdoll
                    // after its controller anchors have already been calibrated.
                    float savedHeight=Player.characterData.calibration.height;
                    var savedScaling=npc.data.possesionScaling;
                    // A destroyed renderer left in either body's renderer list made the game's own
                    // Creature.RefreshRenderers throw inside SetCreature (log 8S3EKH), half-possessing.
                    PruneRenderers(p);PruneRenderers(npc);
                    try
                    {
                        Player.characterData.calibration.height=vessel.height;
                        npc.data.possesionScaling=CreatureData.PossesionScaling.ScaleCreature;
                        Player.local.SetCreature(npc);
                    }
                    finally
                    {
                        Player.characterData.calibration.height=savedHeight;
                        npc.data.possesionScaling=savedScaling;
                    }
                    possessed=Player.local.creature==npc && npc.isPlayer && !p.isPlayer;
                    if(!possessed)throw new InvalidOperationException("Native possession did not bind the vessel");
                    // The released body must not keep the player's skills hooked to its hands either.
                    try{p.UnloadSkills();}catch(Exception ex){Warn("Old body skills unload: "+ex.GetBaseException().Message);}
                    // Neither body may keep a slow motion running from before the swap.
                    ShrineSlowTimeWatch.ClearSlowTime(p);ShrineSlowTimeWatch.ClearSlowTime(npc);
                    npc.LoadSkills();
                    ShrineSlowTimeWatch.Dedupe(npc.mana,"after possession");
                    npc.mana.RefreshMultipliers();
                    originalVitals.Apply(npc);
                    // A stopped combat brain is not a player brain: register native
                    // player sight/sound modules so enemy perception sees the vessel.
                    npc.brain.Load("Player");
                    // The actual vessel already has its native colours and proportions.
                    // The old Creature itself is now the NPC, not a recreated skin.
                    p.SetVariable("IsPlayer",false);npc.SetVariable("IsPlayer",true);
                    p.SetFaction(vesselFaction);npc.SetFaction(oldFaction);
                    p.container.spawnOwner=Item.Owner.None;
                    p.brain.Load(npcBrainId);
                    p.ragdoll.SetState(Ragdoll.State.Standing);
                    p.Teleport(originPosition,originRotation);
                    foreach(RagdollPart oldPart in p.ragdoll.parts)
                        foreach(HandleRagdoll handle in oldPart.handles)
                            if(handle.touchCollider)handle.touchCollider.enabled=true;
                    p.RefreshRenderers();
                    npc.RefreshRenderers();
                    RestorePlayerHandMeshes(npc);
                    repairHandsAt=Time.unscaledTime+1f;
                    foreach(Creature observer in Creature.allActive)
                        if(observer && observer!=p && observer!=npc && !observer.isKilled && observer.brain && observer.brain.currentTarget==p)
                            observer.brain.currentTarget=npc;
                    PersistNativeIdentity(vessel,playerDataId);
                    // R68: a repeat incarnation (Unlimited) keeps the very first body as the original and replaces the
                    // record. Before, the save refused to overwrite it and threw AFTER you were already in the new
                    // body, skipping the rest of the transfer (log MHM97V: the finger stayed, the swap half-finished).
                    SoulRecord nextRecord=new SoulRecord{complete=true,characterId=characterId,
                        original=record!=null && record.complete && record.original!=null?record.original:source,vessel=vessel};
                    if(!Commit(nextRecord))Warn("Per-character record could not be saved; this incarnation lasts until the game closes");
                    try{if(File.Exists(saveFile+".released"))File.Delete(saveFile+".released");}catch(Exception){}
                    released=false;
                    try{string wear=WardrobePath(characterId);if(File.Exists(wear))File.Delete(wear);}catch(Exception){}   // the old vessel's outfit
                    record=nextRecord;player=npc;appearanceApplied=true;playerStateChecked=true;
                    wardrobeMonitoring=true;nextWearAudit=Time.unscaledTime+5f;
                    wardrobeSeen=wardrobeSaved=WardrobeSignature(npc);
                    RestoreFingerVisual();DestroyCharge();
                    // Native character customization + inventory drives selection,
                    // levels and restarts without replacing Crystal Hunt save modules.
                    Player.characterData.SaveAsync(true);
                    if(finger){finger.DisallowDespawn=false;finger.Despawn();finger=null;}
                    Debug.Log("[SHRINE Soul] Native vessel possessed; original Creature released as NPC");
                }
                catch(Exception ex)
                {
                    Warn("Possession failed: "+ex);
                    // Never leave the player rig without a body (that caused hundreds of input errors).
                    try
                    {
                        if(Player.local && (Player.local.creature==null || Player.local.creature!=p && !possessed))
                        {PruneRenderers(p);Player.local.SetCreature(p);p.brain.Load("Player");RestorePlayerHandMeshes(p);
                         Debug.Log("[SHRINE Soul] Recovered: player put back into the original body");}
                    }
                    catch(Exception rex){Warn("Recovery failed: "+rex.Message);}
                    if(record==null || !record.complete)
                    {
                        Player.characterData.customization=oldCustomization;
                        if(possessed)
                        {
                            Player.local.SetCreature(p);
                            p.brain.Load("Player");
                            originalVitals.Apply(p);
                            npc.brain.Load(npcBrainId);
                            vesselVitals.Apply(npc);
                            RestorePlayerHandMeshes(p);
                            npc.ragdoll.SetState(Ragdoll.State.Standing);
                        }
                        p.SetFaction(oldFaction);npc.SetFaction(vesselFaction);
                        p.container.spawnOwner=Item.Owner.Player;
                        npc.container.containerID=vesselContainerId;
                        npc.container.spawnOwner=Item.Owner.None;
                        foreach(ContainerContent content in npc.container.contents.ToArray())
                        {
                            ItemContent item=content as ItemContent;
                            if(item==null || item.data==null || item.data.type!=ItemData.Type.Wardrobe)
                                npc.container.RemoveContent(content);
                        }
                        foreach(ContainerContent content in vesselContents)
                        {
                            ItemContent item=content as ItemContent;
                            if(item==null || item.data==null || item.data.type!=ItemData.Type.Wardrobe)
                                npc.container.AddContent(content);
                        }
                    }
                }
                // Keep the black (and the video) up until the whole clip has played.
                yield return new WaitForSecondsRealtime(Mathf.Max(1.4f,ShrineFeedVideo.Seconds-ShrineFeedVideo.Elapsed));
            }
            finally
            {
                if(controls!=null){controls.moveEnabled=oldMove;controls.turnEnabled=oldTurn;controls.jumpEnabled=oldJump;}
                ShrineFeedVideo.End();
                DestroyBlackout(veil);
                transitioning=false;
                // Start the markings draw-in (and its awakening sound) the moment you can see again.
                if(record!=null && record.complete)fadeStartedAt=Time.unscaledTime;
                // A failed transfer must not trigger another VR overlay every frame.
                if(record==null||!record.complete)
                {
                    retryTime=Time.unscaledTime+2.5f;
                    fadeStartedAt=-1f;
                }
            }
        }
        private static GameObject CreateBlackout()
        {
            // No camera-attached world geometry, inverted spheres, or Quest
            // shader lookup. Cull scene/UI and clear both XR eyes to black.
            GameObject root=new GameObject("SHRINE Native XR Blackout");
            ShrineSoulCameraBlackout mask=root.AddComponent<ShrineSoulCameraBlackout>();
            mask.Apply();
            Debug.Log("[SHRINE Soul] Native camera-black framebuffer active");
            return root;
        }
        private static void DestroyBlackout(GameObject blackout)
        {
            if(!blackout)return;
            ShrineSoulCameraBlackout mask=blackout.GetComponent<ShrineSoulCameraBlackout>();
            if(mask)mask.Restore();
            UnityEngine.Object.Destroy(blackout);
        }
        private bool Commit(SoulRecord data)
        {
            try
            {
                string dir=Path.GetDirectoryName(saveFile);Directory.CreateDirectory(dir);
                string tmp=saveFile+".tmp";
                File.WriteAllBytes(tmp,WriteSoul(data));
                // File.Move on the same filesystem avoids publishing a partial file.
                if(File.Exists(saveFile))
                {
                    // Only a repeat incarnation (Unlimited) may replace the record.
                    if(!ShrineFingerSettings.UnlimitedIncarnation){File.Delete(tmp);return false;}
                    File.Copy(tmp,saveFile,true);File.Delete(tmp);
                    return true;
                }
                File.Move(tmp,saveFile);
                return true;
            }
            catch(Exception ex){Warn("Persistent save failed: "+ex);return false;}
        }
        internal static void PruneRenderers(Creature c)
        {
            if(!c || c.renderers==null)return;
            int removed=c.renderers.RemoveAll(rd=>rd==null || !rd.renderer);
            if(removed>0)Debug.Log("[SHRINE Soul] Removed "+removed+" destroyed renderer entries from "+c.name);
        }
        private static bool RestorePlayerHandMeshes(Creature p)
        {
            if(!p || !p.handLeft || !p.handRight)return false;
            // Re-bind actual controller finger meshes after exchanging Manikin
            // wardrobe channels. No VR controller is replaced or disabled.
            foreach(RagdollHand hand in new[]{p.handLeft,p.handRight})
            {
                try{hand.RefreshFingerMeshParent(true);}catch(Exception e)
                {Debug.LogWarning("[SHRINE Soul] Finger mesh rebind: "+e.Message);}
                try{if(hand.playerHand)hand.playerHand.RefreshTracking();}catch{}
            }
            // Let native Manikin/LOD selection choose the visible skin. Enabling
            // every hand LOD produces duplicate hands and can reveal hidden gloves.
            p.RefreshRenderers();
            Debug.Log("[SHRINE Soul] Native hand bindings refreshed after possession/wardrobe load");
            return true;
        }

        private sealed class PlayerVitals
        {
            internal float health,maxHealth,focus,maxFocus;
            internal static PlayerVitals Capture(Creature c)
            {
                return new PlayerVitals{health=c.currentHealth,maxHealth=c.maxHealth,
                    focus=c.mana.currentFocus,maxFocus=c.mana.MaxFocus};
            }
            internal void Apply(Creature c)
            {
                // maxHealth's setter takes the unmodified base; its getter includes
                // healthModifier. Do not multiply progression a second time.
                float healthBase=ShrineVitalMath.BaseForMaximum(maxHealth,(float)c.healthModifier);
                float focusBase=ShrineVitalMath.BaseForMaximum(maxFocus,1f+c.mana.maxFocusMult);
                c.maxHealth=healthBase;
                c.currentHealth=Mathf.Clamp(health,0f,c.maxHealth);
                c.mana.baseMaxFocus=focusBase;
                c.mana.currentFocus=Mathf.Clamp(focus,0f,c.mana.MaxFocus);
                Debug.Log("[SHRINE Soul] Preserved HP "+c.currentHealth+"/"+c.maxHealth+
                    " focus "+c.mana.currentFocus+"/"+c.mana.MaxFocus);
            }
        }

        private static void RepairLegacyPlayerState(Creature c)
        {
            // Older saves wrote the NPC catalog identity (HumanMale, 50 HP)
            // into the player's customization instead of PlayerDefaultMale (100 HP).
            // Keep the vessel's ethnicity, colours and wardrobe; repair catalog role only.
            if(c.data.id=="HumanMale" || c.data.id=="HumanFemale")
            {
                CreatureData defaults=Catalog.GetData<CreatureData>(c.data.id=="HumanFemale"?"PlayerDefaultFemale":"PlayerDefaultMale");
                if(defaults!=null && c.data.health>0f)
                {
                    float ratio=Mathf.Clamp01(c.currentHealth/Mathf.Max(.0001f,c.maxHealth));
                    c.maxHealth=(ShrineVitalMath.BaseForMaximum(c.maxHealth,(float)c.healthModifier))*defaults.health/c.data.health;
                    c.currentHealth=c.maxHealth*ratio;
                    float focusRatio=Mathf.Clamp01(c.mana.currentFocus/Mathf.Max(.0001f,c.mana.MaxFocus));
                    c.mana.RefreshMultipliers();
                    c.mana.baseMaxFocus=defaults.focus;
                    c.mana.focusRegen=defaults.focusRegen;
                    c.mana.currentFocus=c.mana.MaxFocus*focusRatio;
                    c.SetFaction(defaults.factionId);
                    c.brain.Load(defaults.brainId);
                    Debug.Log("[SHRINE Soul] Repaired legacy NPC catalog stats/brain on player body");
                }
            }
            if(Player.characterData.customization!=null && (Player.characterData.customization.creatureId=="HumanMale"||Player.characterData.customization.creatureId=="HumanFemale"))
            {
                string backup=Path.Combine(Application.persistentDataPath,"SHRINE_PermanentIncarnation",
                    SaveKey()+".character-before-v0884.json");
                Directory.CreateDirectory(Path.GetDirectoryName(backup));
                if(!File.Exists(backup))File.WriteAllText(backup,Player.characterData.ToJson());
                Player.characterData.customization.creatureId=Player.characterData.customization.creatureId=="HumanFemale"?"PlayerDefaultFemale":"PlayerDefaultMale";
                Player.characterData.SaveAsync(true);
            }
        }

        private static string WardrobeId(object content)
        {
            if(content==null)return null;
            string value=Id(content);
            if(!String.IsNullOrEmpty(value) &&
               Catalog.GetData<ItemData>(value)!=null)return value;
            foreach(string key in new[]{"itemData","data","item","itemDataId","itemId","referenceID"})
            {
                object nested=Member(content,key);
                if(nested==null || object.ReferenceEquals(nested,content))continue;
                value=Id(nested);
                if(!String.IsNullOrEmpty(value) &&
                   Catalog.GetData<ItemData>(value)!=null)return value;
            }
            return null;
        }
        private static string[] CurrentWardrobes(Creature c)
        {
            var ids=new List<string>();
            if(!c || !c.equipment)return ids.ToArray();
            IEnumerable items=c.equipment.GetWornContents() as IEnumerable;
            if(items==null)return ids.ToArray();
            foreach(object content in items)
            {
                string id=WardrobeId(content);
                if(!String.IsNullOrEmpty(id)&&!ids.Contains(id))ids.Add(id);
            }
            ids.Sort(StringComparer.Ordinal);
            return ids.ToArray();
        }
        private static string WardrobeSignature(Creature c)
        {return String.Join("\n",CurrentWardrobes(c));}
        private static string WardrobePath(string key)
        {return Path.Combine(Application.persistentDataPath,"SHRINE_PermanentIncarnation",key+".wear");}
        private static string[] LoadWardrobeOverride(string key)
        {
            try
            {
                string path=WardrobePath(key);
                if(!File.Exists(path))return null;
                FileInfo file=new FileInfo(path);
                if(file.Length>65536)return null;
                using(var stream=File.OpenRead(path))
                using(var reader=new BinaryReader(stream))
                {
                    if(reader.ReadString()!="SHRINE_WARDROBE_V1")return null;
                    int count=reader.ReadInt32();
                    if(count<0||count>128)return null;
                    string[] result=new string[count];
                    for(int i=0;i<count;i++)
                    {
                        result[i]=reader.ReadString();
                        if(result[i].Length>256)return null;
                    }
                    return stream.Position==stream.Length?result:null;
                }
            }
            catch(Exception e)
            {Debug.LogWarning("[SHRINE Soul] Wardrobe read: "+e.Message);return null;}
        }
        private static bool SaveWardrobeOverride(string key,string[] wardrobe)
        {
            try
            {
                if(wardrobe==null||wardrobe.Length>128)return false;
                string path=WardrobePath(key);
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                string temp=path+".tmp";
                using(var stream=File.Create(temp))
                using(var writer=new BinaryWriter(stream))
                {
                    writer.Write("SHRINE_WARDROBE_V1");writer.Write(wardrobe.Length);
                    foreach(string id in wardrobe)writer.Write(id??"");
                }
                // Keep the immutable .soul untouched. The supplementary
                // editable wardrobe file may be replaced on normal changes.
                if(File.Exists(path))
                {
                    try{File.Replace(temp,path,null);}
                    catch(PlatformNotSupportedException)
                    {
                        // Older Quest/Mono filesystems may not expose replace.
                        string backup=path+".bak";
                        File.Copy(path,backup,true);
                        File.Delete(path);File.Move(temp,path);
                    }
                }
                else File.Move(temp,path);
                return true;
            }
            catch(Exception e)
            {Debug.LogWarning("[SHRINE Soul] Wardrobe save: "+e.Message);return false;}
        }
        private void MonitorWardrobe()
        {
            if(!player || Time.unscaledTime<nextWearAudit)return;
            nextWearAudit=Time.unscaledTime+1.5f;
            string now=WardrobeSignature(player);
            if(now!=wardrobeSeen)
            {
                wardrobeSeen=now;
                wardrobeStableSince=Time.unscaledTime;
                // Clothing can temporarily hide torso meshes. Refresh only
                // after a stable change; never unequip the user's new clothes.
                nextAppearanceRefresh=Time.unscaledTime+2f;
                return;
            }
            if(now==wardrobeSaved||Time.unscaledTime-wardrobeStableSince<2f)return;
            string[] ids=CurrentWardrobes(player);
            if(SaveWardrobeOverride(characterId,ids))
            {
                wardrobeSaved=now;
                if(record!=null && record.schema>=2 && Player.characterData!=null)
                    Player.characterData.SaveAsync(true);
                if(record!=null&&record.vessel!=null)record.vessel.wardrobes=ids;
                Debug.Log("[SHRINE Soul] Player-chosen vessel wardrobe saved ("+ids.Length+")");
            }
            if(Time.unscaledTime>=nextAppearanceRefresh)
            {
                nextAppearanceRefresh=Time.unscaledTime+30f;
                // Do not reset appearance or replace Manikin on outfit edit.
                // This merely requests current renderers after native edit.
                try{PruneRenderers(player);player.RefreshRenderers();}
                catch(Exception e){Warn("Wardrobe render refresh: "+e.Message);}
            }
        }
        private static Identity CaptureIdentity(Creature c)
        {
            try
            {
                object ethnic=Member(c,"currentEthnicGroup");
                string ethnicId=Id(ethnic);
                if(String.IsNullOrEmpty(ethnicId))return null;
                var names=new List<string>();
                IEnumerable wardrobe=c.equipment==null?null:c.equipment.GetWornContents() as IEnumerable;
                if(wardrobe!=null)foreach(object w in wardrobe)
                {
                    string id=WardrobeId(w);
                    if(!String.IsNullOrEmpty(id)&&!names.Contains(id))names.Add(id);
                }
                Debug.Log("[SHRINE Soul] Captured native wardrobe count="+names.Count+
                    " creature="+c.creatureId);
                return new Identity{ethnicity=ethnicId,wardrobes=names.ToArray(),creatureId=c.creatureId,
                    height=c.GetHeight(),colors=new[]{c.GetColor(Creature.ColorModifier.Hair),
                    c.GetColor(Creature.ColorModifier.HairSecondary),c.GetColor(Creature.ColorModifier.HairSpecular),
                    c.GetColor(Creature.ColorModifier.EyesIris),c.GetColor(Creature.ColorModifier.EyesSclera),
                    c.GetColor(Creature.ColorModifier.Skin)}};
            }
            catch(Exception ex){Debug.LogWarning("[SHRINE Soul] Manikin snapshot failed: "+ex);return null;}
        }
        private static void ApplyColorsAndHeight(Creature c,Identity id)
        {
            // Only unpossessed previews can be resized here. Re-possessing the
            // live body for a cosmetic height correction resets vitals, modifiers,
            // hand bindings and possession listeners. Initial transfer calibrates once.
            if(!c.isPlayer && id.height>0f && Mathf.Abs(c.GetHeight()-id.height)>.001f)
                c.SetHeight(id.height);
            if(id.colors==null || id.colors.Length!=6)return;
            Creature.ColorModifier[] channels={Creature.ColorModifier.Hair,Creature.ColorModifier.HairSecondary,
                Creature.ColorModifier.HairSpecular,Creature.ColorModifier.EyesIris,
                Creature.ColorModifier.EyesSclera,Creature.ColorModifier.Skin};
            for(int i=0;i<6;i++)c.SetColor(id.colors[i],channels[i],i==5);
        }
        private static void PersistNativeIdentity(Identity id,string playerDataId)
        {
            var custom=new SavedCustomizationData{creatureId=playerDataId,ethnicGroupId=id.ethnicity};
            if(id.colors!=null && id.colors.Length==6)
            {
                custom.hairColor=id.colors[0];custom.hairSecondaryColor=id.colors[1];
                custom.hairSpecularColor=id.colors[2];custom.eyesIrisColor=id.colors[3];
                custom.eyesScleraColor=id.colors[4];custom.skinColor=id.colors[5];
            }
            Player.characterData.customization=custom;
        }
        private static bool ApplyIdentity(Creature c,Identity id,bool requireClothing)
        {
            if(!c||id==null||String.IsNullOrEmpty(id.ethnicity))return false;
            try
            {
                MethodInfo setter=typeof(Creature).GetMethods(Flags).FirstOrDefault(m=>m.Name=="SetEthnicGroupFromId"&&
                    m.GetParameters().Length>=1&&m.GetParameters()[0].ParameterType==typeof(string));
                if(setter==null){Debug.LogWarning("[SHRINE Soul] SetEthnicGroupFromId unavailable");return false;}
                InvokeWithFirst(setter,c,id.ethnicity);
                if(Id(Member(c,"currentEthnicGroup"))!=id.ethnicity)return false;
                ApplyColorsAndHeight(c,id);
                if(requireClothing && id.wardrobes!=null &&
                   !TryApplyWardrobe(c,id.wardrobes))return false;
                c.RefreshRenderers();
                return true;
            }
            catch(Exception ex){Debug.LogWarning("[SHRINE Soul] Apply Manikin failed: "+ex);return false;}
        }
        private static bool TryApplyWardrobe(Creature c,string[] ids)
        {
            if(!c.equipment)return false;
            try
            {
                MethodInfo equip=typeof(Equipment).GetMethods(Flags).FirstOrDefault(m=>m.Name=="EquipWardrobe"&&m.GetParameters().Length>0);
                if(equip==null)return false;
                Type contentType=equip.GetParameters()[0].ParameterType;
                // 1.3.2 Equipment.EquipWardrobe takes ItemContent, not WardrobeData.
                var resolved=new List<object>();
                foreach(string id in ids)
                {
                    ItemData data=Catalog.GetData<ItemData>(id);
                    if(data==null){Debug.LogWarning("[SHRINE Soul] Wardrobe item missing: "+id);return false;}
                    object content=data.InstanceContent();
                    if(content==null || !contentType.IsInstanceOfType(content))return false;
                    resolved.Add(content);
                }
                // Use both update flags, otherwise clothes exist in inventory but never render.
                c.equipment.UnequipAllWardrobes(true,true);
                foreach(object wardrobe in resolved)
                {
                    ItemContent content=(ItemContent)wardrobe;
                    // Equipment tracks worn state on inventory objects. Without
                    // AddItemContent these garments cannot be selected in a mirror.
                    c.container.AddItemContent(content);
                    equip.Invoke(c.equipment,new object[]{content,false});
                }
                c.equipment.UpdateParts();
                return true;
            }
            catch(Exception ex){Debug.LogWarning("[SHRINE Soul] Wardrobe swap failed: "+ex);return false;}
        }
        private static object InvokeWithFirst(MethodInfo method,object owner,object first,bool supplyFirst=true)
        {
            ParameterInfo[] ps=method.GetParameters();object[] args=new object[ps.Length];
            for(int i=0;i<ps.Length;i++)
            {
                if(i==0&&supplyFirst){args[i]=first;continue;}
                if(ps[i].HasDefaultValue){args[i]=ps[i].DefaultValue;continue;}
                Type t=ps[i].ParameterType;
                args[i]=t.IsValueType?Activator.CreateInstance(t):null;
            }
            return method.Invoke(owner,args);
        }
        private static string Id(object value)
        {
            if(value==null)return null;
            if(value is string)return (string)value;
            foreach(string key in new[]{"id","ID","referenceID","ethnicGroupId","ethnicityId"})
            {
                object o=Member(value,key);
                if(o!=null){string s=o.ToString();if(s.Length>0)return s;}
            }
            return null;
        }
        private static object Member(object owner,string key)
        {
            if(owner==null)return null;
            for(Type t=owner.GetType();t!=null;t=t.BaseType)
            {
                try
                {
                    FieldInfo f=t.GetField(key,Flags);if(f!=null)return f.GetValue(owner);
                    PropertyInfo p=t.GetProperty(key,Flags);
                    if(p!=null&&p.GetIndexParameters().Length==0)return p.GetValue(owner,null);
                }
                catch{}
            }
            return null;
        }
        private void Warn(string message)
        {
            if(reportedErrors++<8)Debug.LogWarning("[SHRINE Soul] "+message);
        }
        private void CleanupFinger()
        {
            RestoreFingerVisual();DestroyCharge();
            if(finger){finger.DisallowDespawn=false;finger.Despawn();finger=null;}
            if(fingerModel){UnityEngine.Object.Destroy(fingerModel);fingerModel=null;}
            mouthCandidate=null;swallowSince=-1f;spawning=false;
        }
        private void Cleanup()
        {
            CleanupFinger();
            if(driver){UnityEngine.Object.Destroy(driver.gameObject);driver=null;}
            player=null;transitioning=false;record=null;characterId=null;saveFile=null;
            appearanceApplied=false;invalidRecord=false;
        }

    }
    /// <summary>Frame-buffer blackout for both XR eyes: no shaders, no
    /// inside-out geometry and no world-anchored pink spheres.</summary>
    public sealed class ShrineSoulCameraBlackout : MonoBehaviour
    {
        private struct State
        { public int layers; public CameraClearFlags clear; public Color background; }
        private readonly Dictionary<Camera,State> cameras=new Dictionary<Camera,State>();
        private bool active;
        internal void Apply(){active=true;Mask();}
        private void LateUpdate(){if(active)Mask();}
        private void Mask()
        {
            foreach(Camera cam in Camera.allCameras)
            {
                if(!cam || !cam.enabled || cam.targetTexture!=null)continue;
                if(!cameras.ContainsKey(cam))
                    cameras[cam]=new State{layers=cam.cullingMask,
                        clear=cam.clearFlags,background=cam.backgroundColor};
                // Only the feed video's layer stays visible over the black.
                cam.cullingMask=ShrineFeedVideo.Playing?(1<<ShrineDomainIntroFx.VoidLayer):0;
                cam.clearFlags=CameraClearFlags.SolidColor;
                cam.backgroundColor=Color.black;
            }
        }
        internal void Restore()
        {
            if(!active && cameras.Count==0)return;
            active=false;
            foreach(KeyValuePair<Camera,State> pair in cameras)
            {
                Camera cam=pair.Key;if(!cam)continue;
                cam.cullingMask=pair.Value.layers;
                cam.clearFlags=pair.Value.clear;
                cam.backgroundColor=pair.Value.background;
            }
            cameras.Clear();
        }
        private void OnDisable(){Restore();}
        private void OnDestroy(){Restore();}
    }
    public sealed class ShrineSoulDriver : MonoBehaviour {}
}
