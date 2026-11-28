using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    /// <summary>
    /// A mid-air kick should not stop you. The game's kick holds the foot out until you land, and with the
    /// Incarnation's boosted leg strength that foot can catch on the ground or a wall and brake the whole
    /// body. While a foot is auto-kicking in the air, horizontal speed is not allowed to collapse unless the
    /// kick actually hit something solid head-on. Logs every time it steps in, so the cause can be confirmed.
    /// </summary>
    internal sealed class ShrineKickMomentum : MonoBehaviour
    {
        private Creature owner;
        private bool kicking;
        private Vector2 launch;
        private float lastLog;
        internal void Bind(Creature value){owner=value;enabled=true;}

        private void FixedUpdate()
        {
            Player p=Player.local;
            if(!ShrineRuntime.IsActive || !owner || !p || p.creature!=owner || !p.locomotion || p.locomotion.physicBody==null)return;
            Rigidbody rb=p.locomotion.physicBody.rigidBody;
            if(!rb || rb.isKinematic)return;
            bool now=!p.locomotion.isGrounded && ((p.footLeft && p.footLeft.isAutoKicking)||(p.footRight && p.footRight.isAutoKicking));
            Vector3 v=rb.velocity;Vector2 h=new Vector2(v.x,v.z);
            if(!now){kicking=false;return;}
            if(!kicking){kicking=true;launch=h;return;}
            // Keep the best horizontal momentum seen during this kick as the reference (steering may raise it).
            if(h.magnitude>launch.magnitude)launch=h;
            if(launch.magnitude<2f)return;
            // Blocked head-on by something solid right in front: let it stop.
            Vector3 dir=new Vector3(launch.x,0f,launch.y).normalized;
            if(Physics.SphereCast(rb.position+Vector3.up*.9f,.3f,dir,out RaycastHit hit,.7f,~0,QueryTriggerInteraction.Ignore) &&
               !hit.collider.GetComponentInParent<Creature>())return;
            if(h.magnitude<launch.magnitude*.55f)
            {
                Vector2 keep=(h.sqrMagnitude>.01f?h.normalized:launch.normalized)*Mathf.Max(h.magnitude,launch.magnitude*.85f);
                v.x=keep.x;v.z=keep.y;rb.velocity=v;
                if(Time.unscaledTime-lastLog>1f)
                {
                    lastLog=Time.unscaledTime;
                    Debug.Log("[SHRINE] Mid-air kick braked you ("+h.magnitude.ToString("F1")+" of "+launch.magnitude.ToString("F1")+" m/s): momentum kept");
                }
            }
        }
    }
}
