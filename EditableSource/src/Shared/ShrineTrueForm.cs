using System;
using System.Collections.Generic;
using System.IO;
using ThunderRoad;
using UnityEngine;
using UnityEngine.Rendering;

namespace ShrineNomad
{
    /// <summary>
    /// Sukuna's true form, built at runtime on the player's own body (BOOK &gt; The Fallen's Incarnation &gt;
    /// Sukuna's True Form; only while The Fallen is on with all 20 fingers):
    ///  - a second, lower pair of arms: every skinned renderer's arm triangles (skin, sleeves, gloves) cloned and
    ///    bound to duplicate arm bones that copy the real arms' pose every frame, shifted down the torso;
    ///  - the real 3D stomach mouth (lips, mouth cavity, teeth, tongue) and the face growth with its eyes, taken
    ///    from the uploaded Sukuna model (Assets/TrueForm/*.mesh) and conformed onto this body's own surface;
    ///  - a hole cut in the belly under the mouth so its cavity is visible.
    /// Positions are worked out in the skin mesh's bind-pose space, so the pose at build time does not matter.
    /// </summary>
    internal sealed class ShrineTrueForm
    {
        // ---- model constants (Assets/TrueForm was exported in model metres, relative to the model's eye centre) ----
        private const float ModelEyeHeight=1.753f;          // model feet to eye centre
        private const float MouthHeight=-.595f;             // mouth centre below the eye centre
        private const float HoleA=.097f,HoleB=.036f;        // the mouth opening (the model's lip line)
        private const float LipBand=1.75f;                  // the body skin is sculpted into lips out to this many radii
        private const float PatchNeutral=.55f;            // the lip patch texture's skin was normalised to this grey
        private const float EmergeSeconds=.7f;

        /// <summary>Holed belly meshes back to the originals, so the markings do not read a hole as a wardrobe change.</summary>
        private static readonly Dictionary<Mesh,Mesh> holedToOriginal=new Dictionary<Mesh,Mesh>();
        internal static Mesh Unwrap(Mesh mesh)
        {
            Mesh original;
            return mesh!=null && holedToOriginal.TryGetValue(mesh,out original) && original ? original : mesh;
        }

        private sealed class ArmClone
        {
            internal SkinnedMeshRenderer source, clone;
            internal Mesh sourceMesh, mesh;
            internal LODGroup group;
        }
        private sealed class BoneCopy { internal Transform original, copy; internal bool left; }
        private sealed class Hole { internal SkinnedMeshRenderer renderer; internal Mesh original, holed; }
        private sealed class Piece { internal SkinnedMeshRenderer renderer, reference; internal int skinSlot=-1; }

        private struct Frame
        {
            internal Vector3 eye, right, up, forward;
            internal float k;              // rest units per model metre
            internal Vector3 Rest(float x,float y,float f){return eye+(right*x+up*y+forward*f)*k;}
            internal void Model(Vector3 p,out float x,out float y,out float f)
            { Vector3 d=(p-eye)/k; x=Vector3.Dot(d,right); y=Vector3.Dot(d,up); f=Vector3.Dot(d,forward); }
        }

        /// <summary>Front-surface height field of one skin mesh, in model metres, with the nearest vertex per cell.</summary>
        private sealed class SurfaceGrid
        {
            private readonly float x0,y0,cell;private readonly int nx,ny;
            private readonly float[] depth;private readonly int[] vertex;private readonly bool[] known;
            private readonly Vector2[] uvs;   // the body skin's own texture coordinate at the front surface
            internal int Filled;
            internal SurfaceGrid(float xMin,float xMax,float yMin,float yMax,float cellSize)
            {
                x0=xMin;y0=yMin;cell=cellSize;
                nx=Mathf.Max(2,(int)((xMax-xMin)/cell)+1);ny=Mathf.Max(2,(int)((yMax-yMin)/cell)+1);
                depth=new float[nx*ny];vertex=new int[nx*ny];known=new bool[nx*ny];uvs=new Vector2[nx*ny];
                for(int i=0;i<depth.Length;i++){depth[i]=float.NegativeInfinity;vertex[i]=-1;}
            }
            internal bool Inside(float x,float y){return x>=x0 && y>=y0 && x<x0+(nx-1)*cell && y<y0+(ny-1)*cell;}
            internal void Splat(float x,float y,float f,int v,Vector2 uv)
            {
                if(!Inside(x,y))return;
                int i=(int)((y-y0)/cell)*nx+(int)((x-x0)/cell);
                if(f>depth[i]){depth[i]=f;vertex[i]=v;uvs[i]=uv;if(!known[i]){known[i]=true;Filled++;}}
            }
            internal Vector2 Uv(float x,float y)
            {
                float fx=Mathf.Clamp((x-x0)/cell,0f,nx-1.001f),fy=Mathf.Clamp((y-y0)/cell,0f,ny-1.001f);
                int i=(int)fx,j=(int)fy;float tx=fx-i,ty=fy-j;
                return Vector2.Lerp(Vector2.Lerp(uvs[j*nx+i],uvs[j*nx+i+1],tx),Vector2.Lerp(uvs[(j+1)*nx+i],uvs[(j+1)*nx+i+1],tx),ty);
            }
            internal void Finish()
            {
                // Fill empty cells from their neighbours (diffusion), then blur ~1cm like the model's field.
                var next=new float[depth.Length];var nextV=new int[depth.Length];var nextUv=new Vector2[depth.Length];var add=new List<int>(256);
                for(int pass=0;pass<400;pass++)
                {
                    add.Clear();
                    for(int y=0;y<ny;y++)for(int x=0;x<nx;x++)
                    {
                        int i=y*nx+x;if(known[i])continue;
                        float sum=0f;int count=0,v=-1;Vector2 uvSum=Vector2.zero;
                        for(int dy=-1;dy<=1;dy++)for(int dx=-1;dx<=1;dx++)
                        {
                            int xx=x+dx,yy=y+dy;if(xx<0||yy<0||xx>=nx||yy>=ny)continue;
                            int j=yy*nx+xx;if(!known[j])continue;sum+=depth[j];uvSum+=uvs[j];count++;if(v<0)v=vertex[j];
                        }
                        if(count==0)continue;next[i]=sum/count;nextV[i]=v;nextUv[i]=uvSum/count;add.Add(i);
                    }
                    if(add.Count==0)break;
                    foreach(int i in add){depth[i]=next[i];vertex[i]=nextV[i];uvs[i]=nextUv[i];known[i]=true;}
                }
                for(int i=0;i<depth.Length;i++)if(!known[i])depth[i]=0f;
                int r=Mathf.Max(1,Mathf.RoundToInt(.006f/cell));
                for(int k=0;k<2;k++){Blur(r,true);Blur(r,false);}
            }
            private void Blur(int r,bool horizontal)
            {
                var copy=(float[])depth.Clone();
                for(int y=0;y<ny;y++)for(int x=0;x<nx;x++)
                {
                    float sum=0f;int count=0;
                    for(int d=-r;d<=r;d++)
                    {
                        int xx=horizontal?x+d:x,yy=horizontal?y:y+d;
                        if(xx<0||yy<0||xx>=nx||yy>=ny)continue;sum+=copy[yy*nx+xx];count++;
                    }
                    depth[y*nx+x]=sum/count;
                }
            }
            internal float Depth(float x,float y)
            {
                float fx=Mathf.Clamp((x-x0)/cell,0f,nx-1.001f),fy=Mathf.Clamp((y-y0)/cell,0f,ny-1.001f);
                int i=(int)fx,j=(int)fy;float tx=fx-i,ty=fy-j;
                float a=depth[j*nx+i],b=depth[j*nx+i+1],c=depth[(j+1)*nx+i],d=depth[(j+1)*nx+i+1];
                return Mathf.Lerp(Mathf.Lerp(a,b,tx),Mathf.Lerp(c,d,tx),ty);
            }
            internal int Vertex(float x,float y)
            {
                int i=Mathf.Clamp(Mathf.RoundToInt((x-x0)/cell),0,nx-1),j=Mathf.Clamp(Mathf.RoundToInt((y-y0)/cell),0,ny-1);
                return vertex[j*nx+i];
            }
        }

        private Creature bound;
        private string root;
        private bool built;
        private float emerge;
        private float retryAfter,nextCheck,nextBlocks;
        private int failures;
        private GameObject boneRoot;
        private Transform torsoBone;
        private Matrix4x4 torsoBind;
        private Vector3 lowerLeft,lowerRight;  // rest-space shoulder offsets of the lower pair
        private readonly List<ArmClone> arms=new List<ArmClone>();
        private readonly List<BoneCopy> bones=new List<BoneCopy>();
        private readonly List<Hole> holes=new List<Hole>();
        private readonly List<Piece> pieces=new List<Piece>();
        private readonly List<UnityEngine.Object> owned=new List<UnityEngine.Object>();
        private readonly HashSet<int> builtFrom=new HashSet<int>();
        private readonly MaterialPropertyBlock block=new MaterialPropertyBlock();
        private bool holesApplied;

        // ------------------------------------------------------------------ casting with the lower hands
        /// <summary>
        /// While an upper hand holds something (weapon, staff, object) and has a spell equipped, its lower hand
        /// casts instead: the caster's magic source is moved to the lower palm and the trigger fires it. The spell
        /// wheel stays with the upper hand (the held item keeps its own alternate use), so spells can't be changed
        /// from the lower hand.
        /// </summary>
        private sealed class LowerCast
        {
            internal Transform hand,copy,proxy,originalSource;
            internal SpellCaster caster;
            internal bool redirected,firing;
        }
        private readonly LowerCast[] casting=new LowerCast[2];

