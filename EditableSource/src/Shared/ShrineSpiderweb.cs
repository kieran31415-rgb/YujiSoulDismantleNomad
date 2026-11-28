using System;
using System.Collections.Generic;
using ThunderRoad;
using ThunderRoad.Skill.SpellPower;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// Spiderweb: an environmental Cleave. Press Cleave's open palm flat on the floor you are
    /// standing on and hold the trigger. Threads run out from the palm across the ground, ring
    /// threads form between them as they pass (every line joined to the rest), and once the web
    /// is complete it turns black with a white outline. Time then slows for 5 seconds
    /// (Hyperfocus time: you keep your speed) and every enemy standing in the web is ragdolled
    /// and tripped.
    /// </summary>
    internal static class ShrineSpiderweb
    {
        internal const float HoldSeconds=.5f;   // R33: half the old 1s
        // R34: after the hold, the web is cut over this long (scissors cutting the marked dashes, or the regular
        // web inking outward); the debris, trip and slow motion start when the cut finishes. Same for both looks:
        // 0.5s hold + 0.32s cut, 50% longer than R33's 0.545s.
        internal const float CutSeconds=.32f;
        internal const float Cooldown=8f;
        internal const float SlowSeconds=5f;
        private static float holdSince=-1f,lastSeen=-1f,nextAllowed;
        private static ShrineSpiderwebField preview;
        private static readonly object SlowKey=new object();
        private static bool slowOn;
        private static float slowEnds;
        private static float lastPulse;
        private static readonly RaycastHit[] floorHits=new RaycastHit[16];

        internal static float Radius{get{return 6f+.5f*ShrineIncarnationProgress.Fingers;}} // 7m at 2F .. 16m at 20F

        /// <summary>Called every Cleave tick. Returns true while a hold is charging.</summary>
        internal static bool Tick(RagdollHand hand,Vector3 palm,bool triggerHeld,bool touchingNpc)
        {
            ServiceSlow();
            float now=Time.unscaledTime;
            Vector3 floorPoint=Vector3.zero;
            bool onFloor=ShrineRuntime.CleaveOn && triggerHeld && !touchingNpc &&
                now>=nextAllowed && PalmOnFloor(hand,palm,out floorPoint);
            if(!onFloor)
            {
                // Tolerate brief tracking dropouts so a shaky hold does not reset the charge.
                if(holdSince>=0f && now-lastSeen>.2f)Cancel();
                return holdSince>=0f;
            }
            lastSeen=now;
            if(holdSince<0f)
            {
                holdSince=now;
                if(!preview)preview=ShrineSpiderwebField.Create(floorPoint,Radius);
            }
            float p=Mathf.Clamp01((now-holdSince)/HoldSeconds);
            if(preview)preview.Charge(p);
            if(now-lastPulse>.12f){lastPulse=now;try{hand.playerHand.controlHand.HapticShort(.12f+.5f*p);}catch(Exception){}}
            if(p>=1f)
            {
                ShrineSpiderwebField field=preview;preview=null;holdSince=-1f;
                nextAllowed=now+Cooldown;
                try{hand.playerHand.controlHand.HapticShort(1f);}catch(Exception){}
                if(field)field.Fire();
                Debug.Log("[SHRINE] Spiderweb cast at "+floorPoint+" radius "+Radius.ToString("F1")+"m");
                ShrineAutoStand.Request(.9f);   // you crouched to press the floor: stand back up
            }
            return true;
        }
        internal static void Cancel()
        {
            holdSince=-1f;
            if(preview){preview.Dismiss();preview=null;}
        }

        /// <summary>
        /// The palm must be pressed flat on the floor you stand on: palm facing down, within
        /// ~6cm of a walkable surface, while grounded, and that surface level with your feet
        /// (a table, ledge or wall at another height does not count; neither does mid-air).
        /// </summary>
        private static bool PalmOnFloor(RagdollHand hand,Vector3 palm,out Vector3 point)
        {
            point=palm;
            // Palm roughly down (was nearly flat only), so a slightly tilted hand works.
            if(!hand || Vector3.Dot(hand.PalmDir,Vector3.down)<.25f)return false;
            Player p=Player.local;
            if(p==null || !p.locomotion || !p.locomotion.isGrounded)return false;
            float feetY=p.locomotion.groundHit.collider?p.locomotion.groundHit.point.y:p.transform.position.y;
            // Any part of the hand counts, not just the heel of the palm: the palm point, the knuckles/finger
            // tips, and the hand itself, each within ~10cm of the floor.
            const float above=.08f,reach=.10f;
            probes[0]=palm;int np=1;
            foreach(HandPoseData.FingerType ft in FingerProbes)
            {
                RagdollHand.Finger f=hand.GetFinger(ft);
                if(f!=null && f.tip && np<probes.Length)probes[np++]=f.tip.position;
            }
            if(hand.transform && np<probes.Length)probes[np++]=hand.transform.position;
            float best=float.MaxValue;bool found=false;
            for(int k=0;k<np;k++)
            {
                int n=Physics.SphereCastNonAlloc(probes[k]+Vector3.up*above,.03f,Vector3.down,floorHits,above+reach,~0,
                    QueryTriggerInteraction.Ignore);
                for(int i=0;i<n;i++)
                {
                    RaycastHit h=floorHits[i];
                    if(!h.collider || h.normal.y<.6f || h.distance>=best || h.distance<=0f)continue;
                    if(!ShrineCollisionResolver.IsWorld(h.collider) || h.collider.GetComponentInParent<Item>())continue;
                    best=h.distance;point=h.point;found=true;
                }
            }
            if(!found)return false;
            return Mathf.Abs(point.y-feetY)<=.45f;
        }
        private static readonly Vector3[] probes=new Vector3[8];
        private static readonly HandPoseData.FingerType[] FingerProbes={HandPoseData.FingerType.Index,HandPoseData.FingerType.Middle,
            HandPoseData.FingerType.Ring,HandPoseData.FingerType.Little};

        // ---- Hyperfocus-time slow motion: exactly 5 seconds --------------------------------
        internal static void BeginSlow()
        {
            // Burnout: vanilla Hyperfocus only, no mod slow motion.
            if(ShrineRestoration.Burnout)return;
            try
            {
                Creature c=Player.local?Player.local.creature:null;
                SpellPowerSlowTime power=c!=null&&c.mana!=null?c.mana.GetPowerSlowTime():null;
                if(power==null)return;
                // Registered as a Hyperfocus handler, so the Focus driver keeps the player at
                // full speed while the world slows.
                // The finger count's own Hyperfocus time scale; the Focus driver keeps the player at speed.
                power.AddHandler(SlowKey,ShrineIncarnationProgress.HyperfocusWorldTimeScale,false,true);
                slowOn=true;slowEnds=Time.unscaledTime+SlowSeconds;
                EmptyHands(c);
                EventManager.onCreatureHit-=OnHit;EventManager.onCreatureHit+=OnHit;
            }
            catch(Exception e){Debug.LogWarning("[SHRINE] Spiderweb slow motion: "+e.GetBaseException().Message);}
        }
        internal static bool SlowActive{get{return slowOn;}}
        /// <summary>The slow motion ends on the first hit you land on an enemy.</summary>
        private static void OnHit(Creature creature,CollisionInstance hit,EventTime time)
        {
            if(!slowOn || time!=EventTime.OnEnd || !creature || creature.isPlayer)return;
            // Only a PUNCH ends it: a hit from the player's own hand or arm. Dismantle, Cleave, arrows,
            // fire and any other damage no longer count.
            if(!IsPunch(hit))return;
            EndSlow("punch landed");
        }
        private static bool IsPunch(CollisionInstance hit)
        {
            try
            {
                if(hit==null)return false;
                RagdollPart part=hit.sourceColliderGroup!=null && hit.sourceColliderGroup.collisionHandler!=null
                    ? hit.sourceColliderGroup.collisionHandler.ragdollPart : null;
                Creature me=Player.local?Player.local.creature:null;
                if(!part || !me || !part.ragdoll || part.ragdoll.creature!=me)return false;
                RagdollPart.Type t=part.type;
                return (t&(RagdollPart.Type.LeftHand|RagdollPart.Type.RightHand|RagdollPart.Type.LeftArm|RagdollPart.Type.RightArm))!=0;
            }
            catch(Exception){return false;}
        }
        // During the slow motion both hands are empty (so you punch, Cleave can't fire); the spells you had
        // are put back when it ends.
        private static readonly string[] heldSpells=new string[2];
        private static void EmptyHands(Creature c)
        {
            try
            {
                if(c==null||c.mana==null)return;
                SpellCaster[] casters={c.mana.casterLeft,c.mana.casterRight};
                for(int i=0;i<2;i++)
                {
                    heldSpells[i]=casters[i]!=null && casters[i].spellInstance!=null?casters[i].spellInstance.id:null;
                    if(heldSpells[i]!=null)casters[i].UnloadSpell();
                }
            }
            catch(Exception e){Debug.LogWarning("[SHRINE] Spiderweb empty hands: "+e.GetBaseException().Message);}
        }
        private static void RestoreHands()
        {
            try
            {
                Creature c=Player.local?Player.local.creature:null;
                if(c==null||c.mana==null)return;
                SpellCaster[] casters={c.mana.casterLeft,c.mana.casterRight};
                for(int i=0;i<2;i++)
                {
                    string id=heldSpells[i];heldSpells[i]=null;
                    if(id==null||casters[i]==null||casters[i].spellInstance!=null)continue;
                    SpellCastData data=Catalog.GetData<SpellCastData>(id,false);
                    if(data!=null)casters[i].LoadSpell(data);
                }
            }
            catch(Exception e){Debug.LogWarning("[SHRINE] Spiderweb restore hands: "+e.GetBaseException().Message);}
        }
        internal static void Service(){ServiceSlow();}
        private static void ServiceSlow()
        {
            if(!slowOn || Time.unscaledTime<slowEnds)return;
            EndSlow("5s");
        }
        internal static void EndSlow(string reason)
        {
            if(!slowOn)return;
            slowOn=false;
            EventManager.onCreatureHit-=OnHit;
            ShrineTripAccelerator.EndAll();
            try
            {
                Creature c=Player.local?Player.local.creature:null;
                SpellPowerSlowTime power=c!=null&&c.mana!=null?c.mana.GetPowerSlowTime():null;
                if(power!=null)power.RemoveHandler(SlowKey);
            }
            catch(Exception e){Debug.LogWarning("[SHRINE] Spiderweb slow motion end: "+e.GetBaseException().Message);}
            Debug.Log("[SHRINE] Spiderweb slow motion ended ("+reason+")");
            RestoreHands();
            // Pressing the palm to the floor crouched you: stand back up instead of staying stuck low.
            ShrineAutoStand.Request(.6f);
        }

        // ---- everything standing in the web is ragdolled and tripped ----------------------
        internal static int Topple(Vector3 centre,float radius)
        {
            int n=0;
            Creature player=Player.local?Player.local.creature:null;
            foreach(Creature c in new List<Creature>(Creature.allActive))
            {
                if(!c||c==player||c.isPlayer||c.isKilled||!c.gameObject.activeInHierarchy||c.ragdoll==null)continue;
                Vector3 d=c.transform.position-centre;
                if(Mathf.Abs(d.y)>2.5f)continue;   // on another floor: not in the web
                d.y=0f;
                if(d.magnitude>radius)continue;
                try
                {
                    c.ragdoll.SetState(Ragdoll.State.Destabilized);
                    // Sweep the legs out one way and tip the upper body the other way: a trip.
                    Vector3 sweep=Vector3.Cross(Vector3.up,d.sqrMagnitude>.01f?d.normalized:c.transform.forward);
                    if(UnityEngine.Random.value<.5f)sweep=-sweep;
                    Vector3 back=-c.transform.forward;
                    foreach(RagdollPart part in c.ragdoll.parts)
                    {
                        if(!part||part.physicBody==null||part.physicBody.rigidBody==null||part.physicBody.isKinematic)continue;
                        Vector3 push;
                        switch(part.type)
                        {
                            case RagdollPart.Type.LeftLeg:case RagdollPart.Type.RightLeg:
                            case RagdollPart.Type.LeftFoot:case RagdollPart.Type.RightFoot:
                                push=sweep*3.6f+Vector3.up*.6f;break;
                            case RagdollPart.Type.Head:case RagdollPart.Type.Neck:case RagdollPart.Type.Torso:
                                push=back*1.6f-sweep*.8f+Vector3.down*1.2f;break;
                            default:
                                push=back*.8f+Vector3.down*.6f;break;
                        }
                        part.physicBody.rigidBody.AddForce(push,ForceMode.VelocityChange);
                    }
                    ShrineTripAccelerator.Attach(c);
                    n++;
                }
                catch(Exception e){Debug.LogWarning("[SHRINE] Spiderweb trip: "+e.GetBaseException().Message);}
            }
            return n;
        }
    }

    /// <summary>
    /// The web itself: one flat mesh on the ground, rebuilt only while it is still drawing out.
    /// Radial threads run outward at a steady speed; each ring thread starts on one radial as
    /// soon as both of its radials have passed it and runs across to the next radial, so every
    /// line is joined to the rest and the lines extend instead of the web scaling up.
    /// </summary>
    internal sealed class ShrineSpiderwebField:MonoBehaviour
    {
        private sealed class Thread
        {
            internal Vector3 from,to;           // flat (xz) endpoints, y = web plane
            internal Vector3 sag;               // chord: midpoint pulled toward the centre
            internal bool chord;
            internal float start,duration;      // charge window (0..1) in which it draws out
            internal List<Vector3> pts;         // ground-sampled, built when it starts
            internal float[] cum;internal float total;
        }
        private enum Phase{Charge,Flash,Cut,Black,Fade}
        private readonly List<Thread> threads=new List<Thread>();
        private readonly List<Vector3> v=new List<Vector3>(16384);
        private readonly List<Color> col=new List<Color>(16384);
        private readonly List<int> tri=new List<int>(32768);
        private readonly List<Vector3> scratchPts=new List<Vector3>(64);
        private static readonly RaycastHit[] groundHits=new RaycastHit[12];
        private Mesh mesh;private Material mat;
        private Phase phase=Phase.Charge;
        private float phaseAt,lastCharge=-1f,charge;
        private Vector3 centre;private float radius;
        private bool dirty=true;

        // Line widths (metres). Thin, even, clean.
        private const float ChargeWidth=.018f, FlashWidth=.034f, CoreWidth=.017f, OutlineWidth=.040f;
        private const float Lift=.016f, Sample=.45f;

        internal static ShrineSpiderwebField Create(Vector3 at,float radius)
        {
            GameObject go=new GameObject("SHRINE Spiderweb");
            ShrineSpiderwebField f=go.AddComponent<ShrineSpiderwebField>();
            f.centre=at;f.radius=radius;f.Build();
            return f;
        }

        private void Build()
        {
            mesh=new Mesh{name="SHRINE spiderweb"};mesh.MarkDynamic();
            gameObject.AddComponent<MeshFilter>().sharedMesh=mesh;
            MeshRenderer mr=gameObject.AddComponent<MeshRenderer>();
            mat=ShrineDomainShared.MakeMaterial("SHRINE spiderweb",3050);
            if(mat)mr.sharedMaterial=mat;else mr.enabled=false;
            mr.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;mr.receiveShadows=false;

            int fingers=ShrineIncarnationProgress.Fingers;
            int spokes=12+fingers/4;                                  // 12 .. 17
            int rings=Mathf.Clamp(Mathf.RoundToInt(radius/1.35f),5,12);
            float offset=UnityEngine.Random.value*Mathf.PI*2f;
            float[] angle=new float[spokes];
            for(int i=0;i<spokes;i++)
                angle[i]=offset+(i+(UnityEngine.Random.value-.5f)*.35f)*Mathf.PI*2f/spokes;
            float[] spokeLen=new float[spokes];
            const float spokeEnd=.72f;   // radials reach full length at 72% charge
            for(int i=0;i<spokes;i++)
            {
                spokeLen[i]=radius*UnityEngine.Random.Range(.93f,1f);
                Vector3 dir=new Vector3(Mathf.Cos(angle[i]),0f,Mathf.Sin(angle[i]));
                threads.Add(new Thread{from=centre,to=centre+dir*spokeLen[i],start=UnityEngine.Random.Range(0f,.04f),
                    duration=spokeEnd});
            }
            for(int j=1;j<=rings;j++)
            {
                float rj=radius*Mathf.Pow(j/(float)(rings+.35f),1.12f);
                for(int i=0;i<spokes;i++)
                {
                    int k=(i+1)%spokes;
                    float ra=Mathf.Min(rj*UnityEngine.Random.Range(.97f,1.03f),spokeLen[i]*.98f);
                    float rb=Mathf.Min(rj*UnityEngine.Random.Range(.97f,1.03f),spokeLen[k]*.98f);
                    Vector3 a=centre+new Vector3(Mathf.Cos(angle[i]),0f,Mathf.Sin(angle[i]))*ra;
                    Vector3 b=centre+new Vector3(Mathf.Cos(angle[k]),0f,Mathf.Sin(angle[k]))*rb;
                    bool reverse=(j&1)==0;   // alternate the drawing direction ring by ring
                    Vector3 mid=(a+b)*.5f;
                    Vector3 sag=(centre-mid);sag.y=0f;sag=sag.normalized*(Vector3.Distance(a,b)*.07f);
                    float reach=Mathf.Max(ra,rb)/radius*spokeEnd;   // both radials are past it
                    threads.Add(new Thread{chord=true,from=reverse?b:a,to=reverse?a:b,sag=sag,
                        start=Mathf.Min(reach+.02f,.8f),duration=.17f});
                }
            }
        }

        /// <summary>Floor height under (x,z) near the web plane; NaN when there is no floor there.</summary>
        private float GroundY(Vector3 p,float near)
        {
            int n=Physics.RaycastNonAlloc(new Vector3(p.x,near+.55f,p.z),Vector3.down,groundHits,1.4f,~0,QueryTriggerInteraction.Ignore);
            float best=float.MaxValue,y=float.NaN;
            for(int i=0;i<n;i++)
            {
                RaycastHit h=groundHits[i];
                if(!h.collider||h.distance>=best||h.normal.y<.5f)continue;
                if(h.collider.GetComponentInParent<Creature>()||h.collider.GetComponentInParent<Item>())continue;
                if(ShrineCollisionResolver.IsPlayerOwned(h.collider))continue;
                best=h.distance;y=h.point.y;
            }
            return y;
        }

        /// <summary>Lays the thread on the ground; it ends where the floor drops away or steps up.</summary>
        private void Lay(Thread t)
        {
            scratchPts.Clear();
            float len=Vector3.Distance(t.from,t.to);
            int steps=Mathf.Max(2,Mathf.CeilToInt(len/Sample));
            float lastY=t.chord?float.NaN:centre.y;
            for(int s=0;s<=steps;s++)
            {
                float u=s/(float)steps;
                Vector3 p=Vector3.Lerp(t.from,t.to,u)+t.sag*(4f*u*(1f-u));
                float y=GroundY(p,float.IsNaN(lastY)?centre.y:lastY);
                if(float.IsNaN(y) || (!float.IsNaN(lastY) && Mathf.Abs(y-lastY)>.3f))break;
                p.y=y;lastY=y;scratchPts.Add(p);
            }
            t.pts=new List<Vector3>(scratchPts);
            t.cum=new float[t.pts.Count];t.total=0f;
            for(int i=1;i<t.pts.Count;i++){t.total+=Vector3.Distance(t.pts[i-1],t.pts[i]);t.cum[i]=t.total;}
        }

        internal void Charge(float p)
        {
            if(phase!=Phase.Charge)return;
            lastCharge=Time.unscaledTime;
            if(p>charge+.0001f){charge=p;dirty=true;}
        }
        internal void Dismiss(){Destroy(gameObject);}

        internal void Fire()
        {
            charge=1f;phase=Phase.Cut;phaseAt=Time.unscaledTime;dirty=true;
        }
        private float CutProgress{get{return phase==Phase.Cut?Mathf.Clamp01((Time.unscaledTime-phaseAt)/ShrineSpiderweb.CutSeconds):phase==Phase.Charge?0f:1f;}}

        private void Update()
        {
            ShrineSpiderweb.Service();
            float now=Time.unscaledTime;
            float since=now-phaseAt;
            // Cleave was deselected or the palm lifted mid-charge: drop the half-drawn web.
            if(phase==Phase.Charge && lastCharge>0f && now-lastCharge>.6f){Destroy(gameObject);return;}
            switch(phase)
            {
                case Phase.Flash:
                case Phase.Cut:
                    dirty=true;   // the cut runs out along the threads every frame
                    if(since>=ShrineSpiderweb.CutSeconds)
                    {
                        // Into the signature black, outlined in white. Time slows; they trip.
                        phase=Phase.Black;phaseAt=now;dirty=true;
                        BuildRocks();
                        ScarGround();
                        ShrineVfx.WebFire(centre,radius);
                        ShrineSpiderweb.BeginSlow();
                        int n=ShrineSpiderweb.Topple(centre,radius);
                        Debug.Log("[SHRINE] Spiderweb: "+n+" enemy(ies) ragdolled and tripped");
                    }
                    break;
                case Phase.Black:
                    UpdateRocks(now);
                    if(since>=ShrineSpiderweb.SlowSeconds || (since>.3f && !ShrineSpiderweb.SlowActive))
                    {ShrineSpiderweb.EndSlow("3s");phase=Phase.Fade;phaseAt=now;}
                    break;
                case Phase.Fade:
                    // The web is now damage in the ground: black cracks and the torn-up rocks stay,
                    // then sink and fade.
                    UpdateRocks(now);
                    float k=1f-Mathf.Clamp01((since-12f)/3f);
                    if(mat)ShrineDomainShared.SetTint(mat,new Color(1f,1f,1f,1f-Mathf.Clamp01(since/1.5f)));

                    if(since>15f){Destroy(gameObject);return;}
                    break;
            }
            // Ground-sample the threads a few per frame from the start of the charge, so firing
            // never has to lay hundreds of them (thousands of raycasts) in one frame.
            if(phase==Phase.Charge){int budget=12;foreach(Thread t in threads){if(t.pts!=null)continue;Lay(t);if(--budget<=0)break;}}
            if(dirty){dirty=false;Rebuild();}
        }

        private void Rebuild()
        {
            v.Clear();col.Clear();tri.Clear();
            bool black=phase==Phase.Black||phase==Phase.Fade;
            if(ShrineAppearanceSettings.ScissorWeb)RebuildScissors(black);
            else
            {
                // Visual Intensity: bolder threads at Impact / High VFX.
                float bold=ShrineVfx.Scale(1.25f,1.4f);
                int laid=0;
                if(phase==Phase.Cut)
                {
                    // The white web turns into the black, white-edged cut from the centre outward.
                    float c=CutProgress;
                    foreach(Thread t in threads)Strip(t,ChargeWidth*bold,Lift,new Color(1f,1f,1f,.96f),ref laid);
                    foreach(Thread t in threads)Strip(t,OutlineWidth*bold,Lift+.001f,Color.white,ref laid,c);
                    foreach(Thread t in threads)Strip(t,CoreWidth*bold,Lift+.003f,new Color(0f,0f,0f,1f),ref laid,c);
                }
                else
                {
                    float coreW=(phase==Phase.Charge?ChargeWidth:phase==Phase.Flash?FlashWidth:CoreWidth)*bold;
                    Color core=black?new Color(0f,0f,0f,1f):new Color(1f,1f,1f,.96f);
                    // White outline first, black core over it (same submesh: drawn in index order).
                    if(black)foreach(Thread t in threads)Strip(t,OutlineWidth*bold,Lift,Color.white,ref laid);
                    foreach(Thread t in threads)Strip(t,coreW,Lift+.002f,core,ref laid);
                }
            }
            mesh.Clear();
            if(v.Count==0)return;
            mesh.indexFormat=v.Count>65000?UnityEngine.Rendering.IndexFormat.UInt32:UnityEngine.Rendering.IndexFormat.UInt16;
            mesh.SetVertices(v);mesh.SetColors(col);mesh.SetTriangles(tri,0,true);
        }

        /// <summary>A flat ribbon along the revealed part of a thread, mitred at the bends and
        /// tapered at a still-moving tip.</summary>
        private void Strip(Thread t,float width,float lift,Color c,ref int laid,float cap=1f)
        {
            float f=Mathf.Min(Mathf.Clamp01((charge-t.start)/Mathf.Max(.001f,t.duration)),cap);
            if(f<=0f)return;
            if(t.pts==null)
            {
                if(laid>=10 && phase==Phase.Charge){dirty=true;return;}   // spread ground sampling over frames
                Lay(t);laid++;
            }
            if(t.pts.Count<2||t.total<=.01f)return;
            float reveal=t.total*f;
            bool moving=f<1f;
            scratchPts.Clear();
            scratchPts.Add(t.pts[0]);
            for(int i=1;i<t.pts.Count;i++)
            {
                if(t.cum[i]<reveal){scratchPts.Add(t.pts[i]);continue;}
                float seg=t.cum[i]-t.cum[i-1];
                float u=seg>1e-5f?(reveal-t.cum[i-1])/seg:1f;
                scratchPts.Add(Vector3.Lerp(t.pts[i-1],t.pts[i],u));
                break;
            }
            int n=scratchPts.Count;
            if(n<2)return;
            if(moving && phase==Phase.Charge)ShrineVfx.WebTip(scratchPts[n-1]);
            int baseIndex=v.Count;
            float along=0f;
            for(int i=0;i<n;i++)
            {
                Vector3 p=scratchPts[i];
                if(i>0)along+=Vector3.Distance(scratchPts[i-1],p);
                Vector3 dPrev=i>0?p-scratchPts[i-1]:scratchPts[1]-p;
                Vector3 dNext=i<n-1?scratchPts[i+1]-p:dPrev;
                dPrev.y=0f;dNext.y=0f;
                Vector3 nA=Vector3.Cross(Vector3.up,dPrev).normalized;
                Vector3 nB=Vector3.Cross(Vector3.up,dNext).normalized;
                Vector3 nrm=(nA+nB);
                if(nrm.sqrMagnitude<1e-6f)nrm=nA;
                nrm.Normalize();
                float miter=1f/Mathf.Max(.5f,Vector3.Dot(nrm,nA));
                float w=width*.5f*miter;
                // A drawing tip narrows to a point over its last 25cm.
                if(moving){float toTip=reveal-along;w*=Mathf.Lerp(.15f,1f,Mathf.Clamp01(toTip/.25f));}
                Vector3 up=Vector3.up*lift;
                v.Add(p+up+nrm*w);v.Add(p+up-nrm*w);
                col.Add(c);col.Add(c);
                if(i>0)
                {
                    int a=baseIndex+(i-1)*2;
                    tri.Add(a);tri.Add(a+2);tri.Add(a+1);
                    tri.Add(a+1);tri.Add(a+2);tri.Add(a+3);
                }
            }
        }

        // ---- Scissor Spiderweb (Shrine's Appearance > Scissor Spiderweb, or Yuji Visuals) -----------------
        // R34: 1) while you hold, the web is MARKED out from the centre as thin dashed cut-here lines;
        // 2) then thin scissors (the same line weight as the Cleave scissors on enemies) run along every marked
        //    line cutting it, leaving a solid ink cut behind them; 3) when the scissors finish, the floor is cut
        //    and the web activates (debris, trip, slow motion). The scissors then rest, open, at the radial ends.
        private const float ScissorStroke=.0055f;          // blade line width (the enemy scissors' width)
        private const float DashCore=.0045f,DashRim=.0086f; // the enemy cut-line widths
        private void RebuildScissors(bool black)
        {
            Color ink=ShrineDismantleVisibility.Core(new Color(0f,0f,0f,1f));
            Color rim=ShrineDismantleVisibility.Rim(new Color(.95f,.95f,.97f,.95f));
            float size=.13f*ShrineVfx.Scale(1.1f,1.2f);
            float now=Time.unscaledTime;
            bool cutting=phase==Phase.Cut||phase==Phase.Flash;
            float cut=CutProgress;
            const float Period=.26f,Dash=.15f;   // dash pattern along a thread
            int laid=0,index=0;
            Vector3 lift=Vector3.up*(Lift+.002f);
            foreach(Thread t in threads)
            {
                index++;
                float f=Mathf.Clamp01((charge-t.start)/Mathf.Max(.001f,t.duration));
                if(f<=0f)continue;
                if(t.pts==null)
                {
                    if(laid>=10 && phase==Phase.Charge){dirty=true;continue;}
                    Lay(t);laid++;
                }
                if(t.pts.Count<2||t.total<=.01f)continue;
                float marked=t.total*f;                         // how far the dashed marking has run
                float cutTo=black?t.total:cutting?t.total*cut:0f;  // how far the scissors have cut
                // The cut made so far: one thin solid ink line.
                if(cutTo>.01f)
                    for(int i=1;i<t.pts.Count;i++)
                    {
                        if(t.cum[i-1]>=cutTo)break;
                        Vector3 a=t.pts[i-1],b=t.cum[i]<=cutTo?t.pts[i]:PointAt(t,cutTo);
                        ShrineInk.FlatQuad(v,col,tri,a+lift,b+lift,DashRim,DashRim,rim,Vector3.up);
                        ShrineInk.FlatQuad(v,col,tri,a+lift*1.05f,b+lift*1.05f,DashCore,DashCore,ink,Vector3.up);
                    }
                // Still only marked: the dashed cut-here line ahead of the scissors.
                if(!black)
                    for(float d0=Mathf.Floor(cutTo/Period)*Period;d0<marked;d0+=Period)
                    {
                        float s0=Mathf.Max(d0,cutTo),d1=Mathf.Min(marked,d0+Dash);
                        if(d1-s0<.02f)continue;
                        Vector3 a=PointAt(t,s0)+lift,b=PointAt(t,d1)+lift;
                        ShrineInk.FlatQuad(v,col,tri,a,b,DashRim,DashRim,rim,Vector3.up);
                        ShrineInk.FlatQuad(v,col,tri,a+lift*.05f,b+lift*.05f,DashCore,DashCore,ink,Vector3.up);
                    }
                // The scissors: cutting along every line during the cut; afterwards resting at the radial ends.
                bool running=cutting && cut<1f;
                if(!running && !(black && !t.chord))continue;
                float at=running?cutTo:t.total;
                Vector3 head=PointAt(t,at);
                Vector3 dir=PointAt(t,Mathf.Min(t.total,at+.05f))-PointAt(t,Mathf.Max(0f,at-.05f));
                dir.y=0f;
                if(dir.sqrMagnitude<1e-6f)continue;
                dir.Normalize();
                float snip=running ? .5f+.5f*Mathf.Sin(now*36f+index*1.7f) : .9f;
                ShrineInk.Scissors(v,col,tri,head+lift*1.1f-dir*size*.35f,dir,Vector3.up,size,snip,true,Vector3.zero,
                    ink,rim,true,6,ScissorStroke);
                if(running){ShrineVfx.WebTip(head);if(snip<.08f)ShrineVfx.Snip(head,Vector3.up);}
            }
        }
        /// <summary>The ground-laid point `distance` metres along a thread.</summary>
        private static Vector3 PointAt(Thread t,float distance)
        {
            if(t.pts==null || t.pts.Count==0)return Vector3.zero;
            if(distance<=0f)return t.pts[0];
            for(int i=1;i<t.pts.Count;i++)
            {
                if(t.cum[i]<distance)continue;
                float seg=t.cum[i]-t.cum[i-1];
                float u=seg>1e-5f?(distance-t.cum[i-1])/seg:1f;
                return Vector3.Lerp(t.pts[i-1],t.pts[i],u);
            }
            return t.pts[t.pts.Count-1];
        }

        // ---- torn-up ground: jagged rocks forced up along the radial cuts ---------------------
        // ---- rubble: chunks of the floor blasted up out of the cuts, tumbling and landing ----------
        private sealed class Rock{internal Vector3 pos,vel,spinAxis;internal float spin,angle,size,groundY,delay;internal bool landed;
            internal Vector3[] local=new Vector3[8];internal Color col;}
        private readonly List<Rock> rocks=new List<Rock>();
        private Mesh rockMesh;private Material rockMat;private Texture2D rockPalette;
        private float rocksBorn;
        private static readonly int[][] RockFaces={new[]{1,3,7,5},new[]{0,4,6,2},new[]{2,6,7,3},new[]{0,1,5,4},new[]{4,5,7,6},new[]{0,2,3,1}};
        /// <summary>Same environmental after-effect as Dismantle: every thread is cut into the ground
        /// (radials as one straight cut each, ring threads segment by segment).</summary>
        private void ScarGround()
        {
            foreach(Thread t in threads)
            {
                if(t.pts==null||t.pts.Count<2)continue;
                if(!t.chord){ShrineTerrainScars.Segment(t.pts[0],t.pts[t.pts.Count-1],Vector3.up,.045f);continue;}
                for(int i=1;i<t.pts.Count;i++)ShrineTerrainScars.Segment(t.pts[i-1],t.pts[i],Vector3.up,.03f);
            }
        }
        private void BuildRocks()
        {
            rocksBorn=Time.unscaledTime;
            Color floor=new Color(.30f,.27f,.25f,1f);
            RaycastHit probe;
            if(Physics.Raycast(centre+Vector3.up*.5f,Vector3.down,out probe,2f,~0,QueryTriggerInteraction.Ignore) && ShrineTerrainScars.Scarrable(probe.collider))
            {int readbacks=0;Color c;if(ShrineDomainDebris.SampleFloor(probe,ref readbacks,out c))floor=c;}
            var rnd=new System.Random(Environment.TickCount);
            foreach(Thread t in threads)
            {
                if(t.chord||t.pts==null||t.pts.Count<3)continue;
                int per=3+rnd.Next(3)+(ShrineVfx.IsHigh?2:0);
                for(int r=0;r<per;r++)
                {
                    int idx=1+rnd.Next(t.pts.Count-1);
                    AddRock(rnd,t.pts[idx],floor,(float)(.07+.2*rnd.NextDouble()),idx/(float)t.pts.Count);
                }
            }
            int centreRocks=ShrineVfx.IsHigh?16:10;
            for(int r=0;r<centreRocks;r++)AddRock(rnd,centre+new Vector3((float)rnd.NextDouble()-.5f,0f,(float)rnd.NextDouble()-.5f)*1.2f,floor,(float)(.1+.18*rnd.NextDouble()),0f);
            // Solid, depth-writing material; each chunk's colour from its own palette texel.
            int side=Mathf.Max(1,Mathf.CeilToInt(Mathf.Sqrt(rocks.Count)));
            rockPalette=new Texture2D(side,side,TextureFormat.RGBA32,false){filterMode=FilterMode.Point,wrapMode=TextureWrapMode.Clamp};
            var px=new Color32[side*side];
            for(int i=0;i<rocks.Count;i++){Color c=rocks[i].col;px[i]=new Color32((byte)(c.r*255),(byte)(c.g*255),(byte)(c.b*255),255);}
            rockPalette.SetPixels32(px);rockPalette.Apply(false);
            rockSide=side;
            rockMat=ShrineDomainShared.MakeMaterial("SHRINE web rubble",2000,rockPalette,true);
            if(!rockMat)rockMat=ShrineDomainShared.MakeMaterial("SHRINE web rubble",3040,rockPalette);
            rockMesh=new Mesh{name="SHRINE web rubble"};rockMesh.MarkDynamic();
            GameObject g=new GameObject("SHRINE web rubble");g.transform.SetParent(transform,false);
            g.AddComponent<MeshFilter>().sharedMesh=rockMesh;
            MeshRenderer mr=g.AddComponent<MeshRenderer>();mr.sharedMaterial=rockMat;
            mr.shadowCastingMode=UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        private int rockSide=1;
        private void AddRock(System.Random rnd,Vector3 at,Color floor,float size,float delay)
        {
            Rock k=new Rock{pos=at-Vector3.up*size*.5f,size=size,groundY=at.y,delay=delay*.2f};
            Vector3 outward=at-centre;outward.y=0f;
            if(outward.sqrMagnitude<.01f)outward=new Vector3((float)rnd.NextDouble()-.5f,0f,(float)rnd.NextDouble()-.5f);
            // Blasted up out of the cut, mostly upward, kicked a little outward.
            k.vel=Vector3.up*(3.5f+(float)rnd.NextDouble()*4.5f)+outward.normalized*(.5f+(float)rnd.NextDouble()*2f)+
                  new Vector3((float)rnd.NextDouble()-.5f,0f,(float)rnd.NextDouble()-.5f)*1.2f;
            k.spinAxis=new Vector3((float)rnd.NextDouble()-.5f,(float)rnd.NextDouble()-.5f,(float)rnd.NextDouble()-.5f).normalized;
            if(k.spinAxis.sqrMagnitude<.1f)k.spinAxis=Vector3.right;
            k.spin=200f+(float)rnd.NextDouble()*500f;
            Vector3 s=new Vector3(.7f+(float)rnd.NextDouble()*.6f,.5f+(float)rnd.NextDouble()*.5f,.7f+(float)rnd.NextDouble()*.6f)*size;
            for(int c=0;c<8;c++)
            {
                Vector3 corner=new Vector3((c&1)!=0?1f:-1f,(c&2)!=0?1f:-1f,(c&4)!=0?1f:-1f);
                Vector3 jit=new Vector3((float)rnd.NextDouble()-.5f,(float)rnd.NextDouble()-.5f,(float)rnd.NextDouble()-.5f)*.8f;
                k.local[c]=Vector3.Scale(corner*.5f+jit*.5f,s);   // broken, irregular chunk
            }
            float v=.85f+.2f*(float)rnd.NextDouble();
            k.col=new Color(Mathf.Clamp01(floor.r*v),Mathf.Clamp01(floor.g*v),Mathf.Clamp01(floor.b*v),1f);
            rocks.Add(k);
        }
        private readonly List<Vector3> rv=new List<Vector3>(2048);
        private readonly List<Vector2> ruv=new List<Vector2>(2048);
        private readonly List<int> rt=new List<int>(3072);
        private void UpdateRocks(float now)
        {
            if(!rockMesh)return;
            rv.Clear();ruv.Clear();rt.Clear();
            float age=now-rocksBorn;
            float dt=Time.deltaTime;   // game time: the rubble hangs in the slow motion
            float sink=Mathf.Clamp01((age-13f)/2.5f);
            for(int i=0;i<rocks.Count;i++)
            {
                Rock k=rocks[i];
                if(age>=k.delay && !k.landed)
                {
                    k.vel+=Physics.gravity*dt;k.pos+=k.vel*dt;k.angle+=k.spin*dt;
                    if(k.vel.y<0f && k.pos.y<=k.groundY+k.size*.25f){k.pos.y=k.groundY+k.size*.25f;k.landed=true;}
                }
                Quaternion q=Quaternion.AngleAxis(k.angle,k.spinAxis);
                Vector3 c=k.pos+Vector3.down*sink*k.size*1.5f;
                Vector2 uv=new Vector2((i%rockSide+.5f)/rockSide,(i/rockSide+.5f)/rockSide);
                foreach(int[] f in RockFaces)
                {
                    int b=rv.Count;
                    for(int j=0;j<4;j++){rv.Add(c+q*k.local[f[j]]);ruv.Add(uv);}
                    rt.Add(b);rt.Add(b+1);rt.Add(b+2);rt.Add(b);rt.Add(b+2);rt.Add(b+3);
                }
            }
            rockMesh.Clear();
            rockMesh.SetVertices(rv);rockMesh.SetUVs(0,ruv);rockMesh.SetTriangles(rt,0,true);
            rockMesh.RecalculateNormals();
        }

        private void OnDestroy()
        {
            if(rockMesh)Destroy(rockMesh);
            if(rockPalette)Destroy(rockPalette);
            if(rockMat)ShrineDomainShared.ReleaseMaterial(rockMat);
            if(phase==Phase.Black)ShrineSpiderweb.EndSlow("web removed");
            if(mesh)Destroy(mesh);
            if(mat)ShrineDomainShared.ReleaseMaterial(mat);
        }
    }
}

