using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(CharacterController))]
[RequireComponent(typeof(AnimalAnimations))]
public class TPSController : MonoBehaviour
{
    public bool rotateToCameraWhenAiming = true;
    public Transform cameraTransform, gunMuzzle, rifleMuzzle;
    public GameObject bulletPrefab, pistolModel, shotgunModel, rifleModel;
    public GameObject cachedShotgunPrefab, cachedRiflePrefab;
    public float snowballSize = 0.11f, throwSpeed = 52f, moveSpeed = 6.5f, sprintSpeed = 11.5f, crouchSpeed = 3.2f, aimMoveSpeed = 4.0f, climbSpeed = 5.2f, coverSlideSpeed = 4.8f, turnSpeed = 14f, aimTurnSpeed = 22f, gravity = -18f, jumpForce = 8.8f, shootRange = 100f, fireCooldown = 0.32f;
    public float coverDetectDistance = 2.3f, coverStandOffset = 0.38f, coverPeekOffset = 0.68f, coverSnapSpeed = 18f;
    public int magazineSize = 5, currentAmmo = 5, reserveAmmo = 999;
    public float reloadDuration = 1.35f;
    public bool isReloading;
    public float reloadProgress;
    public bool isClimbing;
    public bool isInCover;
    public bool isLowCover;
    public bool isPeekingCover;

    public bool hasShotgun, usingShotgun;
    public int shotgunMagSize = 3, shotgunAmmo = 3, shotgunReserve = 999, shotgunPellets = 5;
    public float shotgunSpreadAngle = 7.5f, shotgunFireCooldown = 0.85f, shotgunPelletDamage = 18f;

    public bool hasRifle, usingRifle;
    public int rifleMagSize = 10, rifleAmmo = 10, rifleReserve = 999;
    public float rifleFireCooldown = 0.16f, rifleDamage = 26f, rifleSpreadAngle = 1.6f;

    public string targetTag = "Enemy";
    [Range(0f, 1f)] public float headshotTopFraction = 0.14f, critChance = 0.25f;
    public Color bodyHitColor = new Color(0.65f, 0.92f, 1f, 1f), headshotColor = new Color(0.25f, 0.85f, 1f, 1f), critHitColor = Color.white;

    public string CurrentWeaponName => usingShotgun ? "SNOWBALL CLUSTER" : (usingRifle ? "RAPID SNOWSLINGER" : "PACKED SNOWBALLS");
    public int ActiveAmmo => usingShotgun ? shotgunAmmo : (usingRifle ? rifleAmmo : currentAmmo);
    public int ActiveMagSize => usingShotgun ? shotgunMagSize : (usingRifle ? rifleMagSize : magazineSize);
    public int ActiveReserve => ActiveMagSize;
    public bool IsCrouching => isCrouching || (isInCover && isLowCover && !isPeekingCover);

    private CharacterController controller;
    private AnimalAnimations anim;
    private Camera mainCam;
    private TPSCamera tpsCamera;
    private float verticalVelocity, nextFireTime, defaultHeight, overdriveTimer, dashTimer, blindFireTimer, lastCoverSide = 1f;
    private bool isCrouching;
    private Vector3 defaultCenter, dashVelocity, coverNormal, coverAnchorPos;
    void Start()
    {
        controller = GetComponent<CharacterController>();
        anim = GetComponent<AnimalAnimations>();
        defaultHeight = controller.height;
        defaultCenter = controller.center;

        if (!GetComponent<Health>()) gameObject.AddComponent<Health>();

        if (!cameraTransform && Camera.main) cameraTransform = Camera.main.transform;
        if (cameraTransform)
        {
            mainCam = cameraTransform.GetComponent<Camera>();
            tpsCamera = cameraTransform.GetComponent<TPSCamera>();
        }

        foreach (Transform t in GetComponentsInChildren<Transform>(true))
        {
            if (t == transform) continue;
            string n = t.name.ToLower();
            if (n.Contains("gun") || n.Contains("rifle") || n.Contains("shotgun"))
                t.gameObject.SetActive(false);
        }

        if (RogueliteManager.Instance) RogueliteManager.Instance.ApplyRunStatsToPlayer();
    }

    public void AddSnowballs(int amount)
    {
        currentAmmo = Mathf.Min(magazineSize, currentAmmo + amount);
        if (hasShotgun) shotgunAmmo = Mathf.Min(shotgunMagSize, shotgunAmmo + amount);
        if (hasRifle) rifleAmmo = Mathf.Min(rifleMagSize, rifleAmmo + amount);
    }

