using System;
using System.Collections.Generic;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// Sukuna's second pair of eyes (BOOK &gt; The Fallen &gt; Sukuna's Eyes). Like Yuji, the player ALWAYS carries the
    /// closed lines under each eye; turning The Fallen on opens them, turning it off closes them again.
    ///
    /// Each extra eye is the player's OWN in-game eyeball (every triangle skinned to that CreatureEye's bones, copied
    /// onto copies of those bones that follow the real eye's gaze) under a head-space offset: smaller, outer corner
    /// tilted up, set below and to the side of the real eye with its front just proud of the cheek. Over it sit two
    /// eyelids built here: thin shells on the eyeball's sphere, drawn with the head's own skin material and texture
    /// coordinates taken from the cheek underneath (so they match the face, ink included), which part into an almond
    /// opening. While shut a fine dark crease marks the line.
    /// In True Form the right one is hidden: the face growth and its own eyes cover that side.
    /// </summary>
    internal sealed class ShrineExtraEye
    {
        private const float Shrink=.72f;
        private const float Down=.021f;          // metres below the real eye
        private const float Out=.007f;           // metres toward the side of the face
        private const float TiltDegrees=22f;     // outer corner raised
        private const float Proud=.0022f;        // eyeball front this far in front of the cheek
        private const float OpenSeconds=.45f;
        private const int Cols=17,Rows=8;
        private const float YawMax=58f,PitchMax=72f,OpenUpper=30f,OpenLower=16f;

        private sealed class Part { internal Transform original, copy; }
        private sealed class Clone { internal SkinnedMeshRenderer source, clone; internal Mesh sourceMesh; }
        private sealed class Side
        {
            internal bool right;
            internal GameObject container;
            internal readonly List<Part> parts=new List<Part>();
            internal readonly List<Clone> clones=new List<Clone>();
            internal readonly List<KeyValuePair<Renderer,Renderer>> rigid=new List<KeyValuePair<Renderer,Renderer>>();
            internal MeshRenderer lids;internal Mesh lidMesh;internal Vector3[] lidVerts;
            internal MeshRenderer crease;internal Material creaseMaterial;
            internal float radius;          // eyeball radius in head-local units
            internal float shownOpen=-1f;
        }

        private Creature bound;
        private bool built;
        private float retryAfter,nextBlocks;
        private int failures;
        private float open;
        private Transform head;
        private SkinnedMeshRenderer headSkin;
        private int skinSlot=-1;
        private readonly Side[] sides={new Side{right=false},new Side{right=true}};
        private readonly List<UnityEngine.Object> owned=new List<UnityEngine.Object>();
        private readonly MaterialPropertyBlock block=new MaterialPropertyBlock();
        private static Material creaseTemplate;

        /// <param name="show">BOOK &gt; The Fallen &gt; Sukuna's Eyes.</param>
        /// <param name="opened">The Fallen is on.</param>
        /// <param name="trueForm">True Form is showing (hides the right eye under the face growth).</param>
        internal void Tick(Creature player,bool show,bool opened,bool trueForm)
        {
            if(player!=bound){Reset();bound=player;}
            if(!player)return;
            if(!show){if(built)Teardown();open=0f;return;}
            if(!built && Time.unscaledTime>=retryAfter)
            {
                retryAfter=Time.unscaledTime+(failures<3?3f:20f);
                try{Build(player);}
                catch(Exception e){Debug.LogWarning("[SHRINE ExtraEye] build failed: "+e.Message);Teardown();}
                if(built)failures=0;else failures++;
            }
            if(!built)return;
            if(!head || !headSkin || headSkin.sharedMesh==null){Teardown();retryAfter=Time.unscaledTime+1f;return;}
            foreach(Side s in sides)foreach(Clone c in s.clones)
                if(!c.source || c.source.sharedMesh!=c.sourceMesh && ShrineTrueForm.Unwrap(c.source.sharedMesh)!=c.sourceMesh)
                {Teardown();retryAfter=Time.unscaledTime+1f;return;}
            open=Mathf.MoveTowards(open,opened?1f:0f,Time.unscaledDeltaTime/OpenSeconds);
            bool copyBlocks=Time.unscaledTime>=nextBlocks;
            if(copyBlocks)nextBlocks=Time.unscaledTime+.1f;
            bool headLive=headSkin.enabled && headSkin.gameObject.activeInHierarchy;
            foreach(Side s in sides)
            {
                if(!s.container)continue;
                bool visible=!(s.right && trueForm);
                if(s.container.activeSelf!=visible)s.container.SetActive(visible);
                if(!visible)continue;
                foreach(Clone c in s.clones)
                {
                    if(!c.clone)continue;
                    bool live=c.source.enabled && c.source.gameObject.activeInHierarchy;
                    if(c.clone.enabled!=live)c.clone.enabled=live;
                    c.clone.shadowCastingMode=c.source.shadowCastingMode;c.clone.gameObject.layer=c.source.gameObject.layer;
                    if(copyBlocks && live)
                    {
                        c.source.GetPropertyBlock(block);c.clone.SetPropertyBlock(block);
                        for(int i=0;i<c.source.sharedMaterials.Length;i++){c.source.GetPropertyBlock(block,i);c.clone.SetPropertyBlock(block,i);}
                    }
                }
                foreach(var pair in s.rigid)
                    if(pair.Key && pair.Value)
                    {
                        bool live=pair.Key.enabled && pair.Key.gameObject.activeInHierarchy;
                        if(pair.Value.enabled!=live)pair.Value.enabled=live;
                        pair.Value.shadowCastingMode=pair.Key.shadowCastingMode;pair.Value.gameObject.layer=pair.Key.gameObject.layer;
                    }
                if(s.lids)
                {
                    // First person hides the head (layer / shadows-only); the lids and crease follow it exactly.
                    if(s.lids.enabled!=headLive)s.lids.enabled=headLive;
                    s.lids.shadowCastingMode=headSkin.shadowCastingMode;s.lids.gameObject.layer=headSkin.gameObject.layer;
                    if(copyBlocks && skinSlot>=0){headSkin.GetPropertyBlock(block,skinSlot);s.lids.SetPropertyBlock(block,0);}
                    if(Mathf.Abs(s.shownOpen-open)>.001f){Shape(s,open);s.shownOpen=open;}
                }
                if(s.crease)
                {
                    bool creaseLive=headLive && headSkin.shadowCastingMode!=UnityEngine.Rendering.ShadowCastingMode.ShadowsOnly;
                    if(s.crease.enabled!=creaseLive)s.crease.enabled=creaseLive;
                    s.crease.gameObject.layer=headSkin.gameObject.layer;
                    if(s.creaseMaterial)s.creaseMaterial.color=new Color(.03f,.01f,.01f,Mathf.Lerp(.92f,0f,Mathf.SmoothStep(0f,1f,Mathf.Clamp01(open*1.6f))));
                }
            }
        }

        /// <summary>Copies the real eyes' gaze every frame (DefaultExecutionOrder 31000, after the game's eye update).</summary>
        internal void Sync()
        {
            if(!built || !head)return;
            Quaternion toHead=Quaternion.Inverse(head.rotation);
            float headScale=Mathf.Max(1e-4f,head.lossyScale.x);
            foreach(Side s in sides)
                foreach(Part p in s.parts)
                {
                    if(!p.original || !p.copy)continue;
                    p.copy.localPosition=head.InverseTransformPoint(p.original.position);
                    p.copy.localRotation=toHead*p.original.rotation;
                    p.copy.localScale=p.original.lossyScale/headScale;
                }
        }

        internal void Reset(){Teardown();bound=null;failures=0;retryAfter=0f;open=0f;}

        private void Build(Creature player)
        {
            Teardown();
            if(!player.centerEyes || player.allEyes==null)throw new InvalidOperationException("no eyes yet");
            head=ShrineTrueForm.PartBone(player,RagdollPart.Type.Head);
            if(!head)throw new InvalidOperationException("no head bone");
            Transform eyes=player.centerEyes;
            headSkin=null;
            var renderers=new List<SkinnedMeshRenderer>();
            foreach(SkinnedMeshRenderer r in player.GetComponentsInChildren<SkinnedMeshRenderer>(false))
            {
                if(!r || !r.sharedMesh || r.name.StartsWith("SHRINE") || !r.sharedMesh.isReadable || ShrineTrueForm.Index(r,head)<0)continue;
                renderers.Add(r);
                if(ShrineFallenMarkings.IsHead(r) && ShrineFallenMarkings.IsBareSkin(r) && (!headSkin || r.sharedMesh.vertexCount>headSkin.sharedMesh.vertexCount))headSkin=r;
            }
            if(!headSkin)throw new InvalidOperationException("no readable head skin");
            Material[] mats=headSkin.sharedMaterials;skinSlot=-1;
            for(int m=0;m<mats.Length;m++)if(mats[m] && !ShrineFallenMarkings.IsClothingMaterial(mats[m].name)){skinSlot=m;break;}
            if(skinSlot<0)throw new InvalidOperationException("no head skin material");

            // Head skin in world space once (for the cheek depth and the lids' texture coordinates).
            int hi=ShrineTrueForm.Index(headSkin,head);
            Matrix4x4 skinToWorld=head.localToWorldMatrix*headSkin.sharedMesh.bindposes[hi];
            Vector3[] hv=headSkin.sharedMesh.vertices;Vector2[] huv=headSkin.sharedMesh.uv;
            var skinWorld=new Vector3[hv.Length];for(int i=0;i<hv.Length;i++)skinWorld[i]=skinToWorld.MultiplyPoint3x4(hv[i]);

            // One driver on the head copies both eyes' gaze every frame (the right container can be inactive).
            var driver=head.gameObject.AddComponent<ShrineExtraEyeDriver>();driver.owner=this;owned.Add(driver);
            int made=0;
            foreach(CreatureEye eye in player.allEyes)
            {
                if(!eye || eye.eyeParts==null || eye.eyeParts.Count==0)continue;
                Vector3 c=Vector3.zero;int n=0;
                foreach(var part in eye.eyeParts)if(part!=null && part.transform){c+=part.transform.position;n++;}
                if(n==0)continue;c/=n;
                bool right=Vector3.Dot(c-eyes.position,eyes.right)>0f;
                Side s=sides[right?1:0];
                if(s.container)continue;
                BuildSide(player,s,eye,c,eyes,renderers,skinWorld,huv);
                made++;
            }
            if(made==0)throw new InvalidOperationException("no CreatureEye with parts");
            built=true;
            Sync();
            Debug.Log("[SHRINE ExtraEye] built "+made+" eye(s): eyeball radius "+(sides[0].radius*head.lossyScale.x*1000f).ToString("F1")+
                "mm, head skin "+headSkin.name+", clones L="+sides[0].clones.Count+"+"+sides[0].rigid.Count+" R="+sides[1].clones.Count+"+"+sides[1].rigid.Count);
        }

        private void BuildSide(Creature player,Side s,CreatureEye eye,Vector3 pivot,Transform eyes,List<SkinnedMeshRenderer> renderers,Vector3[] skinWorld,Vector2[] skinUv)
        {
            var roots=new List<Transform>();
            foreach(var part in eye.eyeParts)if(part!=null && part.transform)roots.Add(part.transform);
            Func<Transform,bool> isEye=bone=>{if(!bone)return false;foreach(Transform t in roots)if(bone==t || bone.IsChildOf(t))return true;return false;};

            s.container=new GameObject("SHRINE_ExtraEye_"+(s.right?"R":"L"));owned.Add(s.container);
            s.container.transform.SetParent(head,false);
            var inner=new GameObject("SHRINE_ExtraEye_Space").transform;inner.SetParent(s.container.transform,false);

            var copies=new Dictionary<Transform,Transform>();
            Func<Transform,Transform> copyOf=bone=>
            {
                Transform dup;
                if(copies.TryGetValue(bone,out dup))return dup;
                dup=new GameObject(bone.name+"_SHRINE_extra").transform;dup.SetParent(inner,false);
                copies[bone]=dup;s.parts.Add(new Part{original=bone,copy=dup});
                return dup;
            };

            var distances=new List<float>();
            foreach(SkinnedMeshRenderer r in renderers)
            {
                int hi=ShrineTrueForm.Index(r,head);
                Transform[] rb=r.bones;var isE=new bool[rb.Length];bool any=false;
                for(int i=0;i<rb.Length;i++)if(isEye(rb[i])){isE[i]=true;any=true;}
                if(!any)continue;
                Mesh mesh=r.sharedMesh;BoneWeight[] w=mesh.boneWeights;
                if(w==null || w.Length!=mesh.vertexCount)continue;
                Matrix4x4[] bind=mesh.bindposes;Vector3[] mv=mesh.vertices;
                var pick=new bool[w.Length];int picked=0;
                for(int i=0;i<w.Length;i++)
                {
                    BoneWeight b=w[i];
                    float e=(isE[b.boneIndex0]?b.weight0:0f)+(isE[b.boneIndex1]?b.weight1:0f)+(isE[b.boneIndex2]?b.weight2:0f)+(isE[b.boneIndex3]?b.weight3:0f);
                    if(e<.35f)continue;
                    pick[i]=true;picked++;
                    if(isE[b.boneIndex0] && b.weight0>.6f && rb[b.boneIndex0])
                        distances.Add(Vector3.Distance((rb[b.boneIndex0].localToWorldMatrix*bind[b.boneIndex0]).MultiplyPoint3x4(mv[i]),pivot));
                }
                if(picked==0)continue;
                var tris=new List<int>[mesh.subMeshCount];int kept=0;
                for(int sm=0;sm<mesh.subMeshCount;sm++)
                {
                    int[] t=mesh.GetTriangles(sm);var keep=new List<int>();
                    for(int i=0;i+2<t.Length;i+=3)if(pick[t[i]] && pick[t[i+1]] && pick[t[i+2]]){keep.Add(t[i]);keep.Add(t[i+1]);keep.Add(t[i+2]);}
                    tris[sm]=keep;kept+=keep.Count;
                }
                if(kept==0)continue;
                Mesh copy=UnityEngine.Object.Instantiate(mesh);copy.name=mesh.name+" (SHRINE extra eye)";
                for(int sm=0;sm<tris.Length;sm++)copy.SetTriangles(tris[sm],sm,false);
                var map=(Transform[])rb.Clone();
                for(int i=0;i<rb.Length;i++){if(isE[i])map[i]=copyOf(rb[i]);else{map[i]=inner;bind[i]=bind[hi];}}
                copy.bindposes=bind;owned.Add(copy);
                var go=new GameObject("SHRINE_ExtraEye_"+r.name);owned.Add(go);
                go.transform.SetParent(r.transform.parent,false);
                go.transform.localPosition=r.transform.localPosition;go.transform.localRotation=r.transform.localRotation;go.transform.localScale=r.transform.localScale;
                go.layer=r.gameObject.layer;
                var smr=go.AddComponent<SkinnedMeshRenderer>();
                smr.sharedMesh=copy;smr.sharedMaterials=r.sharedMaterials;smr.bones=map;smr.rootBone=r.rootBone;
                Bounds bb=r.localBounds;bb.Expand(.3f);smr.localBounds=bb;
                smr.shadowCastingMode=r.shadowCastingMode;smr.receiveShadows=r.receiveShadows;smr.enabled=false;
                s.clones.Add(new Clone{source=r,clone=smr,sourceMesh=mesh});
            }
            foreach(MeshRenderer mr in player.GetComponentsInChildren<MeshRenderer>(false))
            {
                if(!mr || mr.name.StartsWith("SHRINE") || !isEye(mr.transform.parent))continue;
                MeshFilter mf=mr.GetComponent<MeshFilter>();if(!mf || !mf.sharedMesh)continue;
                var go=new GameObject("SHRINE_ExtraEye_"+mr.name);owned.Add(go);
                go.transform.SetParent(copyOf(mr.transform.parent),false);
                go.transform.localPosition=mr.transform.localPosition;go.transform.localRotation=mr.transform.localRotation;go.transform.localScale=mr.transform.localScale;
                go.layer=mr.gameObject.layer;
                go.AddComponent<MeshFilter>().sharedMesh=mf.sharedMesh;
                var copy=go.AddComponent<MeshRenderer>();copy.sharedMaterials=mr.sharedMaterials;
                copy.shadowCastingMode=mr.shadowCastingMode;copy.receiveShadows=mr.receiveShadows;
                s.rigid.Add(new KeyValuePair<Renderer,Renderer>(mr,copy));
                distances.Add(mr.bounds.extents.magnitude*.58f);
            }
            float radiusWorld=0f;
            if(distances.Count>0){distances.Sort();radiusWorld=distances[Mathf.Min(distances.Count-1,(int)(distances.Count*.9f))];}
            if(radiusWorld<.006f || radiusWorld>.02f)radiusWorld=.0115f*head.lossyScale.x;

            // Placement: below and out from the real eye, front of the (shrunk) eyeball just proud of the cheek.
            Vector3 up=eyes.up,right=eyes.right,forward=eyes.forward;
            float side=s.right?1f:-1f;
            Vector3 spot=pivot-up*Down+right*(Out*side);
            float cheek=Front(skinWorld,spot,forward);
            Vector3 target=spot+forward*(cheek+Proud-radiusWorld*Shrink);
            float headScale=Mathf.Max(1e-4f,head.lossyScale.x);
            Vector3 pivotLocal=head.InverseTransformPoint(pivot);
            Vector3 fwdLocal=head.InverseTransformDirection(forward).normalized,upLocal=head.InverseTransformDirection(up).normalized;
            s.container.transform.localPosition=head.InverseTransformPoint(target);
            // Outer corner up on both sides (the outer corner is on the left of the left eye, the right of the right).
            s.container.transform.localRotation=Quaternion.AngleAxis(TiltDegrees*-side,fwdLocal);
            s.container.transform.localScale=Vector3.one*Shrink;
            inner.localPosition=-pivotLocal;
            s.radius=radiusWorld/headScale;

            // Eyelids on the eyeball's sphere, in the eye's own frame (looking along the face).
            var lidRoot=new GameObject("SHRINE_ExtraEye_Lids").transform;
            lidRoot.SetParent(inner,false);lidRoot.localPosition=pivotLocal;
            lidRoot.localRotation=Quaternion.LookRotation(fwdLocal,upLocal);
            lidRoot.gameObject.layer=headSkin.gameObject.layer;
            s.lidMesh=new Mesh{name="SHRINE extra eyelids"};owned.Add(s.lidMesh);
            s.lidVerts=new Vector3[Cols*Rows*2];
            var tri=new List<int>();
            for(int lid=0;lid<2;lid++)
                for(int j=0;j<Rows-1;j++)for(int i=0;i<Cols-1;i++)
                {
                    int a=lid*Cols*Rows+j*Cols+i,b=a+1,c=a+Cols,d=c+1;
                    // Faces point out of the sphere, towards the viewer, for both lids (checked numerically).
                    if(lid==0){tri.Add(a);tri.Add(b);tri.Add(c);tri.Add(b);tri.Add(d);tri.Add(c);}
                    else{tri.Add(a);tri.Add(c);tri.Add(b);tri.Add(b);tri.Add(c);tri.Add(d);}
                }
            Shape(s,0f);
            s.lidMesh.vertices=s.lidVerts;s.lidMesh.SetTriangles(tri,0);
            // Texture coordinates: the cheek skin right under each lid point (inverse-distance of the 4 nearest).
            s.container.transform.localPosition=head.InverseTransformPoint(target);   // ensure world transforms are current
            var luv=new Vector2[s.lidVerts.Length];var lcol=new Color32[s.lidVerts.Length];
            for(int i=0;i<luv.Length;i++)
            {
                Vector3 wp=lidRoot.TransformPoint(s.lidVerts[i]);
                luv[i]=SkinUv(skinWorld,skinUv,wp);lcol[i]=new Color32(255,255,255,255);
            }
            s.lidMesh.uv=luv;s.lidMesh.uv2=luv;s.lidMesh.colors32=lcol;
            s.lidMesh.RecalculateNormals();s.lidMesh.RecalculateTangents();s.lidMesh.RecalculateBounds();
            var lidGo=lidRoot.gameObject;
            lidGo.AddComponent<MeshFilter>().sharedMesh=s.lidMesh;
            s.lids=lidGo.AddComponent<MeshRenderer>();
            s.lids.sharedMaterial=headSkin.sharedMaterials[skinSlot];
            s.lids.shadowCastingMode=headSkin.shadowCastingMode;

            // The line: a fine dark crease along the closed slit.
            if(!creaseTemplate)
            {
                Shader sh=Shader.Find("Sprites/Default");
                if(sh)creaseTemplate=new Material(sh){name="SHRINE extra eye crease"};
            }
            if(creaseTemplate)
            {
                var cm=new Mesh{name="SHRINE extra eye crease"};owned.Add(cm);
                var cv=new List<Vector3>();var ct=new List<int>();
                float r=s.radius*1.075f;
                for(int i=0;i<Cols;i++)
                {
                    float yaw=Mathf.Lerp(-YawMax,YawMax,i/(float)(Cols-1))*.92f;
                    float k=Mathf.Cos(yaw/YawMax*Mathf.PI*.5f);
                    float half=Mathf.Lerp(.06f,.55f,Mathf.Pow(Mathf.Max(0f,k),.7f))*.001f/headScale/Shrink;   // 0.06..0.55mm
                    Quaternion q=Quaternion.Euler(0f,yaw,0f);
                    float dp=half/r*Mathf.Rad2Deg;
                    cv.Add(q*Quaternion.Euler(-dp,0f,0f)*new Vector3(0f,0f,r));   // upper edge
                    cv.Add(q*Quaternion.Euler(dp,0f,0f)*new Vector3(0f,0f,r));    // lower edge
                    if(i>0){int a=cv.Count-4;ct.Add(a);ct.Add(a+1);ct.Add(a+2);ct.Add(a+1);ct.Add(a+3);ct.Add(a+2);}
                }
                cm.SetVertices(cv);cm.SetTriangles(ct,0);cm.RecalculateBounds();
                var cg=new GameObject("SHRINE_ExtraEye_Crease");cg.transform.SetParent(lidRoot,false);cg.layer=headSkin.gameObject.layer;
                cg.AddComponent<MeshFilter>().sharedMesh=cm;
                s.crease=cg.AddComponent<MeshRenderer>();
                s.creaseMaterial=new Material(creaseTemplate);s.creaseMaterial.renderQueue=3001;owned.Add(s.creaseMaterial);
                s.crease.sharedMaterial=s.creaseMaterial;s.crease.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        /// <summary>Lid shells for an opening amount: both meet on the slit when shut, part into an almond when open.</summary>
        private static void Shape(Side s,float amount)
        {
            float t=Mathf.SmoothStep(0f,1f,amount);
            float r=s.radius*1.06f;
            for(int lid=0;lid<2;lid++)
                for(int j=0;j<Rows;j++)for(int i=0;i<Cols;i++)
                {
                    float u=i/(float)(Cols-1),yaw=Mathf.Lerp(-YawMax,YawMax,u);
                    float almond=Mathf.Pow(Mathf.Max(0f,Mathf.Cos((u*2f-1f)*Mathf.PI*.5f)),.8f);
                    float edge=(lid==0?OpenUpper:OpenLower)*t*almond;
                    float pitch=Mathf.Lerp(edge,PitchMax,j/(float)(Rows-1));
                    if(lid==1)pitch=-pitch;
                    // Unity: +X rotation tips forward downwards, so "pitch up" is a negative X angle.
                    s.lidVerts[lid*Cols*Rows+j*Cols+i]=Quaternion.Euler(-pitch,yaw,0f)*new Vector3(0f,0f,r);
                }
            if(s.lidMesh && s.lidMesh.vertexCount==s.lidVerts.Length){s.lidMesh.vertices=s.lidVerts;s.lidMesh.RecalculateNormals();s.lidMesh.RecalculateBounds();}
        }

        /// <summary>How far forward (world metres) the head skin reaches around a point.</summary>
        private static float Front(Vector3[] skinWorld,Vector3 at,Vector3 forward)
        {
            float best=float.NegativeInfinity;
            foreach(Vector3 v in skinWorld)
            {
                Vector3 d=v-at;float along=Vector3.Dot(d,forward);
                if((d-forward*along).sqrMagnitude<.007f*.007f && along>best)best=along;
            }
            return float.IsNegativeInfinity(best)?0f:best;
        }

        private static Vector2 SkinUv(Vector3[] skinWorld,Vector2[] uv,Vector3 at)
        {
            if(uv==null || uv.Length!=skinWorld.Length)return Vector2.zero;
            var bestI=new int[4];var bestD=new float[4];
            for(int k=0;k<4;k++){bestI[k]=-1;bestD[k]=float.MaxValue;}
            for(int i=0;i<skinWorld.Length;i++)
            {
                float d=(skinWorld[i]-at).sqrMagnitude;
                if(d>=bestD[3])continue;
                int k=3;while(k>0 && d<bestD[k-1]){bestD[k]=bestD[k-1];bestI[k]=bestI[k-1];k--;}
                bestD[k]=d;bestI[k]=i;
            }
            Vector2 sum=Vector2.zero;float wsum=0f;
            for(int k=0;k<4;k++){if(bestI[k]<0)continue;float w=1f/(Mathf.Sqrt(bestD[k])+.0005f);sum+=uv[bestI[k]]*w;wsum+=w;}
            return wsum>0f?sum/wsum:Vector2.zero;
        }

        private void Teardown()
        {
            foreach(UnityEngine.Object o in owned)if(o)UnityEngine.Object.Destroy(o);
            owned.Clear();
            for(int i=0;i<sides.Length;i++)sides[i]=new Side{right=i==1};
            headSkin=null;built=false;
        }
    }

    [DefaultExecutionOrder(31000)]
    internal sealed class ShrineExtraEyeDriver : MonoBehaviour
    {
        internal ShrineExtraEye owner;
        private void LateUpdate(){ if(owner!=null)owner.Sync(); }
    }
}
