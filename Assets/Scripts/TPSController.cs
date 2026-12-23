using UnityEngine;
using UnityEngine.InputSystem;
#if UNITY_EDITOR
using UnityEditor;
#endif

[RequireComponent(typeof(CharacterController))]
[RequireComponent(typeof(AnimalAnimations))]
public class TPSController : MonoBehaviour
{
    public bool rotateToCameraWhenAiming = true;
    public Transform cameraTransform, gunMuzzle, rifleMuzzle;
    public GameObject bulletPrefab, pistolModel, shotgunModel, rifleModel;
    public float bulletScale = 0.03f, bulletSpeed = 160f, moveSpeed = 6.5f, sprintSpeed = 11.5f, crouchSpeed = 3.2f, aimMoveSpeed = 4.0f, climbSpeed = 5.2f, coverSlideSpeed = 4.8f, turnSpeed = 14f, aimTurnSpeed = 22f, gravity = -18f, jumpForce = 8.8f, shootRange = 100f, fireCooldown = 0.2f;
    public float coverDetectDistance = 2.3f, coverStandOffset = 0.38f, coverPeekOffset = 0.68f, coverSnapSpeed = 18f;
    public int magazineSize = 15, currentAmmo = 15, reserveAmmo = 90;
    public float reloadDuration = 1.2f;
    public bool isReloading;
    public float reloadProgress;
    public bool isClimbing;
    public bool isInCover;
    public bool isLowCover;
    public bool isPeekingCover;

    public bool hasShotgun, usingShotgun;
    public int shotgunMagSize = 6, shotgunAmmo = 6, shotgunReserve = 24, shotgunPellets = 8;
    public float shotgunSpreadAngle = 6.5f, shotgunFireCooldown = 0.85f, shotgunPelletDamage = 18f;
    public Vector3 shotgunLocalPos = new Vector3(0.02f, 0.04f, 0.14f);
    public Vector3 shotgunLocalEuler = Vector3.zero;

    public bool hasRifle, usingRifle;
    public int rifleMagSize = 30, rifleAmmo = 30, rifleReserve = 120;
    public float rifleFireCooldown = 0.095f, rifleDamage = 28f, rifleSpreadAngle = 1.1f;
    public Vector3 rifleLocalPos = new Vector3(0.02f, 0.04f, 0.14f);
    public Vector3 rifleLocalEuler = Vector3.zero;

    public Vector3 bulletModelRotationOffset = new Vector3(90f, 0f, 0f);
    public string targetTag = "Enemy";
    [Range(0f, 1f)] public float headshotTopFraction = 0.12f, critChance = 0.25f;
    public Color bodyHitColor = Color.red, headshotColor = Color.yellow, critHitColor = Color.cyan, bloodParticleColor = new Color(0.75f, 0.02f, 0.02f, 1f);

    public string CurrentWeaponName => usingShotgun ? "12G BEAST SHOTGUN" : (usingRifle ? "5.56 FURY RIFLE" : "9MM PAW PISTOL");
    public int ActiveAmmo => usingShotgun ? shotgunAmmo : (usingRifle ? rifleAmmo : currentAmmo);
    public int ActiveMagSize => usingShotgun ? shotgunMagSize : (usingRifle ? rifleMagSize : magazineSize);
    public int ActiveReserve => usingShotgun ? shotgunReserve : (usingRifle ? rifleReserve : reserveAmmo);
    public bool IsCrouching => isCrouching || (isInCover && isLowCover && !isPeekingCover);

    private CharacterController controller;
    private AnimalAnimations anim;
    private Camera mainCam;
    private TPSCamera tpsCamera;
    private float verticalVelocity, nextFireTime, defaultHeight, overdriveTimer, dashTimer, blindFireTimer, wallPushTimer, coverExitCooldown, lastCoverSide = 1f;
    private Material particleMat, bloodMarkMat;
    private bool isCrouching;
    private Vector3 defaultCenter, dashVelocity, coverNormal, coverAnchorPos;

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

        if (RogueliteManager.Instance) RogueliteManager.Instance.ApplyRunStatsToPlayer();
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

