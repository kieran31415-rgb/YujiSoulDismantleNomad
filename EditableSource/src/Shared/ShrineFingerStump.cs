using System.Collections.Generic;
using UnityEngine;
namespace ShrineNomad
{
    internal static class ShrineFingerStump
    {
        // Weld positions for topology only, including UV/material seams. The cap
        // still uses original weighted vertices, so it follows the native hand.
        internal static void Close(Mesh original, Mesh edited, bool[] removed)
        {
            Vector3[] vertices=original.vertices;
            var welded=new Dictionary<Vector3Int,int>();var canonical=new int[vertices.Length];
            for(int i=0;i<vertices.Length;i++)
            {
                Vector3 p=vertices[i]*100000f;
                var key=new Vector3Int(Mathf.RoundToInt(p.x),Mathf.RoundToInt(p.y),Mathf.RoundToInt(p.z));
                int index;if(!welded.TryGetValue(key,out index)){index=i;welded.Add(key,i);}canonical[i]=index;
            }
            var cut=new Dictionary<ulong,int>();var retained=new HashSet<ulong>();
            var material=new Dictionary<ulong,int>();
            for(int sub=0;sub<original.subMeshCount;sub++)
            {
                int[] triangles=original.GetTriangles(sub);
                for(int i=0;i<triangles.Length;i+=3)
                {
                    bool deleted=removed[triangles[i]]&&removed[triangles[i+1]]&&removed[triangles[i+2]];
                    for(int e=0;e<3;e++)
                    {
                        int a=canonical[triangles[i+e]],b=canonical[triangles[i+(e+1)%3]];
                        if(a==b)continue;
                        ulong key=Edge(a,b);
                        if(deleted){int n;cut.TryGetValue(key,out n);cut[key]=n+1;material[key]=sub;}
                        else retained.Add(key);
                    }
                }
            }
            var neighbours=new Dictionary<int,List<int>>();
            foreach(var pair in cut)
            {
                if(pair.Value!=1 || !retained.Contains(pair.Key))continue;
                int a=(int)(pair.Key>>32),b=(int)(pair.Key&0xffffffff);
                if(!neighbours.ContainsKey(a))neighbours[a]=new List<int>();
                if(!neighbours.ContainsKey(b))neighbours[b]=new List<int>();
                neighbours[a].Add(b);neighbours[b].Add(a);
            }
            var output=new List<int>[original.subMeshCount];
            for(int i=0;i<output.Length;i++)output[i]=new List<int>(edited.GetTriangles(i));
            var visited=new HashSet<int>();
            foreach(int seed in neighbours.Keys)
            {
                if(visited.Contains(seed)||neighbours[seed].Count!=2)continue;
                var loop=new List<int>();int at=seed,previous=-1;
                do {
                    if(visited.Contains(at)||neighbours[at].Count!=2)break;
                    visited.Add(at);loop.Add(at);
                    int next=neighbours[at][0]==previous?neighbours[at][1]:neighbours[at][0];previous=at;at=next;
                }while(at!=seed && loop.Count<=256);
                if(at!=seed || loop.Count<3)continue;
                var cap=output[material[Edge(loop[0],loop[1])]];
                for(int i=1;i+1<loop.Count;i++)
                {
                    cap.Add(loop[0]);cap.Add(loop[i]);cap.Add(loop[i+1]);
                    cap.Add(loop[0]);cap.Add(loop[i+1]);cap.Add(loop[i]);
                }
            }
            for(int i=0;i<output.Length;i++)edited.SetTriangles(output[i],i);
            edited.RecalculateBounds();
        }
        private static ulong Edge(int a,int b){return ((ulong)(uint)Mathf.Min(a,b)<<32)|(uint)Mathf.Max(a,b);}
    }
}
