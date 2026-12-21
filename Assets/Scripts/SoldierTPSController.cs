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
    public Transform cameraTransform, gunMuzzle, rifleMuzzle;
    public GameObject bulletPrefab, pistolModel, shotgunModel, rifleModel;
    public float bulletScale = 0.03f, bulletSpeed = 160f, moveSpeed = 3.5f, sprintSpeed = 6.5f, crouchSpeed = 1.8f, aimMoveSpeed = 2.0f, coverMoveSpeed = 2.2f, climbSpeed = 3.2f, coverDetectRange = 1.25f, peekStepDistance = 0.28f, turnSpeed = 12f, aimTurnSpeed = 20f, gravity = -14f, shootRange = 100f, backShootMaxDistance = 3.5f, fireCooldown = 0.2f;
    public int magazineSize = 15, currentAmmo = 15, reserveAmmo = 90;
    public float reloadDuration = 1.4f;
    public bool isReloading;
    public float reloadProgress;

    public bool hasShotgun, usingShotgun;
    public int shotgunMagSize = 6, shotgunAmmo = 6, shotgunReserve = 24, shotgunPellets = 8;
    public float shotgunSpreadAngle = 6.5f, shotgunFireCooldown = 0.85f, shotgunPelletDamage = 18f;
    public Vector3 shotgunLocalPos = new Vector3(0.02f, 0.04f, 0.14f);
    public Vector3 shotgunLocalEuler = new Vector3(0f, 0f, 0f);

    public bool hasRifle, usingRifle;
    public int rifleMagSize = 30, rifleAmmo = 30, rifleReserve = 120;
    public float rifleFireCooldown = 0.095f, rifleDamage = 28f, rifleSpreadAngle = 1.1f;
    public Vector3 rifleLocalPos = new Vector3(0.02f, 0.04f, 0.14f);
    public Vector3 rifleLocalEuler = new Vector3(0f, 0f, 0f);

    public Vector3 bulletModelRotationOffset = new Vector3(90f, 0f, 0f);
    public string targetTag = "Enemy";
    [Range(0f, 1f)] public float headshotTopFraction = 0.08f, critChance = 0.25f;
    public Color bodyHitColor = Color.red, headshotColor = Color.yellow, critHitColor = Color.cyan, bloodParticleColor = new Color(0.75f, 0.02f, 0.02f, 1f);

    public string CurrentWeaponName => usingShotgun ? "12G TACTICAL SHOTGUN" : (usingRifle ? "5.56 ASSAULT RIFLE" : "9MM TACTICAL PISTOL");
    public int ActiveAmmo => usingShotgun ? shotgunAmmo : (usingRifle ? rifleAmmo : currentAmmo);
    public int ActiveMagSize => usingShotgun ? shotgunMagSize : (usingRifle ? rifleMagSize : magazineSize);
    public int ActiveReserve => usingShotgun ? shotgunReserve : (usingRifle ? rifleReserve : reserveAmmo);
    public bool IsInCover => isInCover;
    public bool IsCrouching => isCrouching;
    public bool IsClimbing => isClimbing;
    public bool IsBackShotReady => !isClimbing && cameraTransform != null && Vector3.Dot(Vector3.ProjectOnPlane(cameraTransform.forward, Vector3.up).normalized, transform.forward) < -0.25f && !(Mouse.current != null && Mouse.current.rightButton.isPressed);

    private CharacterController controller;
    private SoldierAnimations anim;
    private Camera mainCam;
    private TPSCamera tpsCamera;
    private float verticalVelocity, nextFireTime, defaultHeight, tempShootAimTimer;
    private Material particleMat, bloodMarkMat;
    private bool isCrouching, isInCover, isClimbing;
    private Vector3 coverNormal, defaultCenter, coverAnchorPos, ladderNormal;
    private Collider activeLadder;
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

        if (!GetComponent<Health>()) gameObject.AddComponent<Health>();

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
                    pistolModel = t.gameObject;
                    var muzzle = new GameObject("GunMuzzle");
                    muzzle.transform.SetParent(t, false);
                    muzzle.transform.localPosition = new Vector3(0f, 0.08f, 0.22f);
                    gunMuzzle = muzzle.transform;
                    break;
                }
            }
        }
        else if (!pistolModel && gunMuzzle.parent != transform)
        {
            pistolModel = gunMuzzle.parent.gameObject;
        }

        particleMat = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Particles/Standard Unlit") ?? Shader.Find("Sprites/Default"));
        bloodMarkMat = CreateBloodMarkMaterial();
    }

    public void UnlockAndEquipShotgun(GameObject prefab, int bonusShells)
    {
        if (!hasShotgun) { hasShotgun = true; shotgunAmmo = shotgunMagSize; shotgunReserve = bonusShells; }
        else shotgunReserve += bonusShells;

        if (!shotgunModel && prefab)
        {
            Transform handParent = pistolModel ? pistolModel.transform.parent : (gunMuzzle ? gunMuzzle.parent : null);
            if (handParent)
            {
                shotgunModel = Instantiate(prefab, handParent);
                shotgunModel.transform.localPosition = shotgunLocalPos;
                shotgunModel.transform.localRotation = Quaternion.Euler(shotgunLocalEuler);
                foreach (Collider c in shotgunModel.GetComponentsInChildren<Collider>()) Destroy(c);
            }
        }
        SwitchWeapon(1);
    }

    public void UnlockAndEquipRifle(GameObject prefab, int bonusAmmo)
    {
        if (!hasRifle) { hasRifle = true; rifleAmmo = rifleMagSize; rifleReserve = bonusAmmo; }
        else rifleReserve += bonusAmmo;

        if (!rifleModel && prefab)
        {
            Transform handParent = pistolModel ? pistolModel.transform.parent : (gunMuzzle ? gunMuzzle.parent : null);
            if (handParent)
            {
                rifleModel = Instantiate(prefab, handParent);
                rifleModel.transform.localPosition = rifleLocalPos;
                rifleModel.transform.localRotation = Quaternion.Euler(rifleLocalEuler);
                foreach (Collider c in rifleModel.GetComponentsInChildren<Collider>()) Destroy(c);

                var m = new GameObject("RifleMuzzle");
                m.transform.SetParent(rifleModel.transform, false);
                m.transform.localPosition = new Vector3(0f, 0.08f, 0.62f);
                rifleMuzzle = m.transform;
            }
        }
        SwitchWeapon(2);
    }

    public void SwitchWeapon(int slot)
    {
        if (slot == 1 && !hasShotgun) return;
        if (slot == 2 && !hasRifle) return;

        isReloading = false;
        reloadProgress = 0f;
        usingShotgun = (slot == 1);
        usingRifle = (slot == 2);
        anim.isRifleEquipped = usingRifle || usingShotgun;

        if (pistolModel) pistolModel.SetActive(slot == 0);
        if (shotgunModel) shotgunModel.SetActive(usingShotgun);
        if (rifleModel) rifleModel.SetActive(usingRifle);
    }
    void Update()
    {
        if (Keyboard.current == null) return;

        if (tempShootAimTimer > 0f) tempShootAimTimer -= Time.deltaTime;
        bool rightClickHeld = (Mouse.current != null && Mouse.current.rightButton.isPressed) || tempShootAimTimer > 0f;
        bool shiftHeld = Keyboard.current.leftShiftKey.isPressed;

        float h = (Keyboard.current.dKey.isPressed ? 1f : 0f) - (Keyboard.current.aKey.isPressed ? 1f : 0f);
        float v = (Keyboard.current.wKey.isPressed ? 1f : 0f) - (Keyboard.current.sKey.isPressed ? 1f : 0f);

        if (Keyboard.current.digit1Key.wasPressedThisFrame) SwitchWeapon(0);
        if (Keyboard.current.digit2Key.wasPressedThisFrame && hasShotgun) SwitchWeapon(1);
        if (Keyboard.current.digit3Key.wasPressedThisFrame && hasRifle) SwitchWeapon(2);

        int activeAmmo = ActiveAmmo;
        int activeMag = ActiveMagSize;
        int activeRes = ActiveReserve;

        if (isReloading)
        {
            reloadProgress += Time.deltaTime / Mathf.Max(reloadDuration, 0.1f);
            if (reloadProgress >= 1f)
            {
                int loaded = Mathf.Min(activeMag - activeAmmo, activeRes);
                if (usingShotgun) { shotgunAmmo += loaded; shotgunReserve -= loaded; }
                else if (usingRifle) { rifleAmmo += loaded; rifleReserve -= loaded; }
                else { currentAmmo += loaded; reserveAmmo -= loaded; }
                isReloading = false;
                reloadProgress = 0f;
            }
        }
        else if (Keyboard.current.rKey.wasPressedThisFrame && activeAmmo < activeMag && activeRes > 0)
        {
            isReloading = true;
            reloadProgress = 0f;
        }

        bool fireInput = Mouse.current != null && (usingRifle ? Mouse.current.leftButton.isPressed : Mouse.current.leftButton.wasPressedThisFrame);
        if (fireInput && Time.time >= nextFireTime && !isReloading)
        {
            if (activeAmmo <= 0)
            {
                if (activeRes > 0) { isReloading = true; reloadProgress = 0f; }
                CombatAudio.PlayReload();
            }
            else
            {
                if (usingShotgun) shotgunAmmo--;
                else if (usingRifle) rifleAmmo--;
                else currentAmmo--;

                float cd = usingShotgun ? shotgunFireCooldown : (usingRifle ? rifleFireCooldown : fireCooldown);
                nextFireTime = Time.time + cd;
                Vector3 flatCam = Vector3.ProjectOnPlane(cameraTransform.forward, Vector3.up).normalized;
                bool shootingBehind = !isClimbing && flatCam.sqrMagnitude > 0.01f && Vector3.Dot(flatCam, transform.forward) < -0.25f;

                if ((isInCover || isClimbing) && !rightClickHeld && !shootingBehind)
                {
                    tempShootAimTimer = 0.28f;
                    rightClickHeld = true;
                }
                Shoot(rightClickHeld);
            }
        }

        if (isClimbing)
        {
            HandleLadderClimbing(v, rightClickHeld);
            return;
        }

        if (controller.isGrounded && verticalVelocity < 0f) verticalVelocity = -2f;
        verticalVelocity += gravity * Time.deltaTime;

        if (Keyboard.current.cKey.wasPressedThisFrame)
        {
            if (isInCover || isCrouching) { isInCover = false; isCrouching = false; currentPeekOffset = Vector2.zero; }
            else if (!TryEnterCover()) isCrouching = true;
        }

        if (shiftHeld && !rightClickHeld) { isInCover = false; isCrouching = false; currentPeekOffset = Vector2.zero; }

        if (v > 0.1f && TryGrabLadder()) return;

        Vector3 camForward = Vector3.ProjectOnPlane(cameraTransform.forward, Vector3.up).normalized;
        Vector3 camRight = Vector3.ProjectOnPlane(cameraTransform.right, Vector3.up).normalized;

        if (isInCover) { HandleCoverMovement(h, rightClickHeld, camForward); return; }

        Vector2 wallAvoidPeek = Vector2.zero;
        if (rightClickHeld) wallAvoidPeek = ComputeFreePeekOffset(camForward);
        currentPeekOffset = Vector2.Lerp(currentPeekOffset, wallAvoidPeek, 12f * Time.deltaTime);

        bool lowered = isCrouching && currentPeekOffset.y < 0.5f;
        anim.isClimbing = false;
        anim.isAiming = rightClickHeld;
        anim.isCrouching = lowered;
        anim.coverPeekOffset = currentPeekOffset;

        float footOffset = defaultCenter.y - defaultHeight * 0.5f;
        controller.height = Mathf.Lerp(controller.height, lowered ? defaultHeight * 0.6f : defaultHeight, 12f * Time.deltaTime);
        controller.center = new Vector3(defaultCenter.x, footOffset + controller.height * 0.5f, defaultCenter.z);

        Vector3 moveDir = (camForward * v + camRight * h).normalized;
        bool isMoving = moveDir.magnitude >= 0.1f;
        bool isSprinting = isMoving && shiftHeld && !rightClickHeld && !isCrouching && controller.isGrounded;

        anim.moveState = !isMoving ? 0f : (isSprinting ? 2f : 1f);
        float currentSpeed = isCrouching ? crouchSpeed : (rightClickHeld ? aimMoveSpeed : (isSprinting ? sprintSpeed : moveSpeed));

        if (rightClickHeld && rotateToCameraWhenAiming && camForward.sqrMagnitude > 0.01f)
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(camForward), aimTurnSpeed * Time.deltaTime);
        else if (isMoving)
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(moveDir), turnSpeed * Time.deltaTime);

        controller.Move(((moveDir * currentSpeed) + (Vector3.up * verticalVelocity)) * Time.deltaTime);
        anim.isGrounded = controller.isGrounded;
        anim.verticalSpeed = verticalVelocity;
    }
    private bool IsLadderObject(Collider col) => col != null && (col.CompareTag("Ladder") || col.name.ToLower().Contains("ladder") || col.transform.root.name.ToLower().Contains("ladder"));

    private Bounds GetLadderBounds(Collider col)
    {
        Transform root = col.transform.root != null && col.transform.root.name.ToLower().Contains("ladder") ? col.transform.root : col.transform;
        Bounds b = col.bounds;
        foreach (Collider c in root.GetComponentsInChildren<Collider>()) b.Encapsulate(c.bounds);
        return b;
    }

    private bool TryGrabLadder()
    {
        Vector3 origin = transform.position + Vector3.up * 0.8f;
        if (Physics.Raycast(origin, transform.forward, out RaycastHit hit, 0.9f) && IsLadderObject(hit.collider))
        {
            isClimbing = true;
            isInCover = false;
            isCrouching = false;
            activeLadder = hit.collider;
            ladderNormal = Vector3.ProjectOnPlane(hit.normal, Vector3.up).normalized;
            if (ladderNormal.sqrMagnitude < 0.01f) ladderNormal = -transform.forward;
            verticalVelocity = 0f;
            return true;
        }
        return false;
    }

    private void HandleLadderClimbing(float v, bool rightClickHeld)
    {
        if (Keyboard.current.spaceKey.wasPressedThisFrame)
        {
            isClimbing = false;
            anim.isClimbing = false;
            verticalVelocity = -2f;
            controller.Move(ladderNormal * 0.35f);
            return;
        }

        if (!activeLadder) { isClimbing = false; anim.isClimbing = false; return; }

        Bounds b = GetLadderBounds(activeLadder);
        if (v > 0.1f && transform.position.y >= b.max.y - 0.35f)
        {
            isClimbing = false;
            anim.isClimbing = false;
            float halfThick = Mathf.Min(b.extents.x, b.extents.z);
            Vector3 roofPos = new Vector3(b.center.x, b.max.y + 0.25f, b.center.z) - ladderNormal * (halfThick + controller.radius + 1.05f);
            if (Physics.Raycast(roofPos + Vector3.up * 1.2f, Vector3.down, out RaycastHit rHit, 2.5f)) roofPos.y = rHit.point.y + 0.05f;
            controller.enabled = false;
            transform.position = roofPos;
            controller.enabled = true;
            return;
        }

        if (v < -0.1f && controller.isGrounded)
        {
            isClimbing = false;
            anim.isClimbing = false;
            return;
        }

        anim.isClimbing = true;
        anim.isGrounded = true;
        anim.verticalSpeed = 0f;
        anim.isCrouching = false;
        anim.isAiming = rightClickHeld;
        anim.climbVerticalInput = v;
        anim.moveState = 0f;

        if (-ladderNormal.sqrMagnitude > 0.01f)
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(-ladderNormal), 16f * Time.deltaTime);

        Vector3 climbMove = Vector3.up * (v * climbSpeed) - ladderNormal * 0.4f;
        controller.Move(climbMove * Time.deltaTime);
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
        Vector3 muzzleOrigin = gunMuzzle ? gunMuzzle.position : transform.position + Vector3.up * (isCrouching ? 0.95f : 1.45f);
        if (IsLineClear(muzzleOrigin, aimDir, 1.3f)) return Vector2.zero;

        Vector3 right = Vector3.Cross(Vector3.up, aimDir).normalized;
        if (IsLineClear(muzzleOrigin + right * peekStepDistance, aimDir, 1.3f)) return new Vector2(1f, 0f);
        if (IsLineClear(muzzleOrigin - right * peekStepDistance, aimDir, 1.3f)) return new Vector2(-1f, 0f);
        if (IsLineClear(transform.position + Vector3.up * 1.75f, aimDir, 1.3f)) return new Vector2(0f, 1.25f);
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
                if (hit.transform == transform || hit.transform.IsChildOf(transform) || hit.collider.CompareTag(targetTag) || IsLadderObject(hit.collider) || Mathf.Abs(hit.normal.y) > 0.3f) continue;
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
                if (hit.transform == transform || hit.transform.IsChildOf(transform) || hit.collider.CompareTag(targetTag) || IsLadderObject(hit.collider) || Mathf.Abs(hit.normal.y) > 0.3f) continue;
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
            Vector3 crouchMuzzle = coverAnchorPos + Vector3.up * 1.05f;
            Vector3 standMuzzle = coverAnchorPos + Vector3.up * 1.68f;

            bool rightOpen = IsLineClear(crouchMuzzle + wallRight * peekStepDistance, aimDir, 1.4f);
            bool leftOpen = IsLineClear(crouchMuzzle - wallRight * peekStepDistance, aimDir, 1.4f);
            bool topOpen = IsLineClear(standMuzzle, aimDir, 1.4f);

            if (rightOpen && !leftOpen) desiredPeek = new Vector2(1f, 0f);
            else if (leftOpen && !rightOpen) desiredPeek = new Vector2(-1f, 0f);
            else if (rightOpen && leftOpen) desiredPeek = new Vector2(Vector3.Dot(aimDir, wallRight) >= 0f ? 1f : -1f, 0f);
            else if (topOpen) desiredPeek = new Vector2(0f, 1.25f);
            else desiredPeek = new Vector2(0f, 1.25f);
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
        Vector3 camFlatForward = Vector3.ProjectOnPlane(cameraTransform.forward, Vector3.up).normalized;
        bool lookingBehind = !isClimbing && camFlatForward.sqrMagnitude > 0.01f && Vector3.Dot(camFlatForward, transform.forward) < -0.25f;
        bool holdingRightClick = Mouse.current != null && Mouse.current.rightButton.isPressed;
        bool isBackShot = lookingBehind && !holdingRightClick && !usingRifle;

        Vector3 spawnPos;
        Vector3 aimTargetPoint;

        if (isBackShot)
        {
            anim.PlayBackShoot();
            float originHeight = isInCover ? 1.58f : (anim.isCrouching ? 1.12f : 1.62f);
            Vector3 shoulderOrigin = transform.position + Vector3.up * originHeight + transform.right * 0.28f;
            spawnPos = shoulderOrigin - transform.forward * 0.22f;

            Vector3 backDir = cameraTransform.forward.normalized;
            aimTargetPoint = spawnPos + backDir * shootRange;

            RaycastHit[] backHits = Physics.RaycastAll(shoulderOrigin, backDir, shootRange);
            System.Array.Sort(backHits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (RaycastHit hit in backHits)
            {
                if (hit.transform == transform || hit.transform.IsChildOf(transform)) continue;
                aimTargetPoint = hit.point;
                break;
            }
        }
        else
        {
            anim.PlayShoot();
            if (!isClimbing && rotateToCameraWhenAiming && camFlatForward.sqrMagnitude > 0.01f)
            {
                transform.rotation = Quaternion.LookRotation(camFlatForward);
            }

            Transform activeMuzzle = usingRifle && rifleMuzzle ? rifleMuzzle : gunMuzzle;
            spawnPos = activeMuzzle ? activeMuzzle.position : transform.position + Vector3.up * 1.42f + transform.forward * 0.55f + transform.right * 0.18f;
            if (isClimbing) spawnPos = transform.position + Vector3.up * 1.55f + transform.right * 0.25f + transform.forward * 0.35f;

            Ray camRay = mainCam ? mainCam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f)) : new Ray(cameraTransform.position, cameraTransform.forward);
            aimTargetPoint = camRay.origin + camRay.direction * shootRange;

            RaycastHit[] camHits = Physics.RaycastAll(camRay, shootRange);
            System.Array.Sort(camHits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (RaycastHit hit in camHits)
            {
                if (hit.transform == transform || hit.transform.IsChildOf(transform)) continue;
                if (!isClimbing && Vector3.Dot(hit.point - spawnPos, camRay.direction) <= 0.1f) continue;
                aimTargetPoint = hit.point;
                break;
            }
        }

        if (!bulletPrefab) return;
        CombatAudio.PlayPistolShot(spawnPos, 0.9f); CombatAudio.PlayPistolShot(spawnPos, 0.9f);
        Vector3 baseDir = (aimTargetPoint - spawnPos).normalized;
        int count = usingShotgun ? Mathf.Max(shotgunPellets, 1) : 1;

        for (int i = 0; i < count; i++)
        {
            Vector3 pelletDir = baseDir;
            if (usingShotgun)
            {
                float yawSpread = Random.Range(-shotgunSpreadAngle, shotgunSpreadAngle);
                float pitchSpread = Random.Range(-shotgunSpreadAngle, shotgunSpreadAngle);
                pelletDir = (Quaternion.Euler(pitchSpread, yawSpread, 0f) * baseDir).normalized;
            }
            else if (usingRifle)
            {
                float yawSpread = Random.Range(-rifleSpreadAngle, rifleSpreadAngle);
                float pitchSpread = Random.Range(-rifleSpreadAngle, rifleSpreadAngle);
                pelletDir = (Quaternion.Euler(pitchSpread, yawSpread, 0f) * baseDir).normalized;
            }

            GameObject bulletObj = Instantiate(bulletPrefab, spawnPos, Quaternion.LookRotation(pelletDir) * Quaternion.Euler(bulletModelRotationOffset));
            bulletObj.transform.localScale = Vector3.one * (usingShotgun ? bulletScale * 0.85f : bulletScale);
            foreach (Collider col in bulletObj.GetComponentsInChildren<Collider>()) Destroy(col);

            var proj = bulletObj.AddComponent<BulletProjectile>();
            proj.direction = pelletDir;
            proj.modelRotationOffset = bulletModelRotationOffset;
            proj.speed = usingShotgun ? bulletSpeed * 0.85f : (usingRifle ? bulletSpeed * 1.15f : bulletSpeed);
            proj.baseDamage = usingShotgun ? shotgunPelletDamage : (usingRifle ? rifleDamage : 25f);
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