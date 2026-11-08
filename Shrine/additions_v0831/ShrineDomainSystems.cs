using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using CleaveNomad;
using ThunderRoad;
using UnityEngine;
using Zandatsu;

namespace ShrineNomad
{
    /// <summary>
    /// Quest controllers do not track individual fingers. A two-hand Dismantle
    /// hold near the player's face/chest activates a cosmetic hand-seal pose.
    /// Both triggers + actual hand-tip contact + upward, matching finger
    /// vectors for 0.52s are required for the Domain. Self hand collisions
    /// are briefly suppressed so the animated fingers can interleave.
    /// </summary>
    internal static class ShrineDomainGesture
    {
        private struct CollisionPair { internal Collider a, b; }
        private static readonly List<CollisionPair> ignored = new List<CollisionPair>();
        private static RagdollHand left, right;
        private static bool leftDown, rightDown, lockedThisHold;
        private static float lastLeft, lastRight, sealStart, nextCast;
        private static bool allowingTouch;
        private static string modRoot;
        private static ShrineDomainStorm storm;

        internal static void Configure(string root) { modRoot = root; }
        internal static void Report(RagdollHand hand, bool pressed)
        {
            Creature user = Player.local == null ? null : Player.local.creature;
            if (!user || !hand || !ShrineRuntime.IsActive) { Release(hand); return; }
            float now = Time.unscaledTime;
            if (hand == user.handLeft)
            {
                left = hand; leftDown = pressed; lastLeft = now;
            }
            else if (hand == user.handRight)
            {
                right = hand; rightDown = pressed; lastRight = now;
            }
            else return;
            if (!pressed)
            {
                if (!leftDown && !rightDown) lockedThisHold = false;
                StopTouching();
                return;
            }
            bool close = AreTogether(now);
            if (!close)
            {
                sealStart = 0f;
                StopTouching();
                return;
            }
            AllowTouch();
            // The relative controller directions approximate the intended
            // middle/ring fingers; the pose itself curls index/pinky/thumb.
            Vector3 lp = left.PointDir.normalized;
            Vector3 rp = right.PointDir.normalized;
            bool fingersUp = Vector3.Dot(lp, Vector3.up) > 0.30f &&
                             Vector3.Dot(rp, Vector3.up) > 0.30f &&
                             Vector3.Dot(lp, rp) > 0.42f;
            Vector3 ltip = left.playerHand.transform.position + lp * 0.075f;
            Vector3 rtip = right.playerHand.transform.position + rp * 0.075f;
            if (!fingersUp || Vector3.Distance(ltip, rtip) > 0.23f)
            { sealStart = 0f; return; }
            if (sealStart <= 0f) sealStart = now;
            if (lockedThisHold || now - sealStart < 0.52f ||
                now < nextCast) return;
            lockedThisHold = true;
            nextCast = now + 1.2f;
            // Form the same complete two-controller seal again to DISMISS;
            // user must release both triggers between casts to re-arm.
            if (storm)
            {
                storm.EndDomain();
                Debug.Log("[SHRINE] Malevolent Shrine dismissed by second hand seal");
                return;
            }
            GameObject go = new GameObject("SHRINE - Malevolent Shrine Domain");
            storm = go.AddComponent<ShrineDomainStorm>();
            storm.Begin(user, modRoot);
            Debug.Log("[SHRINE] Domain Expansion: Malevolent Shrine behind caster");
        }
        internal static bool IsForming(RagdollHand hand)
        {
            return hand && (hand == left || hand == right) &&
                   AreTogether(Time.unscaledTime);
        }
        private static bool AreTogether(float now)
        {
            return ShrineRuntime.IsActive && left && right &&
                leftDown && rightDown && left.playerHand && right.playerHand &&
                !left.grabbedHandle && !right.grabbedHandle &&
                now-lastLeft < 0.12f && now-lastRight < 0.12f &&
                Vector3.Distance(left.playerHand.transform.position,
                                 right.playerHand.transform.position) <= 0.36f;
        }
        internal static void Release(RagdollHand hand)
        {
            if (hand && hand == left) { leftDown=false;lastLeft=-100f; }
            if (hand && hand == right) { rightDown=false;lastRight=-100f; }
            if (!leftDown && !rightDown) lockedThisHold = false;
            sealStart=0f;
            StopTouching();
        }
        private static void AllowTouch()
        {
            if (allowingTouch || !left || !right) return;
            Collider[] a = left.GetComponentsInChildren<Collider>();
            Collider[] b = right.GetComponentsInChildren<Collider>();
            int cap=0;
            for (int i=0;i<a.Length && cap<96;i++)
                for (int j=0;j<b.Length && cap<96;j++)
                {
                    if (!a[i] || !b[j] || a[i]==b[j] ||
                        a[i].isTrigger || b[j].isTrigger) continue;
                    try
                    {
                        Physics.IgnoreCollision(a[i],b[j],true);
                        ignored.Add(new CollisionPair {a=a[i],b=b[j]});
                        cap++;
                    }
                    catch (Exception ex) { Debug.LogWarning("[SHRINE] Hand touch: "+ex.Message); }
                }
            allowingTouch=true;
        }
        private static void StopTouching()
        {
            if (!allowingTouch && ignored.Count==0) return;
            foreach (CollisionPair pair in ignored)
                if (pair.a && pair.b)
                    Physics.IgnoreCollision(pair.a,pair.b,false);
            ignored.Clear();
            allowingTouch=false;
        }
        internal static void StormEnded(ShrineDomainStorm ended)
        { if (storm == ended) storm=null; }
        internal static void Reset()
        {
            StopTouching();
            left=null;right=null;leftDown=false;rightDown=false;
            lockedThisHold=false;lastLeft=lastRight=-100f;sealStart=0f;nextCast=0f;
            if (storm) UnityEngine.Object.Destroy(storm.gameObject);
            storm=null;
        }
    }