namespace ShrineNomad
{
    /// <summary>
    /// Enemies tripped by the Spiderweb fall at one third of real speed while the world is in
    /// Hyperfocus time (at 3% world time that is ~11x faster than everything else), so you can
    /// see them going down. Their bodies' velocities are re-encoded each physics step and gravity
    /// is boosted to match; everything is decoded when the slow motion ends.
    /// </summary>
    internal sealed class ShrineTripAccelerator : MonoBehaviour
    {
        private static readonly System.Collections.Generic.List<ShrineTripAccelerator> live=new System.Collections.Generic.List<ShrineTripAccelerator>();
        private Creature creature;private float k=1f;private float born;
        internal static void Attach(Creature c)
        {
            if(!c || c.GetComponent<ShrineTripAccelerator>())return;
            var a=c.gameObject.AddComponent<ShrineTripAccelerator>();a.creature=c;a.born=Time.unscaledTime;live.Add(a);
        }
        internal static void EndAll(){foreach(var a in live.ToArray())if(a)a.Finish();live.Clear();}
        private float Target{get{return Mathf.Max(1f,(1f/3f)/Mathf.Max(.01f,Time.timeScale));}}
        private void FixedUpdate()
        {
            if(!creature || creature.ragdoll==null || Time.unscaledTime-born>8f){Finish();return;}
            float target=Target,ratio=target/k;
            foreach(RagdollPart p in creature.ragdoll.parts)
            {
                if(!p||p.physicBody==null||p.physicBody.isKinematic)continue;
                Rigidbody rb=p.physicBody.rigidBody;if(!rb)continue;
                rb.velocity*=ratio;rb.angularVelocity*=ratio;
                rb.AddForce(Physics.gravity*(target*target-1f),ForceMode.Acceleration);
            }
            k=target;
        }
        private void Finish()
        {
            if(creature && creature.ragdoll!=null && k>1f)
                foreach(RagdollPart p in creature.ragdoll.parts)
                    if(p&&p.physicBody!=null&&!p.physicBody.isKinematic&&p.physicBody.rigidBody)
                    {p.physicBody.rigidBody.velocity/=k;p.physicBody.rigidBody.angularVelocity/=k;}
            k=1f;live.Remove(this);Destroy(this);
        }
    }