    public void UnlockAndEquipShotgun(GameObject prefab, int bonusShells)
    {
        if (prefab) cachedShotgunPrefab = prefab;
        hasShotgun = true;
        shotgunAmmo = shotgunMagSize;
        SwitchWeapon(1);
    }

    public void UnlockAndEquipRifle(GameObject prefab, int bonusAmmo)
    {
        if (prefab) cachedRiflePrefab = prefab;
        hasRifle = true;
        rifleAmmo = rifleMagSize;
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
        anim.isRifleEquipped = false;
    }

    void Update()
    {
        if (Keyboard.current == null) return;

        if (overdriveTimer > 0f) overdriveTimer -= Time.deltaTime;
        if (dashTimer > 0f) dashTimer -= Time.deltaTime;
        if (blindFireTimer > 0f) blindFireTimer -= Time.deltaTime;

        bool rightClickHeld = Mouse.current != null && Mouse.current.rightButton.isPressed;
        bool shiftHeld = Keyboard.current.leftShiftKey.isPressed;

        float h = (Keyboard.current.dKey.isPressed ? 1f : 0f) - (Keyboard.current.aKey.isPressed ? 1f : 0f);
        float v = (Keyboard.current.wKey.isPressed ? 1f : 0f) - (Keyboard.current.sKey.isPressed ? 1f : 0f);

        if (Keyboard.current.digit1Key.wasPressedThisFrame) SwitchWeapon(0);
        if (Keyboard.current.digit2Key.wasPressedThisFrame && hasShotgun) SwitchWeapon(1);
        if (Keyboard.current.digit3Key.wasPressedThisFrame && hasRifle) SwitchWeapon(2);
        if (Keyboard.current.qKey.wasPressedThisFrame) TryActivateAbility();

        if (Keyboard.current.cKey.wasPressedThisFrame && !isClimbing && !isReloading)
        {
            if (isInCover) ExitCover();
            else if (!TryEnterCover(Vector3.zero)) isCrouching = !isCrouching;
        }
        int activeAmmo = ActiveAmmo;
        int activeMag = ActiveMagSize;

        if (isReloading)
        {
            reloadProgress += Time.deltaTime / Mathf.Max(reloadDuration, 0.15f);
            if (reloadProgress >= 1f)
            {
                if (usingShotgun) shotgunAmmo = shotgunMagSize;
                else if (usingRifle) rifleAmmo = rifleMagSize;
                else currentAmmo = magazineSize;

                isReloading = false;
                reloadProgress = 0f;
            }
        }
        else if (Keyboard.current.rKey.wasPressedThisFrame && activeAmmo < activeMag && controller.isGrounded && !isClimbing)
        {
            StartSnowScoopReload();
        }

        bool fireInput = Mouse.current != null && (usingRifle || overdriveTimer > 0f ? Mouse.current.leftButton.isPressed : Mouse.current.leftButton.wasPressedThisFrame);
        if (fireInput && Time.time >= nextFireTime && !isReloading)
        {
            if (activeAmmo <= 0)
            {
                if (controller.isGrounded && !isClimbing)
                    StartSnowScoopReload();
            }
            else
            {
                if (overdriveTimer <= 0f)
                {
                    if (usingShotgun) shotgunAmmo--;
                    else if (usingRifle) rifleAmmo--;
                    else currentAmmo--;
                }

                float cd = usingShotgun ? shotgunFireCooldown : (usingRifle ? rifleFireCooldown : fireCooldown);
                if (overdriveTimer > 0f) cd *= 0.45f;

                nextFireTime = Time.time + cd;
                if (isInCover && !rightClickHeld) blindFireTimer = 0.25f;
                ThrowSnowball(isInCover && !rightClickHeld);
            }
        }

        Vector3 camForward = Vector3.ProjectOnPlane(cameraTransform.forward, Vector3.up).normalized;
        Vector3 camRight = Vector3.ProjectOnPlane(cameraTransform.right, Vector3.up).normalized;
        Vector3 moveDir = (camForward * v + camRight * h).normalized;

        if (isInCover)
        {
            if (Keyboard.current.spaceKey.wasPressedThisFrame || v < -0.55f)
                ExitCover();
            else
            {
                UpdateCoverMovement(h, rightClickHeld, camForward);
                return;
            }
        }

        bool nearLadder = false;
        Vector3 p1 = transform.position + Vector3.up * controller.radius;
        Vector3 p2 = transform.position + Vector3.up * (controller.height - controller.radius);
        foreach (Collider col in Physics.OverlapCapsule(p1, p2, controller.radius + 0.35f))
        {
            if (col.transform == transform || col.transform.IsChildOf(transform)) continue;
            if (col.CompareTag("Ladder") || col.name.ToLower().Contains("ladder")) { nearLadder = true; break; }
        }

        if (nearLadder && (v > 0.1f || (isClimbing && !controller.isGrounded)))
        {
            isClimbing = true;
            isCrouching = false;
            isReloading = false;
            verticalVelocity = v * climbSpeed;
            if (Keyboard.current.spaceKey.wasPressedThisFrame) { isClimbing = false; verticalVelocity = jumpForce; }
        }
        else
        {
            isClimbing = false;
            if (controller.isGrounded && verticalVelocity < 0f) verticalVelocity = -2f;
            if (controller.isGrounded && Keyboard.current.spaceKey.wasPressedThisFrame && !isReloading)
            {
                verticalVelocity = jumpForce;
                isCrouching = false;
            }
            verticalVelocity += gravity * Time.deltaTime;
        }

        if (shiftHeld && !rightClickHeld && !isReloading) isCrouching = false;

        anim.isAiming = rightClickHeld && !isReloading;
        anim.isCrouching = isCrouching;
        anim.isClimbing = isClimbing;
        anim.isInCover = false;
        anim.isPeekingCover = false;
        anim.isReloading = isReloading;
        anim.reloadProgress = reloadProgress;

        float footOffset = defaultCenter.y - defaultHeight * 0.5f;
        bool lowBody = isCrouching || isReloading;
        controller.height = Mathf.Lerp(controller.height, lowBody ? defaultHeight * 0.6f : defaultHeight, 12f * Time.deltaTime);
        controller.center = new Vector3(defaultCenter.x, footOffset + controller.height * 0.5f, defaultCenter.z);

        bool isMoving = !isReloading && moveDir.magnitude >= 0.1f;
        bool isSprinting = isMoving && shiftHeld && !rightClickHeld && !isCrouching && controller.isGrounded && !isClimbing;

        anim.moveState = !isMoving ? 0f : (isSprinting ? 2f : 1f);
        float currentSpeed = isReloading ? 0f : (isCrouching ? crouchSpeed : (rightClickHeld ? aimMoveSpeed : (isSprinting ? sprintSpeed : moveSpeed)));

        if (rightClickHeld && rotateToCameraWhenAiming && camForward.sqrMagnitude > 0.01f && !isReloading)
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(camForward), aimTurnSpeed * Time.deltaTime);
        else if (isMoving && !isClimbing)
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(moveDir), turnSpeed * Time.deltaTime);

        Vector3 horizontalMove = isClimbing ? (camRight * h * (climbSpeed * 0.6f) + camForward * Mathf.Max(v, 0f) * 1.5f) : (moveDir * currentSpeed);
        Vector3 finalMove = dashTimer > 0f ? dashVelocity : horizontalMove;
        controller.Move((finalMove + (Vector3.up * verticalVelocity)) * Time.deltaTime);
        anim.isGrounded = controller.isGrounded || isClimbing;
        anim.verticalSpeed = verticalVelocity;
    }

    private void StartSnowScoopReload()
    {
        isReloading = true;
        reloadProgress = 0f;
        CombatAudio.PlayReload();
    }
    private bool TryEnterCover(Vector3 preferredDir)
    {
        Vector3 origin = transform.position + Vector3.up * 0.6f;
        Vector3[] dirs = preferredDir.sqrMagnitude > 0.01f
            ? new[] { preferredDir, transform.forward, cameraTransform.forward }
            : new[] { transform.forward, cameraTransform.forward, -transform.right, transform.right, -transform.forward };

        RaycastHit bestHit = default;
        float bestDist = float.MaxValue;

        foreach (Vector3 d in dirs)
        {
            Vector3 flatD = Vector3.ProjectOnPlane(d, Vector3.up).normalized;
            if (flatD.sqrMagnitude < 0.01f) continue;
            if (Physics.SphereCast(origin, 0.18f, flatD, out RaycastHit hit, coverDetectDistance))
            {
                if (hit.transform == transform || hit.transform.IsChildOf(transform)) continue;
                if (hit.collider.CompareTag("Enemy") || hit.collider.isTrigger) continue;
                if (Mathf.Abs(hit.normal.y) > 0.35f) continue;
                if (hit.distance < bestDist) { bestDist = hit.distance; bestHit = hit; }
            }
        }

        if (bestHit.collider != null)
        {
            isInCover = true;
            isCrouching = false;
            coverNormal = Vector3.ProjectOnPlane(bestHit.normal, Vector3.up).normalized;
            coverAnchorPos = bestHit.point + coverNormal * coverStandOffset;
            coverAnchorPos.y = transform.position.y;
            isLowCover = !Physics.Raycast(coverAnchorPos + Vector3.up * 1.25f, -coverNormal, coverDetectDistance + 0.3f);
            return true;
        }
        return false;
    }

    private void ExitCover()
    {
        isInCover = false;
        isPeekingCover = false;
        anim.isInCover = false;
        anim.isPeekingCover = false;
    }

    private void UpdateCoverMovement(float h, bool rightClickHeld, Vector3 camForward)
    {
        if (Mathf.Abs(h) > 0.1f) lastCoverSide = Mathf.Sign(h);

        Vector3 coverRight = Vector3.Cross(Vector3.up, coverNormal).normalized;
        float sideDot = Vector3.Dot(coverRight, Vector3.ProjectOnPlane(cameraTransform.right, Vector3.up).normalized);
        float alignedH = sideDot >= 0f ? h : -h;

        isPeekingCover = (rightClickHeld || blindFireTimer > 0f) && !isReloading;

        if (!isPeekingCover && !isReloading && Mathf.Abs(alignedH) > 0.05f)
        {
            Vector3 slideStep = coverRight * (alignedH * coverSlideSpeed * Time.deltaTime);
            Vector3 testPos = coverAnchorPos + slideStep;
            if (Physics.SphereCast(testPos + Vector3.up * 0.6f, 0.16f, -coverNormal, out RaycastHit wallHit, coverDetectDistance))
            {
                coverNormal = Vector3.ProjectOnPlane(wallHit.normal, Vector3.up).normalized;
                coverAnchorPos = wallHit.point + coverNormal * coverStandOffset;
                coverAnchorPos.y = transform.position.y;
                isLowCover = !Physics.Raycast(coverAnchorPos + Vector3.up * 1.25f, -coverNormal, coverDetectDistance + 0.3f);
            }
        }

        Vector3 targetPos = coverAnchorPos;
        if (isPeekingCover)
        {
            float peekSign = Mathf.Abs(alignedH) > 0.1f ? Mathf.Sign(alignedH) : lastCoverSide;
            targetPos += isLowCover ? Vector3.zero : (coverRight * (peekSign * coverPeekOffset));
        }

        verticalVelocity = controller.isGrounded ? -2f : verticalVelocity + gravity * Time.deltaTime;
        Vector3 flatCurrent = new Vector3(transform.position.x, 0f, transform.position.z);
        Vector3 flatTarget = new Vector3(targetPos.x, 0f, targetPos.z);
        Vector3 nextFlat = Vector3.MoveTowards(flatCurrent, flatTarget, coverSnapSpeed * Time.deltaTime);
        controller.Move((nextFlat - flatCurrent) + Vector3.up * (verticalVelocity * Time.deltaTime));

        Quaternion targetRot = isPeekingCover && camForward.sqrMagnitude > 0.01f ? Quaternion.LookRotation(camForward) : Quaternion.LookRotation(coverNormal);
        transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, aimTurnSpeed * Time.deltaTime);

        float footOffset = defaultCenter.y - defaultHeight * 0.5f;
        bool crouchedNow = (isLowCover && !isPeekingCover) || isReloading;
        controller.height = Mathf.Lerp(controller.height, crouchedNow ? defaultHeight * 0.6f : defaultHeight, 14f * Time.deltaTime);
        controller.center = new Vector3(defaultCenter.x, footOffset + controller.height * 0.5f, defaultCenter.z);

        anim.isInCover = true;
        anim.isLowCover = isLowCover;
        anim.isPeekingCover = isPeekingCover;
        anim.isAiming = rightClickHeld && !isReloading;
        anim.isCrouching = crouchedNow;
        anim.isReloading = isReloading;
        anim.reloadProgress = reloadProgress;
        anim.coverMoveDir = alignedH;
        anim.moveState = (!isPeekingCover && !isReloading && Mathf.Abs(alignedH) > 0.05f) ? 1f : 0f;
        anim.isGrounded = true;
        anim.verticalSpeed = 0f;
    }

    void OnControllerColliderHit(ControllerColliderHit hit)
    {
        Rigidbody rb = hit.collider.attachedRigidbody;
        if (!rb || rb.isKinematic) return;

        Vector3 pushDir = new Vector3(hit.moveDirection.x, 0.05f, hit.moveDirection.z).normalized;
        float pushSpeed = dashTimer > 0f ? 6.5f : 3.2f;
        if (rb.linearVelocity.magnitude < pushSpeed)
            rb.AddForce(pushDir * (pushSpeed * 0.35f), ForceMode.VelocityChange);
    }

    private void TryActivateAbility()
    {
        var rm = RogueliteManager.Instance;
        if (!rm || rm.equippedAbility == ActiveAbilityType.None || rm.abilityTimer > 0f) return;
        rm.abilityTimer = rm.abilityCooldown;

        if (rm.equippedAbility == ActiveAbilityType.Dash) { ExitCover(); dashTimer = 0.22f; dashVelocity = transform.forward * 22f; }
        else if (rm.equippedAbility == ActiveAbilityType.Shockwave)
        {
            foreach (Collider col in Physics.OverlapSphere(transform.position, 6.5f))
            {
                if (col.transform == transform || col.transform.IsChildOf(transform)) continue;
                Health hp = col.GetComponentInParent<Health>();
                if (hp && !hp.isDead) hp.TakeDamage(45f * rm.DamageMultiplier, col.transform.position, (col.transform.position - transform.position).normalized);
            }
        }
        else if (rm.equippedAbility == ActiveAbilityType.Overdrive) overdriveTimer = 4f;
    }

    private void ThrowSnowball(bool blindFire = false)
    {
        anim.PlayShoot();
        Vector3 camFlatForward = Vector3.ProjectOnPlane(cameraTransform.forward, Vector3.up).normalized;
        if (rotateToCameraWhenAiming && camFlatForward.sqrMagnitude > 0.01f)
            transform.rotation = Quaternion.LookRotation(camFlatForward);

        Vector3 spawnPos = transform.position + Vector3.up * 1.15f + transform.forward * 0.45f + transform.right * 0.22f;

        if (blindFire && isInCover)
        {
            Vector3 coverRight = Vector3.Cross(Vector3.up, coverNormal).normalized;
            spawnPos = isLowCover
                ? coverAnchorPos + Vector3.up * 1.45f - coverNormal * 0.35f
                : coverAnchorPos + Vector3.up * 1.2f + coverRight * (lastCoverSide * (coverPeekOffset + 0.15f)) - coverNormal * 0.3f;
        }

        Ray camRay = mainCam ? mainCam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f)) : new Ray(cameraTransform.position, cameraTransform.forward);
        Vector3 aimTargetPoint = camRay.origin + camRay.direction * shootRange;

        RaycastHit[] camHits = Physics.RaycastAll(camRay, shootRange);
        System.Array.Sort(camHits, (a, b) => a.distance.CompareTo(b.distance));
        foreach (RaycastHit hit in camHits)
        {
            if (hit.transform == transform || hit.transform.IsChildOf(transform)) continue;
            if (Vector3.Dot(hit.point - spawnPos, camRay.direction) <= 0.1f) continue;
            aimTargetPoint = hit.point;
            break;
        }

        CombatAudio.PlayPistolShot(spawnPos, 0.65f);
        Vector3 baseDir = (aimTargetPoint - spawnPos).normalized;
        int count = usingShotgun ? Mathf.Max(shotgunPellets, 1) : 1;
        float dmgMult = RogueliteManager.Instance ? RogueliteManager.Instance.DamageMultiplier : 1f;

        for (int i = 0; i < count; i++)
        {
            Vector3 throwDir = baseDir;
            float extraSpread = blindFire ? 3.8f : 0f;
            if (usingShotgun || usingRifle || blindFire)
            {
                float spread = (usingShotgun ? shotgunSpreadAngle : (usingRifle ? rifleSpreadAngle : 0f)) + extraSpread;
                throwDir = (Quaternion.Euler(Random.Range(-spread, spread), Random.Range(-spread, spread), 0f) * baseDir).normalized;
            }

            GameObject ballObj = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            ballObj.name = "Snowball";
            Destroy(ballObj.GetComponent<Collider>());
            ballObj.transform.position = spawnPos;
            ballObj.transform.localScale = Vector3.one * (usingShotgun ? snowballSize * 0.8f : snowballSize);

            var proj = ballObj.AddComponent<BulletProjectile>();
            proj.direction = throwDir;
            proj.speed = usingShotgun ? throwSpeed * 0.9f : (usingRifle ? throwSpeed * 1.15f : throwSpeed);
            proj.gravityDrop = 8.5f;
            proj.baseDamage = (usingShotgun ? shotgunPelletDamage : (usingRifle ? rifleDamage : 28f)) * dmgMult;
            proj.owner = transform;
            proj.tpsCamera = tpsCamera;
            proj.targetTag = targetTag;
            proj.headshotTopFraction = headshotTopFraction;
            proj.critChance = critChance;
            proj.bodyHitColor = bodyHitColor;
            proj.headshotColor = headshotColor;
            proj.critHitColor = critHitColor;
        }
    }
}
