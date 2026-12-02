using System;
using System.Collections.Generic;
using System.IO;
using ThunderRoad;
using UnityEngine;
using UnityEngine.Rendering;

namespace ShrineNomad
{
    /// <summary>
    /// R46: while the Karate hand sign charges with the hand held out in front (ShrineHandSignState.Aiming), the
    /// lower arms leave the upper arms' pose and form Sukuna's domain hand sign in front of the stomach (palms
    /// together, middle and ring fingers folded in, index and little fingers straight), and the stomach mouth -
    /// otherwise closed to a thin line - opens.
    /// The lower arm bones are free copies (no physics), so the pose is set directly: a two-bone solve for the
    /// upper arm and forearm, the hand turned palm-to-palm, and the folded fingers curled toward the palm.
    /// </summary>
    internal sealed partial class ShrineTrueForm
    {
        private const float SignBlendSeconds=.22f;
        private float signBlend;          // 0 = lower arms copy the upper arms, 1 = the domain hand sign
        private float mouthBlend;         // 0 = closed (thin line), 1 = open
        private bool mouthOpenShown,signLatched;

        private sealed class SignSide
        {
            internal Transform upper,fore,hand;                   // the duplicate bones
            internal Transform origUpper,origFore,origHand;
            internal readonly List<Transform> upperSeg=new List<Transform>(),foreSeg=new List<Transform>(),handSeg=new List<Transform>();
            internal Transform[][] fingers;                       // thumb, index, middle, ring, little: prox/inter/dist dups
            internal Vector3 localPoint,localPalm;                // hand bone space: toward the middle finger, palm normal
            internal float a,b;                                   // upper arm and forearm lengths
            internal bool ok;
        }
        private SignSide signLeft,signRight;

        /// <summary>Finds each lower arm's duplicate chain once the arms are copied (called at the end of Build).</summary>
        private void PrepareSign(Creature player)
        {
            signLeft=SignChain(player,true);signRight=SignChain(player,false);
            Debug.Log("[SHRINE TrueForm] lower-arm hand sign: left="+(signLeft!=null && signLeft.ok)+" right="+(signRight!=null && signRight.ok));
        }

