using UnityEngine;
using UnityEngine.InputSystem;
#if UNITY_EDITOR
using UnityEditor;
#endif

[RequireComponent(typeof(CharacterController))]
[RequireComponent(typeof(SoldierAnimations))]
public class SoldierTPSController : MonoBehaviour
{
    public bool rotateToCameraWhenAiming = true;
    public Transform cameraTransform, gunMuzzle;
    public GameObject bulletPrefab;
    public float bulletScale = 0.03f, bulletSpeed = 160f, moveSpeed = 3.5f, sprintSpeed = 6.5f, crouchSpeed = 1.8f, aimMoveSpeed = 2.0f, coverMoveSpeed = 2.2f, coverDetectRange = 1.25f, peekStepDistance = 0.28f, turnSpeed = 12f, aimTurnSpeed = 20f, gravity = -9.81f, shootRange = 100f, backShootMaxDistance = 3.5f, fireCooldown = 0.2f;
    public Vector3 bulletModelRotationOffset = new Vector3(90f, 0f, 0f);
    public string targetTag = "Enemy";
    [Range(0f, 1f)] public float headshotTopFraction = 0.08f, critChance = 0.25f;
    public Color bodyHitColor = Color.red, headshotColor = Color.yellow, critHitColor = Color.cyan, bloodParticleColor = new Color(0.75f, 0.02f, 0.02f, 1f);

    private CharacterController controller;
    private SoldierAnimations anim;
    private Camera mainCam;
    private TPSCamera tpsCamera;
    private float verticalVelocity, nextFireTime, defaultHeight, tempShootAimTimer;
    private Material particleMat, bloodMarkMat;
    private bool isCrouching, isInCover;
    private Vector3 coverNormal, defaultCenter, coverAnchorPos;
    private Vector2 currentPeekOffset;

#if UNITY_EDITOR
    void Reset() => AutoAssignReferences();
    void OnValidate() { if (!bulletPrefab || !gunMuzzle) AutoAssignReferences(); }

    private void AutoAssignReferences()
    {
        if (!bulletPrefab)
        {
            string[] guids = AssetDatabase.FindAssets("bullet_9_mm");
            if (guids.Length > 0) bulletPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guids[0]));
        }
        if (!gunMuzzle)
            foreach (Transform t in GetComponentsInChildren<Transform>(true))
                if (t.name == "GunMuzzle") { gunMuzzle = t; break; }
    }
