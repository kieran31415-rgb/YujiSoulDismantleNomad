from pathlib import Path
import hashlib
root=Path('Shrine/src/src')
def replace(rel,old,new):
    p=root/rel
    s=p.read_text()
    if s.count(old)!=1:raise RuntimeError('Unexpected patch anchor '+str(p)+' '+str(s.count(old)))
    p.write_text(s.replace(old,new,1))
replace('Cleave/Effects/CleaveSlashVisuals.cs',
'                    : Mathf.Clamp(width * 1.15f, 0.36f, 0.72f);',
'                    : Mathf.Clamp(width * MinorProjectedWidthMultiplier,\n                        MinorMinimumLength, MinorMaximumLength);')
replace('Cleave/Combat/CleaveSpell.cs',
'                blockedUntil = Time.time + 2f;\n                Debug.LogError("[Cleave v0.6] Selected-tick failure: " + exception);',
'                blockedUntil = Time.time + 0.35f;\n                ResetTriggerGesture();\n                Debug.LogError("[Cleave v0.8.26] Selected-tick failure: " + exception);')
replace('Cleave/Combat/CleaveSpell.cs',
'                if (castingHandPose) castingHandPose.Release();\n                DropContact();\n                return;\n            }\n            if (spellCaster == null ||',
'                if (castingHandPose) castingHandPose.Release();\n                DropContact();\n                ResetTriggerGesture();\n                return;\n            }\n            if (spellCaster == null ||')
replace('Cleave/Combat/CleaveSpell.cs',
'            RagdollPart grabbedPart = GrabbedNpcPart(hand);\n            bool actualGrab = grabbedPart != null;',
'            // Release stale magnetic contacts after lethal hits so subsequent weak casts can reattach.\n            if (hasContact && (!contact.creature || contact.creature.isKilled ||\n                !contact.creature.gameObject.activeInHierarchy || !contact.part || !contact.collider))\n            {\n                DropContact();\n                reattachAfter = Time.time + 0.06f;\n            }\n            RagdollPart grabbedPart = GrabbedNpcPart(hand);\n            bool actualGrab = grabbedPart != null;')
replace('Cleave/Combat/CleaveSpell.cs',
'                if (follower) UnityEngine.Object.Destroy(follower);\n                follower = null;\n                activeHand = hand;',
'                if (follower) UnityEngine.Object.Destroy(follower);\n                follower = null;\n                blockedUntil = 0f;\n                activeHand = hand;')
replace('Shared/ShrineFallenMarkings.cs',
'            renderer.receiveShadows = false;\n            go.SetActive(false);',
'            renderer.receiveShadows = false;\n            if (part == Part.Head)\n            {\n                var eyeGuard = go.AddComponent<ShrineFirstPersonFaceOcclusion>();\n                eyeGuard.Bind(renderer);\n            }\n            go.SetActive(false);')
(root/'Shared/ShrineFirstPersonFaceOcclusion.cs').write_text(r'''using UnityEngine;
using UnityEngine.Rendering;

namespace ShrineNomad
{
    // Suppress face ink only while the player's near-eye camera renders.
    // A separately rendered mirror camera still sees the normal face markings.
    internal sealed class ShrineFirstPersonFaceOcclusion : MonoBehaviour
    {
        private SkinnedMeshRenderer head;
        private Camera activeCamera;
        private bool previousEnabled;
        internal void Bind(SkinnedMeshRenderer r) { head = r; }
        private void OnEnable()
        {
            Camera.onPreCull += Before;
            Camera.onPostRender += After;
            RenderPipelineManager.beginCameraRendering += BeforeSRP;
            RenderPipelineManager.endCameraRendering += AfterSRP;
        }
        private void OnDisable()
        {
            Camera.onPreCull -= Before;
            Camera.onPostRender -= After;
            RenderPipelineManager.beginCameraRendering -= BeforeSRP;
            RenderPipelineManager.endCameraRendering -= AfterSRP;
            Restore();
        }
        private void OnDestroy() { Restore(); }
        private void BeforeSRP(ScriptableRenderContext ctx, Camera cam) { Before(cam); }
        private void AfterSRP(ScriptableRenderContext ctx, Camera cam) { After(cam); }
        private void Before(Camera cam)
        {
            if (!head || !cam || activeCamera) return;
            if (cam != Camera.main && !cam.CompareTag("MainCamera")) return;
            if ((head.bounds.center - cam.transform.position).sqrMagnitude > 0.2025f) return;
            activeCamera = cam;
            previousEnabled = head.enabled;
            head.enabled = false;
        }
        private void After(Camera cam) { if (cam == activeCamera) Restore(); }
        private void Restore()
        {
            if (activeCamera && head) head.enabled = previousEnabled;
            activeCamera = null;
        }
    }
}
''')
for name in ['Cleave/Combat/CleaveSpell.cs','Cleave/Effects/CleaveSlashVisuals.cs','Shared/ShrineFallenMarkings.cs','Shared/ShrineFirstPersonFaceOcclusion.cs']:
    p=root/name
    print('SHRINE v0.8.26',name,hashlib.sha256(p.read_bytes()).hexdigest())
