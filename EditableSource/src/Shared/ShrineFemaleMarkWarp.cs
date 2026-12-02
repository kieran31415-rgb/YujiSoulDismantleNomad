using System;
using System.Collections.Generic;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// R63/R65: the marking art is laid out on the male body. The female skeleton is proportioned differently (arms
    /// about 10cm shorter and hanging more steeply, shoulders and neck higher), so the same body coordinates put her
    /// marks in the wrong places. Each of her vertices is instead carried onto the male skeleton bone by bone: its
    /// position relative to each bone it is skinned to (from her mesh's own bind poses) is placed on that same bone
    /// of the male (from the SDK's HumanMaleRig, whose bones point the same way as hers - checked within ~12 degrees),
    /// and the results are blended by the skin weights. This needs no guess about how her mesh is oriented (R61b's
    /// front-to-back mirror of her hands is not used on this path), so the marks land on her exactly where they sit
    /// on him.
    /// </summary>
    internal static class ShrineFemaleMarkWarp
    {
        private struct Bone
        {
            internal Matrix4x4 world;
            internal Bone(float x,float y,float z,float qx,float qy,float qz,float qw)
            {world=Matrix4x4.TRS(new Vector3(x,y,z),new Quaternion(qx,qy,qz,qw),Vector3.one);}
        }
        // HumanMaleRig bone transforms in rig space (Y up, Z forward), the space the male meshes - and so the art -
        // are in.
        private static readonly Dictionary<string,Bone> Male=new Dictionary<string,Bone>
        {
            {"Head",new Bone(0.00000f,1.82592f,-0.03003f, -0.005282f,-0.005282f,0.707087f,-0.707087f)},
            {"Hips",new Bone(-0.00000f,1.05643f,-0.01198f, 0.089381f,0.089381f,-0.701435f,0.701435f)},
            {"Jaw",new Bone(-0.00010f,1.84113f,0.01271f, -0.331859f,0.331859f,0.624395f,0.624396f)},
            {"LeftArm",new Bone(-0.21113f,1.62624f,-0.07003f, -0.010673f,0.030365f,0.331548f,0.942889f)},
            {"LeftFingerIndexDistal",new Bone(-0.78608f,1.15871f,0.08670f, 0.586664f,0.311841f,-0.485254f,-0.568427f)},
            {"LeftFingerIndexIntermediate",new Bone(-0.77359f,1.17727f,0.08126f, 0.640004f,0.242328f,-0.412360f,-0.601358f)},
            {"LeftFingerIndexProximal",new Bone(-0.73982f,1.21618f,0.06840f, 0.663404f,0.206119f,-0.373551f,-0.614711f)},
            {"LeftFingerLittleDistal",new Bone(-0.77618f,1.15945f,-0.00790f, -0.576183f,-0.401892f,0.415859f,0.577544f)},
            {"LeftFingerLittleIntermediate",new Bone(-0.76448f,1.17667f,-0.00827f, 0.625149f,0.323784f,-0.337810f,-0.624690f)},
            {"LeftFingerLittleProximal",new Bone(-0.74065f,1.20275f,-0.00894f, 0.647739f,0.278207f,-0.292164f,-0.646278f)},
            {"LeftFingerMIddleIntermediate",new Bone(-0.78180f,1.17287f,0.05118f, 0.621071f,0.285483f,-0.427286f,-0.591774f)},
            {"LeftFingerMiddleDistal",new Bone(-0.79389f,1.15081f,0.05613f, 0.576936f,0.341260f,-0.485229f,-0.561461f)},
            {"LeftFingerMiddleProximal",new Bone(-0.74695f,1.21484f,0.03995f, 0.658359f,0.228805f,-0.367240f,-0.615911f)},
            {"LeftFingerRingDistal",new Bone(-0.78694f,1.14626f,0.02864f, 0.564507f,0.364379f,-0.483701f,-0.560886f)},
            {"LeftFingerRingIntermediate",new Bone(-0.77759f,1.16933f,0.02493f, 0.590694f,0.332415f,-0.451347f,-0.580402f)},
            {"LeftFingerRingProximal",new Bone(-0.74716f,1.21005f,0.01653f, 0.643091f,0.256247f,-0.372919f,-0.617821f)},
            {"LeftFingerThumbDistal",new Bone(-0.67384f,1.18960f,0.10478f, 0.041796f,0.184520f,0.576943f,0.794570f)},
            {"LeftFingerThumbIntermediate",new Bone(-0.67003f,1.22503f,0.07512f, -0.094039f,0.364904f,0.570760f,0.729544f)},
            {"LeftFingerThumbProximal",new Bone(-0.66919f,1.24833f,0.05022f, -0.132115f,0.413023f,0.563166f,0.703422f)},
            {"LeftFoot",new Bone(-0.23231f,0.09467f,-0.09003f, -0.487311f,0.182066f,0.483165f,0.704224f)},
            {"LeftForeArm",new Bone(-0.44248f,1.44058f,-0.05090f, -0.040187f,0.112194f,0.320607f,0.939685f)},
            {"LeftForeArmTwist",new Bone(-0.53962f,1.36522f,-0.02092f, -0.040138f,0.112108f,0.320830f,0.939622f)},
            {"LeftHand",new Bone(-0.66126f,1.27174f,0.01640f, 0.672178f,0.192759f,-0.321448f,-0.638508f)},
            {"LeftLeg",new Bone(-0.16343f,0.61852f,-0.00903f, 0.050105f,-0.057129f,0.657500f,0.749613f)},
            {"LeftShoulder",new Bone(-0.05419f,1.66992f,-0.05337f, 0.006913f,-0.050538f,0.135353f,0.989484f)},
            {"LeftUpLeg",new Bone(-0.10857f,1.08328f,-0.01075f, -0.001221f,0.001369f,0.664368f,0.747404f)},
            {"LowerBack",new Bone(-0.00000f,1.07985f,-0.00591f, -0.004161f,-0.004161f,0.707095f,-0.707095f)},
            {"Neck",new Bone(0.00000f,1.71894f,-0.05265f, -0.073514f,-0.073514f,0.703275f,-0.703275f)},
            {"RightArm",new Bone(0.21113f,1.62624f,-0.07003f, -0.030365f,0.010673f,0.942889f,0.331548f)},
            {"RightFingerIndexDistal",new Bone(0.78608f,1.15871f,0.08670f, 0.311841f,0.586663f,0.568427f,0.485254f)},
            {"RightFingerIndexIntermediate",new Bone(0.77359f,1.17728f,0.08126f, 0.242328f,0.640003f,0.601359f,0.412360f)},
            {"RightFingerIndexProximal",new Bone(0.73982f,1.21618f,0.06840f, 0.206119f,0.663404f,0.614711f,0.373551f)},
            {"RightFingerLittleDistal",new Bone(0.77618f,1.15945f,-0.00790f, 0.401892f,0.576183f,0.577544f,0.415859f)},
            {"RightFingerLittleIntermediate",new Bone(0.76448f,1.17667f,-0.00827f, 0.323784f,0.625148f,0.624691f,0.337809f)},
            {"RightFingerLittleProximal",new Bone(0.74065f,1.20275f,-0.00894f, 0.278207f,0.647739f,0.646278f,0.292164f)},
            {"RightFingerMIddleIntermediate",new Bone(0.78180f,1.17287f,0.05119f, 0.285483f,0.621071f,0.591775f,0.427286f)},
            {"RightFingerMiddleDistal",new Bone(0.79389f,1.15081f,0.05613f, 0.341260f,0.576936f,0.561462f,0.485228f)},
            {"RightFingerMiddleProximal",new Bone(0.74695f,1.21484f,0.03995f, 0.228805f,0.658359f,0.615911f,0.367240f)},
            {"RightFingerRingDistal",new Bone(0.78694f,1.14626f,0.02864f, 0.364378f,0.564506f,0.560888f,0.483701f)},
            {"RightFingerRingIntermediate",new Bone(0.77759f,1.16933f,0.02493f, 0.332414f,0.590694f,0.580402f,0.451347f)},
            {"RightFingerRingProximal",new Bone(0.74716f,1.21005f,0.01653f, 0.256247f,0.643091f,0.617822f,0.372919f)},
            {"RightFingerThumbDistal",new Bone(0.67384f,1.18960f,0.10478f, -0.184520f,-0.041796f,0.794571f,0.576943f)},
            {"RightFingerThumbIntermediate",new Bone(0.67003f,1.22503f,0.07512f, -0.364904f,0.094038f,0.729545f,0.570760f)},
            {"RightFingerThumbProximal",new Bone(0.66919f,1.24833f,0.05022f, -0.413022f,0.132115f,0.703422f,0.563166f)},
            {"RightFoot",new Bone(0.23241f,0.09394f,-0.08509f, -0.184730f,0.490274f,0.701848f,0.482612f)},
            {"RightForeArm",new Bone(0.44248f,1.44058f,-0.05090f, -0.112194f,0.040187f,0.939685f,0.320607f)},
            {"RightForeArmTwist",new Bone(0.53962f,1.36522f,-0.02092f, -0.112108f,0.040138f,0.939622f,0.320829f)},
            {"RightHand",new Bone(0.66126f,1.27174f,0.01640f, 0.192759f,0.672177f,0.638508f,0.321448f)},
            {"RightLeg",new Bone(0.16343f,0.61852f,-0.00903f, 0.053627f,-0.047032f,0.749872f,0.657727f)},
            {"RightShoulder",new Bone(0.05419f,1.66992f,-0.05337f, 0.050538f,-0.006913f,0.989484f,0.135353f)},
            {"RightUpLeg",new Bone(0.10857f,1.08328f,-0.01075f, -0.001371f,0.001224f,0.747404f,0.664367f)},
            {"Spine",new Bone(0.00000f,1.27669f,-0.00373f, 0.041870f,0.041870f,0.705866f,-0.705866f)},
            {"Spine1",new Bone(0.00000f,1.42725f,-0.02168f, 0.037373f,0.037373f,0.706118f,-0.706118f)},
        };

        /// <summary>Fills canon with each vertex carried onto the male skeleton, in the art's coordinates
        /// (X lateral, Y depth, Z height). False if the mesh could not be mapped (then nothing is changed).</summary>
        internal static bool Apply(SkinnedMeshRenderer source,Mesh mesh,Vector3[] vertices,Vector3[] canon)
        {
            Transform[] bones=source.bones;
            Matrix4x4[] bind=mesh.bindposes;
            BoneWeight[] weights=mesh.boneWeights;
            if(bones==null || bind==null || weights==null || bones.Length!=bind.Length ||
               weights.Length!=vertices.Length || canon.Length!=vertices.Length)return false;
            int n=bones.Length;
            // Per bone: mesh space -> male rig space.
            var maps=new Matrix4x4[n];
            var ok=new bool[n];
            int usable=0;
            for(int i=0;i<n;i++)
            {
                Transform b=bones[i];
                if(!b)continue;
                Bone male;
                if(Male.TryGetValue(b.name,out male))
                {maps[i]=male.world*bind[i];ok[i]=true;usable++;continue;}
                // A bone the male lacks (her breast bones) rides on the nearest ancestor he has, keeping its
                // current offset from it.
                Transform a=b.parent;
                for(int up=0;a && up<6 && !Male.ContainsKey(a.name);up++)a=a.parent;
                if(a && Male.TryGetValue(a.name,out male))
                {maps[i]=male.world*(a.worldToLocalMatrix*b.localToWorldMatrix)*bind[i];ok[i]=true;usable++;}
            }
            if(usable==0)return false;
            int moved=0;
            var result=new Vector3[vertices.Length];
            for(int v=0;v<vertices.Length;v++)
            {
                BoneWeight w=weights[v];
                Vector3 sum=Vector3.zero;float total=0f;
                Add(maps,ok,w.boneIndex0,w.weight0,vertices[v],ref sum,ref total);
                Add(maps,ok,w.boneIndex1,w.weight1,vertices[v],ref sum,ref total);
                Add(maps,ok,w.boneIndex2,w.weight2,vertices[v],ref sum,ref total);
                Add(maps,ok,w.boneIndex3,w.weight3,vertices[v],ref sum,ref total);
                if(total<.001f)return false;   // an unmapped vertex: leave the whole mesh to the old path
                Vector3 p=sum/total;
                result[v]=new Vector3(p.x,-p.z,p.y);
                moved++;
            }
            Array.Copy(result,canon,result.Length);
            Bounds after=new Bounds(canon[0],Vector3.zero);
            for(int v=1;v<canon.Length;v++)after.Encapsulate(canon[v]);
            Debug.Log("[SHRINE MARKINGS] Female warp on "+source.name+": "+usable+"/"+n+" bones, "+moved+
                " vertices onto the male skeleton, now spanning "+after.min.ToString("F2")+" to "+after.max.ToString("F2"));
            return true;
        }
        private static void Add(Matrix4x4[] maps,bool[] ok,int index,float weight,Vector3 v,ref Vector3 sum,ref float total)
        {
            if(weight<=0f || index<0 || index>=maps.Length || !ok[index])return;
            sum+=maps[index].MultiplyPoint3x4(v)*weight;total+=weight;
        }
    }
}