        private SignSide SignChain(Creature player,bool left)
        {
            try
            {
                var s=new SignSide();
                Transform hand=PartBone(player,left?RagdollPart.Type.LeftHand:RagdollPart.Type.RightHand);
                Transform upper=PartBone(player,left?RagdollPart.Type.LeftArm:RagdollPart.Type.RightArm);
                Transform fore=null;
                foreach(RagdollPart p in player.ragdoll.parts)
                    if(p && p.meshBone && p.type==(left?RagdollPart.Type.LeftArm:RagdollPart.Type.RightArm) && p.meshBone!=upper &&
                       (!fore || p.meshBone.IsChildOf(fore)))fore=p.meshBone;
                if(!hand || !upper || !fore)return s;
                var dup=new Dictionary<Transform,Transform>();
                foreach(BoneCopy c in bones)if(c.left==left && c.original && c.copy)dup[c.original]=c.copy;
                if(!dup.TryGetValue(upper,out s.upper) || !dup.TryGetValue(fore,out s.fore) || !dup.TryGetValue(hand,out s.hand))return s;
                s.origUpper=upper;s.origFore=fore;s.origHand=hand;
                foreach(var kv in dup)
                {
                    Transform o=kv.Key;
                    if(o==hand || o.IsChildOf(hand))s.handSeg.Add(kv.Value);
                    else if(o==fore || o.IsChildOf(fore))s.foreSeg.Add(kv.Value);
                    else if(o==upper || o.IsChildOf(upper))s.upperSeg.Add(kv.Value);
                }
                // R58: arm bones that are not children of the arm chain (twist/helper bones named "...arm..." but hung
                // from the shoulder or torso) were in no segment, so they kept copying the top arms while the rest
                // of the lower arm formed the sign - the skin weighted to them was dragged after the top arm (the
                // stretched, pointed forearm). Each goes with the arm segment it lies along.
                int adopted=0;
                foreach(var kv in dup)
                {
                    Transform o=kv.Key,d=kv.Value;
                    if(!o || !d || s.upperSeg.Contains(d) || s.foreSeg.Contains(d) || s.handSeg.Contains(d))continue;
                    if(upper.IsChildOf(o))continue;                       // above the arm (shoulder): stays put
                    if(d.name.EndsWith("_SHRINE_lower_L") || d.name.EndsWith("_SHRINE_lower_R"))continue;   // shoulder-band copies of body bones
                    Vector3 p=o.position;
                    float dU=SegmentDistance(p,upper.position,fore.position),dF=SegmentDistance(p,fore.position,hand.position);
                    float dH=Vector3.Distance(p,hand.position);
                    if(dH<.04f || (o.IsChildOf(hand)))s.handSeg.Add(d);
                    else if(dF<=dU)s.foreSeg.Add(d);
                    else s.upperSeg.Add(d);
                    adopted++;
                }
                if(adopted>0)Debug.Log("[SHRINE TrueForm] hand sign: "+adopted+" loose "+(left?"left":"right")+" arm bone(s) now follow the sign pose");
                s.a=Vector3.Distance(upper.position,fore.position);s.b=Vector3.Distance(fore.position,hand.position);
                RagdollHand rh=left?player.handLeft:player.handRight;
                Vector3 point=fore.position-hand.position;point=-point;   // forearm -> hand continues toward the fingers
                s.fingers=new Transform[5][];
                if(rh)
                {
                    RagdollHand.Finger[] f={rh.fingerThumb,rh.fingerIndex,rh.fingerMiddle,rh.fingerRing,rh.fingerLittle};
                    for(int i=0;i<5;i++)
                    {
                        if(f[i]==null || f[i].proximal==null || f[i].intermediate==null || f[i].distal==null)continue;
                        Transform p0,p1,p2;
                        if(dup.TryGetValue(f[i].proximal.mesh,out p0) && dup.TryGetValue(f[i].intermediate.mesh,out p1) && dup.TryGetValue(f[i].distal.mesh,out p2))
                            s.fingers[i]=new[]{p0,p1,p2};
                    }
                    // R52: the finger bones are not always children of the hand bone, so they were left behind in the
                    // upper arms' pose while the hand moved to the sign (the stretched hands). Every finger bone, and
                    // any bone between it and the hand, moves with the hand.
                    foreach(Transform[] chain in s.fingers)
                    {
                        if(chain==null)continue;
                        foreach(Transform d in chain)if(d && !s.handSeg.Contains(d)){s.handSeg.Remove(d);s.foreSeg.Remove(d);s.upperSeg.Remove(d);s.handSeg.Add(d);}
                    }
                    for(int i=0;i<5;i++)
                    {
                        if(f[i]==null || f[i].proximal==null || !f[i].proximal.mesh)continue;
                        for(Transform o=f[i].proximal.mesh.parent;o && o!=hand && o!=fore && o!=upper && !fore.IsChildOf(o);o=o.parent)
                        {
                            Transform d;
                            if(!dup.TryGetValue(o,out d) || s.handSeg.Contains(d))continue;
                            s.foreSeg.Remove(d);s.upperSeg.Remove(d);s.handSeg.Add(d);
                        }
                    }
                    if(rh.fingerMiddle!=null && rh.fingerMiddle.proximal!=null && rh.fingerMiddle.proximal.mesh)
                        point=rh.fingerMiddle.proximal.mesh.position-hand.position;
                    s.localPalm=Quaternion.Inverse(hand.rotation)*rh.PalmDir;
                }
                else s.localPalm=Vector3.down;
                s.localPoint=Quaternion.Inverse(hand.rotation)*point.normalized;
                s.ok=s.a>.05f && s.b>.05f;
                return s;
            }
            catch(Exception e){Debug.LogWarning("[SHRINE TrueForm] hand sign chain: "+e.Message);return null;}
        }