    /// <summary>
    /// A brief black surface burn on static environment geometry after
    /// a REAL travelling Weak Dismantle ray/swept plane collides.
    /// This is visual only: no terrain or wall mesh is destructively altered.
    /// </summary>
    internal static class ShrineWorldScorch
    {
        private static Material soot;
        private static readonly Queue<GameObject> marks=new Queue<GameObject>();
        internal static void Mark(Collider c, Vector3 at, Vector3 normal, Vector3 axis)
        {
            if (!c) return;
            Vector3 plane=Vector3.ProjectOnPlane(axis,normal);
            if (plane.sqrMagnitude<0.01f) return;
            if (!soot)
            {
                Shader shader=Shader.Find("Sprites/Default");
                if (!shader) shader=Shader.Find("Unlit/Transparent");
                if (!shader) return;
                soot=new Material(shader);
                soot.color=new Color(0.01f,0.005f,0.005f,1f);
            }
            GameObject go=new GameObject("SHRINE Weak Dismantle Scorch");
            go.transform.SetParent(c.transform, true);
            LineRenderer line=go.AddComponent<LineRenderer>();
            line.sharedMaterial=soot;
            line.useWorldSpace=false;
            line.startWidth=0.009f;
            line.endWidth=0.009f;
            line.positionCount=2;
            Vector3 tangent=plane.normalized*0.38f;
            Vector3 raised=at+normal.normalized*0.004f;
            line.SetPosition(0,go.transform.InverseTransformPoint(raised-tangent));
            line.SetPosition(1,go.transform.InverseTransformPoint(raised+tangent));
            UnityEngine.Object.Destroy(go,80f);
            marks.Enqueue(go);
            while(marks.Count>160)
            {
                GameObject old=marks.Dequeue();
                if (old) UnityEngine.Object.Destroy(old);
            }
        }
    }


    /// <summary>A limited pool of floating black slash markings which appear
    /// ONLY while Malevolent Shrine is active. Does not alter Weak Dismantle.</summary>
    /// <summary>
    /// Malevolent Shrine's ambient marks are literal copies of SHRINE's
    /// existing white-edged / black-core Cleave and Weak Dismantle hit
    /// silhouettes. No lines, curves, sprites, fireflies or coloured beams.
    /// Both tapered meshes come from CleaveShrineSlashShape.Create, and
    /// shortening/fading follows CleaveShrineSlashAnimation's original
    /// hold -> contraction sequence. Objects are pooled for Quest.
    /// </summary>
    internal sealed class ShrineDomainAirCuts : MonoBehaviour
    {
        private const int Capacity = 140;
        private sealed class Slash
        {
            internal GameObject root;
            internal Transform transform;
            internal MeshRenderer edge, core;
            internal MaterialPropertyBlock edgeBlock, coreBlock;
            internal Vector3 birthPosition, drift;
            internal float born, hold, lifetime, length;
            internal bool active;
        }
        private readonly Slash[] pool = new Slash[Capacity];
        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private Mesh edgeMesh, coreMesh;
        private Material edgeMaterial, coreMaterial;
        private int next, count;
        private float nextSpawn;
        private Vector3 origin;
        private float radius;

