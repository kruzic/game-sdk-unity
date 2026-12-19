using UnityEngine;

namespace Kruzic.Samples.Tanks
{
    // Looks down at the local tank from a fixed angle; pulls back on tall (portrait) screens
    public class TanksCamera : MonoBehaviour
    {
        static Transform _target;
        public static void Follow(Transform target) => _target = target;

        void LateUpdate()
        {
            var focus = _target && _target.gameObject.activeInHierarchy ? _target.position : Vector3.zero;
            var distance = _target ? 32f : 55f;
            if (Screen.height > Screen.width) distance *= 1.6f;
            var wanted = focus + new Vector3(0f, 0.8f, -0.6f) * distance;
            var t = 1f - Mathf.Exp(-6f * Time.deltaTime);
            transform.position = Vector3.Lerp(transform.position, wanted, t);
            transform.rotation = Quaternion.LookRotation(focus - wanted);
        }
    }
}
