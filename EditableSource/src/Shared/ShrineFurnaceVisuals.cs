using System;
using UnityEngine;
using UnityEngine.Rendering;

namespace ShrineNomad
{
    // One persistent mesh/material per spell or projectile. Geometry owns the
    // animated colour channels, so no unshipped custom shader is looked up.
    internal sealed class ShrineFurnaceVisuals : MonoBehaviour
    {
        private const int Capacity=192, SparkCount=12;
        private struct Sample { internal Vector3 p; internal float time; }
        private struct Spark { internal Vector3 p,v; internal float born,life; internal bool live; }
        private readonly Sample[] history=new Sample[Capacity];
        private readonly Spark[] sparks=new Spark[SparkCount];
        private readonly Vector3[] path=new Vector3[Capacity*2];
        private readonly float[] alpha=new float[Capacity*2];
        private readonly float[] coordinates=new float[Capacity*2];
        private readonly ShrineFurnaceGeometry geometry=new ShrineFurnaceGeometry();
        private Mesh mesh;
        private MeshRenderer display;
        private Material material;
        private Camera viewer;
        private Vector3 normal=Vector3.up,handAcross=Vector3.right;
        private int first,count,frame=-1,sparkFrame=-1;
        private float lastSample=-100f,lastSpark=-100f,emitDebt;
        private bool initialized,available;
        private int uploadedTopology,uploadedVertexCount=-1;
        private float readyBlend;
        private float bowStarted;
        private int lastBowFrame=-10;
        // R2 living-flame state (all visual-only).
        private Vector3 fingerDirection=Vector3.forward;
        private bool trailFading;
        private float trailFadeStart;
        private int ritualFrame=-10;
        private float ritualBlend;
        private int lastPillarFrame=-10;
        private bool wasCharged,wasPrimed;
        private float chargedAt=-10f,primedAt=-10f;
        private const float TrailFadeSeconds=.75f;
        internal Vector3 ArrowUp { get { return arrowUp; } }
        internal void SetArrowUp(Vector3 up) { if(up.sqrMagnitude>.1f)arrowUp=up.normalized; }
        private Vector3 arrowUp=Vector3.up;
        private Vector3 indexTip,middleTip;
        private bool fingerAnchors;
        internal void SetFingerAnchors(Vector3 index,Vector3 middle,bool valid)
        {indexTip=index;middleTip=middle;fingerAnchors=valid;}
        internal void Initialize()
        {
            if(initialized)return;
            initialized=true;
            // Only fallbacks known to consume mesh vertex colours. URP/Unlit
            // and Unlit/Transparent are NOT equivalent and would lose the veins.
            Shader shader=Shader.Find("Sprites/Default");
            if(!shader || !shader.isSupported)shader=Shader.Find("Legacy Shaders/Particles/Alpha Blended");
            if(!shader || !shader.isSupported)
            {Debug.LogWarning("[SHRINE Furnace] No supported vertex-colour shader; VFX disabled, gameplay preserved.");return;}
            material=new Material(shader){name="SHRINE Furnace ribbon surface",renderQueue=3100};
            material.color=Color.white;
            material.mainTexture=Texture2D.whiteTexture;
            mesh=new Mesh{name="SHRINE Furnace animated ribbons"};mesh.MarkDynamic();
            gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
            display=gameObject.AddComponent<MeshRenderer>();
            display.sharedMaterial=material;
            display.shadowCastingMode=ShadowCastingMode.Off;display.receiveShadows=false;
            display.lightProbeUsage=LightProbeUsage.Off;
            display.reflectionProbeUsage=ReflectionProbeUsage.Off;
            viewer=Camera.main;available=true;
            Debug.Log("[SHRINE Furnace] Ribbon renderer: "+shader.name+" (device validation still required)");
        }
        internal void SetHandFrame(Vector3 palmNormal,Vector3 across)
        {
            normal=palmNormal.sqrMagnitude>.1f?palmNormal.normalized:Vector3.up;
            across=Vector3.ProjectOnPlane(across,normal);
            if(across.sqrMagnitude>.01f)handAcross=across.normalized;
        }
        internal void Clear()
        {
            if(!initialized)Initialize();
            geometry.Clear(transform.position);frame=Time.frameCount;
            geometry.anime=true;
            if(!viewer)viewer=Camera.main;
            geometry.hasEye=viewer;
            if(viewer)geometry.eye=viewer.transform.position;
            geometry.highlight=Mathf.Clamp(ShrineFurnaceVisualSettings.Highlight,.0f,100f)*.01f;
            geometry.emission=Mathf.Clamp(ShrineFurnaceVisualSettings.Emission,60,130)*.01f;
        }
        private void Begin()
        {if(frame!=Time.frameCount)Clear();}
        private int Samples(Vector3 at)
        {
            if(!viewer)viewer=Camera.main;
            if(!viewer)return 25;
            float distance=(viewer.transform.position-at).sqrMagnitude;
            return distance>1600f?13:distance>225f?19:25;
        }
        private int TongueLod(Vector3 at)
        {int n=Samples(at);return n>=25?14:n>=19?11:8;}
        private float Gain{get{return Mathf.Clamp(geometry.emission,.25f,1.3f);}}
        private static float Flare(float now,float since)
        {return since<-5f?0f:(float)Math.Exp(-(now-since)*3.6f);}