        internal void Begin(Vector3 at, float extent)
        {
            origin = at;
            radius = extent;
            // Same shader preference, mesh and colours as CleaveSlashVisuals.
            Shader shader = Shader.Find("Unlit/Transparent");
            if (!shader) shader = Shader.Find("Sprites/Default");
            if (!shader)
            {
                Debug.LogWarning("[SHRINE] Domain cut mesh shader unavailable");
                enabled = false;
                return;
            }
            edgeMesh = CleaveShrineSlashShape.Create(true);
            coreMesh = CleaveShrineSlashShape.Create(false);
            edgeMaterial = new Material(shader);
            edgeMaterial.name = "SHRINE Domain Cut - White Edge";
            edgeMaterial.color = new Color(1f, 1f, 1f, .98f);
            edgeMaterial.renderQueue = 4000;
            coreMaterial = new Material(shader);
            coreMaterial.name = "SHRINE Domain Cut - Black Core";
            coreMaterial.color = Color.black;
            coreMaterial.renderQueue = 4001;

            for (int i = 0; i < Capacity; i++)
            {
                Slash slash = new Slash();
                slash.root = new GameObject("Domain original Dismantle cut " + i);
                slash.root.transform.SetParent(transform, false);
                slash.transform = slash.root.transform;
                slash.edge = Layer(slash.transform, "RaggedWhiteEdge",
                    edgeMesh, edgeMaterial, 0f);
                slash.core = Layer(slash.transform, "BlackInkCore",
                    coreMesh, coreMaterial, .0015f);
                slash.edgeBlock = new MaterialPropertyBlock();
                slash.coreBlock = new MaterialPropertyBlock();
                slash.root.SetActive(false);
                pool[i] = slash;
            }
            Debug.Log("[SHRINE] Domain: " + Capacity +
                " pooled original black-core white-edged slash effects (not fireflies)");
        }

        private static MeshRenderer Layer(Transform parent, string name,
            Mesh mesh, Material material, float z)
        {
            GameObject go = new GameObject(name);
            go.transform.SetParent(parent, false);
            go.transform.localPosition = new Vector3(0f, 0f, z);
            go.transform.localRotation = Quaternion.identity;
            go.transform.localScale = Vector3.one;
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            MeshRenderer renderer = go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.receiveShadows = false;
            return renderer;
        }

        private void Update()
        {
            float now = Time.time;
            if (now >= nextSpawn)
            {
                // Density is ~12 hits per .085 s, rather than the old
                // three long, coloured LineRenderers.
                nextSpawn = now + 0.085f;
                // A small thermal adaptation prevents runaway frame times.
                int batch = Time.smoothDeltaTime > 0.026f ? 7 : 12;
                for (int i = 0; i < batch; i++)
                {
                    // Most are enlarged original Minor slashes, occasional
                    // enormous ones cut across several metres of the sky.
                    bool giant = (++count % 23) == 0;
                    Spawn(now, giant);
                }
            }
            for (int i = 0; i < pool.Length; i++)
            {
                Slash slash = pool[i];
                if (!slash.active) continue;
                float elapsed = now - slash.born;
                if (elapsed >= slash.lifetime)
                {
                    slash.active = false;
                    slash.root.SetActive(false);
                    continue;
                }
                float contraction = 0f;
                if (elapsed > slash.hold)
                {
                    float t = Mathf.Clamp01((elapsed - slash.hold) /
                        Mathf.Max(.001f, slash.lifetime - slash.hold));
                    contraction = t * t * (3f - 2f * t);
                }
                float remaining = Mathf.Max(.001f, 1f - contraction);
                float lengthScale = Mathf.Pow(remaining, 1.22f);
                float widthScale = Mathf.Lerp(.21f, 1f, Mathf.Sqrt(remaining));
                slash.transform.localScale = new Vector3(
                    lengthScale, widthScale, 1f);
                float fade = Mathf.Clamp01(remaining * 3.6f);
                // Exact colours of original Weak and Minor hit ribbon.
                Color white = new Color(1f, 1f, 1f, .98f * fade);
                Color black = new Color(0f, 0f, 0f, fade);
                slash.edgeBlock.SetColor(ColorId, white);
                slash.coreBlock.SetColor(ColorId, black);
                slash.edgeBlock.SetColor(BaseColorId, white);
                slash.coreBlock.SetColor(BaseColorId, black);
                slash.edge.SetPropertyBlock(slash.edgeBlock);
                slash.core.SetPropertyBlock(slash.coreBlock);
                slash.transform.position = slash.birthPosition +
                    slash.drift * Mathf.Clamp01(elapsed / slash.lifetime);
            }
        }