        private void LowerHandCasting(Creature player)
        {
            for(int side=0;side<2;side++)
            {
                LowerCast c=casting[side];
                if(c==null)continue;
                RagdollHand hand=player.GetHand(side==0?Side.Left:Side.Right);
                SpellCaster caster=hand?hand.caster:null;
                bool want=emerge>.9f && c.copy && c.hand && caster && hand.grabbedHandle && caster.spellInstance!=null &&
                          hand.playerHand!=null && hand.playerHand.controlHand!=null;
                if(!want){Release(c);continue;}
                if(!c.redirected || c.caster!=caster)
                {
                    Release(c);
                    if(!caster.magicSource)continue;
                    if(!c.proxy){c.proxy=new GameObject("SHRINE_LowerPalm_"+(side==0?"L":"R")).transform;c.proxy.SetParent(c.copy,false);}
                    // The palm point keeps the same place relative to the lower hand as the magic source has to the upper.
                    c.proxy.localPosition=c.hand.InverseTransformPoint(caster.magicSource.position);
                    c.proxy.localRotation=Quaternion.Inverse(c.hand.rotation)*caster.magicSource.rotation;
                    c.caster=caster;c.originalSource=caster.magicSource;
                    caster.magicSource=c.proxy;c.redirected=true;
                    Debug.Log("[SHRINE TrueForm] "+(side==0?"left":"right")+" lower hand casts "+caster.spellInstance.id+" (upper hand holding "+hand.grabbedHandle.name+")");
                }
                // Grabbing blocks casting on that hand; the lower hand is free.
                caster.ClearDisallowCasting();
                float axis=hand.playerHand.controlHand.useAxis;
                bool press=axis>=.5f;
                if(press!=c.firing){caster.Fire(press);c.firing=press;}
                if(press)caster.FireAxis(axis);
            }
        }

        private static void Release(LowerCast c)
        {
            if(c==null || !c.redirected)return;
            try
            {
                if(c.caster)
                {
                    if(c.firing)c.caster.Fire(false);
                    if(c.caster.magicSource==c.proxy)c.caster.magicSource=c.originalSource;
                }
            }
            catch(Exception e){Debug.LogWarning("[SHRINE TrueForm] lower-hand cast release: "+e.Message);}
            c.firing=false;c.redirected=false;c.caster=null;
        }

        private void ReleaseCasting(){for(int i=0;i<casting.Length;i++){Release(casting[i]);casting[i]=null;}}

        internal static bool Wanted(bool fallenActive)
        {
            return fallenActive && ShrineFallenSettings.TrueForm && Mathf.Clamp(ShrineFingerSettings.FingerCount,1,20)==20;
        }

        internal void Tick(Creature player,string modRoot,bool wanted)
        {
            if(player!=bound || modRoot!=root){Reset();bound=player;root=modRoot;}
            if(!player || String.IsNullOrEmpty(root))return;
            if(wanted && !built && Time.unscaledTime>=retryAfter)
            {
                retryAfter=Time.unscaledTime+(failures<3?3f:15f);
                try{Build(player);}
                catch(Exception e){Debug.LogWarning("[SHRINE TrueForm] build failed: "+e);Teardown();}
                if(!built)failures++;else failures=0;
            }
            if(!built)return;
            emerge=Mathf.MoveTowards(emerge,wanted?1f:0f,Time.unscaledDeltaTime/EmergeSeconds);
            if(!wanted && emerge<=0f){Teardown();return;}
            if(Time.unscaledTime>=nextCheck)
            {
                nextCheck=Time.unscaledTime+1f;
                if(Stale(player))
                {
                    Debug.Log("[SHRINE TrueForm] body renderers changed: rebuilding");
                    float keep=emerge;Teardown();
                    if(wanted){retryAfter=0f;try{Build(player);}catch(Exception e){Debug.LogWarning("[SHRINE TrueForm] rebuild failed: "+e.Message);Teardown();}}
                    emerge=keep;if(!built)return;
                }
            }
            bool show=emerge>.35f;
            SetHoles(show);
            foreach(Piece p in pieces)
            {
                if(!p.renderer)continue;
                bool live=show && p.reference && p.reference.enabled && p.reference.gameObject.activeInHierarchy;
                if(p.renderer.enabled!=live)p.renderer.enabled=live;
                if(p.reference){p.renderer.shadowCastingMode=p.reference.shadowCastingMode;p.renderer.gameObject.layer=p.reference.gameObject.layer;}
                // The skin ring carries the body's live skin values (ink, wounds) like the body itself.
                if(live && p.skinSlot>=0 && Time.unscaledTime>=nextBlocks){p.reference.GetPropertyBlock(block,p.skinSlot);p.renderer.SetPropertyBlock(block,1);}
            }
            LowerHandCasting(player);
            bool copyBlocks=Time.unscaledTime>=nextBlocks;
            if(copyBlocks)nextBlocks=Time.unscaledTime+.1f;
            foreach(ArmClone a in arms)
            {
                if(!a.clone)continue;
                bool live=emerge>.02f && a.source && a.source.enabled && a.source.gameObject.activeInHierarchy;
                if(a.clone.enabled!=live)a.clone.enabled=live;
                if(!live)continue;
                a.clone.shadowCastingMode=a.source.shadowCastingMode;
                a.clone.gameObject.layer=a.source.gameObject.layer;
                if(copyBlocks)
                {
                    // Skin ink (the singular bands), wound reveal masks and tints live in property blocks.
                    a.source.GetPropertyBlock(block);a.clone.SetPropertyBlock(block);
                    int count=a.source.sharedMaterials.Length;
                    // An EMPTY per-material block must not be copied: it would hide the renderer-wide one (skin tint),
                    // which is why the lower arms were a lighter shade (R38 test 3).
                    for(int i=0;i<count;i++)
                    {
                        a.source.GetPropertyBlock(block,i);
                        if(block.isEmpty)a.clone.SetPropertyBlock(null,i);else a.clone.SetPropertyBlock(block,i);
                    }
                }
            }
        }

        internal void Reset(){Teardown();bound=null;root=null;failures=0;retryAfter=0f;emerge=0f;}

        // ------------------------------------------------------------------ per-frame arm copy
        internal void SyncBones()
        {
            if(!built || !torsoBone)return;
            Matrix4x4 restToWorld=torsoBone.localToWorldMatrix*torsoBind;
            float t=Mathf.SmoothStep(0f,1f,emerge);
            Vector3 left=restToWorld.MultiplyVector(lowerLeft)*t,right=restToWorld.MultiplyVector(lowerRight)*t;
            foreach(BoneCopy b in bones)
            {
                if(!b.original || !b.copy)continue;
                b.copy.SetPositionAndRotation(b.original.position+(b.left?left:right),b.original.rotation);
                b.copy.localScale=b.original.lossyScale;
            }
        }