#endif

    void Start()
    {
        controller = GetComponent<CharacterController>();
        anim = GetComponent<SoldierAnimations>();
        defaultHeight = controller.height;
        defaultCenter = controller.center;

        if (!cameraTransform && Camera.main) cameraTransform = Camera.main.transform;
        if (cameraTransform)
        {
            mainCam = cameraTransform.GetComponent<Camera>();
            tpsCamera = cameraTransform.GetComponent<TPSCamera>();
        }
        if (!gunMuzzle)
        {
            foreach (Transform t in GetComponentsInChildren<Transform>(true))
            {
                if (t.name.ToLower().Contains("gun") && t != transform)
                {
                    var muzzle = new GameObject("GunMuzzle");
                    muzzle.transform.SetParent(t, false);
                    muzzle.transform.localPosition = new Vector3(0f, 0.08f, 0.22f);
                    gunMuzzle = muzzle.transform;
                    break;
                }
            }
        }
        particleMat = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Particles/Standard Unlit") ?? Shader.Find("Sprites/Default"));
        bloodMarkMat = CreateBloodMarkMaterial();
    }

    void Update()
    {
        if (Keyboard.current == null) return;
        if (controller.isGrounded && verticalVelocity < 0f) verticalVelocity = -2f;
        verticalVelocity += gravity * Time.deltaTime;

        if (tempShootAimTimer > 0f) tempShootAimTimer -= Time.deltaTime;
        bool rightClickHeld = (Mouse.current != null && Mouse.current.rightButton.isPressed) || tempShootAimTimer > 0f;
        bool shiftHeld = Keyboard.current.leftShiftKey.isPressed;

        if (Keyboard.current.cKey.wasPressedThisFrame)
        {
            if (isInCover || isCrouching) { isInCover = false; isCrouching = false; currentPeekOffset = Vector2.zero; }
            else if (!TryEnterCover()) isCrouching = true;
        }

        if (shiftHeld && !rightClickHeld) { isInCover = false; isCrouching = false; currentPeekOffset = Vector2.zero; }

        if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame && Time.time >= nextFireTime)
        {
            nextFireTime = Time.time + fireCooldown;
            if (isInCover && !rightClickHeld)
            {
                tempShootAimTimer = 0.28f;
                rightClickHeld = true;
            }
            Shoot(rightClickHeld);
        }

        float h = (Keyboard.current.dKey.isPressed ? 1f : 0f) - (Keyboard.current.aKey.isPressed ? 1f : 0f);
        float v = (Keyboard.current.wKey.isPressed ? 1f : 0f) - (Keyboard.current.sKey.isPressed ? 1f : 0f);
        Vector3 camForward = Vector3.ProjectOnPlane(cameraTransform.forward, Vector3.up).normalized;
        Vector3 camRight = Vector3.ProjectOnPlane(cameraTransform.right, Vector3.up).normalized;

        if (isInCover) { HandleCoverMovement(h, rightClickHeld, camForward); return; }

        Vector2 wallAvoidPeek = Vector2.zero;
        if (rightClickHeld) wallAvoidPeek = ComputeFreePeekOffset(camForward);
        currentPeekOffset = Vector2.Lerp(currentPeekOffset, wallAvoidPeek, 12f * Time.deltaTime);

        bool lowered = isCrouching && currentPeekOffset.y < 0.5f;
        anim.isAiming = rightClickHeld;
        anim.isCrouching = lowered;
        anim.coverPeekOffset = currentPeekOffset;

        float footOffset = defaultCenter.y - defaultHeight * 0.5f;
        controller.height = Mathf.Lerp(controller.height, lowered ? defaultHeight * 0.6f : defaultHeight, 12f * Time.deltaTime);
        controller.center = new Vector3(defaultCenter.x, footOffset + controller.height * 0.5f, defaultCenter.z);

        Vector3 moveDir = (camForward * v + camRight * h).normalized;
        bool isMoving = moveDir.magnitude >= 0.1f;
        bool isSprinting = isMoving && shiftHeld && !rightClickHeld && !isCrouching;

        anim.moveState = !isMoving ? 0f : (isSprinting ? 2f : 1f);
        float currentSpeed = isCrouching ? crouchSpeed : (rightClickHeld ? aimMoveSpeed : (isSprinting ? sprintSpeed : moveSpeed));

        if (rightClickHeld && rotateToCameraWhenAiming && camForward.sqrMagnitude > 0.01f)
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(camForward), aimTurnSpeed * Time.deltaTime);
        else if (isMoving)
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(moveDir), turnSpeed * Time.deltaTime);

        controller.Move(((moveDir * currentSpeed) + (Vector3.up * verticalVelocity)) * Time.deltaTime);
    }

    private bool IsLineClear(Vector3 origin, Vector3 dir, float dist)
    {
        foreach (RaycastHit hit in Physics.RaycastAll(origin, dir, dist))
        {
            if (hit.transform == transform || hit.transform.IsChildOf(transform) || hit.collider.CompareTag(targetTag)) continue;
            return false;
        }
        return true;
    }

    private Vector2 ComputeFreePeekOffset(Vector3 aimDir)
    {
        float checkHeight = isCrouching ? 0.95f : 1.45f;
        Vector3 chestOrigin = transform.position + Vector3.up * checkHeight;
        if (IsLineClear(chestOrigin, aimDir, 1.0f)) return Vector2.zero;

        Vector3 right = Vector3.Cross(Vector3.up, aimDir).normalized;
        if (IsLineClear(chestOrigin + right * peekStepDistance, aimDir, 1.1f)) return new Vector2(1f, 0f);
        if (IsLineClear(chestOrigin - right * peekStepDistance, aimDir, 1.1f)) return new Vector2(-1f, 0f);
        if (isCrouching && IsLineClear(transform.position + Vector3.up * 1.55f, aimDir, 1.1f)) return new Vector2(0f, 1f);
        return Vector2.zero;
    }

    private bool FindWallAt(Vector3 checkOrigin, Vector3 normalHint, out RaycastHit bestHit)
    {
        bestHit = default;
        float bestDist = coverDetectRange + 0.55f;
        bool found = false;
        Vector3 wallRight = Vector3.Cross(Vector3.up, normalHint).normalized;
        Vector3[] offsets = { Vector3.zero, wallRight * 0.25f, -wallRight * 0.25f };

        foreach (Vector3 off in offsets)
        {
            if (Physics.Raycast(checkOrigin + off, -normalHint, out RaycastHit hit, bestDist))
            {
                if (hit.transform == transform || hit.transform.IsChildOf(transform) || hit.collider.CompareTag(targetTag) || Mathf.Abs(hit.normal.y) > 0.3f) continue;
                if (hit.distance < bestDist) { bestDist = hit.distance; bestHit = hit; found = true; }
            }
        }
        return found;
    }

    private bool TryEnterCover()
    {
        Vector3 origin = transform.position + Vector3.up * 0.6f;
        float closestDist = coverDetectRange;
        RaycastHit bestHit = default;
        bool found = false;

        for (int i = 0; i < 16; i++)
        {
            Vector3 dir = Quaternion.Euler(0f, i * 22.5f, 0f) * Vector3.forward;
            if (Physics.Raycast(origin, dir, out RaycastHit hit, coverDetectRange))
            {
                if (hit.transform == transform || hit.transform.IsChildOf(transform) || hit.collider.CompareTag(targetTag) || Mathf.Abs(hit.normal.y) > 0.3f) continue;
                if (hit.distance < closestDist) { closestDist = hit.distance; bestHit = hit; found = true; }
            }
        }

        if (!found) return false;
        isInCover = true;
        isCrouching = true;
        coverNormal = Vector3.ProjectOnPlane(bestHit.normal, Vector3.up).normalized;
        coverAnchorPos = bestHit.point + coverNormal * (controller.radius + 0.22f);

        if (Physics.Raycast(coverAnchorPos + Vector3.up * 0.5f, Vector3.down, out RaycastHit groundHit, 2.5f))
            coverAnchorPos.y = groundHit.point.y;
        else
            coverAnchorPos.y = transform.position.y;

        currentPeekOffset = Vector2.zero;
        controller.enabled = false;
        transform.position = coverAnchorPos;
        controller.enabled = true;
        return true;
    }

    private void HandleCoverMovement(float h, bool rightClickHeld, Vector3 camForward)
    {
        Vector3 wallCheckOrigin = coverAnchorPos + Vector3.up * 0.6f;
        if (FindWallAt(wallCheckOrigin, coverNormal, out RaycastHit wallHit))
        {
            coverNormal = Vector3.Lerp(coverNormal, Vector3.ProjectOnPlane(wallHit.normal, Vector3.up).normalized, 16f * Time.deltaTime).normalized;
            Vector3 idealAnchor = wallHit.point + coverNormal * (controller.radius + 0.22f);
            coverAnchorPos.x = Mathf.Lerp(coverAnchorPos.x, idealAnchor.x, 16f * Time.deltaTime);
            coverAnchorPos.z = Mathf.Lerp(coverAnchorPos.z, idealAnchor.z, 16f * Time.deltaTime);
        }

        Vector3 wallRight = Vector3.Cross(Vector3.up, coverNormal).normalized;
        Vector3 desiredPeek = Vector2.zero;

        if (rightClickHeld)
        {
            Vector3 aimDir = camForward.sqrMagnitude > 0.01f ? camForward : -coverNormal;
            Vector3 crouchChest = coverAnchorPos + Vector3.up * 0.95f;
            Vector3 standChest = coverAnchorPos + Vector3.up * 1.55f;

            bool rightOpen = IsLineClear(crouchChest + wallRight * peekStepDistance, aimDir, 1.2f);
            bool leftOpen = IsLineClear(crouchChest - wallRight * peekStepDistance, aimDir, 1.2f);
            bool topOpen = IsLineClear(standChest, aimDir, 1.2f);

            if (rightOpen && !leftOpen) desiredPeek = new Vector2(1f, 0f);
            else if (leftOpen && !rightOpen) desiredPeek = new Vector2(-1f, 0f);
            else if (rightOpen && leftOpen) desiredPeek = new Vector2(Vector3.Dot(aimDir, wallRight) >= 0f ? 1f : -1f, 0f);
            else if (topOpen) desiredPeek = new Vector2(0f, 1f);
            else desiredPeek = new Vector2(0f, 1f);
        }
        else if (Mathf.Abs(h) > 0.1f)
        {
            Vector3 slideStep = wallRight * (h * coverMoveSpeed * Time.deltaTime);
            Vector3 edgeProbe = wallCheckOrigin + slideStep + wallRight * (Mathf.Sign(h) * 0.28f);
            if (Physics.Raycast(edgeProbe, -coverNormal, out RaycastHit edgeHit, coverDetectRange + 0.45f) && Mathf.Abs(edgeHit.normal.y) <= 0.3f)
            {
                coverAnchorPos += slideStep;
            }
        }

        currentPeekOffset = Vector2.Lerp(currentPeekOffset, desiredPeek, 12f * Time.deltaTime);
        bool lowered = !rightClickHeld || currentPeekOffset.y < 0.45f;

        anim.isAiming = rightClickHeld;
        anim.isCrouching = lowered;
        anim.coverPeekOffset = currentPeekOffset;

        float footOffset = defaultCenter.y - defaultHeight * 0.5f;
        controller.height = Mathf.Lerp(controller.height, lowered ? defaultHeight * 0.6f : defaultHeight, 12f * Time.deltaTime);
        controller.center = new Vector3(defaultCenter.x, footOffset + controller.height * 0.5f, defaultCenter.z);

        bool sliding = !rightClickHeld && Mathf.Abs(h) > 0.1f;
        anim.moveState = sliding ? 1f : 0f;

        Vector3 targetLook = (rightClickHeld && rotateToCameraWhenAiming && camForward.sqrMagnitude > 0.01f) ? camForward : coverNormal;
        if (targetLook.sqrMagnitude > 0.01f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(targetLook), (rightClickHeld ? aimTurnSpeed : turnSpeed) * Time.deltaTime);

        Vector3 targetPos = coverAnchorPos + wallRight * (currentPeekOffset.x * peekStepDistance) - coverNormal * (currentPeekOffset.sqrMagnitude > 0.1f ? 0.04f : 0f);
        Vector3 delta = targetPos - transform.position;
        delta.y = -9.81f * Time.deltaTime;
        controller.Move(delta);
    }

    private void Shoot(bool forceSidePeek)
    {
        Ray camRay = mainCam ? mainCam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f)) : new Ray(cameraTransform.position, cameraTransform.forward);
        Vector3 aimTargetPoint = camRay.origin + camRay.direction * shootRange;
        bool isBackShot = false;

        RaycastHit[] camHits = Physics.RaycastAll(camRay, shootRange);
        System.Array.Sort(camHits, (a, b) => a.distance.CompareTo(b.distance));
        foreach (RaycastHit hit in camHits)
        {
            if (hit.transform == transform || hit.transform.IsChildOf(transform)) continue;

            bool behindSoldier = Vector3.Dot(Vector3.ProjectOnPlane(hit.point - transform.position, Vector3.up), transform.forward) < -0.05f;
            if (behindSoldier && Vector3.Distance(transform.position, hit.point) > backShootMaxDistance) continue;
            if (!behindSoldier && Vector3.Dot(hit.point - transform.position, camRay.direction) <= 0.25f) continue;

            aimTargetPoint = hit.point;
            isBackShot = behindSoldier;
            break;
        }

        Vector3 spawnPos;
        if (isBackShot)
        {
            anim.PlayBackShoot();
            spawnPos = transform.position + Vector3.up * 1.65f + transform.right * 0.25f - transform.forward * 0.15f;
        }
        else
        {
            anim.PlayShoot();
            if (rotateToCameraWhenAiming)
            {
                Vector3 flatForward = Vector3.ProjectOnPlane(cameraTransform.forward, Vector3.up);
                if (flatForward.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(flatForward.normalized);
            }
            spawnPos = gunMuzzle ? gunMuzzle.position : transform.position + Vector3.up * 1.42f + transform.forward * 0.55f + transform.right * 0.18f;
        }

        if (!bulletPrefab) return;
        Vector3 bulletDir = (aimTargetPoint - spawnPos).normalized;
        GameObject bulletObj = Instantiate(bulletPrefab, spawnPos, Quaternion.LookRotation(bulletDir) * Quaternion.Euler(bulletModelRotationOffset));
        bulletObj.transform.localScale = Vector3.one * bulletScale;
        foreach (Collider col in bulletObj.GetComponentsInChildren<Collider>()) Destroy(col);

        var proj = bulletObj.AddComponent<BulletProjectile>();
        proj.direction = bulletDir;
        proj.speed = bulletSpeed;
        proj.gravityDrop = 0f;
        proj.airDrag = 0f;
        proj.owner = transform;
        proj.tpsCamera = tpsCamera;
        proj.targetTag = targetTag;
        proj.headshotTopFraction = isBackShot ? Mathf.Max(headshotTopFraction, 0.15f) : headshotTopFraction;
        proj.critChance = critChance;
        proj.bodyHitColor = bodyHitColor;
        proj.headshotColor = headshotColor;
        proj.critHitColor = critHitColor;
        proj.bloodParticleColor = bloodParticleColor;
        proj.particleMat = particleMat;
        proj.bloodMarkMat = bloodMarkMat;
    }




    private Material CreateBloodMarkMaterial()
    {
        int size = 64;
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        var center = new Vector2(size * 0.5f, size * 0.5f);
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dist = Vector2.Distance(new Vector2(x, y), center);
                float angle = Mathf.Atan2(y - center.y, x - center.x);
                float edge = size * 0.45f + Mathf.Sin(angle * 7f) * 3.5f + Mathf.Cos(angle * 13f) * 2.5f;
                tex.SetPixel(x, y, dist <= edge ? new Color(Mathf.Lerp(0.32f, 0.58f, dist / edge), 0.01f, 0.01f, Mathf.Clamp01((edge - dist) / 4f) * 0.92f) : Color.clear);
            }
        tex.Apply();
        var mat = new Material(Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default")) { mainTexture = tex, color = new Color(0.75f, 0.02f, 0.02f, 0.95f) };
        if (mat.HasProperty("_Surface"))
        {
            mat.SetFloat("_Surface", 1f);
            mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            mat.SetInt("_ZWrite", 0);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = 3000;
        }
        return mat;
    }
}