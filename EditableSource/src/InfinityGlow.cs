using System.Collections;
using ThunderRoad;
using UnityEngine;

namespace InfinityNomad
{
    /// <summary>Latching Infinity on: a faint white glow around that hand, fading out over two seconds.</summary>
    internal static class InfinityGlow
    {
        private const float Duration = 2f;
        private const float Peak = 0.8f;

        internal static void Flash(RagdollHand hand)
        {
            if (!hand || !InfinityRunner.Host) return;
            InfinityRunner.Host.StartCoroutine(Glow(hand.transform));
        }

        private static IEnumerator Glow(Transform hand)
        {
            var go = new GameObject("Infinity_HandGlow");
            go.transform.SetParent(hand, false);
            Light light = go.AddComponent<Light>();
            light.type = LightType.Point;
            light.color = new Color(0.92f, 0.96f, 1f);
            light.range = 0.3f;
            light.intensity = Peak;
            light.shadows = LightShadows.None;
            float t = 0f;
            while (t < Duration && go)
            {
                t += Time.deltaTime;
                float k = 1f - t / Duration;
                light.intensity = Peak * k * k;
                yield return null;
            }
            if (go) Object.Destroy(go);
        }
    }
}