        // ------------------------------------------------------------------ build
        private void Build(Creature player)
        {
            var clock=System.Diagnostics.Stopwatch.StartNew();
            Teardown();
            if(!player.ragdoll || !player.centerEyes)throw new InvalidOperationException("player has no ragdoll/eyes yet");
            Transform head=PartBone(player,RagdollPart.Type.Head),torso=PartBone(player,RagdollPart.Type.Torso);
            Transform leftArm=PartBone(player,RagdollPart.Type.LeftArm),rightArm=PartBone(player,RagdollPart.Type.RightArm);
            if(!head || !torso || !leftArm || !rightArm)throw new InvalidOperationException("missing ragdoll mesh bones");

            var all=new List<SkinnedMeshRenderer>(player.GetComponentsInChildren<SkinnedMeshRenderer>(true));
            all.RemoveAll(r=>!Usable(r));
            SkinnedMeshRenderer headSkin=Best(all,r=>ShrineFallenMarkings.IsBareSkin(r) && ShrineFallenMarkings.IsHead(r) && Index(r,head)>=0);
            SkinnedMeshRenderer torsoSkin=Best(all,r=>ShrineFallenMarkings.IsBareSkin(r) && !ShrineFallenMarkings.IsHead(r) &&
                !ShrineFallenMarkings.IsSkinLegs(r) && Index(r,torso)>=0);
            if(!torsoSkin)throw new InvalidOperationException("no readable torso skin renderer");

            Frame torsoFrame;
            if(!MakeFrame(player,torsoSkin,Index(torsoSkin,head)>=0?head:torso,out torsoFrame))
                throw new InvalidOperationException("torso frame failed");
            // The mouth sits on the upper abdomen: 37% of the way from the hips to the neck, sized by that span
            // (calibrated on the SDK male, where it matched the model). Eye height put it at the belt in game.
            Transform hips=player.ragdoll.rootPart?player.ragdoll.rootPart.meshBone:null,neck=PartBone(player,RagdollPart.Type.Neck);
            if(hips && neck)
            {
                Vector3 h=RestPosition(torsoSkin,torso,hips),n=RestPosition(torsoSkin,torso,neck);
                float span=Vector3.Dot(n-h,torsoFrame.up);
                if(span>1e-4f)
                {
                    torsoFrame.k=1.633f*span;
                    float target=Vector3.Dot(h,torsoFrame.up)+.368f*span;
                    torsoFrame.eye+=torsoFrame.up*(target-(Vector3.Dot(torsoFrame.eye,torsoFrame.up)+torsoFrame.k*MouthHeight));
                }
            }
            torsoBone=torso;torsoBind=torsoSkin.sharedMesh.bindposes[Index(torsoSkin,torso)];
            lowerLeft=(torsoFrame.up*-.16f+torsoFrame.right*.03f-torsoFrame.forward*.012f)*torsoFrame.k;
            lowerRight=(torsoFrame.up*-.16f-torsoFrame.right*.03f-torsoFrame.forward*.012f)*torsoFrame.k;

            boneRoot=new GameObject("SHRINE_TrueForm_LowerArmBones");
            owned.Add(boneRoot);
            boneRoot.AddComponent<ShrineTrueFormDriver>().owner=this;

            Color skinTone=SkinTone(torsoSkin);
            string dir=Path.Combine(root,"Assets","TrueForm");

            // Stomach mouth (+ the belly opening under it).
            SurfaceGrid belly=Surface(torsoSkin,torsoFrame,-.22f,.22f,MouthHeight-.17f,MouthHeight+.15f,.005f);
            AddPiece(dir,"stomach_lips",torsoSkin,torsoFrame,belly,Color.white,.3f);
            AddPiece(dir,"stomach_teeth",torsoSkin,torsoFrame,belly,Color.white,.55f);
            AddPiece(dir,"stomach_tongue",torsoSkin,torsoFrame,belly,Color.white,.6f);
            foreach(SkinnedMeshRenderer r in all)PrepareHole(r,torsoSkin,torso,torsoFrame,belly);

            // Face growth and extra eyes.
            Frame faceFrame;
            if(headSkin && MakeFrame(player,headSkin,head,out faceFrame))
            {
                SurfaceGrid face=Surface(headSkin,faceFrame,-.14f,.14f,-.17f,.15f,.004f);
                if(face.Filled>40)
                {
                    AddPiece(dir,"face_growth",headSkin,faceFrame,face,Color.white,.35f);
                    AddPiece(dir,"face_eyes",headSkin,faceFrame,face,Color.white,.85f);
                    try{AddHair(dir,headSkin,faceFrame);}
                    catch(Exception e){Debug.LogWarning("[SHRINE TrueForm] hair skipped: "+e.Message);}
                }
                else Debug.LogWarning("[SHRINE TrueForm] head mesh did not cover the face area; face growth skipped");
            }
            else Debug.LogWarning("[SHRINE TrueForm] no readable head skin; face growth skipped");

            // Lower arms: every renderer that has arm triangles (skin, sleeves, gloves, bracers).
            var copies=new Dictionary<Transform,Transform>();
            Func<Transform,bool> isLeft=ArmTest(player,true),isRight=ArmTest(player,false);
            foreach(SkinnedMeshRenderer r in all)
            {
                CloneArms(r,isLeft,true,copies);
                CloneArms(r,isRight,false,copies);
                builtFrom.Add(r.GetInstanceID());
            }
            // The lower pair's hands (for casting while the upper hands are busy).
            for(int side=0;side<2;side++)
            {
                Transform hand=PartBone(player,side==0?RagdollPart.Type.LeftHand:RagdollPart.Type.RightHand);
                Transform copy;
                casting[side]=new LowerCast{hand=hand,copy=hand && copies.TryGetValue(hand,out copy)?copy:null};
            }
            built=arms.Count>0 || pieces.Count>0;
            Debug.Log("[SHRINE TrueForm] built: lower-arm renderers="+arms.Count+" bones="+bones.Count+" pieces="+pieces.Count+
                " belly holes="+holes.Count+" scale="+torsoFrame.k.ToString("F3")+" torso="+torsoSkin.name+" head="+(headSkin?headSkin.name:"none")+
                " skinTone="+skinTone+" in "+clock.ElapsedMilliseconds+"ms");
            SyncBones();
        }

        internal static Transform PartBone(Creature c,RagdollPart.Type type)
        {
            Transform top=null;
            foreach(RagdollPart p in c.ragdoll.parts)
            {
                if(!p || p.type!=type || !p.meshBone)continue;
                if(!top || top.IsChildOf(p.meshBone))top=p.meshBone;
            }
            return top;
        }

        /// <summary>Bind-pose position of a bone in r's mesh space (through the torso bone if r does not use it).</summary>
        private static Vector3 RestPosition(SkinnedMeshRenderer r,Transform torso,Transform bone)
        {
            int i=Index(r,bone);
            if(i>=0)return r.sharedMesh.bindposes[i].inverse.MultiplyPoint3x4(Vector3.zero);
            int t=Index(r,torso);
            return (torso.localToWorldMatrix*r.sharedMesh.bindposes[t]).inverse.MultiplyPoint3x4(bone.position);
        }

        private static float Ellipse(float x,float y,float a,float b){return (x/a)*(x/a)+(y/b)*(y/b);}

        internal static int Index(SkinnedMeshRenderer r,Transform bone)
        {
            Transform[] b=r.bones;if(b==null)return -1;
            for(int i=0;i<b.Length;i++)if(b[i]==bone)return i;
            return -1;
        }

        private static SkinnedMeshRenderer Best(List<SkinnedMeshRenderer> list,Predicate<SkinnedMeshRenderer> ok)
        {
            SkinnedMeshRenderer best=null;
            foreach(var r in list)
                if(r.sharedMesh.isReadable && r.sharedMesh.bindposes.Length>0 && ok(r) && (!best || r.sharedMesh.vertexCount>best.sharedMesh.vertexCount))best=r;
            return best;
        }

        private static Vector3 Snap(Vector3 v)
        {
            Vector3 a=new Vector3(Mathf.Abs(v.x),Mathf.Abs(v.y),Mathf.Abs(v.z));
            if(a.x>=a.y && a.x>=a.z)return new Vector3(Mathf.Sign(v.x),0f,0f);
            if(a.y>=a.z)return new Vector3(0f,Mathf.Sign(v.y),0f);
            return new Vector3(0f,0f,Mathf.Sign(v.z));
        }

        /// <summary>Eye centre, axes and scale in this renderer's bind-pose space (through a bone rigid with the eyes).</summary>
        private static bool MakeFrame(Creature player,SkinnedMeshRenderer r,Transform bone,out Frame f)
        {
            f=default(Frame);
            int bi=Index(r,bone);if(bi<0)return false;
            Matrix4x4 restToWorld=bone.localToWorldMatrix*r.sharedMesh.bindposes[bi];
            Matrix4x4 worldToRest=restToWorld.inverse;
            Transform eyes=player.centerEyes;
            f.eye=worldToRest.MultiplyPoint3x4(eyes.position);
            f.up=Snap(worldToRest.MultiplyVector(eyes.up));
            f.forward=Snap(worldToRest.MultiplyVector(eyes.forward));
            if(Mathf.Abs(Vector3.Dot(f.up,f.forward))>.5f)return false;
            f.right=Vector3.Cross(f.up,f.forward);
            float worldPerRest=restToWorld.MultiplyVector(f.up).magnitude;
            float eyesHeight=player.morphology!=null?player.morphology.eyesHeight:0f;
            if(eyesHeight<1f || eyesHeight>2.6f)eyesHeight=1.62f;
            f.k=eyesHeight/ModelEyeHeight/Mathf.Max(1e-5f,worldPerRest);
            return true;
        }

        private static SurfaceGrid Surface(SkinnedMeshRenderer r,Frame f,float x0,float x1,float y0,float y1,float cell)
        {
            var grid=new SurfaceGrid(x0,x1,y0,y1,cell);
            Mesh mesh=r.sharedMesh;Vector3[] v=mesh.vertices;
            Vector2[] tex=mesh.uv;bool hasUv=tex!=null && tex.Length==v.Length;
            var mx=new float[v.Length];var my=new float[v.Length];var mf=new float[v.Length];
            for(int i=0;i<v.Length;i++)f.Model(v[i],out mx[i],out my[i],out mf[i]);
            Material[] mats=r.sharedMaterials;
            for(int s=0;s<mesh.subMeshCount;s++)
            {
                if(s<mats.Length && mats[s] && ShrineFallenMarkings.IsClothingMaterial(mats[s].name))continue;
                int[] t=mesh.GetTriangles(s);
                for(int i=0;i+2<t.Length;i+=3)
                {
                    int a=t[i],b=t[i+1],c=t[i+2];
                    if(!grid.Inside(mx[a],my[a]) && !grid.Inside(mx[b],my[b]) && !grid.Inside(mx[c],my[c]))continue;
                    const int n=3;
                    for(int p=0;p<=n;p++)for(int q=0;q<=n-p;q++)
                    {
                        float u=p/(float)n,w=q/(float)n,z=1f-u-w;
                        int near=z>=u&&z>=w?a:(u>=w?b:c);
                        grid.Splat(mx[a]*z+mx[b]*u+mx[c]*w,my[a]*z+my[b]*u+my[c]*w,mf[a]*z+mf[b]*u+mf[c]*w,near,
                            hasUv?tex[a]*z+tex[b]*u+tex[c]*w:Vector2.zero);
                    }
                }
            }
            grid.Finish();
            return grid;
        }