        private static float SegmentDistance(Vector3 p,Vector3 a,Vector3 b)
        {
            Vector3 ab=b-a;float t=ab.sqrMagnitude>1e-8f?Mathf.Clamp01(Vector3.Dot(p-a,ab)/ab.sqrMagnitude):0f;
            return Vector3.Distance(p,a+ab*t);
        }

        /// <summary>Per frame from Tick: eases the sign and the mouth in and out.</summary>
        private void TickSign(bool show)
        {
            // R47: the sign is latched - it starts once a hand sign has FORMED with the hand held out in front and
            // holds until that charge ends (per-frame aiming flickered it in and out: the "glitching" arms).
            if(!ShrineHandSignState.Formed)signLatched=false;
            else if(ShrineHandSignState.Aiming)signLatched=true;
            bool want=show && signLatched;
            float step=Time.unscaledDeltaTime/SignBlendSeconds;
            signBlend=Mathf.MoveTowards(signBlend,want?1f:0f,step);
            bool open=show;   // R47: the stomach mouth is always open again
            SetHoles(open);
            foreach(Piece p in pieces)
            {
                if(!p.renderer || p.kind==PieceKind.Other)continue;
                bool live=show && p.reference && p.reference.enabled && p.reference.gameObject.activeInHierarchy &&
                          (p.kind==PieceKind.Mouth?open:!open);
                if(p.renderer.enabled!=live)p.renderer.enabled=live;
            }
            if(want!=mouthOpenShown){mouthOpenShown=want;Debug.Log("[SHRINE TrueForm] lower arms "+(want?"form":"release")+" the domain hand sign");}
        }

        /// <summary>After the lower arm bones copy the upper arms (SyncBones): blends them into the hand sign.</summary>
        private void PoseSign()
        {
            if(signBlend<=.001f)return;
            Creature me=Player.local?Player.local.creature:null;
            if(!me || signLeft==null || signRight==null || !signLeft.ok || !signRight.ok)return;
            if(!signLeft.upper || !signRight.upper)return;
            float w=Mathf.SmoothStep(0f,1f,signBlend);
            Vector3 up=Vector3.up;
            Vector3 fwd=Vector3.ProjectOnPlane(me.transform.forward,up);
            if(fwd.sqrMagnitude<.01f)fwd=Vector3.forward;
            fwd.Normalize();
            Vector3 right=Vector3.Cross(up,fwd);
            float scale=Mathf.Clamp((signLeft.a+signLeft.b)/.55f,.6f,1.6f);   // arm length as the body's scale
            Vector3 mid=(signLeft.upper.position+signRight.upper.position)*.5f;
            Vector3 centre=mid+fwd*(.30f*scale)-up*(.10f*scale);
            Vector3 fingers=(fwd*.45f+up).normalized;   // pointing up and a little forward, like a prayer
            Pose(signLeft,centre-right*(.032f*scale),fingers,right,-right,up,fwd,w);
            Pose(signRight,centre+right*(.032f*scale),fingers,-right,right,up,fwd,w);
        }

