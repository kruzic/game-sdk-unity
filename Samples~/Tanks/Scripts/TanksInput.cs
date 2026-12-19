using UnityEngine;

namespace Kruzic.Samples.Tanks
{
    // Keyboard (WASD/arrows + Space), mouse (click to fire) and touch: a stick wherever the left
    // half of the screen is touched, and the right half fires.
    public class TanksInput : MonoBehaviour
    {
        public static Vector2 Move { get; private set; }
        public static bool Fire { get; private set; }
        public static bool Enabled = true;

        public Canvas canvas;
        public RectTransform stickRing, stickKnob;
        int _stickFinger = -1;
        Vector2 _stickOrigin;

        void Update()
        {
            var move = new Vector2(Input.GetAxisRaw("Horizontal"), Input.GetAxisRaw("Vertical"));
            var fire = Input.GetKey(KeyCode.Space) || (Input.touchCount == 0 && Input.GetMouseButton(0));
            var stickRadius = 70f * Mathf.Max(1f, Screen.dpi / 160f);

            var stickHeld = false;
            for (var i = 0; i < Input.touchCount; i++)
            {
                var touch = Input.GetTouch(i);
                if (touch.phase == TouchPhase.Began && _stickFinger < 0 && touch.position.x < Screen.width * 0.5f)
                {
                    _stickFinger = touch.fingerId;
                    _stickOrigin = touch.position;
                }
                if (touch.fingerId == _stickFinger)
                {
                    if (touch.phase == TouchPhase.Ended || touch.phase == TouchPhase.Canceled) { _stickFinger = -1; continue; }
                    stickHeld = true;
                    var offset = Vector2.ClampMagnitude(touch.position - _stickOrigin, stickRadius);
                    move = offset / stickRadius;
                    if (stickKnob) stickKnob.position = _stickOrigin + offset;
                }
                else if (touch.position.x >= Screen.width * 0.5f) fire = true;
            }

            if (stickRing)
            {
                stickRing.gameObject.SetActive(stickHeld);
                stickKnob.gameObject.SetActive(stickHeld);
                stickRing.position = _stickOrigin;
                var scale = canvas.scaleFactor; // sizes are in canvas units
                stickRing.sizeDelta = Vector2.one * stickRadius * 2f / scale;
                stickKnob.sizeDelta = Vector2.one * stickRadius * 0.8f / scale;
            }

            Move = Enabled ? move : Vector2.zero;
            Fire = Enabled && fire;
        }
    }
}
