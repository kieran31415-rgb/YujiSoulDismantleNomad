using System;
using System.Collections.Generic;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// R63: the marking art is laid out on the male body (canonical X lateral, Y depth, Z height). The female
    /// skeleton is proportioned differently - her arms are about 10cm shorter, hang more steeply and her shoulders and
    /// neck sit higher - so the same body coordinates put every mark further down her arm than on his (the hand
    /// stripes ended up at the wrist, the forearm bands near the elbow). Before the art is projected, each of her
    /// vertices is carried onto the male skeleton bone by bone: it keeps its place relative to the bones it is
    /// skinned to, and those bones are moved, turned and stretched onto the male's. The marks then land on her body
    /// exactly where they sit on his. Male bone positions come from the SDK's HumanMaleRig, in the art's coordinates.
    /// </summary>
    internal static class ShrineFemaleMarkWarp
    {
        private static readonly Dictionary<string,Vector3> Male=new Dictionary<string,Vector3>
        {
            {"Head",new Vector3(0.0000f,0.0300f,1.8259f)},
            {"Hips",new Vector3(-0.0000f,0.0120f,1.0564f)},
            {"Jaw",new Vector3(-0.0001f,-0.0127f,1.8411f)},
            {"LeftArm",new Vector3(-0.2111f,0.0700f,1.6262f)},
            {"LeftFingerIndexDistal",new Vector3(-0.7861f,-0.0867f,1.1587f)},
            {"LeftFingerIndexIntermediate",new Vector3(-0.7736f,-0.0813f,1.1773f)},
            {"LeftFingerIndexProximal",new Vector3(-0.7398f,-0.0684f,1.2162f)},
            {"LeftFingerLittleDistal",new Vector3(-0.7762f,0.0079f,1.1595f)},
            {"LeftFingerLittleIntermediate",new Vector3(-0.7645f,0.0083f,1.1767f)},
            {"LeftFingerLittleProximal",new Vector3(-0.7406f,0.0089f,1.2027f)},
            {"LeftFingerMIddleIntermediate",new Vector3(-0.7818f,-0.0512f,1.1729f)},
            {"LeftFingerMiddleDistal",new Vector3(-0.7939f,-0.0561f,1.1508f)},
            {"LeftFingerMiddleProximal",new Vector3(-0.7470f,-0.0400f,1.2148f)},
            {"LeftFingerRingDistal",new Vector3(-0.7869f,-0.0286f,1.1463f)},
            {"LeftFingerRingIntermediate",new Vector3(-0.7776f,-0.0249f,1.1693f)},
            {"LeftFingerRingProximal",new Vector3(-0.7472f,-0.0165f,1.2101f)},
            {"LeftFingerThumbDistal",new Vector3(-0.6738f,-0.1048f,1.1896f)},
            {"LeftFingerThumbIntermediate",new Vector3(-0.6700f,-0.0751f,1.2250f)},
            {"LeftFingerThumbProximal",new Vector3(-0.6692f,-0.0502f,1.2483f)},
            {"LeftFoot",new Vector3(-0.2323f,0.0900f,0.0947f)},
            {"LeftForeArm",new Vector3(-0.4425f,0.0509f,1.4406f)},
            {"LeftForeArmTwist",new Vector3(-0.5396f,0.0209f,1.3652f)},
            {"LeftHand",new Vector3(-0.6613f,-0.0164f,1.2717f)},
            {"LeftLeg",new Vector3(-0.1634f,0.0090f,0.6185f)},
            {"LeftShoulder",new Vector3(-0.0542f,0.0534f,1.6699f)},
            {"LeftUpLeg",new Vector3(-0.1086f,0.0107f,1.0833f)},
            {"LowerBack",new Vector3(-0.0000f,0.0059f,1.0798f)},
            {"Neck",new Vector3(0.0000f,0.0526f,1.7189f)},
            {"RightArm",new Vector3(0.2111f,0.0700f,1.6262f)},
            {"RightFingerIndexDistal",new Vector3(0.7861f,-0.0867f,1.1587f)},
            {"RightFingerIndexIntermediate",new Vector3(0.7736f,-0.0813f,1.1773f)},
            {"RightFingerIndexProximal",new Vector3(0.7398f,-0.0684f,1.2162f)},
            {"RightFingerLittleDistal",new Vector3(0.7762f,0.0079f,1.1595f)},
            {"RightFingerLittleIntermediate",new Vector3(0.7645f,0.0083f,1.1767f)},
            {"RightFingerLittleProximal",new Vector3(0.7406f,0.0089f,1.2027f)},
            {"RightFingerMIddleIntermediate",new Vector3(0.7818f,-0.0512f,1.1729f)},
            {"RightFingerMiddleDistal",new Vector3(0.7939f,-0.0561f,1.1508f)},
            {"RightFingerMiddleProximal",new Vector3(0.7470f,-0.0400f,1.2148f)},
            {"RightFingerRingDistal",new Vector3(0.7869f,-0.0286f,1.1463f)},
            {"RightFingerRingIntermediate",new Vector3(0.7776f,-0.0249f,1.1693f)},
            {"RightFingerRingProximal",new Vector3(0.7472f,-0.0165f,1.2101f)},
            {"RightFingerThumbDistal",new Vector3(0.6738f,-0.1048f,1.1896f)},
            {"RightFingerThumbIntermediate",new Vector3(0.6700f,-0.0751f,1.2250f)},
            {"RightFingerThumbProximal",new Vector3(0.6692f,-0.0502f,1.2483f)},
            {"RightFoot",new Vector3(0.2324f,0.0851f,0.0939f)},
            {"RightForeArm",new Vector3(0.4425f,0.0509f,1.4406f)},
            {"RightForeArmTwist",new Vector3(0.5396f,0.0209f,1.3652f)},
            {"RightHand",new Vector3(0.6613f,-0.0164f,1.2717f)},
            {"RightLeg",new Vector3(0.1634f,0.0090f,0.6185f)},
            {"RightShoulder",new Vector3(0.0542f,0.0534f,1.6699f)},
            {"RightUpLeg",new Vector3(0.1086f,0.0107f,1.0833f)},
            {"Spine",new Vector3(0.0000f,0.0037f,1.2767f)},
            {"Spine1",new Vector3(0.0000f,0.0217f,1.4272f)},
        };
        private static Dictionary<string,string> child;
        private static string Child(string bone)
        {
            if(child==null)
            {
                child=new Dictionary<string,string>
                {
                    {"Hips","Spine"},{"Spine","Spine1"},{"Spine1","Neck"},{"Neck","Head"},
                };
                foreach(string s in new[]{"Left","Right"})
                {
                    child[s+"Shoulder"]=s+"Arm";
                    child[s+"Arm"]=s+"ForeArm";
                    child[s+"ForeArm"]=s+"ForeArmTwist";
                    child[s+"ForeArmTwist"]=s+"Hand";
                    child[s+"Hand"]=s+"FingerMiddleProximal";
                    child[s+"UpLeg"]=s+"Leg";
                    child[s+"Leg"]=s+"Foot";
                    foreach(string f in new[]{"Index","Ring","Little","Thumb"})
                    {
                        child[s+"Finger"+f+"Proximal"]=s+"Finger"+f+"Intermediate";
                        child[s+"Finger"+f+"Intermediate"]=s+"Finger"+f+"Distal";
                    }
                    child[s+"FingerMiddleProximal"]=s+"FingerMIddleIntermediate";   // (sic) the rig's own spelling
                    child[s+"FingerMIddleIntermediate"]=s+"FingerMiddleDistal";
                }
            }
            string c;
            return child.TryGetValue(bone,out c)?c:null;
        }

        private struct Map
        {
            internal bool ok;
            internal Vector3 from,to,axis;   // female bone, male bone, female segment direction
            internal Quaternion turn;
            internal float stretch;
            internal Vector3 Apply(Vector3 v)
            {
                Vector3 d=v-from;
                Vector3 along=axis*Vector3.Dot(d,axis);
                return to+turn*(along*stretch+(d-along));
            }
        }

        /// <summary>Warps the canonical positions in place. canon(v) turns a mesh-space point into the same
        /// canonical coordinates the vertices are already in.</summary>
        internal static bool Apply(SkinnedMeshRenderer source,Mesh mesh,Vector3[] positions,Func<Vector3,Vector3> canon)
        {
            Transform[] bones=source.bones;
            Matrix4x4[] bind=mesh.bindposes;
            BoneWeight[] weights=mesh.boneWeights;
            if(bones==null || bind==null || weights==null || bones.Length!=bind.Length ||
               weights.Length!=positions.Length)return false;
            int n=bones.Length;
            // Female bone positions in canonical coordinates, by name.
            var female=new Dictionary<string,Vector3>();
            for(int i=0;i<n;i++)
                if(bones[i] && !female.ContainsKey(bones[i].name))
                    female[bones[i].name]=canon(bind[i].inverse.MultiplyPoint3x4(Vector3.zero));
            var maps=new Map[n];
            int usable=0;
            for(int i=0;i<n;i++)
            {
                if(!bones[i])continue;
                // A bone the male lacks (her breast bones) follows the nearest ancestor he has.
                Transform t=bones[i];
                string name=null;
                for(int up=0;t && up<6;up++,t=t.parent)
                    if(Male.ContainsKey(t.name) && female.ContainsKey(t.name)){name=t.name;break;}
                if(name==null)continue;
                Map m=new Map{ok=true,from=female[name],to=Male[name],turn=Quaternion.identity,stretch=1f,axis=Vector3.zero};
                string c=Child(name);
                if(c==null && name.EndsWith("Distal"))
                {
                    // A fingertip turns like the joint before it.
                    string mid=name.Replace("Distal","Intermediate");
                    if(name.Contains("FingerMiddle"))mid=name.Replace("FingerMiddleDistal","FingerMIddleIntermediate");
                    if(female.ContainsKey(mid) && Male.ContainsKey(mid))
                    {
                        Vector3 df=m.from-female[mid],dm=m.to-Male[mid];
                        if(df.sqrMagnitude>1e-6f && dm.sqrMagnitude>1e-6f)
                        {m.axis=df.normalized;m.turn=Quaternion.FromToRotation(df,dm);m.stretch=Mathf.Clamp(dm.magnitude/df.magnitude,.5f,2f);}
                    }
                }
                else if(c!=null && female.ContainsKey(c) && Male.ContainsKey(c))
                {
                    Vector3 df=female[c]-m.from,dm=Male[c]-m.to;
                    if(df.sqrMagnitude>1e-6f && dm.sqrMagnitude>1e-6f)
                    {m.axis=df.normalized;m.turn=Quaternion.FromToRotation(df,dm);m.stretch=Mathf.Clamp(dm.magnitude/df.magnitude,.5f,2f);}
                }
                maps[i]=m;usable++;
            }
            if(usable==0)return false;
            for(int v=0;v<positions.Length;v++)
            {
                BoneWeight w=weights[v];
                Vector3 sum=Vector3.zero;float total=0f;
                Add(maps,w.boneIndex0,w.weight0,positions[v],ref sum,ref total);
                Add(maps,w.boneIndex1,w.weight1,positions[v],ref sum,ref total);
                Add(maps,w.boneIndex2,w.weight2,positions[v],ref sum,ref total);
                Add(maps,w.boneIndex3,w.weight3,positions[v],ref sum,ref total);
                if(total>.001f)positions[v]=sum/total;
            }
            Vector3 hand;
            string probe=female.ContainsKey("LeftHand")?"LeftHand":female.ContainsKey("RightHand")?"RightHand":
                female.ContainsKey("Spine1")?"Spine1":null;
            if(probe!=null && female.TryGetValue(probe,out hand))
                Debug.Log("[SHRINE MARKINGS] Female warp on "+source.name+": "+usable+"/"+n+" bones, "+probe+
                    " her "+hand.ToString("F3")+" -> his "+Male[probe].ToString("F3"));
            return true;
        }
        private static void Add(Map[] maps,int index,float weight,Vector3 v,ref Vector3 sum,ref float total)
        {
            if(weight<=0f || index<0 || index>=maps.Length || !maps[index].ok)return;
            sum+=maps[index].Apply(v)*weight;total+=weight;
        }
    }
}