        // ------------------------------------------------------------------ model pieces
        private void AddPiece(string dir,string name,SkinnedMeshRenderer reference,Frame f,SurfaceGrid grid,Color tint,float smooth)
        {
            string meshPath=Path.Combine(dir,name+".mesh"),texPath=Path.Combine(dir,name+".png");
            if(!File.Exists(meshPath) || !File.Exists(texPath)){Debug.LogWarning("[SHRINE TrueForm] missing asset "+name);return;}
            int count;float[] data;int[] tris;
            using(var reader=new BinaryReader(File.OpenRead(meshPath)))
            {
                if(new string(reader.ReadChars(4))!="SHTF" || reader.ReadInt32()!=1)throw new InvalidDataException("bad true-form mesh "+name);
                count=reader.ReadInt32();int indices=reader.ReadInt32();
                data=new float[count*8];for(int i=0;i<data.Length;i++)data[i]=reader.ReadSingle();
                tris=new int[indices];for(int i=0;i<indices;i++)tris[i]=reader.ReadInt32();
            }
            BoneWeight[] source=reference.sharedMesh.boneWeights;
            var pos=new Vector3[count];var nrm=new Vector3[count];var uv=new Vector2[count];var weights=new BoneWeight[count];var colors=new Color32[count];
            for(int i=0;i<count;i++)
            {
                int o=i*8;float x=data[o],y=data[o+1],h=data[o+2];
                // The model's mouth runs 20cm deep (the tongue came out of the player's back, R38 test 3): keep it
                // shallow, and draw the deep back teeth in toward the middle so they stay inside the body.
                if(name.StartsWith("stomach") && h<0f)h*=.5f;
                // Teeth and tongue are rigid (one depth for the whole set: conforming each vertex bent them, R38
                // test 4), and a touch smaller so the back teeth stay inside the curve of the belly.
                bool rigid=name=="stomach_teeth" || name=="stomach_tongue";
                if(rigid){x*=.88f;y=MouthHeight+(y-MouthHeight)*.88f;h*=.88f;}
                pos[i]=f.Rest(x,y,h+(rigid?grid.Depth(0f,MouthHeight):grid.Depth(x,y)));
                nrm[i]=(f.right*data[o+3]+f.up*data[o+4]+f.forward*data[o+5]).normalized;
                uv[i]=new Vector2(data[o+6],data[o+7]);
                int v=grid.Vertex(x,y);
                weights[i]=v>=0 && v<source.Length?source[v]:new BoneWeight{boneIndex0=0,weight0=1f};
                colors[i]=new Color32(255,255,255,255);
            }
            // The lip patch's outer ring is drawn with the body's OWN skin material and texture coordinates, so the
            // mouth is moulded into the belly with no visible edge (R38 test 2 looked like a hole with a mouth in it).
            // R38 test 3: the lips are now the body's own skin, sculpted (PrepareHole); of the model's lip patch only
            // the inside of the mouth is kept.
            int skinSlot=-1;int[] skinTris=null;
            if(name=="stomach_lips")
            {
                var inside=new List<int>(tris.Length);
                for(int t=0;t+2<tris.Length;t+=3)
                    if(data[tris[t]*8+2]<-.002f && data[tris[t+1]*8+2]<-.002f && data[tris[t+2]*8+2]<-.002f &&
                       Ellipse((data[tris[t]*8]+data[tris[t+1]*8]+data[tris[t+2]*8])/3f,
                               (data[tris[t]*8+1]+data[tris[t+1]*8+1]+data[tris[t+2]*8+1])/3f-MouthHeight,.13f,.06f)<1f)
                    {inside.Add(tris[t]);inside.Add(tris[t+1]);inside.Add(tris[t+2]);}
                tris=inside.ToArray();
            }
            if(skinSlot>=0)
            {
                var keep=new List<int>(tris.Length);var ring=new List<int>(tris.Length);
                var remap=new Dictionary<int,int>();
                var p2=new List<Vector3>(pos);var n2=new List<Vector3>(nrm);var u2=new List<Vector2>(uv);var w2=new List<BoneWeight>(weights);var c2=new List<Color32>(colors);
                Func<int,float> rad=i=>{float ex=data[i*8]/PatchA,ey=(data[i*8+1]-MouthHeight)/PatchB;return Mathf.Sqrt(ex*ex+ey*ey);};
                for(int t=0;t+2<tris.Length;t+=3)
                {
                    int ta=tris[t],tb=tris[t+1],tc=tris[t+2];
                    if(Mathf.Min(rad(ta),Mathf.Min(rad(tb),rad(tc)))<.6f){keep.Add(ta);keep.Add(tb);keep.Add(tc);continue;}
                    foreach(int i in new[]{ta,tb,tc})
                    {
                        int k;
                        if(!remap.TryGetValue(i,out k))
                        {
                            k=p2.Count;remap[i]=k;
                            p2.Add(pos[i]);n2.Add(nrm[i]);w2.Add(weights[i]);c2.Add(colors[i]);
                            u2.Add(grid.Uv(data[i*8],data[i*8+1]));
                        }
                        ring.Add(k);
                    }
                }
                pos=p2.ToArray();nrm=n2.ToArray();uv=u2.ToArray();weights=w2.ToArray();colors=c2.ToArray();
                tris=keep.ToArray();skinTris=ring.ToArray();count=pos.Length;
            }
            var mesh=new Mesh{name="SHRINE TrueForm "+name};
            if(count>65535)mesh.indexFormat=IndexFormat.UInt32;
            mesh.vertices=pos;mesh.normals=nrm;mesh.uv=uv;mesh.uv2=uv;mesh.colors32=colors;
            if(skinTris!=null){mesh.subMeshCount=2;mesh.SetTriangles(tris,0);mesh.SetTriangles(skinTris,1);}
            else mesh.triangles=tris;
            mesh.boneWeights=weights;mesh.bindposes=reference.sharedMesh.bindposes;
            mesh.RecalculateBounds();mesh.RecalculateTangents();
            owned.Add(mesh);

            var image=new Texture2D(2,2,TextureFormat.RGBA32,true);
            if(!ImageConversion.LoadImage(image,File.ReadAllBytes(texPath),false))throw new InvalidDataException("bad texture "+name);
            image.wrapMode=TextureWrapMode.Clamp;image.name="SHRINE TrueForm "+name;owned.Add(image);
            Material material=MakeMaterial(image,reference,tint,smooth);owned.Add(material);

            var go=new GameObject("SHRINE_TrueForm_"+name);
            go.transform.SetParent(reference.transform.parent,false);
            go.transform.localPosition=reference.transform.localPosition;go.transform.localRotation=reference.transform.localRotation;go.transform.localScale=reference.transform.localScale;
            go.layer=reference.gameObject.layer;
            var smr=go.AddComponent<SkinnedMeshRenderer>();
            smr.sharedMesh=mesh;
            if(skinTris!=null)smr.sharedMaterials=new[]{material,reference.sharedMaterials[skinSlot]};
            else smr.sharedMaterial=material;
            smr.bones=reference.bones;smr.rootBone=reference.rootBone;
            Bounds b=reference.localBounds;b.Expand(.3f);smr.localBounds=b;
            smr.shadowCastingMode=reference.shadowCastingMode;smr.receiveShadows=true;smr.enabled=false;
            owned.Add(go);
            pieces.Add(new Piece{renderer=smr,reference=reference,skinSlot=skinTris!=null?skinSlot:-1});
        }

