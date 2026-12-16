using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Server-side bot brain. Added at runtime on the server's instance of a
/// player object when the match starts — it never exists on client copies.
/// Drives NetworkPlayerController through the same hooks mobile input uses
/// (BotSetMove / BotAddLook / FireMobile / MobileJump).
/// </summary>
public class BotController : MonoBehaviour
{
    public const ulong BotIdBase = 10_000_000UL;

    public static bool IsBot(GameObject go) => go != null && go.GetComponent<BotController>() != null;
    public static ulong DisplayId(NetworkObject no) => BotIdBase + no.NetworkObjectId;

    private NetworkPlayerController _pc;
    private NetworkHealth           _health;

    private float                  _targetRefresh;
    private NetworkPlayerController _target;
    private Vector3                _wanderTarget;
    private float                  _wanderNext;
    private int                    _strafeSign = 1;
    private float                  _strafeFlip;
    private float                  _jumpNext;

    private void Awake()
    {
        _pc     = GetComponent<NetworkPlayerController>();
        _health = GetComponent<NetworkHealth>();
        _pc?.BotActivate();
        _wanderNext = Time.time + Random.Range(1f, 3f);
    }

    private void Update()
    {
        if (_pc == null) return;
        var nm = NetworkManager.Singleton;
        if (nm == null || !nm.IsServer || !nm.IsListening) return;

        if (_health != null && !_health.IsAlive) { _pc.BotSetMove(Vector2.zero); return; }

        var match = NetworkMatchManager.Instance;
        if (match == null || match.Phase.Value != MatchPhase.InProgress)
        { _pc.BotSetMove(Vector2.zero); return; }

        float now = Time.time;
        if (now >= _targetRefresh)
        {
            _target = FindTarget();
            _targetRefresh = now + 0.15f;
        }

        Think(now);
    }

    private NetworkPlayerController FindTarget()
    {
        NetworkPlayerController best = null;
        float bestDist = 80f;
        Vector3 pos = transform.position;
        foreach (var pc in FindObjectsOfType<NetworkPlayerController>())
        {
            if (pc == null || pc.gameObject == gameObject) continue;
            var hp = pc.GetComponent<NetworkHealth>();
            if (hp == null || !hp.IsAlive) continue;
            float d = Vector3.Distance(pos, pc.transform.position);
            if (d < bestDist) { bestDist = d; best = pc; }
        }
        return best;
    }

    private void Think(float now)
    {
        Vector3 pos = transform.position;
        var zone = NetworkSafeZone.Instance;
        bool outsideZone = zone != null && Vector3.Distance(
            new Vector3(pos.x, 0f, pos.z),
            new Vector3(zone.ZoneCenter.x, 0f, zone.ZoneCenter.z)) > zone.CurrentRadius.Value * 0.92f;

        float range = _target != null
            ? Vector3.Distance(pos, _target.transform.position) : float.MaxValue;

        // --- pick destination ---
        Vector3 dest;
        if (outsideZone && zone != null)
        {
            dest = zone.ZoneCenter;
        }
        else if (_target != null)
        {
            Vector3 flat = _target.transform.position - pos;
            flat.y = 0f;
            Vector3 dir = flat.sqrMagnitude > 0.01f ? flat.normalized : transform.forward;
            if (range > 18f)        dest = pos + dir * 12f;          // close in
            else if (range < 9f)    dest = pos - dir * 12f;          // keep distance
            else                                          // strafe
            {
                if (now > _strafeFlip)
                {
                    _strafeSign = -_strafeSign;
                    _strafeFlip  = now + Random.Range(1.5f, 3f);
                }
                dest = pos + Vector3.Cross(Vector3.up, dir) * (8f * _strafeSign);
            }
        }
        else
        {
            if (now > _wanderNext || Vector3.Distance(pos, _wanderTarget) < 3f)
            {
                Vector3 c = zone != null ? zone.ZoneCenter : Vector3.zero;
                float r = zone != null ? zone.CurrentRadius.Value * 0.7f : 60f;
                Vector2 rnd = Random.insideUnitCircle * r;
                _wanderTarget = c + new Vector3(rnd.x, 0f, rnd.y);
                _wanderNext = now + Random.Range(5f, 9f);
            }
            dest = _wanderTarget;
        }

        // --- move (local-space vector) ---
        Vector3 toDest = dest - pos;
        toDest.y = 0f;
        Vector2 move = Vector2.zero;
        if (toDest.sqrMagnitude > 0.36f)
        {
            Vector3 local = transform.InverseTransformDirection(toDest.normalized);
            move = Vector2.ClampMagnitude(new Vector2(local.x, local.z), 1f);
        }
        _pc.BotSetMove(move);

        if (now > _jumpNext && move.sqrMagnitude > 0.5f && Random.value < 0.015f)
        {
            _pc.MobileJump();
            _jumpNext = now + 2.5f;
        }

        // --- look / aim ---
        Vector3 aimPoint = _target != null
            ? _target.transform.position + Vector3.up * 1.3f
            : dest + Vector3.up * 1.3f;
        Vector3 eye   = pos + Vector3.up * 1.5f;
        Vector3 to    = aimPoint - eye;
        float wantYaw   = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
        float yawError  = Mathf.DeltaAngle(transform.eulerAngles.y, wantYaw);
        float horiz     = new Vector2(to.x, to.z).magnitude;
        float wantPitch = -Mathf.Atan2(to.y, horiz) * Mathf.Rad2Deg;

        float maxTurn   = 160f * Time.deltaTime;
        float yawStep   = Mathf.Clamp(yawError, -maxTurn, maxTurn);
        float pitchStep = Mathf.Clamp(_pc.LookPitch - wantPitch,
                                      -100f * Time.deltaTime, 100f * Time.deltaTime);
        _pc.BotAddLook(new Vector2(yawStep, pitchStep));

        // --- fire when on target with line of sight ---
        if (_target != null && range < 50f && Mathf.Abs(yawError) < 7f)
        {
            var cam = _pc.PlayerCamera;
            if (cam != null)
            {
                Vector3 origin = cam.transform.position;
                Vector3 dir = (aimPoint - origin).normalized;
                if (Physics.Raycast(origin, dir, out RaycastHit hit, range + 3f) &&
                    hit.collider.GetComponentInParent<NetworkHealth>() ==
                    _target.GetComponent<NetworkHealth>())
                {
                    _pc.FireMobile();
                }
            }
        }
    }
}