        private void Spawn(float now, bool giant)
        {
            Slash slash = pool[next];
            next = (next + 1) % Capacity;
            if (slash == null) return;

            Vector3 offset = UnityEngine.Random.insideUnitSphere *
                radius * .85f;
            offset.y = Mathf.Abs(offset.y) * .65f +
                UnityEngine.Random.Range(.65f, 5.8f);
            Vector3 position = origin + offset;
            Camera camera = Camera.main;
            if (camera && Vector3.Distance(camera.transform.position, position) < 1.65f)
                position += (position - camera.transform.position).normalized * 2f;
            Vector3 direction = UnityEngine.Random.onUnitSphere;
            if (direction.sqrMagnitude < .05f) direction = Vector3.right;
            direction.Normalize();
            Vector3 view = camera
                ? camera.transform.position - position : Vector3.forward;
            if (view.sqrMagnitude < .01f) view = Vector3.forward;
            view.Normalize();
            Vector3 across = Vector3.Cross(view, direction);
            if (across.sqrMagnitude < .03f)
                across = Vector3.Cross(Vector3.up, direction);
            if (across.sqrMagnitude < .03f)
                across = Vector3.Cross(Vector3.right, direction);
            across.Normalize();
            Vector3 forward = Vector3.Cross(direction, across).normalized;
            slash.transform.rotation = Quaternion.LookRotation(forward, across);
            slash.transform.position = position;
            slash.transform.localScale = Vector3.one;
            // The old original hit is ~1m; these are intentionally much bigger.
            slash.length = giant
                ? UnityEngine.Random.Range(7.5f, 12.0f)
                : UnityEngine.Random.Range(1.75f, 4.8f);
            float width = giant
                ? UnityEngine.Random.Range(.14f, .23f)
                : UnityEngine.Random.Range(.060f, .12f);
            slash.edge.transform.localScale = new Vector3(
                slash.length, width, 1f);
            slash.core.transform.localScale = new Vector3(
                slash.length, width * .72f, 1f);
            slash.birthPosition = position;
            slash.drift = UnityEngine.Random.onUnitSphere *
                UnityEngine.Random.Range(.1f, .8f);
            slash.born = now;
            slash.hold = giant ? .30f : .20f;
            slash.lifetime = giant
                ? UnityEngine.Random.Range(.78f, 1.1f)
                : UnityEngine.Random.Range(.52f, .78f);
            slash.active = true;
            slash.root.SetActive(true);
        }

        private void OnDestroy()
        {
            // Runtime-created materials and meshes are shared by the pool;
            // release them only once when this domain is dismissed.
            if (edgeMaterial) UnityEngine.Object.Destroy(edgeMaterial);
            if (coreMaterial) UnityEngine.Object.Destroy(coreMaterial);
            if (edgeMesh) UnityEngine.Object.Destroy(edgeMesh);
            if (coreMesh) UnityEngine.Object.Destroy(coreMesh);
        }
    }

    /// <summary>Loop the user-supplied 5.15s WAV during the 12s domain.
    /// The audio assembly is unavailable at compile time on the Quest SDK,
    /// so resolve Unity's actual runtime AudioSource/AudioClip reflectively.</summary>
    internal sealed class ShrineDomainTheme : MonoBehaviour
    {
        private Component audioSource;
        private MethodInfo stop;
        private static Type FindAudioType(string name)
        {
            Type t=Type.GetType("UnityEngine."+name+", UnityEngine.AudioModule",false);
            if(t!=null)return t;
            foreach(Assembly asm in AppDomain.CurrentDomain.GetAssemblies())
            {
                t=asm.GetType("UnityEngine."+name,false);
                if(t!=null)return t;
            }
            return null;
        }
        internal void Begin(string path)
        {
            try
            {
                if(!File.Exists(path))
                {Debug.LogWarning("[SHRINE] Domain music file missing: "+path);return;}
                byte[] bytes=File.ReadAllBytes(path);
                if(bytes.Length<44 ||
                    System.Text.Encoding.ASCII.GetString(bytes,0,4)!="RIFF")
                    throw new InvalidDataException("domain theme is not WAV");
                int rate=44100,channels=1,bits=16,dataAt=-1,dataLength=0;
                for(int i=12;i+8<=bytes.Length;)
                {
                    string id=System.Text.Encoding.ASCII.GetString(bytes,i,4);
                    int len=BitConverter.ToInt32(bytes,i+4);
                    int start=i+8;
                    if(len<0 || start>bytes.Length-len)break;
                    if(id=="fmt "&&len>=16)
                    {
                        rate=BitConverter.ToInt32(bytes,start+4);
                        channels=BitConverter.ToUInt16(bytes,start+2);
                        bits=BitConverter.ToUInt16(bytes,start+14);
                    }
                    if(id=="data") {dataAt=start;dataLength=len;break;}
                    i=start+len+(len&1);
                }
                if(dataAt<0 || rate!=44100 || channels!=1 || bits!=16 ||
                   (dataLength&1)!=0)
                    throw new InvalidDataException("Domain music requires 44.1kHz 16-bit mono PCM");
                float[] samples=new float[dataLength/2];
                for(int i=0;i<samples.Length;i++)
                    samples[i]=BitConverter.ToInt16(bytes,dataAt+i*2)/32768f;
                Type clipType=FindAudioType("AudioClip");
                Type sourceType=FindAudioType("AudioSource");
                if(clipType==null||sourceType==null)
                    throw new MissingMemberException("Unity audio classes missing");
                MethodInfo create=clipType.GetMethod("Create",BindingFlags.Public|BindingFlags.Static,
                    null,new Type[]{typeof(string),typeof(int),typeof(int),typeof(int),typeof(bool)},null);
                MethodInfo setData=clipType.GetMethod("SetData",BindingFlags.Public|BindingFlags.Instance,
                    null,new Type[]{typeof(float[]),typeof(int)},null);
                if(create==null||setData==null)
                    throw new MissingMemberException("AudioClip creation API unavailable");
                object clip=create.Invoke(null,new object[]{"SHRINE Malevolent Shrine Theme",samples.Length,1,rate,false});
                setData.Invoke(clip,new object[]{samples,0});
                audioSource=gameObject.AddComponent(sourceType);
                sourceType.GetProperty("clip").SetValue(audioSource,clip,null);
                sourceType.GetProperty("loop").SetValue(audioSource,true,null);
                sourceType.GetProperty("volume").SetValue(audioSource,.80f,null);
                sourceType.GetProperty("spatialBlend").SetValue(audioSource,0f,null);
                sourceType.GetMethod("Play",Type.EmptyTypes).Invoke(audioSource,null);
                stop=sourceType.GetMethod("Stop",Type.EmptyTypes);
                Debug.Log("[SHRINE] Domain music playing in loop");
            }
            catch(Exception e)
            {Debug.LogWarning("[SHRINE] Domain music playback unavailable: "+e.Message);}
        }
        private void OnDestroy()
        {
            if(audioSource!=null && stop!=null)
                try{stop.Invoke(audioSource,null);}catch{}
        }
    }

