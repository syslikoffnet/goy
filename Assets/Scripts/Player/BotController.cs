using Unity.Netcode;
using UnityEngine;

namespace BattlegroundX.Player
{
    /// <summary>
    /// Server-side bot brain. Movement is expressed as input vectors through
    /// <see cref="NetworkPlayerController.BotSetMove"/> (CharacterController-based),
    /// aiming through <see cref="NetworkPlayerController.BotAddLook"/> deltas and
    /// firing through <see cref="NetworkPlayerController.FireMobile"/>.
    /// Ownership stays on the host client (id 0), same as the human host.
    /// </summary>
    [DisallowMultipleComponent]
    public class BotController : NetworkBehaviour
    {
        /// <summary>Display ids for bots are NetworkObjectId + this base.</summary>
        public const ulong BotIdBase = 10_000_000ul;

        /// <summary>True when the GameObject carries a bot brain (server-only component).</summary>
        public static bool IsBot(GameObject go)
            => go != null && go.GetComponent<BotController>() != null;

        /// <summary>Display id used by kill feed / winner banner (bots never show as id 0).</summary>
        public static ulong DisplayId(NetworkObject no)
            => no != null ? BotIdBase + no.NetworkObjectId : 0ul;

        [Header("Combat")]
        public float engageRange    = 60f;
        public float aimConeDegrees = 7f;
        public float thinkInterval  = 0.35f;

        [Header("Survival")]
        public float retreatHealthFraction = 0.30f;
        public float medkitCooldown        = 10f;

        private NetworkPlayerController _pc;
        private NetworkHealth           _health;
        private PlayerInventory         _inventory;

        private readonly Vector3[] _waypoints = new Vector3[14];
        private int   _wpIndex;
        private float _nextThink, _nextFire, _nextMedkit, _nextAimJitter, _nextUnstuck;
        private float _reactionUntil = -1f;
        private float _stuckSince    = -999f;
        private Vector3 _lastPos;
        private Vector3 _aimOffset;
        private Vector3? _aimPoint;
        private bool    _sideFlip;
        private Transform _lastSeenTarget;

        // ── lifecycle ────────────────────────────────────────────────────────

        public override void OnNetworkSpawn()
        {
            if (!IsServer || !IsOwner) return;

            // Safety net: only genuine bot instances (named "Bot_*" before
            // spawn) may run the brain — a human player must never be
            // hijacked even if this component ends up on the wrong object.
            if (!name.StartsWith("Bot"))
            {
                Destroy(this);
                return;
            }

            _pc        = GetComponent<NetworkPlayerController>();
            _health    = GetComponent<NetworkHealth>();
            _inventory = GetComponent<PlayerInventory>();
            if (_pc != null) _pc.BotActivate();

            BuildWaypoints();
            _wpIndex = Random.Range(0, _waypoints.Length);
            _lastPos = transform.position;
            _sideFlip = Random.value > 0.5f;
        }

        // ── every-frame: stuck + obstacle steering (input space) ─────────────

        private void Update()
        {
            if (!IsServer || !IsOwner || _pc == null) return;

            // stuck: ordered to move but barely displacing
            Vector3 pos = transform.position;
            float moved = Vector3.Distance(pos, _lastPos);
            _lastPos = pos;

            if (moved < 0.004f)
            {
                if (_stuckSince < 0f) _stuckSince = Time.time;
                else if (Time.time - _stuckSince > 1.1f)
                {
                    _stuckSince = -999f;
                    _sideFlip = !_sideFlip;
                    _pc.MobileJump();                       // hop the blocker
                    _nextUnstuck = Time.time + 1.0f;
                }
            }
            else
            {
                _stuckSince = -999f;
            }

            // smooth continuous aim toward the last seen point
            AimStep();
        }

        // ── brain ────────────────────────────────────────────────────────────

        private void FixedUpdate()
        {
            if (!IsServer || !IsOwner || _pc == null) return;
            if (Time.time < _nextThink) return;
            _nextThink = Time.time + thinkInterval;
            Think();
        }

