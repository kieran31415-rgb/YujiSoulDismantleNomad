using System;
using System.Collections.Generic;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// Quest-friendly flame rendering with persistent WORLD-space trails.
    /// Three layered animated flame ribbons form the red/orange/gold
    /// body seen in the supplied furnace reference. No prefab, particle
    /// module, asset bundle or permanent per-frame GameObject allocations.
    /// </summary>
    internal sealed class ShrineFurnaceVisuals : MonoBehaviour
    {
        private struct Ember
        {
            internal Vector3 position;
            internal float born;
        }
        private readonly List<Ember> trail=new List<Ember>(220);
        private readonly LineRenderer[] wake=new LineRenderer[3];
        private readonly LineRenderer[] pillar=new LineRenderer[3];
        private readonly LineRenderer[] arrow=new LineRenderer[3];
        private readonly Material[] material=new Material[3];
        private float lastSample=-100f;
        private Vector3 lastPoint;
        private bool created, showingColumn;
        private const float Persistence=9f;
        private const int MaxPoints=180;

        internal void Initialize()
        {
            if(created)return;
            created=true;
            Shader shader=Shader.Find("Sprites/Default");
            if(!shader)shader=Shader.Find("Universal Render Pipeline/Unlit");
            if(!shader)shader=Shader.Find("Unlit/Transparent");
            if(!shader)
            {Debug.LogWarning("[SHRINE] Furnace flames missing Quest shader");return;}
            Color[] colors={
                new Color(1f,.075f,.008f,.80f),
                new Color(1f,.39f,.015f,.96f),
                new Color(1f,.92f,.35f,.99f)
            };
            for(int i=0;i<3;i++)
            {
                material[i]=new Material(shader);
                material[i].name="SHRINE Furnace "+i;
                material[i].color=colors[i];
                material[i].renderQueue=3100+i;
                wake[i]=Layer("Persistent fire trail "+i,material[i],
                    .28f-.085f*i);
                pillar[i]=Layer("Fire pillar "+i,material[i],
                    .38f-.115f*i);
                pillar[i].enabled=false;
                arrow[i]=Layer("Fire arrow "+i,material[i],
                    .21f-.065f*i);
                arrow[i].enabled=false;
            }
        }
        private LineRenderer Layer(string name,Material mat,float width)
        {
            GameObject go=new GameObject(name);
            go.transform.SetParent(transform,false);
            LineRenderer line=go.AddComponent<LineRenderer>();
            line.useWorldSpace=true;line.sharedMaterial=mat;
            line.positionCount=0;line.startWidth=width;
            line.endWidth=width*.5f;
            line.numCapVertices=3;line.numCornerVertices=2;
            line.enabled=false;
            return line;
        }

        internal void DrawTrail(Vector3 at,float now)
        {
            if(!created)Initialize();
            if(trail.Count==0 || Vector3.Distance(at,lastPoint)>.033f ||
               now-lastSample>.11f)
            {
                trail.Add(new Ember {position=at,born=now});
                lastPoint=at;lastSample=now;
            }
            while(trail.Count>0 &&
                 (now-trail[0].born>Persistence || trail.Count>MaxPoints))
                trail.RemoveAt(0);
            int count=trail.Count;
            if(count<2)
            {
                for(int k=0;k<3;k++)if(wake[k])wake[k].enabled=false;
                return;
            }
            for(int layer=0;layer<3;layer++)
            {
                LineRenderer line=wake[layer];
                if(!line)continue;
                line.enabled=true;
                line.positionCount=count;
                float flicker=Mathf.Sin(now*14f+layer*1.4f);
                line.startWidth=(.30f-layer*.09f)*(1f+.12f*flicker);
                line.endWidth=(.25f-layer*.072f);
                for(int i=0;i<count;i++)
                {
                    Ember e=trail[i];
                    float age=Mathf.Clamp01((now-e.born)/Persistence);
                    float dance=Mathf.Sin(now*8.0f+i*2.3f+layer)*.034f;
                    Vector3 pos=e.position+Vector3.up*(.02f+
                        age*.10f+Mathf.Sin(now*9f+i*.58f)*.03f)+
                        Vector3.right*dance;
                    line.SetPosition(i,pos);
                }
            }
        }

        internal void Column(bool show,Vector3 bottom,Vector3 top,float now)
        {
            showingColumn=show;
            for(int layer=0;layer<3;layer++)
            {
                LineRenderer line=pillar[layer];
                if(!line)continue;
                line.enabled=show;
                if(!show)continue;
                const int samples=16;
                line.positionCount=samples;
                line.startWidth=.43f-.12f*layer;
                line.endWidth=.25f-.072f*layer;
                Vector3 axis=top-bottom;
                for(int i=0;i<samples;i++)
                {
                    float t=i/(float)(samples-1);
                    float curve=Mathf.Sin(t*Mathf.PI);
                    float theta=t*(7.2f+layer*.9f)*Mathf.PI+now*7.5f;
                    float radius=curve*(.040f+.017f*layer);
                    Vector3 v=Vector3.Lerp(bottom,top,t)+
                        new Vector3(Mathf.Cos(theta)*radius,
                            Mathf.Sin(now*7f+i)*.010f,
                            Mathf.Sin(theta)*radius);
                    line.SetPosition(i,v);
                }
            }
        }

        internal void DrawArrow(Vector3 start,Vector3 direction,float now)
        {
            Vector3 forward=direction.sqrMagnitude>.2f
                ? direction.normalized : Vector3.forward;
            Camera camera=Camera.main;
            Vector3 up=camera ? camera.transform.up : Vector3.up;
            Vector3 right=Vector3.Cross(forward,up);
            if(right.sqrMagnitude<.04f)right=Vector3.Cross(forward,Vector3.up);
            if(right.sqrMagnitude<.04f)right=Vector3.right;
            right.Normalize();
            up=Vector3.Cross(right,forward).normalized;
            for(int layer=0;layer<3;layer++)
            {
                LineRenderer line=arrow[layer];
                if(!line)continue;
                line.enabled=true;
                line.positionCount=8;
                float size=1f+Mathf.Sin(now*17f+layer)*.06f;
                float len=1.55f*size;
                float radius=(.18f-.045f*layer)*size;
                // Shaft from nock to tip, with a broad fiery arrowhead.
                line.SetPosition(0,start-forward*.22f+right*.12f);
                line.SetPosition(1,start-forward*.07f);
                line.SetPosition(2,start+forward*.46f);
                line.SetPosition(3,start+forward*(len-.44f)+right*radius);
                line.SetPosition(4,start+forward*len);
                line.SetPosition(5,start+forward*(len-.44f)-right*radius);
                line.SetPosition(6,start+forward*.46f);
                line.SetPosition(7,start-forward*.22f-right*.12f);
                line.startWidth=.17f-layer*.046f;
                line.endWidth=.10f-layer*.030f;
            }
        }

        private void OnDisable()
        {
            trail.Clear();
            lastSample=-100f;
            showingColumn=false;
            for(int i=0;i<3;i++)
            {
                if(wake[i])wake[i].enabled=false;
                if(pillar[i])pillar[i].enabled=false;
                if(arrow[i])arrow[i].enabled=false;
            }
        }
        private void OnDestroy()
        {
            for(int i=0;i<3;i++)
                if(material[i])Destroy(material[i]);
        }
    }
}
