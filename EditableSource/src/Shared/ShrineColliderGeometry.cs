using ThunderRoad;
using UnityEngine;

namespace ShrineNomad
{
    // Ray tests against authored primitive shapes, including physics-LOD-disabled
    // colliders. No torso point, Collider.bounds or enlarged body target is used.
    internal static class ShrineColliderGeometry
    {
        internal static bool Ray(Collider c, RagdollPart part, Vector3 origin,
            Vector3 direction, float length, float radius, out float distance)
        {
            distance=float.PositiveInfinity;
            Matrix4x4 matrix=c.transform.localToWorldMatrix;
            if((!c.enabled || !c.gameObject.activeInHierarchy) && part.bone!=null && part.bone.animation)
                matrix=part.bone.animation.localToWorldMatrix *
                    part.transform.worldToLocalMatrix * matrix;
            Matrix4x4 inverse=matrix.inverse;
            Vector3 o=inverse.MultiplyPoint3x4(origin);
            Vector3 d=inverse.MultiplyVector(direction);
            Vector3 scale=matrix.lossyScale;
            float padding=radius/Mathf.Max(.001f,Mathf.Min(Mathf.Abs(scale.x),
                Mathf.Min(Mathf.Abs(scale.y),Mathf.Abs(scale.z))));
            BoxCollider box=c as BoxCollider;
            if(box)
            {
                o-=box.center;Vector3 h=box.size*.5f+Vector3.one*padding;
                float near=0f,far=length;
                for(int i=0;i<3;i++)
                {
                    if(Mathf.Abs(d[i])<.000001f){if(Mathf.Abs(o[i])>h[i])return false;continue;}
                    float a=(-h[i]-o[i])/d[i],b=(h[i]-o[i])/d[i];
                    if(a>b){float swap=a;a=b;b=swap;}
                    near=Mathf.Max(near,a);far=Mathf.Min(far,b);
                    if(near>far)return false;
                }
                distance=near;return true;
            }
            SphereCollider sphere=c as SphereCollider;
            if(sphere)return Sphere(o-sphere.center,d,sphere.radius+padding,length,out distance);
            CapsuleCollider capsule=c as CapsuleCollider;
            if(capsule)
            {
                o-=capsule.center;
                int axis=capsule.direction;
                float r=capsule.radius+padding;
                float half=Mathf.Max(0f,capsule.height*.5f-capsule.radius);
                Vector3 a=Vector3.zero;a[axis]=half;
                float t;
                if(Sphere(o-a,d,r,length,out t))distance=t;
                if(Sphere(o+a,d,r,length,out t))distance=Mathf.Min(distance,t);
                Vector3 radialO=o,radialD=d;radialO[axis]=radialD[axis]=0f;
                float aa=Vector3.Dot(radialD,radialD),bb=Vector3.Dot(radialO,radialD);
                float cc=Vector3.Dot(radialO,radialO)-r*r;
                if(cc<=0f && Mathf.Abs(o[axis])<=half)distance=0f;
                float disc=bb*bb-aa*cc;
                if(aa>.000001f && disc>=0f)
                {
                    t=(-bb-Mathf.Sqrt(disc))/aa;
                    if(t>=0f && t<=length && Mathf.Abs(o[axis]+d[axis]*t)<=half)
                        distance=Mathf.Min(distance,t);
                }
                return distance<=length;
            }
            RaycastHit hit;
            if(c.enabled && c.Raycast(new Ray(origin,direction),out hit,length))
            {distance=hit.distance;return true;}
            return false;
        }

