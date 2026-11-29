using UnityEngine;

[DisallowMultipleComponent]
public class PopupHeadFollower : MonoBehaviour
{
    [Header("Follow Behaviour")]
    [SerializeField] private bool followHead = true;

    [Tooltip("How smoothly the popup follows your head (seconds). 0.12 - 0.20 feels comfortable in VR.")]
    [Range(0f, 0.5f)]
    [SerializeField] private float followSmoothTime = 0.14f;

    [Tooltip("Optional deadzone in degrees. 0 = follows every tiny head movement. 10-15 = stays steady while you glance slightly to tap X.")]
    [Range(0f, 30f)]
    [SerializeField] private float gazeDeadzoneAngle = 12f;

    [Header("5-Slot Multi-Popup Offsets")]
    [Tooltip("Horizontal (X) and Vertical (Y) distance in meters from center for popups 2..5.")]
    [SerializeField] private Vector2 slotOffset = new Vector2(0.24f, 0.16f);

    [Tooltip("Tiny forward step (meters) per slot so overlapping edges never Z-fight.")]
    [SerializeField] private float depthStagger = 0.012f;

    [Header("Placement & Pitch Limits")]
    [SerializeField] private float defaultDistance = 0.65f;
    [SerializeField] private float minDistance = 0.35f;
    [SerializeField] private float verticalOffset = -0.05f;
    [SerializeField] private Vector2 pitchYClamp = new Vector2(-0.35f, 0.30f);

    [Header("Shelf / Wall Avoidance")]
    [SerializeField] private float castRadius = 0.12f;
    [SerializeField] private float surfacePadding = 0.10f;
    [SerializeField] private float distanceSmoothTime = 0.10f;
    [SerializeField] private LayerMask obstacleLayers = ~0;

    // 5-slot pattern: Center -> Right+Down -> Left+Up -> Right+Up -> Left+Down
    private static readonly Vector2[] SlotPattern =
    {
        new Vector2( 0f,  0f),
        new Vector2( 1f, -1f),
        new Vector2(-1f,  1f),
        new Vector2( 1f,  1f),
        new Vector2(-1f, -1f),
    };

    private static readonly PopupHeadFollower[] occupiedSlots = new PopupHeadFollower[5];

    private int mySlotIndex = -1;
    private Transform playerHead;
    private Transform rigRoot;
    private Vector3 targetFollowDir;
    private Vector3 posVelocity;
    private float currentDistance;
    private float distanceVelocity;
    private bool initialized;

    private readonly RaycastHit[] hitBuffer = new RaycastHit[16];

    public void SetFollowEnabled(bool enabled)
    {
        followHead = enabled;
        if (!followHead) ReleaseSlot();
        else if (mySlotIndex == -1) ClaimNextFreeSlot();
    }

    private void OnEnable()
    {
        if (followHead) ClaimNextFreeSlot();
    }

    private void OnDisable()
    {
        ReleaseSlot();
    }

    private void Start()
    {
        ResolveHead();
        InitializePose();
    }

    private void ClaimNextFreeSlot()
    {
        if (mySlotIndex >= 0) return;

        for (int i = 0; i < occupiedSlots.Length; i++)
        {
            if (occupiedSlots[i] == null)
            {
                occupiedSlots[i] = this;
                mySlotIndex = i;
                return;
            }
        }

        // Fallback if >5 ever spawned simultaneously
        mySlotIndex = 0;
    }

    private void ReleaseSlot()
    {
        if (mySlotIndex >= 0 && mySlotIndex < occupiedSlots.Length && occupiedSlots[mySlotIndex] == this)
        {
            occupiedSlots[mySlotIndex] = null;
        }
        mySlotIndex = -1;
    }

    private void ResolveHead()
    {
        OVRCameraRig rig = FindFirstObjectByType<OVRCameraRig>();
        if (rig != null)
        {
            rigRoot = rig.transform.root;
            if (rig.centerEyeAnchor != null)
            {
                playerHead = rig.centerEyeAnchor;
                return;
            }
        }

        if (Camera.main != null)
            playerHead = Camera.main.transform;
    }