    /// <summary>Stands the player up (clears stick crouch) for a short window, so a crouch toggled or held
    /// a moment longer does not immediately put you back down. Toggle mode: latches the stick so a still-held stick cannot flip it back.</summary>
    internal sealed class ShrineAutoStand:MonoBehaviour
    {
        private static ShrineAutoStand runner;private static float until;
        private static System.Reflection.FieldInfo latch;
        internal static void Request(float seconds)
        {
            until=Mathf.Max(until,Time.unscaledTime+seconds);
            if(!runner)
            {
                GameObject go=new GameObject("SHRINE auto stand");DontDestroyOnLoad(go);
                runner=go.AddComponent<ShrineAutoStand>();
            }
            runner.enabled=true;
            Stand();
            Debug.Log("[SHRINE] Spiderweb: standing back up");
        }
        private static void Stand()
        {
            try
            {
                if(Player.local)
                {
                    Player.local.crouching=false;
                    // Stand up NOW: the game eases the crouch height back over time (scaled game time, so
                    // in the slow motion it took ages). Snap the height offset straight to standing.
                    if(Mathf.Abs(Player.local.GetHeightOffset())>.001f)Player.local.SetHeightOffset(0f);
                }
                if(PlayerControl.local)
                {
                    if(latch==null)latch=typeof(PlayerControl).GetField("crouchWasPressed",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Public);
                    if(latch!=null)latch.SetValue(PlayerControl.local,true);   // a still-held stick must not re-toggle
                }
            }
            catch(Exception){}
        }
        private void LateUpdate()
        {
            if(Time.unscaledTime>until){enabled=false;return;}
            Stand();
        }
    }
}