        if (overdriveTimer > 0f) overdriveTimer -= Time.deltaTime;
        if (dashTimer > 0f) dashTimer -= Time.deltaTime;
        if (blindFireTimer > 0f) blindFireTimer -= Time.deltaTime;
        if (coverExitCooldown > 0f) coverExitCooldown -= Time.deltaTime;

        bool rightClickHeld = Mouse.current != null && Mouse.current.rightButton.isPressed;
        bool shiftHeld = Keyboard.current.leftShiftKey.isPressed;

        float h = (Keyboard.current.dKey.isPressed ? 1f : 0f) - (Keyboard.current.aKey.isPressed ? 1f : 0f);
        float v = (Keyboard.current.wKey.isPressed ? 1f : 0f) - (Keyboard.current.sKey.isPressed ? 1f : 0f);

        if (Keyboard.current.digit1Key.wasPressedThisFrame) SwitchWeapon(0);
        if (Keyboard.current.digit2Key.wasPressedThisFrame && hasShotgun) SwitchWeapon(1);
        if (Keyboard.current.digit3Key.wasPressedThisFrame && hasRifle) SwitchWeapon(2);

        if (Keyboard.current.qKey.wasPressedThisFrame) TryActivateAbility();

        if (Keyboard.current.fKey.wasPressedThisFrame && !isClimbing)
        {
            if (isInCover) ExitCover();
            else TryEnterCover(Vector3.zero);
        }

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

        bool fireInput = Mouse.current != null && (usingRifle || overdriveTimer > 0f ? Mouse.current.leftButton.isPressed : Mouse.current.leftButton.wasPressedThisFrame);
        if (fireInput && Time.time >= nextFireTime && !isReloading)
        {
            if (activeAmmo <= 0)
            {
                if (activeRes > 0) { isReloading = true; reloadProgress = 0f; }
                CombatAudio.PlayReload();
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
                Shoot(isInCover && !rightClickHeld);
            }
        }

        Vector3 camForward = Vector3.ProjectOnPlane(cameraTransform.forward, Vector3.up).normalized;
        Vector3 camRight = Vector3.ProjectOnPlane(cameraTransform.right, Vector3.up).normalized;
        Vector3 moveDir = (camForward * v + camRight * h).normalized;

        if (isInCover)
        {
            if (Keyboard.current.spaceKey.wasPressedThisFrame || v < -0.55f)
            {
                ExitCover();
            }
            else
            {
                UpdateCoverMovement(h, rightClickHeld, camForward);
                return;
            }
        }

        if (!isClimbing && coverExitCooldown <= 0f && controller.isGrounded && moveDir.sqrMagnitude > 0.1f && !shiftHeld)
        {
            if (Physics.SphereCast(transform.position + Vector3.up * 0.6f, 0.22f, moveDir, out RaycastHit pushHit, 0.65f)
                && !pushHit.collider.CompareTag("Enemy") && !pushHit.collider.isTrigger && Mathf.Abs(pushHit.normal.y) <= 0.35f)
            {
                wallPushTimer += Time.deltaTime;
                if (wallPushTimer >= 0.08f && TryEnterCover(moveDir))
                {
                    wallPushTimer = 0f;
                    return;
                }
            }
            else
            {
                wallPushTimer = 0f;
            }
        }
        else
        {
            wallPushTimer = 0f;
        }
        bool nearLadder = false;
        Vector3 p1 = transform.position + Vector3.up * controller.radius;
        Vector3 p2 = transform.position + Vector3.up * (controller.height - controller.radius);
        foreach (Collider col in Physics.OverlapCapsule(p1, p2, controller.radius + 0.35f))
        {
            if (col.transform == transform || col.transform.IsChildOf(transform)) continue;
            if (col.CompareTag("Ladder") || col.name.ToLower().Contains("ladder"))
            {
                nearLadder = true;
                break;
            }
        }