        private static void Pose(SignSide s,Vector3 target,Vector3 pointTo,Vector3 palmTo,Vector3 outward,Vector3 up,Vector3 fwd,float w)
        {
            Vector3 u0=s.upper.position,f0=s.fore.position,h0=s.hand.position;
            // Two-bone solve, elbow out to the side and down.
            Vector3 toT=target-u0;float d=Mathf.Clamp(toT.magnitude,Mathf.Abs(s.a-s.b)+.01f,s.a+s.b-.005f);
            Vector3 dir=toT.sqrMagnitude>1e-6f?toT.normalized:fwd;
            target=u0+dir*d;
            float cosA=Mathf.Clamp((s.a*s.a+d*d-s.b*s.b)/(2f*s.a*d),-1f,1f),sinA=Mathf.Sqrt(1f-cosA*cosA);
            Vector3 pole=outward-up*.6f-fwd*.2f;pole=Vector3.ProjectOnPlane(pole,dir);
            if(pole.sqrMagnitude<1e-4f)pole=Vector3.ProjectOnPlane(-up,dir);
            pole.Normalize();
            Vector3 elbow=u0+dir*(s.a*cosA)+pole*(s.a*sinA);
            Quaternion ru=Quaternion.FromToRotation(f0-u0,elbow-u0);
            Vector3 hAfter=u0+ru*(h0-u0);
            Quaternion rf=Quaternion.FromToRotation(hAfter-elbow,target-elbow)*ru;
            // The hand: fingers toward pointTo, palm toward palmTo.
            Quaternion handNow=rf*s.hand.rotation;
            Vector3 p1=handNow*s.localPoint,n1=handNow*s.localPalm;
            n1=Vector3.ProjectOnPlane(n1,p1);
            Vector3 n2=Vector3.ProjectOnPlane(palmTo,pointTo);
            Quaternion rh=rf;
            if(n1.sqrMagnitude>1e-4f && n2.sqrMagnitude>1e-4f)
                rh=Quaternion.LookRotation(pointTo,n2.normalized)*Quaternion.Inverse(Quaternion.LookRotation(p1.normalized,n1.normalized))*rf;
            // R52: half the hand's turn about the forearm is taken by the forearm itself (it twists along its length,
            // as a real forearm does), so the wrist is never wrung round.
            Vector3 foreAxis=target-elbow;
            if(foreAxis.sqrMagnitude>1e-6f)
            {
                foreAxis.Normalize();
                Quaternion extra=rh*Quaternion.Inverse(rf);
                Vector3 im=new Vector3(extra.x,extra.y,extra.z);
                Vector3 pr=foreAxis*Vector3.Dot(im,foreAxis);
                Quaternion twist=new Quaternion(pr.x,pr.y,pr.z,extra.w);
                float mag=Mathf.Sqrt(twist.x*twist.x+twist.y*twist.y+twist.z*twist.z+twist.w*twist.w);
                if(mag>1e-5f)
                {
                    twist=new Quaternion(twist.x/mag,twist.y/mag,twist.z/mag,twist.w/mag);
                    rf=Quaternion.Slerp(Quaternion.identity,twist,.5f)*rf;
                }
            }
            Move(s.upperSeg,u0,u0,ru,w);
            Move(s.foreSeg,f0,elbow,rf,w);
            Move(s.handSeg,h0,target,rh,w);
            // Fingers: middle and ring folded into the palm, index and little straight, thumb along the hands.
            Vector3 axis=Vector3.Cross(pointTo,palmTo).normalized;
            float[][] curl={new[]{-10f,-5f,0f},new[]{0f,0f,0f},new[]{70f,85f,55f},new[]{70f,85f,55f},new[]{0f,0f,0f}};
            if(s.fingers==null)return;
            for(int i=0;i<5;i++)
            {
                Transform[] f=s.fingers[i];
                if(f==null)continue;
                for(int j=0;j<3;j++)
                {
                    if(!f[j])continue;
                    Quaternion r=Quaternion.AngleAxis(curl[i][j]*w,axis);
                    Vector3 pivot=f[j].position;
                    for(int m=j;m<3;m++)
                    {
                        if(!f[m])continue;
                        if(m>j)f[m].position=pivot+r*(f[m].position-pivot);
                        f[m].rotation=r*f[m].rotation;
                    }
                }
            }
        }

        /// <summary>Moves a rigid segment of bones (pivot from -> to, turned by rot), blended by w.</summary>
        private static void Move(List<Transform> seg,Vector3 from,Vector3 to,Quaternion rot,float w)
        {
            foreach(Transform t in seg)
            {
                if(!t)continue;
                Vector3 p=to+rot*(t.position-from);
                Quaternion q=rot*t.rotation;
                t.SetPositionAndRotation(Vector3.Lerp(t.position,p,w),Quaternion.Slerp(t.rotation,q,w));
            }
        }

