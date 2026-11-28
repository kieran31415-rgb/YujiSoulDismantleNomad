using System;
using System.Collections.Generic;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// Sukuna's extra eye under the left eye (BOOK &gt; The Fallen's Incarnation &gt; Sukuna's True Form, 20 fingers).
    /// It is the player's OWN in-game eye: every triangle skinned to the left CreatureEye's parts (eyeball, lids,
    /// lashes, the lid skin) is cloned onto copies of those bones, under a head-space offset that shrinks it,
    /// tilts its outer corner up and sets it below and to the side of the real eye, on the cheek surface.
    /// Open it copies the real eye every frame (gaze and blinks); its lids close when The Fallen is off and open
    /// when it is on, using the eye's own close curves.
    /// </summary>
    internal sealed class ShrineExtraEye
    {
        private const float Shrink=.72f;        // of the real eye
        private const float Down=.021f;          // metres below the real eye
        private const float Out=.007f;           // metres toward the side of the face
        private const float TiltDegrees=22f;     // outer corner raised
        private const float OpenSeconds=.45f;

        private sealed class Part
        {
            internal Transform original, copy;
            internal CreatureEye.EyeMoveable moveable;   // null for child bones without close curves
        }
        private sealed class Clone { internal SkinnedMeshRenderer source, clone; internal Mesh sourceMesh; }

        private Creature bound;
        private bool built;
        private float retryAfter, nextBlocks;
        private int failures;
        private float closed=1f;
        private Transform head;
        private GameObject container;
        private readonly List<Part> parts=new List<Part>();
        private readonly List<Clone> clones=new List<Clone>();
        private readonly List<KeyValuePair<Renderer,Renderer>> rigidCopies=new List<KeyValuePair<Renderer,Renderer>>();
        private readonly List<UnityEngine.Object> owned=new List<UnityEngine.Object>();
        private readonly MaterialPropertyBlock block=new MaterialPropertyBlock();

        /// <param name="show">True Form chosen with 20 fingers (the eye stays, closed, while The Fallen is off).</param>
        /// <param name="open">The Fallen is on.</param>
        internal void Tick(Creature player,bool show,bool open)
        {
            if(player!=bound){Reset();bound=player;}
            if(!player)return;
            if(!show){if(built)Teardown();closed=1f;return;}
            if(!built && Time.unscaledTime>=retryAfter)
            {
                retryAfter=Time.unscaledTime+(failures<3?3f:20f);
                try{Build(player);}
                catch(Exception e){Debug.LogWarning("[SHRINE ExtraEye] build failed: "+e.Message);Teardown();}
                if(built)failures=0;else failures++;
            }
            if(!built)return;
            if(!head || !container){Teardown();return;}
            foreach(Clone c in clones)
                if(!c.source || c.source.sharedMesh!=c.sourceMesh && ShrineTrueForm.Unwrap(c.source.sharedMesh)!=c.sourceMesh){Teardown();retryAfter=Time.unscaledTime+1f;return;}
            closed=Mathf.MoveTowards(closed,open?0f:1f,Time.unscaledDeltaTime/OpenSeconds);
            foreach(var pair in rigidCopies)
                if(pair.Key && pair.Value)
                {
                    bool live=pair.Key.enabled && pair.Key.gameObject.activeInHierarchy;
                    if(pair.Value.enabled!=live)pair.Value.enabled=live;
                    pair.Value.shadowCastingMode=pair.Key.shadowCastingMode;pair.Value.gameObject.layer=pair.Key.gameObject.layer;
                }
            bool copyBlocks=Time.unscaledTime>=nextBlocks;
            if(copyBlocks)nextBlocks=Time.unscaledTime+.1f;
            foreach(Clone c in clones)
            {
                if(!c.clone)continue;
                bool live=c.source.enabled && c.source.gameObject.activeInHierarchy;
                if(c.clone.enabled!=live)c.clone.enabled=live;
                c.clone.shadowCastingMode=c.source.shadowCastingMode;
                c.clone.gameObject.layer=c.source.gameObject.layer;
                if(copyBlocks && live)
                {
                    c.source.GetPropertyBlock(block);c.clone.SetPropertyBlock(block);
                    for(int i=0;i<c.source.sharedMaterials.Length;i++){c.source.GetPropertyBlock(block,i);c.clone.SetPropertyBlock(block,i);}
                }
            }
        }

        /// <summary>Runs after animation, IK and the game's own eye update (DefaultExecutionOrder 31000).</summary>
        internal void Sync()
        {
            if(!built || !head)return;
            Quaternion toHead=Quaternion.Inverse(head.rotation);
            float headScale=Mathf.Max(1e-4f,head.lossyScale.x);
            float t=Mathf.SmoothStep(0f,1f,closed);
            foreach(Part p in parts)
            {
                if(!p.original || !p.copy)continue;
                Quaternion world=p.original.rotation;
                if(p.moveable!=null && p.moveable.curves!=null && p.original.parent && t>0f)
                {
                    Quaternion shut=p.original.parent.rotation*p.moveable.curves.TimeToQuaternion(1f);
                    world=Quaternion.Slerp(world,shut,t);
                }
                p.copy.localPosition=head.InverseTransformPoint(p.original.position);
                p.copy.localRotation=toHead*world;
                p.copy.localScale=p.original.lossyScale/headScale;
            }
        }

        internal void Reset(){Teardown();bound=null;failures=0;retryAfter=0f;closed=1f;}

        private void Build(Creature player)
        {
            Teardown();
            if(!player.centerEyes || player.allEyes==null)throw new InvalidOperationException("no eyes yet");
            head=ShrineTrueForm.PartBone(player,RagdollPart.Type.Head);
            if(!head)throw new InvalidOperationException("no head bone");
            Transform eyes=player.centerEyes;

            // The player's left eye: the CreatureEye whose parts sit on the left of the eye centre.
            CreatureEye left=null;Vector3 pivot=Vector3.zero;
            foreach(CreatureEye eye in player.allEyes)
            {
                if(!eye || eye.eyeParts==null || eye.eyeParts.Count==0)continue;
                Vector3 c=Vector3.zero;int n=0;
                foreach(var part in eye.eyeParts)if(part!=null && part.transform){c+=part.transform.position;n++;}
                if(n==0)continue;c/=n;
                if(Vector3.Dot(c-eyes.position,eyes.right)<0f && (!left || Vector3.Dot(c-eyes.position,eyes.right)<Vector3.Dot(pivot-eyes.position,eyes.right)))
                {left=eye;pivot=c;}
            }
            if(!left)throw new InvalidOperationException("no left CreatureEye");
            var moveables=new Dictionary<Transform,CreatureEye.EyeMoveable>();
            foreach(var part in left.eyeParts)if(part!=null && part.transform)moveables[part.transform]=part;

            container=new GameObject("SHRINE_TrueForm_ExtraEye");owned.Add(container);
            container.transform.SetParent(head,false);
            var inner=new GameObject("SHRINE_TrueForm_ExtraEye_Space").transform;
            inner.SetParent(container.transform,false);
            container.AddComponent<ShrineExtraEyeDriver>().owner=this;

            var copies=new Dictionary<Transform,Transform>();
            Func<Transform,Transform> copyOf=bone=>
            {
                Transform dup;
                if(copies.TryGetValue(bone,out dup))return dup;
                dup=new GameObject(bone.name+"_SHRINE_extra").transform;dup.SetParent(inner,false);
                copies[bone]=dup;
                CreatureEye.EyeMoveable m;moveables.TryGetValue(bone,out m);
                parts.Add(new Part{original=bone,copy=dup,moveable=m});
                return dup;
            };
            Func<Transform,bool> isEye=bone=>
            {
                if(!bone)return false;
                foreach(Transform t in moveables.Keys)if(bone==t || bone.IsChildOf(t))return true;
                return false;
            };

            SkinnedMeshRenderer headSkin=null;
            foreach(SkinnedMeshRenderer r in player.GetComponentsInChildren<SkinnedMeshRenderer>(false))
            {
                if(!r || !r.sharedMesh || r.name.StartsWith("SHRINE") || !r.sharedMesh.isReadable)continue;
                int hi=ShrineTrueForm.Index(r,head);
                if(hi<0)continue;
                if(ShrineFallenMarkings.IsHead(r) && ShrineFallenMarkings.IsBareSkin(r) && (!headSkin || r.sharedMesh.vertexCount>headSkin.sharedMesh.vertexCount))headSkin=r;
                Transform[] rb=r.bones;var eye=new bool[rb.Length];bool any=false;
                for(int i=0;i<rb.Length;i++)if(isEye(rb[i])){eye[i]=true;any=true;}
                if(!any)continue;
                Mesh mesh=r.sharedMesh;BoneWeight[] w=mesh.boneWeights;
                if(w==null || w.Length!=mesh.vertexCount)continue;
                var pick=new bool[w.Length];int picked=0;
                for(int i=0;i<w.Length;i++)
                {
                    BoneWeight b=w[i];
                    float s=(eye[b.boneIndex0]?b.weight0:0f)+(eye[b.boneIndex1]?b.weight1:0f)+(eye[b.boneIndex2]?b.weight2:0f)+(eye[b.boneIndex3]?b.weight3:0f);
                    if(s>=.35f){pick[i]=true;picked++;}
                }
                if(picked==0)continue;
                var tris=new List<int>[mesh.subMeshCount];int kept=0;
                for(int s=0;s<mesh.subMeshCount;s++)
                {
                    int[] t=mesh.GetTriangles(s);var keep=new List<int>();
                    for(int i=0;i+2<t.Length;i+=3)if(pick[t[i]] && pick[t[i+1]] && pick[t[i+2]]){keep.Add(t[i]);keep.Add(t[i+1]);keep.Add(t[i+2]);}
                    tris[s]=keep;kept+=keep.Count;
                }
                if(kept==0)continue;
                Mesh copy=UnityEngine.Object.Instantiate(mesh);copy.name=mesh.name+" (SHRINE extra eye)";
                for(int s=0;s<tris.Length;s++)copy.SetTriangles(tris[s],s,false);
                // Eye bones -> their copies. Any other bone (head, brow, cheek) -> the offset head space, rigidly:
                // its bind pose becomes the head's so those lid-edge vertices stay put relative to the eye.
                Matrix4x4[] bind=mesh.bindposes;var map=(Transform[])rb.Clone();
                for(int i=0;i<rb.Length;i++)
                {
                    if(eye[i])map[i]=copyOf(rb[i]);
                    else{map[i]=inner;bind[i]=bind[hi];}
                }
                copy.bindposes=bind;
                owned.Add(copy);
                var go=new GameObject("SHRINE_TrueForm_ExtraEye_"+r.name);owned.Add(go);
                go.transform.SetParent(r.transform.parent,false);
                go.transform.localPosition=r.transform.localPosition;go.transform.localRotation=r.transform.localRotation;go.transform.localScale=r.transform.localScale;
                go.layer=r.gameObject.layer;
                var smr=go.AddComponent<SkinnedMeshRenderer>();
                smr.sharedMesh=copy;smr.sharedMaterials=r.sharedMaterials;smr.bones=map;smr.rootBone=r.rootBone;
                Bounds bb=r.localBounds;bb.Expand(.3f);smr.localBounds=bb;
                smr.shadowCastingMode=r.shadowCastingMode;smr.receiveShadows=r.receiveShadows;smr.enabled=false;
                clones.Add(new Clone{source=r,clone=smr,sourceMesh=mesh});
            }
            // Eyeballs that are plain meshes parented under the eye bones (not skinned) are copied too.
            int rigid=0;
            foreach(MeshRenderer mr in player.GetComponentsInChildren<MeshRenderer>(false))
            {
                if(!mr || mr.name.StartsWith("SHRINE") || !isEye(mr.transform.parent))continue;
                MeshFilter mf=mr.GetComponent<MeshFilter>();if(!mf || !mf.sharedMesh)continue;
                var go=new GameObject("SHRINE_TrueForm_ExtraEye_"+mr.name);owned.Add(go);
                go.transform.SetParent(copyOf(mr.transform.parent),false);
                go.transform.localPosition=mr.transform.localPosition;go.transform.localRotation=mr.transform.localRotation;go.transform.localScale=mr.transform.localScale;
                go.layer=mr.gameObject.layer;
                go.AddComponent<MeshFilter>().sharedMesh=mf.sharedMesh;
                var copy=go.AddComponent<MeshRenderer>();copy.sharedMaterials=mr.sharedMaterials;
                copy.shadowCastingMode=mr.shadowCastingMode;copy.receiveShadows=mr.receiveShadows;
                rigidCopies.Add(new KeyValuePair<Renderer,Renderer>(mr,copy));rigid++;
            }
            if(clones.Count==0 && rigid==0)throw new InvalidOperationException("no geometry on the left eye");

            // Head-space offset about the eye's centre: shrink, raise the outer corner, move down and out, then
            // forward by however much further the cheek stands out than the eye socket.
            Vector3 up=eyes.up,right=eyes.right,forward=eyes.forward;
            Vector3 target=pivot-up*Down-right*Out;
            float lift=headSkin?Mathf.Clamp(Front(headSkin,head,target,forward)-Front(headSkin,head,pivot,forward)+.002f,-.004f,.03f):.008f;
            target+=forward*lift;
            float headScale=Mathf.Max(1e-4f,head.lossyScale.x);
            Vector3 pivotLocal=head.InverseTransformPoint(pivot);
            container.transform.localPosition=head.InverseTransformPoint(target);
            container.transform.localRotation=Quaternion.AngleAxis(TiltDegrees,head.InverseTransformDirection(forward).normalized);
            container.transform.localScale=Vector3.one*Shrink;
            inner.localPosition=-pivotLocal;
            built=true;
            Sync();
            Debug.Log("[SHRINE ExtraEye] built from "+clones.Count+" skinned + "+rigidCopies.Count+" rigid renderer(s), "+parts.Count+" eye bones, cheek lift "+(lift*1000f).ToString("F1")+"mm, head scale "+headScale.ToString("F2"));
        }

        /// <summary>How far forward (world metres, along the face) the head skin reaches around a point.</summary>
        private static float Front(SkinnedMeshRenderer skin,Transform head,Vector3 at,Vector3 forward)
        {
            int hi=ShrineTrueForm.Index(skin,head);
            Matrix4x4 m=head.localToWorldMatrix*skin.sharedMesh.bindposes[hi];
            float best=float.NegativeInfinity;
            foreach(Vector3 v in skin.sharedMesh.vertices)
            {
                Vector3 d=m.MultiplyPoint3x4(v)-at;float along=Vector3.Dot(d,forward);
                if((d-forward*along).sqrMagnitude<.007f*.007f && along>best)best=along;
            }
            return float.IsNegativeInfinity(best)?0f:best;
        }

        private void Teardown()
        {
            foreach(UnityEngine.Object o in owned)if(o)UnityEngine.Object.Destroy(o);
            owned.Clear();parts.Clear();clones.Clear();rigidCopies.Clear();
            container=null;built=false;
        }
    }

    [DefaultExecutionOrder(31000)]
    internal sealed class ShrineExtraEyeDriver : MonoBehaviour
    {
        internal ShrineExtraEye owner;
        private void LateUpdate(){ if(owner!=null)owner.Sync(); }
    }
}
