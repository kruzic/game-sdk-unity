using System.Collections;
using Unity.Netcode;
using UnityEngine;

namespace Kruzic.Samples.Tanks
{
    // One player's tank. The owner drives it and writes its position; everyone else smooths
    // toward it. Hits, health and kills are decided by the Netcode host.
    [RequireComponent(typeof(CharacterController))]
    public class Tank : NetworkBehaviour
    {
        public const int MaxHealth = 5;
        static readonly Color[] Colors =
        {
            new Color(0.35f, 0.65f, 1f), new Color(1f, 0.45f, 0.35f),
            new Color(0.45f, 0.9f, 0.45f), new Color(1f, 0.85f, 0.3f),
        };

        public Transform projectileMount;
        public TextMesh healthBar;
        public float speed = 10f;
        public float turnSpeed = 220f;
        public float fireCooldown = 0.4f;

        readonly NetworkVariable<Vector3> _position = new NetworkVariable<Vector3>(
            default, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        readonly NetworkVariable<float> _yaw = new NetworkVariable<float>(
            0f, NetworkVariableReadPermission.Everyone, NetworkVariableWritePermission.Owner);
        public readonly NetworkVariable<int> Health = new NetworkVariable<int>(MaxHealth);
        public readonly NetworkVariable<int> Kills = new NetworkVariable<int>(0);

        public static Tank Local { get; private set; }
        public bool Alive => Health.Value > 0;

        CharacterController _controller;
        Animator _animator;
        Renderer[] _renderers;
        float _nextFire;
        bool _placed;

        void Awake()
        {
            _controller = GetComponent<CharacterController>();
            _animator = GetComponentInChildren<Animator>();
            _renderers = GetComponentsInChildren<Renderer>();
        }

        public override void OnNetworkSpawn()
        {
            name = $"Tank {OwnerClientId}";
            var tint = new MaterialPropertyBlock();
            tint.SetColor("_Color", Colors[OwnerClientId % (ulong)Colors.Length]);
            foreach (var r in _renderers)
                if (!(r is MeshRenderer && r.GetComponent<TextMesh>())) r.SetPropertyBlock(tint);

            Health.OnValueChanged += OnHealthChanged;
            OnHealthChanged(MaxHealth, Health.Value);

            if (IsOwner)
            {
                Local = this;
                Teleport(TanksArena.SpawnPoint((int)OwnerClientId));
                TanksCamera.Follow(transform);
            }
        }

        public override void OnNetworkDespawn()
        {
            Health.OnValueChanged -= OnHealthChanged;
            if (Local == this) Local = null;
        }

        void Snap()
        {
            transform.SetPositionAndRotation(_position.Value, Quaternion.Euler(0, _yaw.Value, 0));
            _placed = true;
        }

        void Teleport(Pose pose)
        {
            _controller.enabled = false;
            transform.SetPositionAndRotation(pose.position, pose.rotation);
            _controller.enabled = true;
            _position.Value = pose.position;
            _yaw.Value = pose.rotation.eulerAngles.y;
        }

        void Update()
        {
            healthBar.text = new string('-', Mathf.Max(Health.Value, 0));
            if (Camera.main) healthBar.transform.rotation = Camera.main.transform.rotation;
            if (!IsSpawned) return;

            if (IsOwner) Drive();
            // Jump on the first position (or a respawn far away) instead of sliding across the map
            else if (!_placed && _position.Value != Vector3.zero || (transform.position - _position.Value).sqrMagnitude > 64f) Snap();
            else if (_placed)
            {
                var t = 1f - Mathf.Exp(-15f * Time.deltaTime);
                transform.position = Vector3.Lerp(transform.position, _position.Value, t);
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.Euler(0, _yaw.Value, 0), t);
            }
        }

        void Drive()
        {
            if (!Alive) return;
            // Steer toward the stick or key direction, on screen axes (the camera never turns)
            var input = Vector2.ClampMagnitude(TanksInput.Move, 1f);
            var moving = input.sqrMagnitude > 0.01f;
            if (moving)
            {
                var target = Quaternion.LookRotation(new Vector3(input.x, 0, input.y));
                transform.rotation = Quaternion.RotateTowards(transform.rotation, target, turnSpeed * Time.deltaTime);
                // Only drive once roughly facing the way the player pushes
                var facing = Mathf.Clamp01(Vector3.Dot(transform.forward, target * Vector3.forward));
                _controller.Move(transform.forward * (speed * input.magnitude * facing * Time.deltaTime));
                var p = transform.position;
                if (p.y != 0f) { _controller.enabled = false; transform.position = new Vector3(p.x, 0, p.z); _controller.enabled = true; }
            }
            if (_animator) _animator.SetBool("Moving", moving);

            if ((transform.position - _position.Value).sqrMagnitude > 0.0001f) _position.Value = transform.position;
            if (Mathf.Abs(Mathf.DeltaAngle(transform.eulerAngles.y, _yaw.Value)) > 0.5f) _yaw.Value = transform.eulerAngles.y;

            if (TanksInput.Fire && Time.time >= _nextFire)
            {
                _nextFire = Time.time + fireCooldown;
                FireServerRpc(projectileMount.position, transform.forward);
            }
        }

        [ServerRpc]
        void FireServerRpc(Vector3 from, Vector3 direction)
        {
            if (!Alive) return;
            FiredClientRpc(from, direction.normalized);
        }

        // Every machine flies its own copy of the shell; only the host's copy deals damage
        [ClientRpc]
        void FiredClientRpc(Vector3 from, Vector3 direction)
        {
            TanksGame.Instance.SpawnShell(this, from, direction);
        }

        // Host only: a shell fired by `shooter` hit this tank
        public void Hit(Tank shooter)
        {
            if (!IsServer || !Alive) return;
            Health.Value--;
            if (Alive) return;
            if (shooter) shooter.Kills.Value++;
            StartCoroutine(Respawn());
        }

        IEnumerator Respawn()
        {
            yield return new WaitForSeconds(3f);
            Health.Value = MaxHealth;
            RespawnClientRpc(Random.Range(0, 4));
        }

        [ClientRpc]
        void RespawnClientRpc(int spawn)
        {
            if (IsOwner) Teleport(TanksArena.SpawnPoint(spawn));
        }

        void OnHealthChanged(int before, int now)
        {
            var alive = now > 0;
            foreach (var r in _renderers) r.enabled = alive;
            if (before > 0 && !alive) TanksGame.Instance.Explode(transform.position);
            _controller.enabled = alive; // dead tanks don't stop shells
        }
    }
}