        // ------------------------------------------------------------------ Sukuna's hair
        /// <summary>
        /// Sukuna's spiky hair, modelled here on the player's own scalp: blades swept back over the head (lifted at
        /// the front, lying flatter at the sides and back) on a thin hair-textured cap so no scalp shows between
        /// them. Drawn with the game's own lit skin shader and a pink strand texture, skinned to the head.
        /// The player's own hair renderers are hidden while it shows.
        /// </summary>
        private void AddHair(string dir,SkinnedMeshRenderer head,Frame f)
        {
            string texPath=Path.Combine(dir,"hair_sukuna.png");
            if(!File.Exists(texPath))return;
            Mesh hm=head.sharedMesh;Vector3[] v=hm.vertices;Vector3[] nrm=hm.normals;int[] tri=hm.triangles;
            if(nrm==null || nrm.Length!=v.Length)return;
            BoneWeight[] bw=hm.boneWeights;
            var mx=new float[v.Length];var my=new float[v.Length];var mf=new float[v.Length];var ok=new bool[v.Length];
            float k=f.k;
            var shell=new Vector3[v.Length];var dh=new float[v.Length];
            for(int i=0;i<v.Length;i++)
            {
                f.Model(v[i],out mx[i],out my[i],out mf[i]);
                float t=Mathf.Clamp01((mf[i]-.02f)/-.12f);
                float hairline=Mathf.Lerp(.075f,-.055f,t);   // 7.5cm above the eyes at the front, 5.5cm below at the back
                bool ear=Mathf.Abs(mx[i])>.055f && my[i]<.03f && mf[i]>-.11f;
                ok[i]=my[i]>hairline-.004f && Vector3.Dot(nrm[i].normalized,f.up)>-.3f && !ear;
                // The hair's body: a shell over the scalp, thin at the hairline and the sides, ~2cm thick on top.
                float d=Mathf.SmoothStep(0f,1f,Mathf.Clamp01((my[i]-hairline)/.06f));dh[i]=d;
                float sidef=Mathf.Clamp01((Mathf.Abs(mx[i])-.045f)/.03f)*Mathf.Clamp01((.11f-my[i])/.05f);
                shell[i]=v[i]+nrm[i].normalized*((.003f+.020f*d*(1f-.7f*sidef))*k);
            }
            var scalp=new List<int>();for(int i=0;i<v.Length;i++)if(ok[i])scalp.Add(i);
            if(scalp.Count<8)return;
            var pos=new List<Vector3>();var uv=new List<Vector2>();var w=new List<BoneWeight>();var tris=new List<int>();
            var rng=new System.Random(7);
            float cell=.030f*k;var taken=new HashSet<long>();
            Vector3 up=f.up,fwd=f.forward,right=Vector3.Cross(up,fwd);
            const int Steps=10,Sec=8;
            var path=new Vector3[Steps];
            foreach(int i in scalp)
            {
                Vector3 kp=shell[i]+new Vector3(.37f,.61f,.19f)*cell;
                long key=((long)Mathf.FloorToInt(kp.x/cell)*73856093L)^((long)Mathf.FloorToInt(kp.y/cell)*19349663L)^((long)Mathf.FloorToInt(kp.z/cell)*83492791L);
                if(!taken.Add(key))continue;
                if(Mathf.Abs(mx[i])>.05f && my[i]<.05f)continue;   // nothing sprouts above the ears
                float r0=(float)rng.NextDouble(),r1=(float)rng.NextDouble(),r2=(float)rng.NextDouble(),r3=(float)rng.NextDouble(),r4=(float)rng.NextDouble();
                float front=Mathf.Clamp01(mf[i]/.07f),side=Mathf.Clamp01((Mathf.Abs(mx[i])-.045f)/.04f);
                float back=Mathf.Clamp01((-mf[i]-.04f)/.06f),top=Mathf.Clamp01((my[i]-.08f)/.06f);
                Vector3 lat=right*Mathf.Sign(mx[i]);
                // Each lock lies along the hair shell first, then lifts up and back into a tapered point.
                Vector3 sweep=up*(1f+.6f*front+.8f*back)-fwd*(.6f-.4f*front+.3f*side-.2f*back)+lat*(.1f*side)+right*((r0-.5f)*.3f);
                Vector3 d1=(up*(1.6f+1f*front+.3f*top)-fwd*(.75f-.35f*front+.2f*side)+lat*(.25f*side)+right*((r1-.5f)*.45f)).normalized;
                float L=(.10f+.04f*r2)*(1f+.45f*front+.2f*top)*(1f-.5f*side)*(1f-.15f*back)*k;
                float hug=Mathf.Min(.9f,.18f+.2f*side+.3f*back-.1f*front);
                float Wd=(.042f+.014f*r3)*k*(1f-.3f*side),TH=(.011f+.004f*r4)*k;
                Vector3 sp,sn;Surface(shell[i],shell,nrm,scalp,out sp,out sn);
                Vector3 q=sp-sn*(.004f*k);
                for(int st=0;st<Steps;st++)
                {
                    float t=st/(float)(Steps-1);path[st]=q;
                    Surface(q,shell,nrm,scalp,out sp,out sn);
                    Vector3 along=(sweep-sn*Vector3.Dot(sweep,sn)).normalized;
                    float u=Mathf.Pow(Mathf.Clamp01((t-hug)/(1f-hug)),1.3f);
                    q+=(along*(1f-u)+d1*u).normalized*(L/(Steps-1));
                    Surface(q,shell,nrm,scalp,out sp,out sn);
                    float h=Vector3.Dot(q-sp,sn),mn=(-.004f+.012f*t)*k;
                    if(h<mn)q+=sn*(mn-h);
                }
                int start=pos.Count;BoneWeight bone=bw[i];
                for(int st=0;st<Steps;st++)
                {
                    float t=st/(float)(Steps-1);
                    Vector3 tg=(path[Mathf.Min(st+1,Steps-1)]-path[Mathf.Max(st-1,0)]).normalized;
                    Surface(path[st],shell,nrm,scalp,out sp,out sn);
                    Vector3 nn=(sn-tg*Vector3.Dot(sn,tg)).normalized,sd=Vector3.Cross(tg,nn);
                    float wd=Wd*Mathf.Min(1f,.45f+t/.18f*.55f)*Mathf.Pow(1f-t,.85f)+.0008f*k,th=TH*Mathf.Pow(1f-t,.7f)+.0006f*k;
                    for(int a2=0;a2<Sec;a2++)
                    {
                        float ang=2f*Mathf.PI*a2/Sec,c=Mathf.Cos(ang),si=Mathf.Sin(ang);
                        pos.Add(path[st]+sd*(c*wd*.5f)+nn*(si*th*.5f-c*c*th*.35f));   // flattened, slightly cupped lock
                        uv.Add(new Vector2(a2/(float)Sec,t));w.Add(bone);
                    }
                }
                for(int st=0;st<Steps-1;st++)
                    for(int a2=0;a2<Sec;a2++)
                    {
                        int n2=(a2+1)%Sec,i0=start+st*Sec;
                        // Outward faces: cross(b-a,c-a) points along sd at angle 0 (same winding as the preview).
                        tris.Add(i0+a2);tris.Add(i0+Sec+a2);tris.Add(i0+n2);
                        tris.Add(i0+n2);tris.Add(i0+Sec+a2);tris.Add(i0+Sec+n2);
                    }
            }
            // The shell itself, hair-textured with strands running up from the hairline.
            var map=new Dictionary<int,int>();
            for(int t=0;t+2<tri.Length;t+=3)
            {
                if(!ok[tri[t]] || !ok[tri[t+1]] || !ok[tri[t+2]])continue;
                for(int c=0;c<3;c++)
                {
                    int vi=tri[t+c],m;
                    if(!map.TryGetValue(vi,out m))
                    {
                        m=pos.Count;map[vi]=m;pos.Add(shell[vi]);
                        float az=Mathf.Atan2(mx[vi],mf[vi]+.02f);
                        uv.Add(new Vector2(Mathf.Repeat(az/Mathf.PI*9f,1f),Mathf.Min(.6f,.1f+dh[vi]*.5f)));w.Add(bw[vi]);
                    }
                    tris.Add(m);
                }
            }
            if(pos.Count==0)return;
            var mesh=new Mesh{name="SHRINE TrueForm Sukuna hair"};
            if(pos.Count>65535)mesh.indexFormat=IndexFormat.UInt32;
            mesh.SetVertices(pos);mesh.SetUVs(0,uv);mesh.SetUVs(1,uv);
            var white=new Color32[pos.Count];for(int i=0;i<white.Length;i++)white[i]=new Color32(255,255,255,255);mesh.colors32=white;
            mesh.SetTriangles(tris,0);mesh.boneWeights=w.ToArray();mesh.bindposes=hm.bindposes;
            mesh.RecalculateNormals();mesh.RecalculateBounds();mesh.RecalculateTangents();owned.Add(mesh);
            var image=new Texture2D(2,2,TextureFormat.RGBA32,true);
            ImageConversion.LoadImage(image,File.ReadAllBytes(texPath),false);image.name="SHRINE Sukuna hair";owned.Add(image);
            Material material=MakeMaterial(image,head,Color.white,.35f);owned.Add(material);
            var go=new GameObject("SHRINE_TrueForm_hair");owned.Add(go);
            go.transform.SetParent(head.transform.parent,false);
            go.transform.localPosition=head.transform.localPosition;go.transform.localRotation=head.transform.localRotation;go.transform.localScale=head.transform.localScale;
            go.layer=head.gameObject.layer;
            var smr=go.AddComponent<SkinnedMeshRenderer>();
            smr.sharedMesh=mesh;smr.sharedMaterial=material;smr.bones=head.bones;smr.rootBone=head.rootBone;
            Bounds bb=head.localBounds;bb.Expand(.4f);smr.localBounds=bb;
            smr.shadowCastingMode=head.shadowCastingMode;smr.enabled=false;
            pieces.Add(new Piece{renderer=smr,reference=head});
            // Hide the player's own hair while Sukuna's shows.
            foreach(SkinnedMeshRenderer r in bound.GetComponentsInChildren<SkinnedMeshRenderer>(false))
                if(r && !r.name.StartsWith("SHRINE") && r.enabled && (r.name.IndexOf("hair",StringComparison.OrdinalIgnoreCase)>=0 ||
                   (r.sharedMesh && r.sharedMesh.name.IndexOf("hair",StringComparison.OrdinalIgnoreCase)>=0)))
                {r.enabled=false;hiddenHair.Add(r);}
            Debug.Log("[SHRINE TrueForm] Sukuna hair: "+pos.Count+" vertices; player hair hidden: "+hiddenHair.Count);
        }
        /// <summary>Point and normal on the scalp under q (inverse-distance blend of the 4 nearest scalp vertices).</summary>
        private static void Surface(Vector3 q,Vector3[] v,Vector3[] nrm,List<int> scalp,out Vector3 p,out Vector3 n)
        {
            int[] best={-1,-1,-1,-1};float[] bd={1e9f,1e9f,1e9f,1e9f};
            foreach(int i in scalp)
            {
                float d=(v[i]-q).sqrMagnitude;
                if(d>=bd[3])continue;
                int j=3;while(j>0 && bd[j-1]>d){bd[j]=bd[j-1];best[j]=best[j-1];j--;}
                bd[j]=d;best[j]=i;
            }
            p=Vector3.zero;n=Vector3.zero;float sum=0f;
            for(int j=0;j<4;j++)
            {
                if(best[j]<0)continue;
                float wt=1f/(Mathf.Sqrt(bd[j])+1e-4f);sum+=wt;
                p+=v[best[j]]*wt;n+=nrm[best[j]].normalized*wt;
            }
            p/=Mathf.Max(sum,1e-6f);n=n.normalized;
        }
        private readonly List<Renderer> hiddenHair=new List<Renderer>();