        if (nearLadder && (v > 0.1f || (isClimbing && !controller.isGrounded)))
        {
            isClimbing = true;
            isCrouching = false;
            verticalVelocity = v * climbSpeed;
            if (Keyboard.current.spaceKey.wasPressedThisFrame)
            {
                isClimbing = false;
                verticalVelocity = jumpForce;
            }
        }
        else
        {
            isClimbing = false;
            if (controller.isGrounded && verticalVelocity < 0f) verticalVelocity = -2f;
            if (controller.isGrounded && Keyboard.current.spaceKey.wasPressedThisFrame)
            {
                verticalVelocity = jumpForce;
                isCrouching = false;
            }
            verticalVelocity += gravity * Time.deltaTime;
        }

        if (!isClimbing && Keyboard.current.cKey.wasPressedThisFrame) isCrouching = !isCrouching;
        if (shiftHeld && !rightClickHeld) isCrouching = false;

        anim.isAiming = rightClickHeld;
        anim.isCrouching = isCrouching;
        anim.isClimbing = isClimbing;
        anim.isInCover = false;
        anim.isPeekingCover = false;

        float footOffset = defaultCenter.y - defaultHeight * 0.5f;
        controller.height = Mathf.Lerp(controller.height, isCrouching ? defaultHeight * 0.6f : defaultHeight, 12f * Time.deltaTime);
        controller.center = new Vector3(defaultCenter.x, footOffset + controller.height * 0.5f, defaultCenter.z);

        bool isMoving = moveDir.magnitude >= 0.1f;
        bool isSprinting = isMoving && shiftHeld && !rightClickHeld && !isCrouching && controller.isGrounded && !isClimbing;

        anim.moveState = !isMoving ? 0f : (isSprinting ? 2f : 1f);
        float currentSpeed = isCrouching ? crouchSpeed : (rightClickHeld ? aimMoveSpeed : (isSprinting ? sprintSpeed : moveSpeed));

