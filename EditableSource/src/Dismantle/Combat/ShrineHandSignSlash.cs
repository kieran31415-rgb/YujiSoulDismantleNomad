using System;
using System.Collections.Generic;
using CleaveNomad;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// Karate hand sign Dismantle (BOOK &gt; Shrine's Appearance &gt; Karate Hand Sign).
    /// One level slash, 25m across at launch, that widens as it flies (0.4m wider per metre) along the gaze.
    /// The cut line is always horizontal: the hand's tilt never changes it. It passes through walls (scarring
    /// the faces it enters) and cuts every creature whose body it crosses, once each, for 2000 damage (CT Output
    /// applies; the damage mode is Shrine &gt; Hand Sign Dismantle). A killing cut slices the body at the height
    /// the slash crossed it.
    /// Hit test: each creature's ragdoll collider bounds against the slash plane swept this frame, so distant
    /// sleeping ragdolls (Quest physics LOD) are found exactly like awake ones.
    /// </summary>
    internal sealed class ShrineHandSignSlash : MonoBehaviour
    {
        internal const float BaseDamage=2000f;
        internal const float StartWidth=12.5f;   // the width of a 1s sign (reference for growth and art; R46 halved)
        private const float GrowthPerMetre=.2f;   // at 12.5m; scales with the sign's own width (R46 halved)
        private const float BaseSpeed=40f,Range=120f;
        private const float PlaneHalfThickness=.18f;
        private const int MaxScars=120;
        private Vector3 origin,forward,cutAxis,normal,position;
        private float travelled,damage,startWidth=StartWidth,thickness=1f,speed=BaseSpeed;
        private int scars;
        // R67: the cut the slash's plane leaves across every wall and floor it passes, worked out at launch like the
        // World Cutting Slash's (rays through the plane, hits on one surface joined into one unbroken band), and
        // drawn as the slash reaches each part of it.
        private struct ScarBit{internal float at;internal Vector3 a,b,n;internal bool single;internal float span;}
        private readonly List<ScarBit> scarPlan=new List<ScarBit>();
        private int scarNext;
        private bool cleave;   // R46: the Strong Cleave's slash (lives while Cleave is on)
        private readonly HashSet<int> struck=new HashSet<int>();
        private ShrineHandSignVisual visual;

        private float Width(float distance)
        {return startWidth+GrowthPerMetre*(startWidth/StartWidth)*Mathf.Max(0f,distance);}

        /// <summary>Launch width for how long the sign was held (R46: halved): 0.5s 3.75m, 1s 12.5m, 2.5s 50m.</summary>
        internal static float WidthForHold(float seconds)
        {
            if(seconds<=1f)return Mathf.Lerp(3.75f,12.5f,Mathf.InverseLerp(.5f,1f,seconds));
            return Mathf.Lerp(12.5f,50f,Mathf.InverseLerp(1f,2.5f,seconds));
        }
        /// <summary>Blade thickness factor: x1 up to 1s, rising to x1.5 at 2.5s.</summary>
        internal static float ThicknessForHold(float seconds){return Mathf.Lerp(1f,1.5f,Mathf.InverseLerp(1f,2.5f,seconds));}

        internal static void Launch(Vector3 from,Vector3 direction,RagdollHand hand,float width=StartWidth,float thickness=1f,Vector3 aim=default(Vector3),bool fromCleave=false)
        {
            if(!(fromCleave?ShrineRuntime.CleaveOn:ShrineRuntime.DismantleOn) || direction.sqrMagnitude<.25f)return;
            direction.Normalize();
            // R46: aimed along the hand's line when given; otherwise level and square to the travel direction.
            Vector3 axis=Vector3.ProjectOnPlane(aim,direction);
            if(axis.sqrMagnitude<.04f)axis=Vector3.Cross(Vector3.up,direction);
            if(axis.sqrMagnitude<.01f)
            {
                // Looking straight up or down: fall back to the head's right.
                Camera eye=Camera.main;
                axis=eye?Vector3.ProjectOnPlane(eye.transform.right,direction):Vector3.zero;
                if(axis.sqrMagnitude<.01f)axis=Vector3.Cross(direction,Vector3.forward);
            }
            axis.Normalize();
            GameObject go=new GameObject("SHRINE Hand Sign Dismantle");
            go.transform.position=from;
            ShrineHandSignSlash slash=go.AddComponent<ShrineHandSignSlash>();
            slash.origin=from;slash.position=from;slash.cleave=fromCleave;
            slash.forward=direction;slash.cutAxis=axis;
            slash.normal=Vector3.Cross(direction,axis).normalized;
            slash.damage=BaseDamage*ShrineTechniqueDamage.ChargedScale*ShrineIncarnationProgress.CtOutput;   // R69: scales with fingers
            slash.startWidth=Mathf.Clamp(width,1f,150f);
            slash.thickness=Mathf.Clamp(thickness,.5f,3f);
            slash.speed=BaseSpeed*ShrineDismantleVisibility.SpeedScale;
            ShrineDismantleProjectile.LaunchSound(from,1f);   // R49: launch sound back at launch
            if(ShrineDismantleVisibility.WallCuts)
            {
                try{slash.PlanScars();}
                catch(Exception e){Debug.LogWarning("[SHRINE] Hand sign scars: "+e.Message);}
            }
            slash.visual=go.AddComponent<ShrineHandSignVisual>();
            slash.visual.Configure(axis,direction);
            ShrineVfx.SignLaunch(from,direction,axis,hand);
            Debug.Log("[SHRINE] Hand sign Dismantle launched: "+slash.startWidth.ToString("F1")+"m wide, "+slash.damage.ToString("F0")+
                " damage, mode "+ShrineAttackSettings.Mode(ShrineAttack.HandSignDismantle));
        }

        private void Update()
        {
            if(!(cleave?ShrineRuntime.CleaveOn:ShrineRuntime.DismantleOn)){Destroy(gameObject);return;}
            float dt=Mathf.Clamp(ShrineFocusTime.Delta,0f,.05f);
            if(dt<=0f)return;
            float step=speed*dt;
            float before=travelled;
            Vector3 from=position;
            position+=forward*step;
            travelled+=step;
            transform.position=position;
            float width=Width(travelled);
            try{Sweep(before,travelled,width);}
            catch(Exception e){Debug.LogWarning("[SHRINE] Hand sign sweep: "+e.Message);}
            RevealScars();
            if(visual)visual.Tick(position,width,Mathf.Clamp01((Range-travelled)/18f),thickness);
            if(travelled>=Range)Destroy(gameObject);
        }

        /// <summary>Every creature whose ragdoll the slash plane crossed between d0 and d1 metres.</summary>
        private void Sweep(float d0,float d1,float width)
        {
            List<Creature> all=Creature.allActive;
            if(all==null)return;
            float half=width*.5f;
            for(int i=all.Count-1;i>=0;i--)
            {
                Creature c=all[i];
                if(!c || c.isPlayer || !c.gameObject.activeInHierarchy || c.ragdoll==null)continue;
                int id=c.GetInstanceID();
                if(struck.Contains(id))continue;
                // Cheap reject on the creature's root before touching its colliders.
                Vector3 rel=c.transform.position-origin;
                float along=Vector3.Dot(rel,forward);
                if(along<d0-3f || along>d1+3f)continue;
                if(Mathf.Abs(Vector3.Dot(rel,cutAxis))>half+3f)continue;
                RagdollPart bestPart=null;Collider bestCollider=null;
                float bestGap=float.MaxValue;Vector3 bestPoint=Vector3.zero;
                foreach(RagdollPart part in c.ragdoll.parts)
                {
                    if(!part || part.isSliced || !part.colliderGroup || part.colliderGroup.colliders==null)continue;
                    foreach(Collider col in part.colliderGroup.colliders)
                    {
                        if(!col || !col.enabled || col.isTrigger)continue;
                        Bounds b=col.bounds;
                        Vector3 r=b.center-origin,e=b.extents;
                        float dn=Vector3.Dot(r,normal);
                        float gap=Mathf.Abs(dn)-Reach(normal,e);
                        if(gap>PlaneHalfThickness)continue;
                        float a=Vector3.Dot(r,forward),ra=Reach(forward,e);
                        if(a+ra<d0-.25f || a-ra>d1+.25f)continue;
                        if(Mathf.Abs(Vector3.Dot(r,cutAxis))-Reach(cutAxis,e)>half)continue;
                        if(gap<bestGap){bestGap=gap;bestPart=part;bestCollider=col;bestPoint=b.center-normal*dn;}
                    }
                }
                if(!bestCollider)continue;
                struck.Add(id);
                Strike(c,bestPart,bestCollider,bestPoint);
            }
        }
        private bool sounded;
        /// <summary>R46: the slice sound plays once, where the slash first strikes something (never on a miss).</summary>
        private void Sounded(Vector3 at){if(sounded)return;sounded=true;ShrineVfx.StrikeSound(at);}
        private static float Reach(Vector3 axis,Vector3 extents)
        {return Mathf.Abs(axis.x)*extents.x+Mathf.Abs(axis.y)*extents.y+Mathf.Abs(axis.z)*extents.z;}

        private void Strike(Creature creature,RagdollPart part,Collider collider,Vector3 onPlane)
        {
            Vector3 point=onPlane;
            try
            {
                MeshCollider mesh=collider as MeshCollider;
                if(!mesh || mesh.convex)point=collider.ClosestPoint(onPlane);
            }
            catch(Exception){point=onPlane;}
            CleaveHitInfo info=CleaveHitBus.Create(creature,part,collider,point,-forward,cutAxis,true);
            if(!info.Valid)return;
            info.visualLengthMultiplier=4.5f;
            info.visualThicknessMultiplier=1.75f;
            ShrineFurnaceMarks.MarkDismantle(creature);
            Sounded(point);
            ShrineTechniqueDamage.HitAlong(info,3f,damage,false,true,true,ShrineAttack.HandSignDismantle);
            CleaveV1Cosmetics.PlayCut(point);
            Debug.Log("[SHRINE] Hand sign Dismantle crossed "+creature.name+" at "+part.name+
                " ("+Vector3.Distance(origin,point).ToString("F1")+"m)");
        }

        private sealed class Chain
        {
            internal Collider collider;
            internal readonly List<Vector3> points=new List<Vector3>(),normals=new List<Vector3>();
            internal readonly List<float> at=new List<float>();
            internal Vector3 Last{get{return points[points.Count-1];}}
            internal Vector3 Normal{get{return normals[normals.Count-1];}}
        }
        private static readonly RaycastHit[] planHits=new RaycastHit[8];

        /// <summary>R67: rays run forward through the slash's plane, about one per metre across its widest point
        /// (each starting where the widening slash first reaches its line), every surface each one crosses (up to 8
        /// deep) is a point on the cut, and points on the same surface from neighbouring rays are joined.</summary>
        private void PlanScars()
        {
            float far=Width(Range);
            int rays=Mathf.Clamp(Mathf.RoundToInt(far)+1,9,151);
            float g=GrowthPerMetre*(startWidth/StartWidth);
            var open=new List<Chain>();var done=new List<Chain>();var sorted=new List<RaycastHit>(8);
            for(int k=0;k<rays;k++)
            {
                float s=(k/(float)(rays-1)-.5f)*far;
                float start=g>1e-4f?Mathf.Max(0f,(2f*Mathf.Abs(s)-startWidth)/g):(Mathf.Abs(s)*2f<=startWidth?0f:Range);
                var next=new List<Chain>();
                if(start<Range-.5f)
                {
                    Vector3 from=origin+cutAxis*s+forward*start;
                    int n=Physics.RaycastNonAlloc(from,forward,planHits,Range-start,~0,QueryTriggerInteraction.Ignore);
                    sorted.Clear();
                    for(int h=0;h<n;h++)
                    {
                        RaycastHit hit=planHits[h];
                        if(!hit.collider || hit.normal.sqrMagnitude<.01f || !ShrineTerrainScars.Scarrable(hit.collider))continue;
                        if(hit.collider.GetComponentInParent<Creature>())continue;
                        sorted.Add(hit);
                    }
                    sorted.Sort((x,y)=>x.distance.CompareTo(y.distance));
                    foreach(RaycastHit hit in sorted)
                    {
                        Chain join=null;
                        foreach(Chain ch in open)
                        {
                            if(ch.collider!=hit.collider || Vector3.Dot(ch.Normal,hit.normal)<.85f)continue;
                            if((ch.Last-hit.point).magnitude>Mathf.Max(3f,far/(rays-1)*3f))continue;
                            join=ch;break;
                        }
                        if(join!=null)open.Remove(join);else join=new Chain{collider=hit.collider};
                        join.points.Add(hit.point);join.normals.Add(hit.normal);join.at.Add(start+hit.distance);
                        next.Add(join);
                    }
                }
                done.AddRange(open);open=next;
            }
            done.AddRange(open);
            float spacing=far/(rays-1);
            foreach(Chain ch in done)
            {
                if(ch.points.Count==1)
                {scarPlan.Add(new ScarBit{at=ch.at[0],a=ch.points[0],n=ch.normals[0],single=true,span=spacing*1.05f});continue;}
                for(int i=1;i<ch.points.Count;i++)
                    scarPlan.Add(new ScarBit{at=Mathf.Min(ch.at[i-1],ch.at[i]),a=ch.points[i-1],b=ch.points[i],
                        n=(ch.normals[i-1]+ch.normals[i]).normalized});
            }
            scarPlan.Sort((x,y)=>x.at.CompareTo(y.at));
            if(scarPlan.Count>0)Debug.Log("[SHRINE] Hand sign Dismantle will cut "+scarPlan.Count+" surface pieces in "+done.Count+" lines");
        }

        /// <summary>Draws the planned cuts the slash has reached by now.</summary>
        private void RevealScars()
        {
            while(scarNext<scarPlan.Count && scarPlan[scarNext].at<=travelled)
            {
                ScarBit b=scarPlan[scarNext++];
                if(b.single)ShrineTerrainScars.Line(b.a,b.n,cutAxis,b.span,.07f);
                else ShrineTerrainScars.Ribbon(b.a,b.b,b.n,.05f,false,false);
                Sounded(b.a);
                if(scarNext%6==0)ShrineVfx.SurfaceCut(b.a,b.n,cutAxis,1.5f);
            }
        }

        /// <summary>Scars every world face the slash front enters (13 probes across its width).</summary>
        private void ScarWorld(Vector3 from,float step,float width)
        {
            if(scars>=MaxScars)return;
            // About one probe every 2m across the slash (7 to 41 probes).
            int rays=Mathf.Clamp(Mathf.RoundToInt(width/2f)+1,7,41);
            float spacing=width/(rays-1);
            // R52: neighbouring probes on the same surface are joined into one even band (no dashed lens chain).
            bool havePrev=false;RaycastHit prev=default(RaycastHit);
            for(int k=0;k<rays && scars<MaxScars;k++)
            {
                Vector3 start=from+cutAxis*((k/(float)(rays-1)-.5f)*width);
                RaycastHit h;
                if(!Physics.Raycast(start,forward,out h,step+.05f,~0,QueryTriggerInteraction.Ignore)){havePrev=false;continue;}
                if(!ShrineTerrainScars.Scarrable(h.collider)){havePrev=false;continue;}
                bool joined=havePrev && prev.collider==h.collider && Vector3.Dot(prev.normal,h.normal)>.85f &&
                    (prev.point-h.point).magnitude<spacing*2.5f;
                if(joined)ShrineTerrainScars.Ribbon(prev.point,h.point,(prev.normal+h.normal).normalized,.05f,false,false);
                else ShrineTerrainScars.Line(h.point,h.normal,cutAxis,spacing*1.05f,.07f);
                prev=h;havePrev=true;
                Sounded(h.point);
                if(k%3==0)ShrineVfx.SurfaceCut(h.point,h.normal,cutAxis,spacing);
                scars++;
            }
        }
    }

    /// <summary>The hand-sign slash's art: one long razor (white edge, ink core) turned to the viewer
    /// round its own level cut line, growing with the slash and fading at the end of its flight.</summary>
    internal sealed class ShrineHandSignVisual : MonoBehaviour
    {
        private static Mesh outer,inner;
        private static Material white,black,glow;
        private MeshRenderer outerRenderer,innerRenderer,glowRenderer;
        private MaterialPropertyBlock whiteBlock,blackBlock,glowBlock;
        private Vector3 along,forward;
        private bool ready;
        private static readonly int ColorId=Shader.PropertyToID("_Color");

        internal void Configure(Vector3 axis,Vector3 travel)
        {
            along=axis.normalized;forward=travel.normalized;
            if(!Prepare())return;
            outerRenderer=Layer("Hand Sign White Edge",outer,white,0f);
            innerRenderer=Layer("Hand Sign Ink Core",inner,black,.002f);
            whiteBlock=new MaterialPropertyBlock();blackBlock=new MaterialPropertyBlock();
            // R60 High VFX: anti-aliased edges and a faint cool glow (same shape and colours). Simple: the original look.
            Texture blade=ShrineVfx.IsHigh?ShrineVfxTextures.Blade(true):null;
            white.mainTexture=blade;black.mainTexture=blade;
            if(ShrineVfx.IsHigh && ShrineDismantleVisibility.SlashGlow)   // R61: Visuals > Slash Glow
            {
                if(!glow){glow=new Material(white.shader){name="SHRINE Hand Sign Glow",renderQueue=3999};glow.color=Color.white;}
                glow.mainTexture=ShrineVfxTextures.GlowAcrossV();
                glowRenderer=Layer("Hand Sign Glow",outer,glow,-.002f);
                glowBlock=new MaterialPropertyBlock();
            }
            ready=true;
        }
        private static bool Prepare()
        {
            if(outer && inner && white && black)return true;
            Shader shader=Shader.Find("Sprites/Default");
            if(!shader)shader=Shader.Find("Unlit/Transparent");
            if(!shader)return false;
            if(!outer)outer=CleaveShrineSlashShape.Create(true);
            if(!inner)inner=CleaveShrineSlashShape.Create(false);
            if(!white){white=new Material(shader){name="SHRINE Hand Sign Edge",renderQueue=4000};white.color=Color.white;}
            if(!black){black=new Material(shader){name="SHRINE Hand Sign Core",renderQueue=4001};black.color=Color.white;}
            return true;
        }
        private MeshRenderer Layer(string name,Mesh mesh,Material material,float depth)
        {
            GameObject g=new GameObject(name);
            g.transform.SetParent(transform,false);
            g.transform.localPosition=new Vector3(0f,0f,depth);
            g.transform.localRotation=Quaternion.identity;
            g.AddComponent<MeshFilter>().sharedMesh=mesh;
            MeshRenderer r=g.AddComponent<MeshRenderer>();
            r.sharedMaterial=material;
            r.receiveShadows=false;
            r.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
            return r;
        }

        internal void Tick(Vector3 position,float width,float fade,float thicknessScale)
        {
            if(!ready || !outerRenderer || !innerRenderer)return;
            // Visuals > Show Dismantle Slashes off: the slash flies unseen (its cuts still show on what it hits).
            bool show=ShrineDismantleVisibility.VisibleInFlight;
            outerRenderer.enabled=show;innerRenderer.enabled=show;
            if(glowRenderer)glowRenderer.enabled=show;
            if(!show)return;
            // Face the viewer by turning round the cut line only: the line itself stays level.
            Camera cam=Camera.main;
            Vector3 toCam=cam?Vector3.ProjectOnPlane(cam.transform.position-position,along):Vector3.zero;
            Vector3 n=toCam.sqrMagnitude>.01f?toCam.normalized:-forward;
            Vector3 vertical=Vector3.Cross(n,along);
            if(vertical.sqrMagnitude>.01f)transform.rotation=Quaternion.LookRotation(n,vertical.normalized);
            float thick=Mathf.Lerp(.11f,.2f,Mathf.InverseLerp(ShrineHandSignSlash.StartWidth,ShrineHandSignSlash.StartWidth+40f,width))*
                ShrineVfx.Scale(1.25f,1.5f)*thicknessScale;
            outerRenderer.transform.localScale=new Vector3(width,thick,1f);
            innerRenderer.transform.localScale=new Vector3(width*.992f,thick*.62f,1f);
            fade=Mathf.Clamp01(fade);
            whiteBlock.SetColor(ColorId,ShrineDismantleVisibility.Rim(new Color(.88f,.92f,1f,.8f*fade)));
            blackBlock.SetColor(ColorId,ShrineDismantleVisibility.Core(new Color(.008f,.009f,.014f,.97f*fade)));
            outerRenderer.SetPropertyBlock(whiteBlock);
            innerRenderer.SetPropertyBlock(blackBlock);
            if(glowRenderer && glowBlock!=null)
            {
                glowRenderer.transform.localScale=new Vector3(width*1.02f,thick*3.2f,1f);
                glowBlock.SetColor(ColorId,ShrineDismantleVisibility.Rim(new Color(1.25f,1.35f,1.65f,.14f*fade)));
                glowRenderer.SetPropertyBlock(glowBlock);
            }
            ShrineVfx.SignTrail(position,along,width,forward);
        }
    }
}