        private static bool litLooked;
        private static Material MakeMaterial(Texture2D image,SkinnedMeshRenderer reference,Color tint,float smooth)
        {
            // Always the player's own skin shader: URP/Lit is found by name on Quest but its variants are stripped,
            // so it drew solid magenta (R38 test). The skin shader is guaranteed to render here.
            Material skin=null;
            foreach(Material s in reference.sharedMaterials)if(s && !ShrineFallenMarkings.IsClothingMaterial(s.name)){skin=s;break;}
            if(!skin)skin=reference.sharedMaterial;
            Material m=new Material(skin);
            Shader sh=m.shader;
            for(int p=0;p<sh.GetPropertyCount();p++)
            {
                if(sh.GetPropertyType(p)!=ShaderPropertyType.Texture)continue;
                string n=sh.GetPropertyName(p).ToLowerInvariant();
                if(n.Contains("bump") || n.Contains("normal") || n.Contains("detail") || n.Contains("reveal") || n.Contains("blood"))
                    m.SetTexture(sh.GetPropertyNameId(p),null);
            }
            if(!litLooked){litLooked=true;Debug.Log("[SHRINE TrueForm] piece shader (cloned skin): "+sh.name);}
            m.name="SHRINE TrueForm "+image.name;
            m.mainTexture=image;
            if(m.HasProperty("_BaseMap"))m.SetTexture("_BaseMap",image);
            if(m.HasProperty("_MainTex"))m.SetTexture("_MainTex",image);
            if(m.HasProperty("_BaseColor"))m.SetColor("_BaseColor",tint);
            if(m.HasProperty("_Color"))m.SetColor("_Color",tint);
            return m;
        }

        /// <summary>Colour ratio that turns the model's skin into this body's skin (for the lip and eyelid patches).</summary>
        private static Color SkinTone(SkinnedMeshRenderer r)
        {
            try
            {
                Material skin=null;
                foreach(Material s in r.sharedMaterials)if(s && !ShrineFallenMarkings.IsClothingMaterial(s.name)){skin=s;break;}
                if(!skin)return Color.white;
                Texture basis=skin.HasProperty("_BaseMap")?skin.GetTexture("_BaseMap"):skin.HasProperty("_MainTex")?skin.GetTexture("_MainTex"):null;
                Color tint=skin.HasProperty("_BaseColor")?skin.GetColor("_BaseColor"):skin.HasProperty("_Color")?skin.GetColor("_Color"):Color.white;
                if(!basis)return Color.white;
                var rt=RenderTexture.GetTemporary(32,32,0,RenderTextureFormat.ARGB32,RenderTextureReadWrite.sRGB);
                RenderTexture previous=RenderTexture.active;
                var read=new Texture2D(32,32,TextureFormat.RGBA32,false);
                try
                {
                    Graphics.Blit(basis,rt);RenderTexture.active=rt;
                    read.ReadPixels(new Rect(0,0,32,32),0,0);read.Apply();
                }
                finally{RenderTexture.active=previous;RenderTexture.ReleaseTemporary(rt);}
                Color32[] px=read.GetPixels32();UnityEngine.Object.Destroy(read);
                var rs=new List<float>();var gs=new List<float>();var bs=new List<float>();
                foreach(Color32 c in px)
                {
                    float rr=c.r/255f,gg=c.g/255f,bb=c.b/255f,mx=Mathf.Max(rr,Mathf.Max(gg,bb));
                    if(mx<.12f || mx>.97f || rr<bb)continue;   // skip padding, highlights and non-skin blues
                    rs.Add(rr);gs.Add(gg);bs.Add(bb);
                }
                if(rs.Count<20)return Color.white;
                rs.Sort();gs.Sort();bs.Sort();int m=rs.Count/2;
                Color game=new Color(rs[m]*tint.r,gs[m]*tint.g,bs[m]*tint.b);
                return new Color(Mathf.Clamp(game.r/PatchNeutral,.35f,1.9f),Mathf.Clamp(game.g/PatchNeutral,.35f,1.9f),Mathf.Clamp(game.b/PatchNeutral,.35f,1.9f),1f);
            }
            catch(Exception e){Debug.LogWarning("[SHRINE TrueForm] skin tone read failed: "+e.Message);return Color.white;}
        }

        // ------------------------------------------------------------------ belly opening
        private const float PatchA=.16f,PatchB=.095f;   // extent of the model belly skin around the lips
        private sealed class HoleBuilder
        {
            internal readonly List<Vector3> pos=new List<Vector3>(),nrm=new List<Vector3>();
            internal readonly List<Vector4> tan=new List<Vector4>();
            internal readonly List<Vector4>[] uv=new List<Vector4>[8];
            internal readonly List<Color32> col=new List<Color32>();
            internal readonly List<BoneWeight> bw=new List<BoneWeight>();
            internal readonly List<Vector3> model=new List<Vector3>();
            internal readonly List<List<Vector3>[]> shapes=new List<List<Vector3>[]>();   // per frame: dV,dN,dT
            internal readonly Dictionary<long,int> mids=new Dictionary<long,int>();
            internal int Mid(int a,int b)
            {
                long key=a<b?((long)a<<32)|(uint)b:((long)b<<32)|(uint)a;
                int m;if(mids.TryGetValue(key,out m))return m;
                m=pos.Count;mids[key]=m;
                pos.Add((pos[a]+pos[b])*.5f);model.Add((model[a]+model[b])*.5f);
                if(nrm.Count>0)nrm.Add((nrm[a]+nrm[b]).normalized);
                if(tan.Count>0){Vector4 t=(tan[a]+tan[b])*.5f;Vector3 d=new Vector3(t.x,t.y,t.z).normalized;tan.Add(new Vector4(d.x,d.y,d.z,tan[a].w));}
                foreach(var u in uv)if(u!=null)u.Add((u[a]+u[b])*.5f);
                if(col.Count>0)col.Add(Color32.Lerp(col[a],col[b],.5f));
                if(bw.Count>0)bw.Add(Blend(bw[a],bw[b]));
                foreach(var f in shapes)for(int k=0;k<3;k++)if(f[k]!=null)f[k].Add((f[k][a]+f[k][b])*.5f);
                return m;
            }
            private static BoneWeight Blend(BoneWeight a,BoneWeight b)
            {
                var w=new Dictionary<int,float>();
                Action<int,float> add=(i,x)=>{if(x<=0f)return;float o;w.TryGetValue(i,out o);w[i]=o+x*.5f;};
                add(a.boneIndex0,a.weight0);add(a.boneIndex1,a.weight1);add(a.boneIndex2,a.weight2);add(a.boneIndex3,a.weight3);
                add(b.boneIndex0,b.weight0);add(b.boneIndex1,b.weight1);add(b.boneIndex2,b.weight2);add(b.boneIndex3,b.weight3);
                var list=new List<KeyValuePair<int,float>>(w);list.Sort((x,y)=>y.Value.CompareTo(x.Value));
                float sum=0f;for(int i=0;i<list.Count && i<4;i++)sum+=list[i].Value;
                if(sum<=0f)return a;
                var r=new BoneWeight();
                if(list.Count>0){r.boneIndex0=list[0].Key;r.weight0=list[0].Value/sum;}
                if(list.Count>1){r.boneIndex1=list[1].Key;r.weight1=list[1].Value/sum;}
                if(list.Count>2){r.boneIndex2=list[2].Key;r.weight2=list[2].Value/sum;}
                if(list.Count>3){r.boneIndex3=list[3].Key;r.weight3=list[3].Value/sum;}
                return r;
            }
        }

