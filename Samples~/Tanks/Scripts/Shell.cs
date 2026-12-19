using UnityEngine;

namespace Kruzic.Samples.Tanks
{
    // A shell flies straight until it hits something. Only the Netcode host's copy deals damage.
    public class Shell : MonoBehaviour
    {
        public Tank shooter;
        public bool dealsDamage;
        public Vector3 velocity;

        void Start() => Destroy(gameObject, 2f);

        void Update() => transform.position += velocity * Time.deltaTime;

        void OnTriggerEnter(Collider other)
        {
            var tank = other.GetComponentInParent<Tank>();
            if (tank == shooter) return;
            if (tank && dealsDamage) tank.Hit(shooter);
            Destroy(gameObject);
        }
    }
}