        private void Think()
        {
            Vector3 eye = transform.position + Vector3.up * 1.5f;
            Transform target = FindVisibleEnemy(eye);
            bool hasTarget = target != null;

            float hpFrac = _health != null ? _health.HealthRatio : 1f;
            bool lowHp   = hpFrac < retreatHealthFraction;

            if (hasTarget)
            {
                Vector3 targetPoint = target.position + Vector3.up * 1.4f;
                Vector3 toTarget    = targetPoint - eye;
                float dist          = toTarget.magnitude;

                // ── survival: heal + run ─────────────────────────────────────
                if (lowHp)
                {
                    if (_inventory != null && _inventory.Medkits.Value > 0 && Time.time > _nextMedkit)
                    {
                        _inventory.UseMedkit();
                        _nextMedkit = Time.time + medkitCooldown;
                    }
                    Vector3 away = (transform.position - target.position).normalized;
                    MoveToward(Steer(away, eye), true);
                    _aimPoint = null;                        // fleeing: no aim, no fire
                    return;
                }

                // ── positioning: ring around the target ──────────────────────
                Vector3 flatTo = target.position - transform.position; flatTo.y = 0f;
                float flatDist = flatTo.magnitude;
                Vector3 moveDir;
                if (flatDist < 10f)
                    moveDir = -flatTo.normalized;                       // back off
                else if (flatDist > engageRange * 0.8f)
                    moveDir = flatTo.normalized;                        // close in
                else
                {
                    _sideFlip = ((int)(Time.time / 2.5f)) % 2 == 0;     // alternate strafe
                    Vector3 tangent = Vector3.Cross(Vector3.up, flatTo.normalized)
                                      * (_sideFlip ? 1f : -1f);
                    moveDir = (tangent * 0.85f + flatTo.normalized * 0.35f).normalized;
                }

                MoveToward(Steer(moveDir, eye), false);
                _aimPoint = targetPoint;                   // aim every frame in Update

                // ── fire: reaction delay + LOS + aim cone ────────────────────
                bool ready = Time.time >= _reactionUntil;
                Vector3 flatFwd = transform.forward; flatFwd.y = 0f;
                float angle = Vector3.Angle(flatFwd, flatTo.normalized);
                if (ready && angle <= aimConeDegrees && HasLineOfSight(target, eye))
                {
                    if (Time.time >= _nextFire)
                    {
                        _pc.FireMobile();
                        _nextFire = Time.time + 0.25f;
                    }
                }
            }
            else
            {
                // ── wander / loot bias ───────────────────────────────────────
                Vector3? loot = FindNearestLoot(45f);
                Vector3 goal;
                if (loot.HasValue)
                {
                    goal = loot.Value;
                }
                else
                {
                    if (Vector3.Distance(transform.position, _waypoints[_wpIndex]) < 3f)
                        _wpIndex = (_wpIndex + 1 + Random.Range(0, 3)) % _waypoints.Length;
                    goal = _waypoints[_wpIndex];
                }

                Vector3 toGoal = goal - transform.position; toGoal.y = 0f;
                if (toGoal.sqrMagnitude > 1f)
                    MoveToward(Steer(toGoal.normalized, eye), false);
                else
                    _pc.BotSetMove(Vector2.zero);
                _aimPoint = null;
            }
        }

        // ── movement: steer around obstacles, emit input vector ──────────────

        private Vector3 Steer(Vector3 dir, Vector3 eye)
        {
            dir.y = 0f;
            if (dir.sqrMagnitude < 0.0001f) return Vector3.forward;
            dir.Normalize();

            // forward obstacle → deflect sideways for a bit
            if (Physics.Raycast(eye, dir, out var hit, 3f))
            {
                if (Time.time > _nextUnstuck)
                {
                    _sideFlip = !_sideFlip;
                    _nextUnstuck = Time.time + 1.2f;
                }
                Vector3 side = Vector3.Cross(Vector3.up, dir) * (_sideFlip ? 1f : -1f);
                dir = (dir * 0.25f + side * 0.9f).normalized;
                // if STILL pointing into it, just slide along
                if (Physics.Raycast(eye, dir, out var hit2, 2.2f))
                    dir = Vector3.Cross(Vector3.up, hit2.normal).normalized * (_sideFlip ? 1f : -1f);
            }
            return dir;
        }

        private void MoveToward(Vector3 worldDir, bool sprint)
        {
            Vector3 local = transform.InverseTransformDirection(worldDir); // x=right z=fwd
            Vector2 input = new Vector2(local.x, local.z);
            if (sprint) input = input.normalized * 0.95f; // max magnitude → run
            _pc.BotSetMove(Vector2.ClampMagnitude(input, 1f));
        }