    /// <summary>
    /// Local, finite, non-physics domain: authentic mesh loaded from a
    /// compact source-model conversion, a ring, and repeated real native
    /// blade-hit contexts for nearby NPCs. Finishing cuts use the existing
    /// Zandatsu integration, limited to a small batch per enemy.
    /// </summary>
    internal sealed class ShrineDomainStorm : MonoBehaviour
    {
        private Creature caster;
        private string root;
        private Vector3 center;
        private float nextRain, riseStartTime;
        private Transform shrineStructure;
        private Vector3 startStructureAt, finishStructureAt;
        private bool collidersReady;
        private readonly List<GameObject> physicalParts=new List<GameObject>();
        private readonly List<MeshCollider> structureColliders=new List<MeshCollider>();
        private readonly List<Mesh> collisionMeshes=new List<Mesh>();
        private readonly Collider[] found=new Collider[192];
        private readonly HashSet<int> finishing=new HashSet<int>();
        private readonly HashSet<int> hitThisPulse=new HashSet<int>();
        private readonly List<Mesh> meshes=new List<Mesh>();
        private readonly List<Texture2D> textures=new List<Texture2D>();
        private readonly List<Material> materials=new List<Material>();
        private Material ringMaterial;
        private ShrineDomainAirCuts flyingCuts;
        private ShrineDomainTheme music;
        private const float Radius=12.5f;
        private const float RiseSeconds=2.2f;
        private const float PulseEvery=0.15f;