        if (rightClickHeld && rotateToCameraWhenAiming && camForward.sqrMagnitude > 0.01f)
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(camForward), aimTurnSpeed * Time.deltaTime);
        else if (isMoving && !isClimbing)
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(moveDir), turnSpeed * Time.deltaTime);

        Vector3 horizontalMove = isClimbing ? (camRight * h * (climbSpeed * 0.6f) + camForward * Mathf.Max(v, 0f) * 1.5f) : (moveDir * currentSpeed);
        Vector3 finalMove = dashTimer > 0f ? dashVelocity : horizontalMove;
        controller.Move((finalMove + (Vector3.up * verticalVelocity)) * Time.deltaTime);
        anim.isGrounded = controller.isGrounded || isClimbing;
        anim.verticalSpeed = verticalVelocity;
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
        coverExitCooldown = 0.45f;
        wallPushTimer = 0f;
        anim.isInCover = false;
        anim.isPeekingCover = false;
    }
    private void UpdateCoverMovement(float h, bool rightClickHeld, Vector3 camForward)
    {
        if (Mathf.Abs(h) > 0.1f) lastCoverSide = Mathf.Sign(h);

        Vector3 coverRight = Vector3.Cross(Vector3.up, coverNormal).normalized;
        float sideDot = Vector3.Dot(coverRight, Vector3.ProjectOnPlane(cameraTransform.right, Vector3.up).normalized);
        float alignedH = sideDot >= 0f ? h : -h;

        isPeekingCover = rightClickHeld || blindFireTimer > 0f;

        if (!isPeekingCover && Mathf.Abs(alignedH) > 0.05f)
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
            else
            {
                Vector3 wrapDir = (-coverNormal - coverRight * Mathf.Sign(alignedH) * 0.85f).normalized;
                if (Physics.Raycast(testPos + Vector3.up * 0.6f - coverNormal * 0.45f, wrapDir, out RaycastHit cornerHit, 1.1f)
                    && Mathf.Abs(cornerHit.normal.y) <= 0.35f)
                {
                    coverNormal = Vector3.ProjectOnPlane(cornerHit.normal, Vector3.up).normalized;
                    coverAnchorPos = cornerHit.point + coverNormal * coverStandOffset;
                    coverAnchorPos.y = transform.position.y;
                }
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
        Vector3 moveDelta = (nextFlat - flatCurrent) + Vector3.up * (verticalVelocity * Time.deltaTime);
        controller.Move(moveDelta);

        Quaternion targetRot = isPeekingCover && camForward.sqrMagnitude > 0.01f ? Quaternion.LookRotation(camForward) : Quaternion.LookRotation(coverNormal);
        transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, aimTurnSpeed * Time.deltaTime);

        float footOffset = defaultCenter.y - defaultHeight * 0.5f;
        bool crouchedNow = isLowCover && !isPeekingCover;
        controller.height = Mathf.Lerp(controller.height, crouchedNow ? defaultHeight * 0.6f : defaultHeight, 14f * Time.deltaTime);
        controller.center = new Vector3(defaultCenter.x, footOffset + controller.height * 0.5f, defaultCenter.z);

        anim.isInCover = true;
        anim.isLowCover = isLowCover;
        anim.isPeekingCover = isPeekingCover;
        anim.isAiming = rightClickHeld;
        anim.isCrouching = crouchedNow;
        anim.coverMoveDir = alignedH;
        anim.moveState = (!isPeekingCover && Mathf.Abs(alignedH) > 0.05f) ? 1f : 0f;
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

    private void Shoot(bool blindFire = false)
    {
        anim.PlayShoot();
        Vector3 camFlatForward = Vector3.ProjectOnPlane(cameraTransform.forward, Vector3.up).normalized;
        if (rotateToCameraWhenAiming && camFlatForward.sqrMagnitude > 0.01f)
            transform.rotation = Quaternion.LookRotation(camFlatForward);

        Transform activeMuzzle = usingRifle && rifleMuzzle ? rifleMuzzle : gunMuzzle;
        Vector3 spawnPos = activeMuzzle ? activeMuzzle.position : transform.position + Vector3.up * 1.35f + transform.forward * 0.55f;

        if (blindFire && isInCover)
        {
            Vector3 coverRight = Vector3.Cross(Vector3.up, coverNormal).normalized;
            spawnPos = isLowCover
                ? coverAnchorPos + Vector3.up * 1.48f - coverNormal * 0.35f
                : coverAnchorPos + Vector3.up * 1.25f + coverRight * (lastCoverSide * (coverPeekOffset + 0.15f)) - coverNormal * 0.3f;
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

        if (!bulletPrefab) return;
        CombatAudio.PlayPistolShot(spawnPos, 0.9f);
        Vector3 baseDir = (aimTargetPoint - spawnPos).normalized;
        int count = usingShotgun ? Mathf.Max(shotgunPellets, 1) : 1;
        float dmgMult = RogueliteManager.Instance ? RogueliteManager.Instance.DamageMultiplier : 1f;

        for (int i = 0; i < count; i++)
        {
            Vector3 pelletDir = baseDir;
            float extraSpread = blindFire ? 3.8f : 0f;
            if (usingShotgun || usingRifle || blindFire)
            {
                float spread = (usingShotgun ? shotgunSpreadAngle : (usingRifle ? rifleSpreadAngle : 0f)) + extraSpread;
                pelletDir = (Quaternion.Euler(Random.Range(-spread, spread), Random.Range(-spread, spread), 0f) * baseDir).normalized;
            }

            GameObject bulletObj = Instantiate(bulletPrefab, spawnPos, Quaternion.LookRotation(pelletDir) * Quaternion.Euler(bulletModelRotationOffset));
            bulletObj.transform.localScale = Vector3.one * (usingShotgun ? bulletScale * 0.85f : bulletScale);
            foreach (Collider col in bulletObj.GetComponentsInChildren<Collider>()) Destroy(col);

            var proj = bulletObj.AddComponent<BulletProjectile>();
            proj.direction = pelletDir;
            proj.modelRotationOffset = bulletModelRotationOffset;
            proj.speed = usingShotgun ? bulletSpeed * 0.85f : (usingRifle ? bulletSpeed * 1.15f : bulletSpeed);
            proj.baseDamage = (usingShotgun ? shotgunPelletDamage : (usingRifle ? rifleDamage : 25f)) * dmgMult;
            proj.owner = transform;
            proj.tpsCamera = tpsCamera;
            proj.targetTag = targetTag;
            proj.headshotTopFraction = headshotTopFraction;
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