        // ── aiming: smooth per-frame yaw/pitch deltas in mouse style ─────────

        private void AimStep()
        {
            if (_aimPoint == null || _pc == null) return;

            Vector3 eye = transform.position + Vector3.up * 1.5f;
            Vector3 dir = _aimPoint.Value - eye;
            if (dir.sqrMagnitude < 0.0001f) return;

            if (Time.time > _nextAimJitter)
            {
                float spread = Mathf.Clamp(dir.magnitude * 0.012f, 0.10f, 0.8f);
                _aimOffset = Random.insideUnitSphere * spread;
                _nextAimJitter = Time.time + Random.Range(0.22f, 0.4f);
            }
            dir += _aimOffset;

            // yaw: ApplyLook rotates +delta.x around up
            float yawTarget   = Mathf.Atan2(dir.x, dir.z) * Mathf.Rad2Deg;
            float yawDelta    = Mathf.DeltaAngle(transform.eulerAngles.y, yawTarget);

            // pitch: ApplyLook does _pitch -= delta.y; positive _pitch looks DOWN
            float horizontal  = new Vector2(dir.x, dir.z).magnitude;
            float pitchTarget = Mathf.Atan2(-dir.y, horizontal) * Mathf.Rad2Deg;
            float pitchDelta  = _pc.LookPitch - pitchTarget;

            float maxYawStep   = 300f * Time.deltaTime;
            float maxPitchStep = 200f * Time.deltaTime;
            _pc.BotAddLook(new Vector2(
                Mathf.Clamp(yawDelta,   -maxYawStep,   maxYawStep),
                Mathf.Clamp(pitchDelta, -maxPitchStep, maxPitchStep)));
        }

        // ── perception ───────────────────────────────────────────────────────

        private Transform FindVisibleEnemy(Vector3 eye)
        {
            var all = Object.FindObjectsByType<NetworkPlayerController>(FindObjectsSortMode.None);
            Transform best = null;
            float bestDist = float.MaxValue;

            foreach (var p in all)
            {
                if (p == null || p.gameObject == gameObject) continue;
                Vector3 tp = p.transform.position + Vector3.up * 1.4f;
                Vector3 to = tp - eye;
                float dist = to.magnitude;
                if (dist > engageRange || dist >= bestDist) continue;
                if (Physics.Raycast(eye, to.normalized, out var hit, dist + 1f) &&
                    hit.transform.root == p.transform.root)
                {
                    best = p.transform;
                    bestDist = dist;
                }
            }

            if (best != null && best != _lastSeenTarget)
                _reactionUntil = Time.time + Random.Range(0.15f, 0.45f); // fresh sighting
            _lastSeenTarget = best;
            return best;
        }

        private bool HasLineOfSight(Transform target, Vector3 eye)
        {
            if (target == null) return false;
            Vector3 tp  = target.position + Vector3.up * 1.4f;
            Vector3 dir = tp - eye;
            if (Physics.Raycast(eye, dir.normalized, out var hit, dir.magnitude + 1f))
                return hit.transform.root == target.root;
            return true;
        }

        private Vector3? FindNearestLoot(float maxRange)
        {
            var pickups = Object.FindObjectsByType<NetworkLootPickup>(FindObjectsSortMode.None);
            Vector3? best = null;
            float bestDist = maxRange;
            foreach (var l in pickups)
            {
                if (l == null) continue;
                float d = Vector3.Distance(transform.position, l.transform.position);
                if (d < bestDist) { bestDist = d; best = l.transform.position; }
            }
            return best;
        }

        // ── waypoints: named-zone outskirts (±80) + scattered map points ─────

        private void BuildWaypoints()
        {
            var rng = new System.Random(4242);
            for (int i = 0; i < _waypoints.Length; i++)
            {
                if (i < 6)
                {
                    float sx = (i % 2 == 0) ? 1f : -1f;
                    float sz = (i < 3) ? 1f : -1f;
                    _waypoints[i] = new Vector3(
                        sx * 80f + (float)(rng.NextDouble() * 30.0 - 15.0), 0f,
                        sz * 80f + (float)(rng.NextDouble() * 30.0 - 15.0));
                }
                else
                {
                    _waypoints[i] = new Vector3(
                        (float)(rng.NextDouble() * 280.0 - 140.0), 0f,
                        (float)(rng.NextDouble() * 280.0 - 140.0));
                }
            }
        }
    }
}