        // Stage 1 (palm ignition): licks of fire sprout across the palm and
        // fingers, travel up and curl away, with embers shaken loose.
        internal void HandFlame(Vector3 at,float now,float strength)
        {
            Begin();strength=Mathf.Clamp01(strength);
            if(lastBowFrame<Time.frameCount-1)readyBlend=0f;
            // Once the ritual has begun the palm flame hands its fire to the
            // pillar instead of competing with it.
            float rb=ritualFrame>=Time.frameCount-2?ritualBlend:0f;
            strength*=1f-.55f*rb;
            strength*=1f-.65f*readyBlend;
            Vector3 fingers=fingerAnchors?((indexTip+middleTip)*.5f-at):fingerDirection;
            if(fingers.sqrMagnitude>.0004f)fingerDirection=fingers.normalized;
            ShrineFurnaceFlow.Ignition(geometry,at,normal,handAcross,fingerDirection,now,
                strength,Gain,TongueLod(at));
            // Reference: the whole fist is wrapped in fire that pours off it, not just the palm.
            if(strength>.05f)
            {
                Vector3 back=-normal;
                for(int k=0;k<9;k++)
                {
                    float ang=k*6.2832f/9f;
                    Vector3 around=handAcross*Mathf.Cos(ang)+back*Mathf.Sin(ang);
                    Vector3 root=at+around*.045f+fingerDirection*(.02f*Mathf.Sin(ang*2f));
                    Vector3 dir=(Vector3.up*1.1f+around*.6f-fingerDirection*.25f).normalized;
                    float r=ShrineFurnaceFlow.Hash(k*13+7);
                    ShrineFurnaceFlow.Tongue(geometry,root,dir,(.16f+.18f*r)*strength,.034f+.012f*r,
                        .65f+.3f*r,ShrineFurnaceFlow.Hash(k*5+3),k*2.6f,now,.035f,.06f,(r-.5f)*.12f,.5f,strength,Gain,TongueLod(at));
                }
            }
            Sparkle(at,now,.45f*strength);
        }
        // Stages 2-4 between the palms: braided column that thins as the hands
        // stretch, fattens into a spindle as they return, then closes into a
        // white-hot orb with streamers whipping round it.
        internal void Pillar(Vector3 bottom,Vector3 top,float now,float charge,float squeeze,
            bool charged=false,bool primed=false)
        {
            Begin();Vector3 delta=top-bottom;float span=delta.magnitude;
            if(lastPillarFrame<Time.frameCount-1){wasCharged=wasPrimed=false;chargedAt=primedAt=-10f;}
            lastPillarFrame=Time.frameCount;
            if(charged && !wasCharged)chargedAt=now;
            if(primed && !wasPrimed)primedAt=now;
            wasCharged=charged;wasPrimed=primed;
            float flare=Math.Max(Flare(now,chargedAt)*.6f,Flare(now,primedAt));
            float compact=1f-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.12f,.50f,span));
            Vector3 mid=(bottom+top)*.5f;
            ShrineFurnaceFlow.Pillar(geometry,bottom,top,now,Mathf.Clamp01(charge),compact,flare,Gain,
                Math.Max(8,Math.Min(24,Samples(mid)-4)));
            // The orb exists once the hands are close (or the Fuga is primed).
            float energy=primed?1f:compact*compact;
            if(energy>.04f)
                ShrineFurnaceFlow.Orb(geometry,mid,delta.sqrMagnitude>.0004f?delta:Vector3.up,now,
                    Mathf.Lerp(.035f,.075f,Mathf.Max(energy,Mathf.Clamp01(squeeze)*.6f)),
                    energy,flare,Gain,Math.Max(10,Math.Min(24,Samples(mid)-2)),
                    geometry.hasEye?geometry.eye:mid+Vector3.up);
            Sparkle(mid,now,.45f+.6f*compact);
        }
        // Stage 5 (draw): the orb slides to the front hand, a cord of fire runs
        // hand-to-hand flowing toward the front, and at Ready the arrowhead
        // forms around the orb with flame streaming back from it.
        internal void Bow(Vector3 front,Vector3 nock,float now,float draw,bool ready)
        {
            Begin();Vector3 delta=front-nock;
            if(lastBowFrame<Time.frameCount-1)bowStarted=now;
            lastBowFrame=Time.frameCount;
            float morph=Mathf.SmoothStep(0f,1f,Mathf.Clamp01((now-bowStarted)/.22f));
            int colourStart=geometry.colors.Count;
            if(delta.sqrMagnitude<.0004f)return;
            Vector3 axis=delta.normalized;
            UpdateUp(axis);
            float target=ready?1f:Mathf.Clamp01(draw)*.65f;
            readyBlend=Mathf.MoveTowards(readyBlend,target,Time.unscaledDeltaTime*5f);
            // The head is small and sits on the tips of the index and middle fingers, which hold it
            // (reference: the fingertips go black where the arrow is pinched).
            Vector3 tip=front+axis*.16f;
            if(fingerAnchors)tip=(indexTip+middleTip)*.5f+axis*.03f;
            int lod=Samples(front);
            // Orb: starts mid-way (where compression left it), slides into the front hand.
            Vector3 orbAt=Vector3.Lerp(Vector3.Lerp(front,nock,.5f),front,morph);
            // The charge orb is used up by the arrow: it is gone once the arrow has formed.
            float orbLeft=1f-morph;
            if(orbLeft>.02f)
                ShrineFurnaceFlow.Orb(geometry,orbAt,axis,now,Mathf.Lerp(.075f,.045f,readyBlend)*orbLeft,
                    orbLeft,0f,Gain,Math.Max(10,Math.Min(24,lod-2)),
                    geometry.hasEye?geometry.eye:front+Vector3.up);
            // (Cord of fire between nock and front hand removed on request.)
            colourStart=geometry.colors.Count;
            // Same arrow as the domain Furnace (same design and colours), at 0.8x its former size:
            // lance from the drawing hand to a small head pinched on the blackened fingertips.
            // Drawn with the layered fire palette (dark red rim, saturated orange body, yellow to
            // white core) like the rest of the Furnace. Turning it off here left the arrow on the flat
            // heat ramp, which read as one yellow mass. Shape and motion are untouched.
            ShrineFlameArrow.Build(geometry,front,nock,axis,now,readyBlend*1.5f,draw,fingerAnchors,indexTip,middleTip,.8f);
            for(int i=colourStart;i<geometry.colors.Count;i++)
            {Color c=geometry.colors[i];c.a*=morph;geometry.colors[i]=c;}
            Sparkle(front,now,.5f+.4f*readyBlend);
        }
        private void UpdateUp(Vector3 axis)
        {
            // Parallel transport: no camera-facing flip when aiming overhead.
            Vector3 projected=Vector3.ProjectOnPlane(arrowUp,axis);
            if(projected.sqrMagnitude<.01f)
            {Vector3 side;ShrineFurnaceGeometry.Basis(axis,out side,out projected);}
            arrowUp=projected.normalized;
        }
        internal void DrawArrow(Vector3 start,Vector3 direction,float now)
        {
            Clear();Vector3 axis=direction.normalized;UpdateUp(axis);
            // In flight: the same flame arrow (0.8x of the domain design), head at the collision tip.
            Vector3 tip=start+axis*.35f;
            // R34: a longer, slender lance with a needle point (was a short, bunched arrow).
            ShrineFlameArrow.Build(geometry,tip-axis*.06f,tip-axis*1.45f,axis,now,1.5f,.6f,false,tip,tip,.8f,true);
            Sparkle(start-axis*.3f,now,.4f);
        }
        internal void DrawOriginalHandTrail(Vector3 at,float now)
        {
            // Hands parted / ritual abandoned: start a fresh trail, never revive the faded one.
            if(trailFading){trailFading=false;first=count=0;ritualBlend=0f;}
            Trail(at,now,.85f,.17f,false);
        }
        // Ritual steps have begun: stop laying new trail and let the old one burn out,
        // thinning and cooling to nothing over a fraction of a second.
        internal void FadeHandTrail(float now)
        {
            Begin();
            ritualBlend=ritualFrame>=Time.frameCount-2?
                Mathf.MoveTowards(ritualBlend,1f,Time.unscaledDeltaTime*2.2f):0f;
            ritualFrame=Time.frameCount;
            if(!trailFading){trailFading=true;trailFadeStart=now;}
            float k=1f-Mathf.SmoothStep(0f,1f,(now-trailFadeStart)/TrailFadeSeconds);
            if(count<2 || k<=.01f){first=count=0;return;}
            RenderTrail(now,.85f,.17f,false,k);
        }
        internal void DrawTrail(Vector3 at,float now,bool orb=true){Trail(at,now,.22f,.025f,true);}
        private Sample Get(int index){return history[(first+index)%Capacity];}
        private void Add(Vector3 p,float time)
        {
            if(count==Capacity){first=(first+1)%Capacity;count--;}
            history[(first+count)%Capacity]=new Sample{p=p,time=time};count++;
        }
        private void Trail(Vector3 at,float now,float lifetime,float width,bool projectile)
        {
            Begin();
            while(count>0 && now-Get(0).time>=lifetime){first=(first+1)%Capacity;count--;}
            if(count==0){Add(at,now);lastSample=now;return;}
            Sample last=Get(count-1);float distance=Vector3.Distance(at,last.p);
            float dt=now-lastSample;
            // Treat discontinuous tracking as a reset, not a room-spanning ribbon.
            // Projectile motion has different valid speed and no tracking test.
            if(!projectile && (distance>1.5f || (dt>.001f && distance/dt>18f)))
            {first=count=0;Add(at,now);lastSample=now;return;}
            if(distance>(projectile?.08f:.035f))
            {
                // Bounded interpolation prevents low-FPS point explosions.
                int steps=Mathf.Clamp(Mathf.CeilToInt(distance/(projectile?.25f:.09f)),1,8);
                for(int s=1;s<=steps;s++)
                {float f=s/(float)steps;Add(Vector3.Lerp(last.p,at,f),Mathf.Lerp(last.time,now,f));}
                lastSample=now;
            }
            // Scaled flight can reach 180m/s; cap visual wake length as well
            // as age so it cannot become a room-spanning laser at 20 fingers.
            if(projectile)while(count>1 && (at-Get(0).p).sqrMagnitude>12.25f)
            {first=(first+1)%Capacity;count--;}
            if(count<2)return;
            RenderTrail(now,lifetime,width,projectile,1f);
        }
        // Draws the stored history. fade < 1 is the ritual burn-out: thinner, cooler, clearer.
        private void RenderTrail(float now,float lifetime,float width,bool projectile,float fade)
        {
            Vector3 at=Get(count-1).p;
            width*=.45f+.55f*fade;
            int n=0;
            for(int i=0;i<count-1;i++)
            {
                Sample p0=Get(Math.Max(0,i-1)),p1=Get(i),p2=Get(i+1),p3=Get(Math.Min(count-1,i+2));
                for(int j=0;j<2;j++)
                {
                    float u=j*.5f,u2=u*u,u3=u2*u;
                    // Catmull-Rom interpolation with bounded overshoot.
                    Vector3 p=.5f*((2f*p1.p)+(-p0.p+p2.p)*u+
                        (2f*p0.p-5f*p1.p+4f*p2.p-p3.p)*u2+
                        (-p0.p+3f*p1.p-3f*p2.p+p3.p)*u3);
                    Vector3 linear=Vector3.Lerp(p1.p,p2.p,u);
                    p=linear+Vector3.ClampMagnitude(p-linear,.035f);
                    path[n]=p;
                    coordinates[n]=Mathf.Lerp(p1.time,p2.time,u);
                    alpha[n]=fade*Mathf.Pow(Mathf.Clamp01(1f-(now-Mathf.Lerp(p1.time,p2.time,u))/lifetime),.75f);
                    n++;
                }
            }
            path[n]=at;alpha[n]=fade;coordinates[n]=now;n++;
            // Older knots don't move with array indices: time is sampled in
            // world space. Width/vein flow is animated without moving history.
            if(projectile)geometry.Ribbon(path,alpha,n,Vector3.up,width,now,4.2f,true,false,coordinates);
            else
            {
                // The hand trail is drawn fire: three jagged lashes whipping along where the hand
                // went, thick and hot at the hand, kinked and burning out toward the old end.
                for(int i=0;i<n/2;i++){Vector3 tmp=path[i];path[i]=path[n-1-i];path[n-1-i]=tmp;}
                for(int l=0;l<3;l++)
                    ShrineFurnaceFlow.Lash(geometry,path,n,width*(l==0?.55f:.32f)*fade,now,l*2.7f+1.3f,
                        (.05f+.05f*l)*(.6f+.4f*fade),fade*(l==0?1f:.85f),Gain);
                for(int i=0;i<n/2;i++){Vector3 tmp=path[i];path[i]=path[n-1-i];path[n-1-i]=tmp;}
            }
            if(!projectile)
            {
                for(int i=0;i<n;i++)
                {
                    float q=coordinates[i];
                    float env=Mathf.Sin(i/(float)(n-1)*3.14159f);
                    path[i]+=new Vector3(Mathf.Sin(q*4.1f-now*.5f)*.05f,
                        Mathf.Sin(q*5.3f-now*.8f)*.10f,Mathf.Cos(q*3.7f+now*.4f)*.07f)*env;
                }

                // Living licks rooted on stored trail samples: each is born, travels,
                // and dies on its own clock, so the trail keeps burning where you were.
                int lod=TongueLod(at);
                for(int i=1;i<count;i++)
                {
                    Sample e=Get(i);
                    if((int)(Get(i-1).time*3.4f)==(int)(e.time*3.4f))continue;
                    float life=Mathf.Clamp01(1f-(now-e.time)/lifetime)*fade;
                    if(life<=.02f)continue;
                    float seed=e.time*3.7f;
                    Vector3 d=new Vector3(Mathf.Sin(seed)*.35f,1f,Mathf.Cos(seed)*.30f);
                    ShrineFurnaceFlow.Tongue(geometry,e.p,d,.32f*(.5f+.5f*life),.046f*life,
                        1.1f,ShrineFurnaceFlow.Frac(e.time*7.31f),seed,now,.04f,.05f,
                        (ShrineFurnaceFlow.Hash((int)(e.time*100f))-.5f)*.12f,.5f,life,Gain,lod);
                }
            }
        }
        internal void Sparkle(Vector3 source,float now,float intensity)
        {
            Begin();if(sparkFrame==Time.frameCount)return;sparkFrame=Time.frameCount;
            float dt=Mathf.Clamp(now-lastSpark,0f,.05f);lastSpark=now;
            float density=Mathf.Clamp01(ShrineFurnaceVisualSettings.EmberDensity*.01f);
            if(viewer && (viewer.transform.position-source).sqrMagnitude>225f)density*=.25f;
            emitDebt=Mathf.Min(2f,emitDebt+intensity*density*dt*10f);
            for(int i=0;i<SparkCount;i++)
            {
                Spark s=sparks[i];
                if(s.live && now-s.born>=s.life)s.live=false;
                if(!s.live && emitDebt>=1f)
                {
                    emitDebt-=1f;float phase=now*4.7f+i*2.399f;
                    s=new Spark{p=source,v=new Vector3(Mathf.Sin(phase)*.22f,.26f+.12f*Mathf.Cos(phase),Mathf.Cos(phase)*.18f),born=now,life=.5f+.2f*Mathf.Sin(phase),live=true};
                }
                if(s.live)
                {
                    s.p+=s.v*dt;float fade=1f-(now-s.born)/s.life;
                    geometry.Bezier(s.p,s.p-s.v*.01f,s.p-s.v*.025f,s.p-s.v*.04f,
                        Vector3.right,.0025f*fade,now,i,4,fade,true,0f,true);
                }
                sparks[i]=s;
            }
        }
        private void LateUpdate()
        {
            if(!available || frame!=Time.frameCount){if(display)display.enabled=false;return;}
            if(viewer)
            {
                Vector3 eye=viewer.transform.position-geometry.origin;
                float near=Mathf.Clamp(ShrineFurnaceVisualSettings.NearEyeVisibility,20,100)*.01f;
                for(int i=0;i<geometry.vertices.Count;i++)
                {
                    float d=(geometry.vertices[i]-eye).magnitude;
                    if(d>=.24f)continue;
                    Color c=geometry.colors[i];c.a*=Mathf.Lerp(near,1f,Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.09f,.24f,d)));geometry.colors[i]=c;
                }
            }
            bool topologyChanged=uploadedTopology!=geometry.topologyHash ||
                uploadedVertexCount!=geometry.vertices.Count;
            if(topologyChanged)mesh.Clear(false);
            mesh.SetVertices(geometry.vertices);mesh.SetColors(geometry.colors);
            if(topologyChanged)mesh.SetTriangles(geometry.triangles,0,true);
            else mesh.RecalculateBounds();
            uploadedTopology=geometry.topologyHash;uploadedVertexCount=geometry.vertices.Count;
            display.enabled=geometry.vertices.Count>0;
        }
        private void OnDisable()
        {
            first=count=0;lastSample=lastSpark=-100f;emitDebt=0f;fingerAnchors=false;
            frame=sparkFrame=-1;lastBowFrame=-10;readyBlend=0f;arrowUp=Vector3.up;
            trailFading=false;ritualFrame=lastPillarFrame=-10;ritualBlend=0f;wasCharged=wasPrimed=false;chargedAt=primedAt=-10f;
            Array.Clear(sparks,0,sparks.Length);geometry.Clear(Vector3.zero);
            if(display)display.enabled=false;if(mesh)mesh.Clear();uploadedVertexCount=-1;
        }
        private void OnDestroy(){if(mesh)Destroy(mesh);if(material)Destroy(material);}
    }
}
