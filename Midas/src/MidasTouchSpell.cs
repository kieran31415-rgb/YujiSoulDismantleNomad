using System;
using System.Collections.Generic;
using System.Reflection;
using ThunderRoad;
using UnityEngine;
using UnityEngine.AddressableAssets;
using UnityEngine.ResourceManagement.AsyncOperations;

namespace MidasTouchNomad
{
    // Independent spell-wheel casting. Reuses the Golden Pan's gold MATERIAL when installed,
    // without modifying or redistributing the Golden Pan mod.
    public sealed class MidasTouchSpell : SpellCastCharge
    {
        public float touchRadius = 0.21f;
        public float scanInterval = 0.04f;
        public float touchCooldown = 0.20f;
        public bool killGildedNpcs = true;

        private bool casting;
        private bool previousValid;
        private Vector3 previousPosition;
        private float nextScan;
        private float nextTouch;
        private static readonly Collider[] hits = new Collider[48];
        private static Material panGoldMaterial;
        private static bool panLoadRequested;

        public override void Fire(bool active)
        {
            base.Fire(active);
            casting = active;
            previousValid = false;
            if (active) nextScan = 0f;
        }

        public override void UpdateCaster()
        {
            base.UpdateCaster();
            if (!casting || spellCaster == null || spellCaster.ragdollHand == null)
            {
                previousValid = false;
                return;
            }

            LoadOriginalGoldMaterialWhenAvailable();

            Vector3 current = spellCaster.ragdollHand.transform.position;
            if (!previousValid)
            {
                previousPosition = current;
                previousValid = true;
            }

            if (Time.time < nextScan) return;
            nextScan = Time.time + Mathf.Max(0.02f, scanInterval);

            int count = Physics.OverlapCapsuleNonAlloc(previousPosition, current,
                Mathf.Max(0.07f, touchRadius), hits, ~0, QueryTriggerInteraction.Ignore);
            previousPosition = current;
            if (Time.time < nextTouch) return;

            // Prioritise living NPCs over loose props in the hand's collision area.
            for (int i = 0; i < count; i++)
            {
                Collider collider = hits[i];
                if (collider == null) continue;
                RagdollPart part = collider.GetComponentInParent<RagdollPart>();
                if (part == null || part.ragdoll == null) continue;
                Creature creature = part.ragdoll.creature;
                if (creature == null || creature.isKilled) continue;
                if (Player.local != null && creature == Player.local.creature) continue;

                if (GoldObject(creature.gameObject))
                {
                    if (killGildedNpcs) creature.Kill();
                    nextTouch = Time.time + Mathf.Max(0.08f, touchCooldown);
                    Debug.Log("[MidasTouchNomad] Gilded NPC");
                    return;
                }
            }

            for (int i = 0; i < count; i++)
            {
                Collider collider = hits[i];
                if (collider == null) continue;
                if (collider.GetComponentInParent<RagdollPart>() != null) continue;

                Item item = collider.GetComponentInParent<Item>();
                if (item != null)
                {
                    // Leave the Golden Pan itself untouched, as its material is our optional source.
                    if (item.data != null && item.data.id == "TheGoldenPan") continue;
                    if (GoldObject(item.gameObject))
                    {
                        nextTouch = Time.time + Mathf.Max(0.08f, touchCooldown);
                        Debug.Log("[MidasTouchNomad] Gilded weapon/item");
                        return;
                    }
                    continue;
                }

                // Allow loose physics props without Item components, but avoid accidentally
                // recolouring entire levels, floors, terrain, or the player's body.
                Rigidbody body = collider.attachedRigidbody;
                if (body != null)
                {
                    if (Player.local != null && body.transform.IsChildOf(Player.local.transform)) continue;
                    if (GoldObject(body.gameObject))
                    {
                        nextTouch = Time.time + Mathf.Max(0.08f, touchCooldown);
                        Debug.Log("[MidasTouchNomad] Gilded loose prop");
                        return;
                    }
                    continue;
                }

                // Some small decorative props are static. Recolour only the touched mesh,
                // never the whole transform hierarchy of a map.
                Renderer renderer = collider.GetComponent<Renderer>();
                if (renderer == null) renderer = collider.GetComponentInChildren<Renderer>();
                if (renderer != null && renderer.bounds.size.sqrMagnitude < 5.0f &&
                    GoldObject(renderer.gameObject, true))
                {
                    nextTouch = Time.time + Mathf.Max(0.08f, touchCooldown);
                    Debug.Log("[MidasTouchNomad] Gilded small static prop");
                    return;
                }
            }
        }