        /// <summary>
        /// Cuts the belly opening under the lips. The skin around the mouth is first subdivided (red-green, no cracks)
        /// down to ~6mm triangles so the opening is a clean ellipse whatever the body mesh density; then the
        /// triangles inside it are dropped. Every vertex attribute, bone weight and blend shape is carried.
        /// </summary>
        private void PrepareHole(SkinnedMeshRenderer r,SkinnedMeshRenderer reference,Transform torso,Frame f,SurfaceGrid belly)
        {
            Mesh mesh=r.sharedMesh;
            if(!mesh.isReadable)return;
            int mine=Index(r,torso),theirs=Index(reference,torso);
            if(mine<0 || theirs<0)return;
            Matrix4x4 toReference=reference.sharedMesh.bindposes[theirs].inverse*mesh.bindposes[mine];
            var h=new HoleBuilder();
            mesh.GetVertices(h.pos);
            foreach(Vector3 p in h.pos){float x,y,d;f.Model(toReference.MultiplyPoint3x4(p),out x,out y,out d);h.model.Add(new Vector3(x,y,d));}
            // Quick reject: nothing of this mesh near the front of the mouth.
            bool any=false;
            foreach(Vector3 m in h.model)
            {
                float ex=m.x/PatchA,ey=(m.y-MouthHeight)/PatchB;
                if(ex*ex+ey*ey<1.6f && m.z>belly.Depth(m.x,m.y)-.06f){any=true;break;}
            }
            if(!any)return;
            mesh.GetNormals(h.nrm);mesh.GetTangents(h.tan);
            for(int c=0;c<8;c++)if(mesh.HasVertexAttribute((VertexAttribute)((int)VertexAttribute.TexCoord0+c))){h.uv[c]=new List<Vector4>();mesh.GetUVs(c,h.uv[c]);}
            mesh.GetColors(h.col);
            BoneWeight[] weights=mesh.boneWeights;if(weights!=null && weights.Length==h.pos.Count)h.bw.AddRange(weights);
            int n=h.pos.Count;
            var shapeNames=new List<string>();var shapeWeights=new List<float>();
            for(int sh=0;sh<mesh.blendShapeCount;sh++)
                for(int fr=0;fr<mesh.GetBlendShapeFrameCount(sh);fr++)
                {
                    var dv=new Vector3[n];var dn=new Vector3[n];var dt=new Vector3[n];
                    mesh.GetBlendShapeFrameVertices(sh,fr,dv,dn,dt);
                    h.shapes.Add(new[]{new List<Vector3>(dv),new List<Vector3>(dn),new List<Vector3>(dt)});
                    shapeNames.Add(mesh.GetBlendShapeName(sh));shapeWeights.Add(mesh.GetBlendShapeFrameWeight(sh,fr));
                }
            var subs=new List<int>[mesh.subMeshCount];
            for(int s=0;s<subs.Length;s++)subs[s]=new List<int>(mesh.GetTriangles(s));
            // Only triangles the opening's edge passes through are subdivided: inside ones are dropped whole and
            // outside ones kept whole, so the work stays small (R38 test 2: subdividing everything froze ~0.5s).
            Func<Vector3,float> ell=m=>{float ex=m.x/HoleA,ey=(m.y-MouthHeight)/HoleB;return ex*ex+ey*ey;};
            Func<int,int,int,bool> near=(a,b,c)=>
            {
                Vector3 A=h.model[a],B=h.model[b],C=h.model[c];
                float minX=Mathf.Min(A.x,Mathf.Min(B.x,C.x)),maxX=Mathf.Max(A.x,Mathf.Max(B.x,C.x));
                float minY=Mathf.Min(A.y,Mathf.Min(B.y,C.y)),maxY=Mathf.Max(A.y,Mathf.Max(B.y,C.y));
                float ax=HoleA*LipBand+.012f,ay=HoleB*LipBand+.012f;
                if(minX>ax || maxX<-ax || minY>MouthHeight+ay || maxY<MouthHeight-ay)return false;
                Vector3 mid=(A+B+C)/3f;
                if(Mathf.Max(A.z,Mathf.Max(B.z,C.z))<belly.Depth(mid.x,mid.y)-.06f)return false;
                float e=Mathf.Max(Vector2.Distance(A,B),Mathf.Max(Vector2.Distance(B,C),Vector2.Distance(C,A)));
                if(e<=.005f)return false;
                // Fine triangles across the opening's edge AND the lip band around it (the skin is sculpted there);
                // triangles wholly inside the opening are dropped whole.
                bool inside=false,band=false,allIn=true;
                foreach(Vector3 q in new[]{A,B,C,mid,(A+B)*.5f,(B+C)*.5f,(C+A)*.5f})
                {float r=ell(q);if(r<1f)inside=true;else allIn=false;if(r<LipBand*LipBand)band=true;}
                if(band && !allIn)return true;
                // A big triangle can hold the whole opening with every sample outside it.
                if(!inside && minX<0f && maxX>0f && minY<MouthHeight && maxY>MouthHeight)return true;
                return false;
            };
            var split=new HashSet<long>();
            Func<int,int,long> key=(a,b)=>a<b?((long)a<<32)|(uint)b:((long)b<<32)|(uint)a;
            for(int level=0;level<8;level++)
            {
                split.Clear();
                foreach(var t in subs)for(int i=0;i+2<t.Count;i+=3)
                    if(near(t[i],t[i+1],t[i+2])){split.Add(key(t[i],t[i+1]));split.Add(key(t[i+1],t[i+2]));split.Add(key(t[i+2],t[i]));}
                if(split.Count==0 || h.pos.Count>400000)break;
                for(int s=0;s<subs.Length;s++)
                {
                    var t=subs[s];var o=new List<int>(t.Count+64);
                    for(int i=0;i+2<t.Count;i+=3)
                    {
                        int[] v={t[i],t[i+1],t[i+2]};
                        bool[] e={split.Contains(key(v[0],v[1])),split.Contains(key(v[1],v[2])),split.Contains(key(v[2],v[0]))};
                        int count=(e[0]?1:0)+(e[1]?1:0)+(e[2]?1:0);
                        if(count==0){o.Add(v[0]);o.Add(v[1]);o.Add(v[2]);continue;}
                        if(count==3)
                        {
                            int ab=h.Mid(v[0],v[1]),bc=h.Mid(v[1],v[2]),ca=h.Mid(v[2],v[0]);
                            o.AddRange(new[]{v[0],ab,ca, ab,v[1],bc, ca,bc,v[2], ab,bc,ca});continue;
                        }
                        int r0=0;
                        for(int q=0;q<3;q++)if(e[q] && (count==1 || e[(q+1)%3])){r0=q;break;}
                        int a=v[r0],b=v[(r0+1)%3],c=v[(r0+2)%3];
                        if(count==1){int ab=h.Mid(a,b);o.AddRange(new[]{a,ab,c, ab,b,c});}
                        else{int ab=h.Mid(a,b),bc=h.Mid(b,c);o.AddRange(new[]{a,ab,c, ab,b,bc, ab,bc,c});}
                    }
                    subs[s]=o;
                }
            }
            int removed=0;
            for(int s=0;s<subs.Length;s++)
            {
                var t=subs[s];var keep=new List<int>(t.Count);
                for(int i=0;i+2<t.Count;i+=3)
                {
                    Vector3 c=(h.model[t[i]]+h.model[t[i+1]]+h.model[t[i+2]])/3f;
                    float ex=c.x/HoleA,ey=(c.y-MouthHeight)/HoleB;
                    if(ex*ex+ey*ey<1f && c.z>belly.Depth(c.x,c.y)-.06f){removed++;continue;}
                    keep.Add(t[i]);keep.Add(t[i+1]);keep.Add(t[i+2]);
                }
                subs[s]=keep;
            }
            if(removed==0)return;
            // Sculpt the lips out of the body's own skin: it rolls inward at the opening, rises in a soft lip ridge
            // just outside it, and settles back into the belly by LipBand radii (no foreign skin, no visible edge).
            Vector3 inward=toReference.inverse.MultiplyVector(f.forward*f.k);   // one model metre forward, in this mesh
            var sculpted=new List<int>();var moved=new Dictionary<int,float>();
            for(int i=0;i<h.pos.Count;i++)
            {
                Vector3 m=h.model[i];
                if(m.z<belly.Depth(m.x,m.y)-.06f)continue;
                float rr=Mathf.Sqrt(ell(m));
                if(rr>=LipBand)continue;
                float t=Mathf.Clamp01((rr-1f)/(LipBand-1f));
                float roll=-.013f*(1f-Mathf.SmoothStep(0f,.38f,t));
                float ridge=.0042f*Mathf.Exp(-((t-.22f)/.14f)*((t-.22f)/.14f));
                h.pos[i]+=inward*(roll+ridge);
                sculpted.Add(i);moved[i]=roll+ridge;
            }
            var holed=new Mesh{name=mesh.name+" (SHRINE stomach mouth)"};
            if(h.pos.Count>65535)holed.indexFormat=IndexFormat.UInt32;
            holed.SetVertices(h.pos);
            if(h.nrm.Count==h.pos.Count)holed.SetNormals(h.nrm);
            if(h.tan.Count==h.pos.Count)holed.SetTangents(h.tan);
            for(int c=0;c<8;c++)if(h.uv[c]!=null && h.uv[c].Count==h.pos.Count)holed.SetUVs(c,h.uv[c]);
            if(h.col.Count==h.pos.Count)holed.SetColors(h.col);
            if(h.bw.Count==h.pos.Count)holed.boneWeights=h.bw.ToArray();
            holed.bindposes=mesh.bindposes;
            holed.subMeshCount=subs.Length;
            for(int s=0;s<subs.Length;s++)holed.SetTriangles(subs[s],s,false);
            for(int i=0;i<h.shapes.Count;i++)
                holed.AddBlendShapeFrame(shapeNames[i],shapeWeights[i],h.shapes[i][0].ToArray(),h.shapes[i][1].ToArray(),h.shapes[i][2].ToArray());
            holed.bounds=mesh.bounds;
            // Fresh normals for the sculpted skin only (recalculating everything would show the body's UV seams).
            if(sculpted.Count>0 && h.nrm.Count==h.pos.Count)
            {
                var probe=UnityEngine.Object.Instantiate(holed);probe.RecalculateNormals();
                var fresh=new List<Vector3>();probe.GetNormals(fresh);UnityEngine.Object.Destroy(probe);
                // Blend toward the fresh normal only as far as the skin actually moved, so the sculpt fades into
                // the body's own shading with no visible ring (R38 test 4: "weird skin difference").
                foreach(int i in sculpted)
                {
                    float w=Mathf.Clamp01(Mathf.Abs(moved[i])/.004f);
                    h.nrm[i]=Vector3.Slerp(h.nrm[i],fresh[i],w*w*(3f-2f*w)).normalized;
                }
                holed.SetNormals(h.nrm);
            }
            owned.Add(holed);
            holedToOriginal[holed]=mesh;
            holes.Add(new Hole{renderer=r,original=mesh,holed=holed});
            Debug.Log("[SHRINE TrueForm] belly opening in "+r.name+": "+n+" -> "+h.pos.Count+" vertices, "+removed+" triangles cut");
        }

        private void SetHoles(bool on)
        {
            if(on==holesApplied)return;
            holesApplied=on;
            foreach(Hole h in holes)
            {
                if(!h.renderer)continue;
                if(on && h.renderer.sharedMesh==h.original)h.renderer.sharedMesh=h.holed;
                else if(!on && h.renderer.sharedMesh==h.holed)h.renderer.sharedMesh=h.original;
            }
        }

