using System;
using System.Collections.Generic;
using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// Sukuna coats his hand in tiny Dismantles: with Dismantle on a hand (selected, not
    /// necessarily in use), an enemy's swung weapon cannot pass that palm. Each physics step any
    /// NPC-held weapon moving into the palm has that motion removed (it stops dead against your
    /// hand, with a slight rebound) and a few small sparks fly off it. No other visuals.
    /// </summary>
    internal static class ShrineDismantleGuard
    {
        private const float Radius=.22f;
        private static readonly Collider[] overlap=new Collider[48];
        private static readonly HashSet<Rigidbody> handled=new HashSet<Rigidbody>();
        private static readonly Dictionary<Item,float> lastSpark=new Dictionary<Item,float>();
        // Weapon/hand collider pairs whose collision is switched off until a time (restored after).
        private struct Ignored{internal Collider a,b;internal float until;}
        private static readonly List<Ignored> ignored=new List<Ignored>();

        internal static void FixedTick()
        {
            RestoreExpired();
            Creature player=Player.local?Player.local.creature:null;
            // Passive while Dismantle is usable (The Fallen on, or Dismantle unlinked from it).
            if(!player || !ShrineRuntime.DismantleOn || player.mana==null)return;
            handled.Clear();
            Guard(player,player.handLeft,player.mana.casterLeft);
            Guard(player,player.handRight,player.mana.casterRight);
        }

        private static void Guard(Creature player,RagdollHand hand,SpellCaster caster)
        {
            if(!hand || !caster || !(caster.spellInstance is ShrineDismantleSpell) || hand.grabbedHandle)return;
            Vector3 palm=hand.palmCollider?hand.palmCollider.bounds.center:hand.transform.position;
            Rigidbody handBody=hand.physicBody!=null?hand.physicBody.rigidBody:null;
            Vector3 handVel=handBody?handBody.velocity:Vector3.zero;
            float step=Time.fixedDeltaTime;
            // Look one physics step ahead too: a fast swing would otherwise pass the palm between two checks.
            int n=Physics.OverlapSphereNonAlloc(palm,Radius+.25f,overlap,~0,QueryTriggerInteraction.Ignore);
            for(int i=0;i<n;i++)
            {
                Collider col=overlap[i];
                if(!col)continue;
                Item item=col.GetComponentInParent<Item>();
                if(!item)continue;
                Creature attacker=EnemyHolder(item,player);
                if(!attacker)continue;
                Rigidbody rb=item.physicBody!=null?item.physicBody.rigidBody:col.attachedRigidbody;
                if(!rb || rb.isKinematic || !handled.Add(rb))continue;
                Vector3 contact=col.ClosestPoint(palm);
                Vector3 rel=rb.GetPointVelocity(contact)-handVel;
                Vector3 next=contact+rel*step;
                float now=(contact-palm).magnitude,ahead=(next-palm).magnitude;
                if(Mathf.Min(now,ahead)>Radius)continue;
                Vector3 away=contact-palm;
                if(away.sqrMagnitude<1e-6f)away=-hand.PalmDir;
                away.Normalize();
                float into=-Vector3.Dot(rel,away);           // speed toward the palm
                if(into<=.05f && Mathf.Min(now,ahead)>Radius*.8f)continue;   // still held while pressed against the palm
                // 1) The hand takes no hit from this weapon for a moment.
                IgnoreHand(item,hand,.5f);
                // 2) The swing is paused against the palm (not deflected): the motion into the hand is cancelled
                //    and the rest heavily damped, every physics step while the blade stays at the palm.
                Vector3 v=rb.GetPointVelocity(contact);
                Vector3 intoPalm=Vector3.Project(v-handVel,-away);
                rb.AddForceAtPosition(-intoPalm*rb.mass,contact,ForceMode.Impulse);
                rb.velocity=Vector3.Lerp(rb.velocity,handVel,.6f);
                rb.angularVelocity*=.15f;
                // 3) Sparks pour off the contact the whole time it is held.
                float t=Time.unscaledTime,last;
                bool first=!lastSpark.TryGetValue(item,out last) || t-last>.3f;
                if(first || t-last>.05f)
                {
                    lastSpark[item]=t;
                    if(lastSpark.Count>32)lastSpark.Clear();
                    ShrineSparks.Burst(contact,away,first?1f:.35f);
                }
            }
        }

        private static void IgnoreHand(Item item,RagdollHand hand,float seconds)
        {
            float until=Time.unscaledTime+seconds;
            Collider[] weapon=item.GetComponentsInChildren<Collider>();
            var mine=new List<Collider>();
            if(hand.colliderGroup)mine.AddRange(hand.colliderGroup.colliders);
            if(hand.lowerArmPart)mine.AddRange(hand.lowerArmPart.GetComponentsInChildren<Collider>());
            foreach(Collider w in weapon)
            {
                if(!w || w.isTrigger)continue;
                foreach(Collider h in mine)
                {
                    if(!h)continue;
                    bool found=false;
                    for(int k=0;k<ignored.Count;k++)
                        if(ignored[k].a==w && ignored[k].b==h){var e=ignored[k];e.until=until;ignored[k]=e;found=true;break;}
                    if(found)continue;
                    Physics.IgnoreCollision(w,h,true);
                    ignored.Add(new Ignored{a=w,b=h,until=until});
                }
            }
        }
        private static void RestoreExpired()
        {
            float t=Time.unscaledTime;
            for(int k=ignored.Count-1;k>=0;k--)
            {
                if(ignored[k].until>t)continue;
                if(ignored[k].a && ignored[k].b)Physics.IgnoreCollision(ignored[k].a,ignored[k].b,false);
                ignored.RemoveAt(k);
            }
        }

        private static Creature EnemyHolder(Item item,Creature player)
        {
            foreach(RagdollHand h in item.handlers)
                if(h && h.creature && h.creature!=player && !h.creature.isPlayer)return h.creature;
            return null;
        }
    }

    /// <summary>Small, short metal sparks: thin bright streaks thrown off a contact, falling.</summary>
    internal sealed class ShrineSparks:MonoBehaviour
    {
        private struct Spark{internal Vector3 p,v;internal float born,life;}
        private static ShrineSparks instance;
        private readonly List<Spark> sparks=new List<Spark>(128);
        private Mesh mesh;private Material mat;
        private readonly List<Vector3> v=new List<Vector3>(512);
        private readonly List<Color> c=new List<Color>(512);
        private readonly List<int> t=new List<int>(768);

        internal static void Burst(Vector3 at,Vector3 normal,float strength)
        {
            if(!instance)
            {
                GameObject g=new GameObject("SHRINE sparks");DontDestroyOnLoad(g);
                instance=g.AddComponent<ShrineSparks>();
            }
            int count=8+Mathf.RoundToInt(10f*strength);
            for(int i=0;i<count && instance.sparks.Count<120;i++)
            {
                Vector3 dir=(normal+UnityEngine.Random.insideUnitSphere*.9f).normalized;
                instance.sparks.Add(new Spark{p=at,v=dir*UnityEngine.Random.Range(2f,5.5f),born=Time.unscaledTime,life=UnityEngine.Random.Range(.12f,.28f)});
            }
        }
        private void Update()
        {
            float now=Time.unscaledTime,dt=Time.unscaledDeltaTime;
            v.Clear();c.Clear();t.Clear();
            Camera cam=Camera.main;Vector3 eye=cam?cam.transform.position:Vector3.zero;
            for(int i=sparks.Count-1;i>=0;i--)
            {
                Spark s=sparks[i];
                float age=(now-s.born)/s.life;
                if(age>=1f){sparks.RemoveAt(i);continue;}
                s.v+=Physics.gravity*dt*.6f;s.p+=s.v*dt;sparks[i]=s;
                Vector3 tail=s.p-s.v*.018f;
                Vector3 side=Vector3.Cross(s.v,eye-s.p).normalized*.003f;
                Color hot=new Color(1f,Mathf.Lerp(.95f,.72f,age),Mathf.Lerp(.45f,.10f,age),1f-age);   // yellow
                int b=v.Count;
                v.Add(s.p+side);v.Add(s.p-side);v.Add(tail-side*.3f);v.Add(tail+side*.3f);
                c.Add(hot);c.Add(hot);Color fade=hot;fade.a=0f;c.Add(fade);c.Add(fade);
                t.Add(b);t.Add(b+1);t.Add(b+2);t.Add(b);t.Add(b+2);t.Add(b+3);
            }
            if(v.Count==0)return;
            if(!mat)mat=ShrineDomainShared.MakeMaterial("SHRINE sparks",3300);
            if(!mesh){mesh=new Mesh{name="SHRINE sparks"};mesh.MarkDynamic();}
            mesh.Clear();mesh.SetVertices(v);mesh.SetColors(c);mesh.SetTriangles(t,0,true);
            if(mat)Graphics.DrawMesh(mesh,Matrix4x4.identity,mat,0);
        }
    }

    /// <summary>Runs the palm guard every physics step.</summary>
    internal sealed class ShrineDismantleGuardDriver:MonoBehaviour
    {
        private static ShrineDismantleGuardDriver instance;
        internal static void Ensure()
        {
            if(instance)return;
            GameObject g=new GameObject("SHRINE dismantle guard");DontDestroyOnLoad(g);
            instance=g.AddComponent<ShrineDismantleGuardDriver>();
        }
        private void FixedUpdate(){try{ShrineDismantleGuard.FixedTick();}catch(Exception){}}
    }
}
