using System;
using System.Collections.Generic;
using ThunderRoad;
using UnityEngine;
using UnityEngine.Rendering;

namespace ShrineNomad
{
    /// <summary>
    /// Build a single, complete, skin-conforming ring on EACH bare leg.
    /// The previous bitmap projected X into one shared 0..1 range across
    /// both legs, so the tattoo covered only their visible fronts.
    ///
    /// This uses the ORIGINAL runtime skinned leg triangles, clips each
    /// triangle exactly against two horizontal planes, interpolates bone
    /// weights at the new vertices, and preserves the skin's bind poses.
    /// It therefore wraps both left and right circumferences without
    /// adding a rigid cylinder, double shell or geometry on clothing.
    /// </summary>
    internal static class ShrineLegBandProjector
    {
        private struct Point
        {
            internal Vector3 position, normal;
            internal BoneWeight weight;
            internal Vector2 skinUv;
        }

        internal static Mesh Make(SkinnedMeshRenderer skin,
            bool zUp, bool thigh)
        {
            if (!skin || !skin.sharedMesh) return null;
            Mesh original=skin.sharedMesh;
            if (original.vertexCount==0 || original.bindposes==null ||
                original.bindposes.Length==0) return null;
            Vector3[] sourceVertices=original.vertices;
            Vector2[] sourceUv=original.uv;
            if(sourceUv.Length!=sourceVertices.Length)return null;
            Vector3[] sourceNormals=original.normals;
            BoneWeight[] sourceWeights=original.boneWeights;
            if (sourceWeights==null || sourceWeights.Length!=sourceVertices.Length)
                return null;
            Bounds bounds=original.bounds;
            float min = zUp ? bounds.min.z : bounds.min.y;
            float max = zUp ? bounds.max.z : bounds.max.y;
            float height=max-min;
            if(height<.35f || height>2.20f) return null;

            // Height is relative to each Legs_LOD1 MESH, not the full body.
            // The mask is exactly ONE continuous 8.6cm high mid-thigh band
            // and ONE continuous 6.2cm high ankle band, on BOTH sides.
            float central=min+height*(thigh ? .690f : .155f);
            float thickness=thigh ? .043f : .031f;
            float low=central-thickness*.5f;
            float high=central+thickness*.5f;
            List<Vector3> positions=new List<Vector3>(1800);
            List<Vector3> normals=new List<Vector3>(1800);
            List<BoneWeight> weights=new List<BoneWeight>(1800);
            List<Vector2> uv=new List<Vector2>(1800);
            List<Vector2> skinUv=new List<Vector2>(1800);
            List<int> triangles=new List<int>(2500);
            int skippedClothing=0, clipped=0;

            for(int sub=0;sub<original.subMeshCount;sub++)
            {
                Material surface=skin.sharedMaterials!=null && sub<skin.sharedMaterials.Length
                    ? skin.sharedMaterials[sub] : null;
                if(!ShrineFallenMarkings.IsSkinMaterial(surface))   // R63: only real skin, never armour on top
                {skippedClothing++;continue;}
                int[] indices=original.GetTriangles(sub);
                for(int i=0;i+2<indices.Length;i+=3)
                {
                    Point a=From(indices[i],sourceVertices,sourceNormals,sourceWeights,sourceUv);
                    Point b=From(indices[i+1],sourceVertices,sourceNormals,sourceWeights,sourceUv);
                    Point c=From(indices[i+2],sourceVertices,sourceNormals,sourceWeights,sourceUv);
                    List<Point> polygon=new List<Point>(3){a,b,c};
                    polygon=Clip(polygon,low,true,zUp);
                    if(polygon.Count<3)continue;
                    polygon=Clip(polygon,high,false,zUp);
                    if(polygon.Count<3)continue;
                    clipped++;
                    for(int j=1;j<polygon.Count-1;j++)
                    {
                        Add(polygon[0],positions,normals,weights,uv,skinUv,triangles);
                        Add(polygon[j],positions,normals,weights,uv,skinUv,triangles);
                        Add(polygon[j+1],positions,normals,weights,uv,skinUv,triangles);
                    }
                }
            }
            if(triangles.Count==0)
            {
                Debug.LogWarning("[SHRINE] No leg triangles intersect " +
                    (thigh?"thigh":"ankle")+" band; checked height="+height);
                return null;
            }
            Mesh output=new Mesh();
            output.name=thigh?"SHRINE One Full Thigh Ring":
                "SHRINE One Full Ankle Ring";
            if(positions.Count>65535) output.indexFormat=IndexFormat.UInt32;
            output.SetVertices(positions);
            output.SetNormals(normals);
            output.SetUVs(0,uv);
            output.SetUVs(1,skinUv);
            output.boneWeights=weights.ToArray();
            output.bindposes=original.bindposes;
            output.SetTriangles(triangles.ToArray(),0);
            output.bounds=original.bounds;
            Debug.Log("[SHRINE] One circumferential "+(thigh?"thigh":"ankle")+
                " band per leg: "+(thickness*100f).ToString("F1")+
                "cm height, "+clipped+" native triangles clipped; "+
                skippedClothing+" clothing submeshes excluded");
            return output;
        }