        // ------------------------------------------------------------------ lower arms
        /// <summary>
        /// Whether a skinning bone belongs to one arm (upper arm down to the fingertips, not the shoulder).
        /// R38 test: the mesh rig is not parented under the ragdoll arm bone, so only the upper arm was found and
        /// the lower arms were stumps. Uses the ragdoll parts, their hierarchy AND the bone names.
        /// </summary>
        private static Func<Transform,bool> ArmTest(Creature c,bool left)
        {
            var roots=new HashSet<Transform>();
            foreach(RagdollPart p in c.ragdoll.parts)
            {
                if(!p)continue;
                bool mine=left?(p.type==RagdollPart.Type.LeftArm || p.type==RagdollPart.Type.LeftHand)
                               :(p.type==RagdollPart.Type.RightArm || p.type==RagdollPart.Type.RightHand);
                if(!mine)continue;
                if(p.meshBone)roots.Add(p.meshBone);
                if(p.linkedMeshBones!=null)foreach(Transform t in p.linkedMeshBones)if(t)roots.Add(t);
            }
            string[] parts={"arm","hand","finger","thumb","index","middle","ring","pinky","little","wrist","elbow"};
            return bone=>
            {
                if(!bone)return false;
                if(roots.Contains(bone))return true;
                foreach(Transform r in roots)if(bone.IsChildOf(r))return true;
                string n=bone.name.ToLowerInvariant();
                if(n.Contains("shoulder") || n.Contains("clavicle"))return false;
                bool side=left?(n.StartsWith("left") || n.StartsWith("l_") || n.EndsWith("_l") || n.Contains("_l_") || n.EndsWith(".l"))
                              :(n.StartsWith("right") || n.StartsWith("r_") || n.EndsWith("_r") || n.Contains("_r_") || n.EndsWith(".r"));
                if(!side)return false;
                foreach(string w in parts)if(n.Contains(w))return true;
                return false;
            };
        }

        private void CloneArms(SkinnedMeshRenderer r,Func<Transform,bool> isArm,bool left,Dictionary<Transform,Transform> copies)
        {
            Mesh mesh=r.sharedMesh;
            if(!mesh.isReadable)return;
            Transform[] rb=r.bones;if(rb==null || rb.Length==0)return;
            var arm=new bool[rb.Length];bool any=false;
            for(int i=0;i<rb.Length;i++)if(isArm(rb[i])){arm[i]=true;any=true;}
            if(!any)return;
            BoneWeight[] w=mesh.boneWeights;
            if(w==null || w.Length!=mesh.vertexCount)return;
            var pick=new bool[w.Length];int picked=0;
            for(int i=0;i<w.Length;i++)
            {
                BoneWeight b=w[i];
                float s=(arm[b.boneIndex0]?b.weight0:0f)+(arm[b.boneIndex1]?b.weight1:0f)+(arm[b.boneIndex2]?b.weight2:0f)+(arm[b.boneIndex3]?b.weight3:0f);
                if(s<.5f)continue;
                pick[i]=true;picked++;
                // The copy hangs from the duplicate arm alone: drop shoulder/chest influence and renormalise.
                if(!arm[b.boneIndex0])b.weight0=0f; if(!arm[b.boneIndex1])b.weight1=0f;
                if(!arm[b.boneIndex2])b.weight2=0f; if(!arm[b.boneIndex3])b.weight3=0f;
                b.weight0/=s;b.weight1/=s;b.weight2/=s;b.weight3/=s;
                w[i]=b;
            }
            if(picked==0)return;
            var tris=new List<int>[mesh.subMeshCount];int kept=0;
            for(int s=0;s<mesh.subMeshCount;s++)
            {
                int[] t=mesh.GetTriangles(s);var keep=new List<int>();
                for(int i=0;i+2<t.Length;i+=3)
                    if(pick[t[i]] && pick[t[i+1]] && pick[t[i+2]]){keep.Add(t[i]);keep.Add(t[i+1]);keep.Add(t[i+2]);}
                tris[s]=keep;kept+=keep.Count;
            }
            if(kept==0)return;
            Mesh copy=UnityEngine.Object.Instantiate(mesh);
            copy.name=mesh.name+" (SHRINE lower "+(left?"left":"right")+" arm)";
            for(int s=0;s<tris.Length;s++)copy.SetTriangles(tris[s],s,false);
            copy.boneWeights=w;
            owned.Add(copy);

            var mapped=(Transform[])rb.Clone();
            for(int i=0;i<rb.Length;i++)
            {
                if(!arm[i])continue;
                Transform dup;
                if(!copies.TryGetValue(rb[i],out dup))
                {
                    dup=new GameObject(rb[i].name+"_SHRINE_lower").transform;
                    dup.SetParent(boneRoot.transform,false);
                    copies[rb[i]]=dup;
                    bones.Add(new BoneCopy{original=rb[i],copy=dup,left=left});
                }
                mapped[i]=dup;
            }
            var go=new GameObject("SHRINE_TrueForm_LowerArm_"+(left?"L_":"R_")+r.name);
            go.transform.SetParent(r.transform.parent,false);
            go.transform.localPosition=r.transform.localPosition;go.transform.localRotation=r.transform.localRotation;go.transform.localScale=r.transform.localScale;
            go.layer=r.gameObject.layer;
            var smr=go.AddComponent<SkinnedMeshRenderer>();
            smr.sharedMesh=copy;smr.sharedMaterials=r.sharedMaterials;
            smr.bones=mapped;smr.rootBone=r.rootBone;
            Bounds bb=r.localBounds;bb.Expand(1f);smr.localBounds=bb;
            smr.updateWhenOffscreen=r.updateWhenOffscreen;
            // Same light and reflection probes as the real arm, so both pairs are lit alike.
            smr.lightProbeUsage=r.lightProbeUsage;smr.reflectionProbeUsage=r.reflectionProbeUsage;
            smr.probeAnchor=r.probeAnchor;
            smr.shadowCastingMode=r.shadowCastingMode;smr.receiveShadows=r.receiveShadows;smr.enabled=false;
            owned.Add(go);
            var entry=new ArmClone{source=r,clone=smr,sourceMesh=mesh,mesh=copy};
            // Same LOD level as its source, so distance switching never shows two LODs of the lower arms at once.
            LODGroup group=r.GetComponentInParent<LODGroup>();
            if(group)
            {
                LOD[] lods=group.GetLODs();
                for(int i=0;i<lods.Length;i++)
                {
                    if(lods[i].renderers==null || Array.IndexOf(lods[i].renderers,r)<0)continue;
                    var list=new List<Renderer>(lods[i].renderers){smr};
                    lods[i].renderers=list.ToArray();group.SetLODs(lods);entry.group=group;break;
                }
            }
            arms.Add(entry);
        }

        /// <summary>The body renderers True Form copies. The build and the wardrobe check MUST use the same rule:
        /// R38 test 2 rebuilt every second (a 0.7s freeze each time) because the VFX renderer was skipped by the
        /// build but counted as "newly equipped" by the check.</summary>
        private static bool Usable(SkinnedMeshRenderer r)
        {
            return r && r.sharedMesh && !r.name.StartsWith("SHRINE") && r.gameObject.activeInHierarchy &&
                r.name.IndexOf("vfx",StringComparison.OrdinalIgnoreCase)<0;
        }

        // ------------------------------------------------------------------ upkeep
        private bool Stale(Creature player)
        {
            foreach(ArmClone a in arms)
                if(!a.source || (a.source.sharedMesh!=a.sourceMesh && Unwrap(a.source.sharedMesh)!=a.sourceMesh))return true;
            foreach(Hole h in holes)
                if(!h.renderer || (h.renderer.sharedMesh!=h.original && h.renderer.sharedMesh!=h.holed))return true;
            foreach(Piece p in pieces)if(!p.reference)return true;
            foreach(SkinnedMeshRenderer r in player.GetComponentsInChildren<SkinnedMeshRenderer>(false))
            {
                if(!Usable(r))continue;
                if(!builtFrom.Contains(r.GetInstanceID()))return true;   // newly equipped garment
            }
            return false;
        }

        private void Teardown()
        {
            foreach(Renderer r in hiddenHair)if(r)r.enabled=true;
            hiddenHair.Clear();
            ReleaseCasting();
            SetHoles(false);
            foreach(ArmClone a in arms)
            {
                if(!a.group)continue;
                LOD[] lods=a.group.GetLODs();
                for(int i=0;i<lods.Length;i++)
                    if(lods[i].renderers!=null && Array.IndexOf(lods[i].renderers,a.clone)>=0)
                    {
                        var list=new List<Renderer>(lods[i].renderers);list.RemoveAll(x=>!x || x==a.clone);
                        lods[i].renderers=list.ToArray();
                    }
                a.group.SetLODs(lods);
            }
            foreach(Hole h in holes)if(h.holed)holedToOriginal.Remove(h.holed);
            foreach(UnityEngine.Object o in owned)if(o)UnityEngine.Object.Destroy(o);
            owned.Clear();arms.Clear();bones.Clear();holes.Clear();pieces.Clear();builtFrom.Clear();
            boneRoot=null;torsoBone=null;built=false;holesApplied=false;
        }
    }

    /// <summary>Copies the real arms' final pose (after animation, IK and the SHRINE hand poses) onto the lower pair.</summary>
    [DefaultExecutionOrder(31000)]
    internal sealed class ShrineTrueFormDriver : MonoBehaviour
    {
        internal ShrineTrueForm owner;
        private void LateUpdate(){ if(owner!=null)owner.SyncBones(); }
    }
}