        // The broad-phase ray may intersect a collider that was expanded by
        // 8-19 cm. That padded contact is NEVER a flesh position: putting a
        // native blood emitter there makes empty air bleed. Project onto the
        // UNPADDED, animated authored shape instead. Unsupported disabled mesh
        // colliders must be resolved by the native wake fallback, not guessed.
        internal static bool Surface(Collider c,RagdollPart part,
            Vector3 proposed,Vector3 incoming,out Vector3 surface,
            out Vector3 normal,out float gap)
        {
            surface=proposed;normal=-incoming;gap=float.PositiveInfinity;
            if(!c || !part)return false;
            Matrix4x4 matrix=c.transform.localToWorldMatrix;
            if((!c.enabled || !c.gameObject.activeInHierarchy) &&
               part.bone!=null && part.bone.animation)
                matrix=part.bone.animation.localToWorldMatrix *
                    part.transform.worldToLocalMatrix * matrix;
            Vector3 local=matrix.inverse.MultiplyPoint3x4(proposed);
            Vector3 skin=local,axis=Vector3.zero;
            BoxCollider box=c as BoxCollider;
            SphereCollider sphere=c as SphereCollider;
            CapsuleCollider capsule=c as CapsuleCollider;
            if(box)
            {
                Vector3 half=box.size*.5f;
                Vector3 rel=local-box.center;
                skin=box.center+new Vector3(Mathf.Clamp(rel.x,-half.x,half.x),
                    Mathf.Clamp(rel.y,-half.y,half.y),Mathf.Clamp(rel.z,-half.z,half.z));
                Vector3 outward=local-skin;
                if(outward.sqrMagnitude<.00000001f)
                {
                    // For an interior point, choose the nearest genuine face.
                    Vector3 margin=new Vector3(half.x-Mathf.Abs(rel.x),
                        half.y-Mathf.Abs(rel.y),half.z-Mathf.Abs(rel.z));
                    int face=margin.x<=margin.y && margin.x<=margin.z ? 0 :
                        margin.y<=margin.z ? 1 : 2;
                    Vector3 on=skin-box.center;
                    on[face]=(rel[face]<0f?-1f:1f)*half[face];
                    skin=box.center+on;
                    axis=Vector3.zero;axis[face]=rel[face]<0f?-1f:1f;
                }
                else axis=outward.normalized;
            }
            else if(sphere)
            {
                axis=local-sphere.center;
                if(axis.sqrMagnitude<.000001f)
                    axis=matrix.inverse.MultiplyVector(-incoming);
                axis=axis.sqrMagnitude>.000001f?axis.normalized:Vector3.up;
                skin=sphere.center+axis*sphere.radius;
            }
            else if(capsule)
            {
                Vector3 origin=capsule.center;
                int i=capsule.direction;
                float half=Mathf.Max(0f,capsule.height*.5f-capsule.radius);
                origin[i]+=Mathf.Clamp(local[i]-origin[i],-half,half);
                axis=local-origin;
                if(axis.sqrMagnitude<.000001f)
                    axis=matrix.inverse.MultiplyVector(-incoming);
                axis=axis.sqrMagnitude>.000001f?axis.normalized:Vector3.up;
                skin=origin+axis*capsule.radius;
            }
            else
            {
                if(!c.enabled || !c.gameObject.activeInHierarchy)return false;
                try { surface=c.ClosestPoint(proposed); }
                catch { return false; }
                gap=Vector3.Distance(proposed,surface);
                normal=(proposed-surface).sqrMagnitude>.000001f ?
                    (proposed-surface).normalized : -incoming;
                return !float.IsNaN(gap) && gap<5f;
            }
            surface=matrix.MultiplyPoint3x4(skin);
            normal=matrix.inverse.transpose.MultiplyVector(axis).normalized;
            if(normal.sqrMagnitude<.01f)normal=-incoming;
            gap=Vector3.Distance(proposed,surface);
            return !float.IsNaN(gap) && gap<5f;
        }

        private static bool Sphere(Vector3 o,Vector3 d,float r,float length,out float t)
        {
            t=float.PositiveInfinity;float c=Vector3.Dot(o,o)-r*r;
            if(c<=0f){t=0f;return true;}
            float a=Vector3.Dot(d,d),b=Vector3.Dot(o,d),disc=b*b-a*c;
            if(a<.000001f || disc<0f)return false;
            float root=(-b-Mathf.Sqrt(disc))/a;
            if(root<0f || root>length)return false;
            t=root;return true;
        }
    }
}