        internal void Begin(Creature user,string modRoot)
        {
            caster=user; root=modRoot;
            center=user ? user.transform.position : transform.position;
            transform.position=center;
            CreateRing(12.2f);
            flyingCuts=gameObject.AddComponent<ShrineDomainAirCuts>();
            flyingCuts.Begin(center,Radius);
            music=gameObject.AddComponent<ShrineDomainTheme>();
            music.Begin(Path.Combine(root??"", "Sounds", "sukuna-domain-theme.wav"));
            try { LoadModel(); }
            catch (Exception e)
            { Debug.LogWarning("[SHRINE] Shrine model unavailable; cuts remain active: "+e.Message); }
            nextRain=Time.time+0.3f;
        }
        internal void EndDomain()
        {
            // Stop sound and slash effects on the actual second hand seal.
            if (!gameObject) return;
            gameObject.SetActive(false);
            Destroy(gameObject);
        }
        private void Update()
        {
            if (!caster || !ShrineRuntime.IsActive)
            { EndDomain(); return; }
            if (shrineStructure)
            {
                float progress=Mathf.Clamp01((Time.time-riseStartTime)/RiseSeconds);
                float eased=progress*progress*(3f-2f*progress);
                shrineStructure.position=Vector3.Lerp(
                    startStructureAt,finishStructureAt,eased);
                if (progress>=1f && !collidersReady)
                {
                    foreach(MeshCollider c in structureColliders)
                        if(c) c.enabled=true;
                    collidersReady=true;
                    Debug.Log("[SHRINE] Physical shrine has fully risen; "+
                        structureColliders.Count+" architectural colliders enabled");
                }
            }
            if (Time.time<nextRain) return;
            nextRain=Time.time+PulseEvery;
            Rain();
        }
        private void Rain()
        {
            hitThisPulse.Clear();
            int count=Physics.OverlapSphereNonAlloc(center,Radius,
                found,~0,QueryTriggerInteraction.Ignore);
            int delivered=0;
            int start=count>0 ? UnityEngine.Random.Range(0,count) : 0;
            for (int iteration=0;iteration<count && delivered<4;iteration++)
            {
                Collider c=found[(start+iteration)%count];
                if (!c || !c.enabled || !c.GetComponentInParent<ColliderGroup>()) continue;
                RagdollPart part=c.GetComponentInParent<RagdollPart>();
                if (!part || !part.ragdoll) continue;
                Creature victim=part.ragdoll.creature;
                if (!victim || victim==caster || victim.isPlayer ||
                    victim.isKilled || !victim.gameObject.activeInHierarchy) continue;
                int id=victim.GetInstanceID();
                if (!hitThisPulse.Add(id)) continue;
                float hp=ReadHealth(victim,"currentHealth",100f);
                float max=ReadHealth(victim,"maxHealth",100f);
                if (hp<=Mathf.Max(7f,max*0.13f) && !finishing.Contains(id))
                {
                    finishing.Add(id);
                    StartCoroutine(Finish(victim));
                }
                if (LightCut(victim,part,c)) delivered++;
            }
        }
        private static float ReadHealth(object target,string key,float fallback)
        {
            try
            {
                Type t=target.GetType();
                FieldInfo f=t.GetField(key,BindingFlags.Public|BindingFlags.Instance);
                if (f!=null) return Convert.ToSingle(f.GetValue(target));
                PropertyInfo p=t.GetProperty(key,BindingFlags.Public|BindingFlags.Instance);
                if (p!=null) return Convert.ToSingle(p.GetValue(target,null));
            }
            catch { }
            return fallback;
        }
        private static bool LightCut(Creature victim,RagdollPart part,Collider c)
        {
            Vector3 outward=UnityEngine.Random.onUnitSphere;
            Vector3 starting=c.bounds.center+outward*(c.bounds.extents.magnitude+0.35f);
            RaycastHit surface;
            if (!c.Raycast(new Ray(starting,-outward),out surface,
                c.bounds.extents.magnitude*2.3f+0.85f)) return false;
            Vector3 axis=Vector3.Cross(surface.normal,UnityEngine.Random.onUnitSphere);
            if (axis.sqrMagnitude<0.04f) return false;
            CleaveHitInfo slash=CleaveHitBus.Create(victim,part,c,
                surface.point,surface.normal,axis.normalized,false,true);
            if (!slash.Valid) return false;
            slash.visualLengthMultiplier=1.5f;
            try
            {
                bool landed=CleaveNativeSwordSlash.TrySlash(ref slash,1.25f,
                    1f,0.4f,true);
                if (!landed) return false;
                CleaveHitBus.Minor(slash);
                CleaveV1Cosmetics.PlayMinorCut(slash.position);
                return true;
            }
            catch (Exception e)
            {
                Debug.LogWarning("[SHRINE] Domain light cut: "+e.Message);
                return false;
            }
        }
        private IEnumerator Finish(Creature victim)
        {
            // Give the light-cut storm a chance to finish naturally; near death
            // perform repeated mesh-cuts before the NPC dies or disappears.
            RagdollPart[] parts=victim ? victim.GetComponentsInChildren<RagdollPart>() : null;
            if (parts==null || parts.Length==0) yield break;
            int cuts=0;
            for(int i=0;i<parts.Length && cuts<9;i++)
            {
                if (!victim || !ShrineRuntime.IsActive) break;
                RagdollPart part=parts[(i*7+1)%parts.Length];
                if (!part || !part.ragdoll || part.ragdoll.creature!=victim) continue;
                Collider c=part.GetComponentInChildren<Collider>();
                if (!c) continue;
                Vector3 normal=(c.bounds.center-center);
                if (normal.sqrMagnitude<0.05f) normal=Vector3.forward;
                normal.Normalize();
                Vector3 tangent=Vector3.Cross(normal,UnityEngine.Random.onUnitSphere);
                if(tangent.sqrMagnitude<0.05f) tangent=Vector3.Cross(normal,Vector3.up);
                if(tangent.sqrMagnitude<0.05f) continue;
                try
                {
                    // Only the shipped Zandatsu code cuts NPC meshes; native
                    // fallbacks cannot invent subdivision or tiny fragments.
                    ZandatsuScript.TryCleave(victim,part,c.bounds.center,
                        tangent.normalized,normal);
                    cuts++;
                }
                catch (Exception e)
                { Debug.LogWarning("[SHRINE] Domain finishing cut: "+e.Message); }
                yield return new WaitForSeconds(0.065f);
            }
        }
        private void CreateRing(float radius)
        {
            Shader shader=Shader.Find("Sprites/Default");
            if (!shader) shader=Shader.Find("Unlit/Transparent");
            if (!shader) return;
            ringMaterial=new Material(shader);
            ringMaterial.color=new Color(0.35f,0.015f,0.035f,0.80f);
            for(int r=0;r<2;r++)
            {
                GameObject go=new GameObject("Malevolent Shrine Domain Boundary");
                go.transform.SetParent(transform,false);
                LineRenderer line=go.AddComponent<LineRenderer>();
                line.sharedMaterial=ringMaterial;
                line.useWorldSpace=false;
                line.loop=true; line.positionCount=96;
                line.startWidth=r==0?0.045f:0.012f;
                line.endWidth=line.startWidth;
                float rr=radius-r*0.22f;
                for(int i=0;i<96;i++)
                {
                    float a=i*2f*Mathf.PI/96f;
                    line.SetPosition(i,new Vector3(Mathf.Cos(a)*rr,0.05f,Mathf.Sin(a)*rr));
                }
            }
        }
        private void LoadModel()
        {
            if (String.IsNullOrEmpty(root)) throw new FileNotFoundException("Mod root unavailable");
            string folder=Path.Combine(root,"Assets","Domain");
            string path=Path.Combine(folder,"malevolent-shrine.meshbin");
            if (!File.Exists(path)) throw new FileNotFoundException(path);
            byte[] bytes=File.ReadAllBytes(path);
            using(MemoryStream stream=new MemoryStream(bytes))
            using(BinaryReader reader=new BinaryReader(stream))
            {
                string magic=System.Text.Encoding.ASCII.GetString(reader.ReadBytes(4));
                int version=reader.ReadInt32();
                int count=reader.ReadInt32();
                if(magic!="SHRM" || version!=1 || count!=5)
                    throw new InvalidDataException("Incorrect shrine mesh header");
                // Quest strips Unlit/Texture and Standard. These shader names
                // caused the verified v0.8.31 "Domain shader" failure.
                Shader shader=null;
                string[] availableShaders={
                    "Sprites/Default", // already proven for SHRINE overlays on Quest
                    "Universal Render Pipeline/Unlit",
                    "ThunderRoad/LitMoss"
                };
                foreach(string candidateName in availableShaders)
                {
                    Shader candidate=Shader.Find(candidateName);
                    if(candidate && candidate.isSupported)
                    { shader=candidate;break; }
                }
                if (!shader) throw new MissingMemberException("Supported Quest shrine mesh shader");
                GameObject model=new GameObject("Original Malevolent Shrine Model");
                model.transform.SetParent(transform,false);
                Vector3 view=Camera.main ? Camera.main.transform.forward : caster.transform.forward;
                view.y=0f;
                if(view.sqrMagnitude<0.01f) view=Vector3.forward;
                // The 18m wide shrine stands well BEHIND the caster. Its
                // front faces the player and rises from below terrain.
                view.Normalize();
                model.transform.rotation=Quaternion.LookRotation(view,Vector3.up);
                Vector3 anchor=FindRearGroundAnchor(center,view);
                finishStructureAt=anchor+Vector3.up*0.50f;
                startStructureAt=finishStructureAt-Vector3.up*14.0f;
                shrineStructure=model.transform;
                shrineStructure.position=startStructureAt;
                riseStartTime=Time.time;
                Debug.Log("[SHRINE] Physical structure will rise behind player at "+
                    finishStructureAt.ToString("F2"));
                for(int meshIndex=0;meshIndex<count;meshIndex++)
                {
                    int vertexCount=reader.ReadInt32();
                    int indexCount=reader.ReadInt32();
                    if(vertexCount<=0 || vertexCount>65535 ||
                       indexCount<=0 || indexCount>600000 || indexCount%3!=0)
                        throw new InvalidDataException("Unsafe shrine mesh dimensions");
                    Vector3[] positions=new Vector3[vertexCount];
                    Vector2[] uv=new Vector2[vertexCount];
                    int[] triangles=new int[indexCount];
                    for(int v=0;v<vertexCount;v++)
                        positions[v]=new Vector3(reader.ReadSingle(),reader.ReadSingle(),reader.ReadSingle());
                    for(int v=0;v<vertexCount;v++)
                        uv[v]=new Vector2(reader.ReadSingle(),reader.ReadSingle());
                    for(int t=0;t<indexCount;t++)
                        triangles[t]=reader.ReadInt32();
                    Mesh mesh=new Mesh();
                    mesh.name="Original Malevolent Shrine part "+meshIndex;
                    mesh.vertices=positions;mesh.uv=uv;mesh.triangles=triangles;
                    mesh.RecalculateBounds();
                    meshes.Add(mesh);
                    string image=Path.Combine(folder,"color"+meshIndex+".jpg");
                    Texture2D texture=new Texture2D(2,2,TextureFormat.RGB24,false);
                    if(!texture.LoadImage(File.ReadAllBytes(image)))
                        throw new InvalidDataException("Invalid shrine texture "+image);
                    textures.Add(texture);
                    Material mat=new Material(shader);
                    mat.mainTexture=texture;
                    if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap",texture);
                    if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor",Color.white);
                    mat.color=Color.white;
                    mat.renderQueue=3000;
                    materials.Add(mat);
                    GameObject part=new GameObject("Shrine Building "+meshIndex);
                    part.transform.SetParent(model.transform,false);
                    physicalParts.Add(part);
                    part.AddComponent<MeshFilter>().sharedMesh=mesh;
                    MeshRenderer renderer=part.AddComponent<MeshRenderer>();
                    renderer.sharedMaterial=mat;
                    renderer.receiveShadows=false;
                }
                AttachPhysicalMeshes(folder);
                Debug.Log("[SHRINE] Malevolent Shrine model: 5 textured parts, "+structureColliders.Count+
                    " physical structure colliders, 2.2s rear emergence");
            }
        }
        private static Vector3 FindRearGroundAnchor(Vector3 playerPoint,Vector3 forward)
        {
            Collider[] near=new Collider[32];
            Vector3 fallback=playerPoint-forward*17f;
            float bestScore=float.MaxValue;
            Vector3 best=fallback;
            // Probe several back-facing distances, with geometry checks 1.3m
            // above the terrain so the floor itself does not count as an obstacle.
            for(int attempt=0;attempt<4;attempt++)
            {
                float distance=10.5f+attempt*2.4f;
                Vector3 candidate=playerPoint-forward*distance;
                RaycastHit floor;
                if(Physics.Raycast(candidate+Vector3.up*35f,Vector3.down,
                    out floor,80f,~0,QueryTriggerInteraction.Ignore))
                {
                    if(Vector3.Dot(floor.normal,Vector3.up)<0.62f)continue;
                    candidate.y=floor.point.y;
                }
                int count=Physics.OverlapBoxNonAlloc(
                    candidate+Vector3.up*5.5f,new Vector3(8.7f,4.1f,7.6f),
                    near,Quaternion.LookRotation(forward),~0,
                    QueryTriggerInteraction.Ignore);
                float score=count*.30f+attempt*1.35f; // strongly prefer a nearer clear-enough spot
                if(score<bestScore){bestScore=score;best=candidate;}
                if(count==0)break;
            }
            if(bestScore>=1f)
                Debug.LogWarning("[SHRINE] Rear shrine placement has nearby map geometry;"+
                    " chose least obstructed location (geometry cannot be changed)");
            return best;
        }