    private void InitializePose()
    {
        if (playerHead == null) return;

        targetFollowDir = GetClampedGazeDir();
        currentDistance = ComputeSafeDistance(playerHead.position, targetFollowDir);
        initialized = true;
    }

    private void LateUpdate()
    {
        if (!followHead) return;

        if (playerHead == null)
        {
            ResolveHead();
            if (playerHead == null) return;
        }

        if (!initialized) InitializePose();
        if (mySlotIndex == -1) ClaimNextFreeSlot();

        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
        if (dt <= 0f) return;

        // 1. Determine facing direction
        Vector3 gazeDir = GetClampedGazeDir();
        if (gazeDeadzoneAngle <= 0.01f || Vector3.Angle(targetFollowDir, gazeDir) > gazeDeadzoneAngle)
        {
            targetFollowDir = gazeDir;
        }

        // 2. Dynamic shelf/wall avoidance
        float desiredDistance = ComputeSafeDistance(playerHead.position, targetFollowDir);
        currentDistance = Mathf.SmoothDamp(
            currentDistance, desiredDistance, ref distanceVelocity,
            distanceSmoothTime, Mathf.Infinity, dt);

        // 3. Apply this slot's 2D offset + tiny depth stagger
        Quaternion desiredRot = Quaternion.LookRotation(targetFollowDir);
        Vector2 pattern = (mySlotIndex >= 0 && mySlotIndex < SlotPattern.Length)
            ? SlotPattern[mySlotIndex]
            : Vector2.zero;

        Vector3 rightOffset = (desiredRot * Vector3.right) * (pattern.x * slotOffset.x);
        Vector3 upOffset = (desiredRot * Vector3.up) * (pattern.y * slotOffset.y);
        Vector3 forwardStagger = targetFollowDir * (-mySlotIndex * depthStagger);

        Vector3 desiredPos = playerHead.position
                           + (targetFollowDir * currentDistance)
                           + (Vector3.up * verticalOffset)
                           + rightOffset
                           + upOffset
                           + forwardStagger;

        // 4. Move smoothly
        if (followSmoothTime <= 0.001f)
        {
            transform.SetPositionAndRotation(desiredPos, desiredRot);
        }
        else
        {
            transform.position = Vector3.SmoothDamp(
                transform.position, desiredPos, ref posVelocity,
                followSmoothTime, Mathf.Infinity, dt);

            float rotBlend = 1f - Mathf.Exp(-dt / followSmoothTime);
            transform.rotation = Quaternion.Slerp(transform.rotation, desiredRot, rotBlend);
        }
    }

    private Vector3 GetClampedGazeDir()
    {
        Vector3 fwd = playerHead.forward;
        Vector3 clamped = new Vector3(fwd.x, Mathf.Clamp(fwd.y, pitchYClamp.x, pitchYClamp.y), fwd.z);
        return clamped.sqrMagnitude > 0.0001f ? clamped.normalized : Vector3.forward;
    }

    private float ComputeSafeDistance(Vector3 origin, Vector3 dir)
    {
        int count = Physics.SphereCastNonAlloc(
            origin, castRadius, dir, hitBuffer,
            defaultDistance + castRadius, obstacleLayers, QueryTriggerInteraction.Ignore);

        float closestHit = float.PositiveInfinity;

        for (int i = 0; i < count; i++)
        {
            RaycastHit hit = hitBuffer[i];
            if (hit.distance <= 0f) continue;

            Transform hitTransform = hit.collider.transform;

            if (hitTransform.IsChildOf(transform)) continue;
            if (rigRoot != null && hitTransform.IsChildOf(rigRoot)) continue;
            if (hit.collider is CharacterController || hit.collider.CompareTag("Player")) continue;
            if (hitTransform.gameObject.layer == gameObject.layer) continue;

            Book book = hit.collider.GetComponentInParent<Book>();
            if (book != null && book.IsHeld) continue;

            if (hit.distance < closestHit)
                closestHit = hit.distance;
        }

        if (float.IsPositiveInfinity(closestHit))
            return defaultDistance;

        return Mathf.Clamp(closestHit - surfacePadding, minDistance, defaultDistance);
    }
}