        private static bool Clothing(string name)
        {
            if(String.IsNullOrEmpty(name))return false;
            string lower=name.ToLowerInvariant();
            string[] words={"cloth","outfit","pant","trouser","skirt",
                "armor","boot","shoe","leather","fabric","metal"};
            foreach(string word in words)if(lower.Contains(word))return true;
            return false;
        }

        private static Point From(int index,Vector3[] verts,
            Vector3[] normals,BoneWeight[] weights,Vector2[] skinUv)
        {
            return new Point{
                position=verts[index],
                normal=(normals!=null && normals.Length==verts.Length)
                    ? normals[index] : Vector3.up,
                skinUv=skinUv[index],
                weight=weights[index]
            };
        }

        private static void Add(Point point,List<Vector3> verts,
            List<Vector3> normals,List<BoneWeight> weights,List<Vector2> uv,List<Vector2> skinUv,
            List<int> triangles)
        {
            // Offset is visual-only (0.8mm), not a second thick body layer.
            verts.Add(point.position+point.normal.normalized*.00016f);
            normals.Add(point.normal.normalized);
            weights.Add(point.weight);
            // Fully opaque ink supplied as a real PNG, independent of the
            // old planar texture's partial horizontal coverage.
            uv.Add(new Vector2(.5f,.5f));
            skinUv.Add(point.skinUv);
            triangles.Add(triangles.Count);
        }

        private static List<Point> Clip(List<Point> input,
            float level,bool above,bool zUp)
        {
            List<Point> result=new List<Point>(input.Count+2);
            if(input.Count==0)return result;
            Point before=input[input.Count-1];
            float p=Height(before.position,zUp)-level;
            bool insideBefore=above?p>=0f:p<=0f;
            for(int i=0;i<input.Count;i++)
            {
                Point current=input[i];
                float q=Height(current.position,zUp)-level;
                bool inside=above?q>=0f:q<=0f;
                if(inside!=insideBefore)
                {
                    float denominator=p-q;
                    float t=Mathf.Abs(denominator)<1e-7f
                        ? .5f : Mathf.Clamp01(p/denominator);
                    result.Add(Blend(before,current,t));
                }
                if(inside) result.Add(current);
                before=current;p=q;insideBefore=inside;
            }
            return result;
        }
        private static float Height(Vector3 p,bool zUp)
        {return zUp?p.z:p.y;}

        private static Point Blend(Point a,Point b,float t)
        {
            return new Point{
                position=Vector3.Lerp(a.position,b.position,t),
                normal=Vector3.Lerp(a.normal,b.normal,t).normalized,
                skinUv=Vector2.Lerp(a.skinUv,b.skinUv,t),
                weight=MixWeights(a.weight,b.weight,t)
            };
        }

        /// <summary>Shared with the arm band projector.</summary>
        internal static BoneWeight MixBoneWeights(BoneWeight a,BoneWeight b,float t){return MixWeights(a,b,t);}
        private static BoneWeight MixWeights(BoneWeight a,BoneWeight b,float t)
        {
            // Preserve and interpolate all four original influences on both
            // vertices, combining matching bones before selecting top four.
            int[] ids=new int[8]{
                a.boneIndex0,a.boneIndex1,a.boneIndex2,a.boneIndex3,
                b.boneIndex0,b.boneIndex1,b.boneIndex2,b.boneIndex3};
            float[] values=new float[8]{
                a.weight0*(1f-t),a.weight1*(1f-t),
                a.weight2*(1f-t),a.weight3*(1f-t),
                b.weight0*t,b.weight1*t,b.weight2*t,b.weight3*t};
            for(int i=0;i<8;i++)
            {
                if(values[i]<=0f)continue;
                for(int j=i+1;j<8;j++)
                {
                    if(ids[j]!=ids[i])continue;
                    values[i]+=values[j];values[j]=0f;
                }
            }
            int[] selected={0,0,0,0};
            float[] amount={0f,0f,0f,0f};
            for(int place=0;place<4;place++)
            {
                int best=-1;
                for(int i=0;i<8;i++)
                    if(values[i]>0f && (best<0 || values[i]>values[best]))
                        best=i;
                if(best<0)break;
                selected[place]=ids[best];
                amount[place]=values[best];
                values[best]=0f;
            }
            float sum=amount[0]+amount[1]+amount[2]+amount[3];
            if(sum<.00001f)return a;
            return new BoneWeight{
                boneIndex0=selected[0],boneIndex1=selected[1],
                boneIndex2=selected[2],boneIndex3=selected[3],
                weight0=amount[0]/sum,weight1=amount[1]/sum,
                weight2=amount[2]/sum,weight3=amount[3]/sum
            };
        }
    }
}