        private static bool GoldObject(GameObject target, bool localOnly = false)
        {
            if (target == null) return false;
            GoldState state = target.GetComponent<GoldState>();
            if (state == null) state = target.AddComponent<GoldState>();
            Renderer[] renderers = localOnly
                ? target.GetComponents<Renderer>()
                : target.GetComponentsInChildren<Renderer>(true);
            return state.Apply(renderers, panGoldMaterial);
        }

        private static void LoadOriginalGoldMaterialWhenAvailable()
        {
            if (panLoadRequested || panGoldMaterial != null) return;
            // This is the already-existing NOMAD Golden Pan mod supplied by the user.
            // Without it we provide our own compatible gold material fallback.
            if (Catalog.GetData<ItemData>("TheGoldenPan") == null) return;
            panLoadRequested = true;
            try
            {
                Addressables.LoadAssetAsync<GameObject>("TheGoldenPan.Item").Completed += operation =>
                {
                    if (operation.Status != AsyncOperationStatus.Succeeded ||
                        operation.Result == null)
                    {
                        Debug.LogWarning("[MidasTouchNomad] Couldn't load Golden Pan prefab; using fallback gold.");
                        return;
                    }

                    foreach (MonoBehaviour behaviour in operation.Result.GetComponentsInChildren<MonoBehaviour>(true))
                    {
                        if (behaviour == null || behaviour.GetType().Name != "GoldenPanController") continue;
                        Type type = behaviour.GetType();
                        FieldInfo field = type.GetField("goldMaterial",
                            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance);
                        if (field != null)
                        {
                            Material material = field.GetValue(behaviour) as Material;
                            if (material != null)
                            {
                                panGoldMaterial = material;
                                Debug.Log("[MidasTouchNomad] Using original Golden Pan gold material.");
                                return;
                            }
                        }
                    }
                    Debug.LogWarning("[MidasTouchNomad] Pan material not exposed by prefab; fallback gold active.");
                };
            }
            catch (Exception exception)
            {
                Debug.LogWarning("[MidasTouchNomad] Gold material lookup failed: " + exception.Message);
            }
        }

        public override void Unload()
        {
            casting = false;
            previousValid = false;
            base.Unload();
        }
    }

    // Store material changes per target, restoring them when an NPC or item is pooled.
    public sealed class GoldState : MonoBehaviour
    {
        private readonly Dictionary<Renderer, Material[]> originals =
            new Dictionary<Renderer, Material[]>();
        private readonly List<Material> fallbackCopies = new List<Material>();

        public bool Apply(Renderer[] renderers, Material originalPanGold)
        {
            bool changed = false;
            if (renderers == null) return false;
            foreach (Renderer renderer in renderers)
            {
                if (renderer == null || !renderer.enabled ||
                    renderer.GetType().Name == "ParticleSystemRenderer" ||
                    renderer is TrailRenderer || renderer is LineRenderer ||
                    originals.ContainsKey(renderer)) continue;

                Material[] before = renderer.sharedMaterials;
                if (before == null || before.Length == 0) continue;
                Material[] after = new Material[before.Length];
                for (int i = 0; i < before.Length; i++)
                {
                    if (before[i] == null) continue;
                    after[i] = originalPanGold != null ? originalPanGold : MakeFallbackGold(before[i]);
                }
                originals[renderer] = before;
                renderer.sharedMaterials = after;
                changed = true;
            }
            return changed;
        }

        private Material MakeFallbackGold(Material source)
        {
            Material gold = new Material(source);
            Color colour = new Color(1.0f, 0.71f, 0.12f, 1.0f);
            if (gold.HasProperty("_BaseColor")) gold.SetColor("_BaseColor", colour);
            if (gold.HasProperty("_Color")) gold.SetColor("_Color", colour);
            if (gold.HasProperty("_Metallic")) gold.SetFloat("_Metallic", 1f);
            if (gold.HasProperty("_Smoothness")) gold.SetFloat("_Smoothness", 0.94f);
            if (gold.HasProperty("_Glossiness")) gold.SetFloat("_Glossiness", 0.94f);
            if (gold.HasProperty("_BaseMap")) gold.SetTexture("_BaseMap", Texture2D.whiteTexture);
            if (gold.HasProperty("_MainTex")) gold.SetTexture("_MainTex", Texture2D.whiteTexture);
            fallbackCopies.Add(gold);
            return gold;
        }

        private void OnDisable()
        {
            foreach (KeyValuePair<Renderer, Material[]> pair in originals)
            {
                if (pair.Key != null) pair.Key.sharedMaterials = pair.Value;
            }
            originals.Clear();
            foreach (Material material in fallbackCopies)
            {
                if (material != null) Destroy(material);
            }
            fallbackCopies.Clear();
        }
    }
}