        private void AttachPhysicalMeshes(string folder)
        {
            string path=Path.Combine(folder,"malevolent-shrine.colliderbin");
            if(!File.Exists(path))
            {
                Debug.LogWarning("[SHRINE] Missing reduced shrine collision mesh: "+path);
                return;
            }
            using(FileStream stream=File.OpenRead(path))
            using(BinaryReader reader=new BinaryReader(stream))
            {
                string magic=System.Text.Encoding.ASCII.GetString(reader.ReadBytes(4));
                int version=reader.ReadInt32(),count=reader.ReadInt32();
                if(magic!="SHRC"||version!=1||count!=physicalParts.Count)
                    throw new InvalidDataException("Bad physical shrine collision mesh header");
                for(int i=0;i<count;i++)
                {
                    int vc=reader.ReadInt32(),ic=reader.ReadInt32();
                    if(vc<=0||vc>65535||ic<=0||ic>120000||ic%3!=0)
                        throw new InvalidDataException("Invalid shrine collision mesh data");
                    Vector3[] v=new Vector3[vc];
                    int[] triangles=new int[ic];
                    for(int n=0;n<vc;n++)
                        v[n]=new Vector3(reader.ReadSingle(),
                            reader.ReadSingle(),reader.ReadSingle());
                    for(int n=0;n<ic;n++)triangles[n]=reader.ReadInt32();
                    Mesh collision=new Mesh();
                    collision.name="SHRINE Physical Architecture "+i;
                    collision.vertices=v;collision.triangles=triangles;
                    collision.RecalculateBounds();
                    collisionMeshes.Add(collision);
                    MeshCollider solid=physicalParts[i].AddComponent<MeshCollider>();
                    solid.enabled=false;
                    solid.sharedMesh=collision;
                    solid.convex=false; // stationary after emergence
                    structureColliders.Add(solid);
                }
            }
        }

        private void OnDestroy()
        {
            ShrineDomainGesture.StormEnded(this);
            foreach(Mesh mesh in collisionMeshes)if(mesh)Destroy(mesh);
            foreach(Mesh m in meshes) if(m) Destroy(m);
            foreach(Material m in materials) if(m) Destroy(m);
            foreach(Texture2D t in textures) if(t) Destroy(t);
            if(ringMaterial) Destroy(ringMaterial);
        }
    }
}