        // ------------------------------------------------------------------ the closed stomach mouth
        /// <summary>The closed mouth: a thin dark lip line lying on the belly skin, skinned like the belly.</summary>
        private void AddMouthSeam(SkinnedMeshRenderer reference,Frame f,SurfaceGrid grid)
        {
            const int N=24;const float Half=.088f,Thick=.0028f;
            BoneWeight[] source=reference.sharedMesh.boneWeights;
            var pos=new List<Vector3>();var uv=new List<Vector2>();var w=new List<BoneWeight>();var tris=new List<int>();
            for(int i=0;i<=N;i++)
            {
                float u=i/(float)N,x=Mathf.Lerp(-Half,Half,u),e=x/Half;
                float t=Thick*Mathf.Pow(Mathf.Max(0f,1f-e*e),.6f)+.0004f;
                float y=MouthHeight+.004f*(e*e);   // the corners turn up very slightly
                foreach(float side in new[]{-1f,1f})
                {
                    float yy=y+side*t;
                    pos.Add(f.Rest(x,yy,grid.Depth(x,yy)+.0012f));
                    uv.Add(new Vector2(u,side<0f?0f:1f));
                    int v=grid.Vertex(x,yy);
                    w.Add(v>=0 && v<source.Length?source[v]:new BoneWeight{boneIndex0=0,weight0=1f});
                }
                if(i==N)break;
                int b=i*2;
                tris.Add(b);tris.Add(b+1);tris.Add(b+2);tris.Add(b+1);tris.Add(b+3);tris.Add(b+2);
            }
            var mesh=new Mesh{name="SHRINE TrueForm stomach mouth (closed)"};
            mesh.SetVertices(pos);mesh.SetUVs(0,uv);mesh.SetUVs(1,uv);mesh.SetTriangles(tris,0);
            var white=new Color32[pos.Count];for(int i=0;i<white.Length;i++)white[i]=new Color32(255,255,255,255);mesh.colors32=white;
            mesh.boneWeights=w.ToArray();mesh.bindposes=reference.sharedMesh.bindposes;
            mesh.RecalculateNormals();mesh.RecalculateBounds();mesh.RecalculateTangents();owned.Add(mesh);
            // Both winding orders, so it shows whichever way the skin faces.
            var both=new List<int>(tris);for(int i=0;i+2<tris.Count;i+=3){both.Add(tris[i]);both.Add(tris[i+2]);both.Add(tris[i+1]);}
            mesh.SetTriangles(both,0);
            var image=new Texture2D(4,4,TextureFormat.RGBA32,false);
            var px=new Color32[16];for(int i=0;i<16;i++)px[i]=new Color32(46,14,16,255);
            image.SetPixels32(px);image.Apply();image.name="SHRINE stomach mouth line";owned.Add(image);
            Material material=MakeMaterial(image,reference,Color.white,.3f);owned.Add(material);
            var go=new GameObject("SHRINE_TrueForm_stomach_closed");owned.Add(go);
            go.transform.SetParent(reference.transform.parent,false);
            go.transform.localPosition=reference.transform.localPosition;go.transform.localRotation=reference.transform.localRotation;go.transform.localScale=reference.transform.localScale;
            go.layer=reference.gameObject.layer;
            var smr=go.AddComponent<SkinnedMeshRenderer>();
            smr.sharedMesh=mesh;smr.sharedMaterial=material;smr.bones=reference.bones;smr.rootBone=reference.rootBone;
            Bounds bb=reference.localBounds;bb.Expand(.3f);smr.localBounds=bb;
            smr.shadowCastingMode=ShadowCastingMode.Off;smr.enabled=false;
            pieces.Add(new Piece{renderer=smr,reference=reference,kind=PieceKind.Closed});
        }
    }
}
