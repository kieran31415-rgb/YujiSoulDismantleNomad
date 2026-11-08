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
    internal sealed class ShrineDomainAirCuts : MonoBehaviour
    {
        // Instead of barely-visible black 2-point doodles, use bright
        // fast-moving wide slash arcs in the surrounding air like the
        // user's Shibuya / Malevolent Shrine reference video. Pooled and
        // never attached to Weak Dismantle's invisible projectiles.
        private const int PoolSize=96;
        private readonly LineRenderer[] lines=new LineRenderer[PoolSize];
        private readonly float[] ends=new float[PoolSize];
        private readonly float[] starts=new float[PoolSize];
        private readonly Vector3[] origins=new Vector3[PoolSize];
        private readonly Vector3[] directions=new Vector3[PoolSize];
        private readonly Vector3[] travel=new Vector3[PoolSize];
        private readonly float[] widths=new float[PoolSize];
        private readonly float[] halfLengths=new float[PoolSize];
        private readonly Color[] tints=new Color[PoolSize];
        private Material ink;
        private int cursor;
        private float nextSpawn;
        private Vector3 origin;
        private float radius;
        internal void Begin(Vector3 at,float extent)
        {
            origin=at;radius=extent;
            Shader shader=Shader.Find("Sprites/Default");
            if (!shader) shader=Shader.Find("Universal Render Pipeline/Unlit");
            if (!shader)
            {
                Debug.LogWarning("[SHRINE] Domain air cuts: no suitable Quest shader");
                enabled=false;return;
            }
            ink=new Material(shader);
            ink.name="SHRINE Domain Wide Air Cut";
            ink.color=Color.white;
            for(int i=0;i<PoolSize;i++)
            {
                GameObject go=new GameObject("Domain slash "+i);
                go.transform.SetParent(transform,false);
                LineRenderer line=go.AddComponent<LineRenderer>();
                line.sharedMaterial=ink;
                line.useWorldSpace=true;
                line.positionCount=5;
                line.textureMode=LineTextureMode.Stretch;
                line.numCapVertices=2;
                line.numCornerVertices=1;
                line.enabled=false;
                lines[i]=line;
            }
        }
        private void Update()
        {
            float now=Time.time;
            if(now>=nextSpawn)
            {
                nextSpawn=now+0.082f;
                // Distinct cuts across the sky, not thin repeated hatchmarks.
                for(int k=0;k<5;k++)Spawn(now);
            }
            for(int i=0;i<PoolSize;i++)
            {
                LineRenderer line=lines[i];
                if(!line || !line.enabled)continue;
                if(now>=ends[i]){line.enabled=false;continue;}
                float length=Mathf.Max(.05f,ends[i]-starts[i]);
                float phase=Mathf.Clamp01((now-starts[i])/length);
                // Quick snap in, linger for a few frames, then disappear.
                float fade=Mathf.Min(1f,phase*12f) *
                    Mathf.Clamp01((1f-phase)*4f);
                Color c=tints[i];c.a*=fade;
                line.startColor=c;
                line.endColor=new Color(c.r,c.g,c.b,c.a*.22f);
                float width=widths[i]*(0.7f+0.3f*fade);
                line.startWidth=width;
                line.endWidth=width*.1f;
                Vector3 middle=origins[i]+travel[i]*phase;
                Vector3 tangent=directions[i];
                Vector3 curve=Vector3.Cross(tangent,Vector3.up);
                if(curve.sqrMagnitude<.08f)
                    curve=Vector3.Cross(tangent,Vector3.right);
                curve.Normalize();
                for(int j=0;j<5;j++)
                {
                    float u=j/4f;
                    float arc=Mathf.Sin(u*Mathf.PI)*halfLengths[i]*.12f;
                    line.SetPosition(j,middle+tangent*(u*2f-1f)*
                        halfLengths[i]+curve*arc);
                }
            }
        }
        private void Spawn(float now)
        {
            int i=cursor;cursor=(cursor+1)%PoolSize;
            LineRenderer line=lines[i];
            if(!line)return;
            Vector3 offset=UnityEngine.Random.insideUnitSphere * radius*.90f;
            offset.y=Mathf.Abs(offset.y)*.70f+UnityEngine.Random.Range(1.0f,5.7f);
            origins[i]=origin+offset;
            Vector3 axis=UnityEngine.Random.onUnitSphere;
            axis.y=Mathf.Clamp(axis.y,-.58f,.58f);
            if(axis.sqrMagnitude<.1f)axis=Vector3.forward;
            directions[i]=axis.normalized;
            travel[i]=UnityEngine.Random.onUnitSphere*
                UnityEngine.Random.Range(1.8f,5.2f);
            // 1.6–6.8m long, and 3–11cm thick. Old version was
            // 0.5–3m long and 0.4–1.9cm thick.
            halfLengths[i]=UnityEngine.Random.Range(.8f,3.4f);
            widths[i]=UnityEngine.Random.Range(.035f,.110f);
            float variant=UnityEngine.Random.value;
            tints[i]=variant<.24f
                ? new Color(1f,.92f,.70f,.98f)
                : variant<.63f
                ? new Color(1f,.35f,.11f,.94f)
                : new Color(.95f,.11f,.14f,.92f);
            starts[i]=now;
            ends[i]=now+UnityEngine.Random.Range(.55f,1.20f);
            line.enabled=true;
        }
        private void OnDestroy()
        {
            if(ink)UnityEngine.Object.Destroy(ink);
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
                float distance=17f+attempt*4.5f;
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
                float score=count+attempt*.02f;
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
