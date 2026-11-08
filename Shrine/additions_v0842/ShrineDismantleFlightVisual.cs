using System;
using CleaveNomad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// Actual airborne version of the existing Cleave/Dismantle slash: the
    /// exact ragged white-edge and black-core geometry used on NPC hits.
    /// World-space orientation follows the recorded CUT axis, not head yaw.
    /// There is NO target-anchored flash in visible weak/karate modes.
    /// Objects are owned by pooled Dismantle projectiles and reused.
    /// </summary>
    internal sealed class ShrineDismantleFlightVisual : MonoBehaviour
    {
        private static Mesh outer, inner;
        private static Material white, black;
        private MeshRenderer outerRenderer, innerRenderer;
        private float length, width;
        private bool configured;
        private static bool shaderWarning;

        private static bool Prepare()
        {
            if(outer && inner && white && black)return true;
            Shader shader=Shader.Find("Unlit/Transparent");
            if(!shader)shader=Shader.Find("Sprites/Default");
            if(!shader)
            {
                if(!shaderWarning)
                {
                    shaderWarning=true;
                    Debug.LogWarning("[SHRINE] Flying Dismantle slash has no Quest shader");
                }
                return false;
            }
            if(!outer)outer=CleaveShrineSlashShape.Create(true);
            if(!inner)inner=CleaveShrineSlashShape.Create(false);
            if(!white)
            {
                white=new Material(shader);
                white.name="SHRINE Airborne White Slash Edge";
                white.color=new Color(1f,1f,1f,.98f);
                white.renderQueue=4000;
            }
            if(!black)
            {
                black=new Material(shader);
                black.name="SHRINE Airborne Black Slash Core";
                black.color=Color.black;
                black.renderQueue=4001;
            }
            return true;
        }

        internal void Configure(bool isKarate,Vector3 forward,Vector3 axis)
        {
            if(!Prepare())return;
            if(!outerRenderer)
                outerRenderer=CreateLayer("Original Slash White Edge",outer,white,0f);
            if(!innerRenderer)
                innerRenderer=CreateLayer("Original Slash Black Core",inner,black,.0015f);
            length=isKarate?2.8f:1.85f;
            width=isKarate?.16f:.095f;
            outerRenderer.transform.localScale=new Vector3(length,width,1f);
            innerRenderer.transform.localScale=new Vector3(length*.984f,width*.74f,1f);
            outerRenderer.enabled=true;
            innerRenderer.enabled=true;
            configured=true;
            Orient(forward,axis);
        }

        private MeshRenderer CreateLayer(string name,Mesh geometry,
            Material ink,float depth)
        {
            GameObject layer=new GameObject(name);
            layer.transform.SetParent(transform,false);
            layer.transform.localPosition=new Vector3(0f,0f,depth);
            layer.transform.localRotation=Quaternion.identity;
            layer.AddComponent<MeshFilter>().sharedMesh=geometry;
            MeshRenderer renderer=layer.AddComponent<MeshRenderer>();
            renderer.sharedMaterial=ink;
            renderer.receiveShadows=false;
            return renderer;
        }

        internal void Orient(Vector3 forward,Vector3 axis)
        {
            if(!configured || forward.sqrMagnitude<.25f)return;
            forward.Normalize();
            Vector3 along=Vector3.ProjectOnPlane(axis,forward);
            if(along.sqrMagnitude<.02f)return;
            along.Normalize();
            // Local X of the existing slash mesh must equal the REAL
            // hand-swing direction. For a downward karate chop the visible
            // cut is therefore vertical, not upward or screen-horizontal.
            Vector3 up=Vector3.Cross(forward,along);
            if(up.sqrMagnitude<.02f)return;
            transform.rotation=Quaternion.LookRotation(forward,up.normalized);
        }

        internal void Hide()
        {
            configured=false;
            if(outerRenderer)outerRenderer.enabled=false;
            if(innerRenderer)innerRenderer.enabled=false;
        }
        private void OnDisable(){Hide();}
    }
}
