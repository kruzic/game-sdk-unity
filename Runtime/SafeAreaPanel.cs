using UnityEngine;
#if UNITY_WEBGL && !UNITY_EDITOR
using System.Runtime.InteropServices;
#endif

namespace Kruzic.GameSDK
{
    /// <summary>
    /// Drži panel van isečka za kameru i linije za početni ekran, na svakoj platformi. Stavite ga na
    /// panel direktno ispod Canvas-a, razvučen preko celog ekrana. Ne zavisi od KruzicSDK-a.
    /// </summary>
    [AddComponentMenu("Kruzic/Safe Area Panel")]
    [RequireComponent(typeof(RectTransform))]
    public class SafeAreaPanel : MonoBehaviour
    {
#if UNITY_WEBGL && !UNITY_EDITOR
        [DllImport("__Internal")]
        private static extern void KruzicSafeInsets(float[] insets);
        private static readonly float[] Insets = new float[4]; // left, bottom, right, top
#endif

        /// <summary>Kao Screen.safeArea (pikseli, od donjeg levog ugla), ali tačno i na vebu.</summary>
        public static Rect Area
        {
            get
            {
                Rect area = Screen.safeArea;
#if UNITY_WEBGL && !UNITY_EDITOR
                KruzicSafeInsets(Insets);
                // Whichever is tighter, so nothing is counted twice if Unity reports the notch on the web too
                area = Rect.MinMaxRect(
                    Mathf.Max(area.xMin, Insets[0] * Screen.width),
                    Mathf.Max(area.yMin, Insets[1] * Screen.height),
                    Mathf.Min(area.xMax, (1 - Insets[2]) * Screen.width),
                    Mathf.Min(area.yMax, (1 - Insets[3]) * Screen.height));
#endif
                return area;
            }
        }

        private void OnEnable()
        {
            Apply();
        }

        // Every frame: the insets can arrive after the rotation, and no event covers every platform
        private void Update()
        {
            Apply();
        }

        private void Apply()
        {
            if (Screen.width <= 0 || Screen.height <= 0) return;
            Rect area = Area;
            var min = new Vector2(area.xMin / Screen.width, area.yMin / Screen.height);
            var max = new Vector2(area.xMax / Screen.width, area.yMax / Screen.height);
            var panel = (RectTransform)transform;
            if (panel.anchorMin == min && panel.anchorMax == max) return;
            panel.anchorMin = min;
            panel.anchorMax = max;
        }
    }
}
