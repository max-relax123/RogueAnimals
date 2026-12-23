using UnityEngine;
using UnityEngine.InputSystem;

[RequireComponent(typeof(CharacterController))]
[RequireComponent(typeof(AnimalAnimations))]
public class TPSController : MonoBehaviour
{
    public bool rotateToCameraWhenAiming = true;
    public Transform cameraTransform;
    public Transform snowSwordTransform;
    public bool hasSnowSword = false;
    public bool swordDrawn = false;
    public float snowballSize = 0.11f;
    public float throwSpeed = 52f;
    public float moveSpeed = 6.5f;
    public float sprintSpeed = 11.5f;
    public float crouchSpeed = 3.2f;
    public float aimMoveSpeed = 4.0f;
    public float climbSpeed = 5.2f;
    public float coverSlideSpeed = 4.8f;
    public float turnSpeed = 14f;
    public float aimTurnSpeed = 22f;
    public float gravity = -18f;
    public float jumpForce = 8.8f;
    public float shootRange = 100f;
    public float fireCooldown = 0.32f;

    public float swordDamage = 65f;
    public float swordRange = 2.8f;
    public float swordCooldown = 0.48f;
    public float swordKnockback = 14f;

    public float coverDetectDistance = 2.3f;
    public float coverStandOffset = 0.38f;
    public float coverPeekOffset = 0.68f;
    public float coverSnapSpeed = 18f;

    public int magazineSize = 5;
    public int currentAmmo = 5;
    public float reloadDuration = 1.35f;
    public bool isReloading;
    public float reloadProgress;
    public bool isClimbing;
    public bool isInCover;
    public bool isLowCover;
    public bool isPeekingCover;

    public string targetTag = "Enemy";
    [Range(0f, 1f)] public float headshotTopFraction = 0.14f;
    [Range(0f, 1f)] public float critChance = 0.25f;
    public Color bodyHitColor = new Color(0.65f, 0.92f, 1f, 1f);
    public Color headshotColor = new Color(0.25f, 0.85f, 1f, 1f);
    public Color critHitColor = Color.white;

    public string CurrentWeaponName => "SNOW SWORD & SNOWBALLS";
    public int ActiveAmmo => currentAmmo;
    public int ActiveMagSize => magazineSize;
    public int ActiveReserve => magazineSize;
    public bool IsCrouching => isCrouching || (isInCover && isLowCover && !isPeekingCover);
    private CharacterController controller;
    private AnimalAnimations anim;
    private Camera mainCam;
    private TPSCamera tpsCamera;
    private GameObject activeCosmeticObj;
    private float verticalVelocity;
    private float nextFireTime;
    private float nextSwordTime;
    private float defaultHeight;
    private float overdriveTimer;
    private float dashTimer;
    private float blindFireTimer;
    private float lastCoverSide = 1f;
    private bool isCrouching;
    private Vector3 defaultCenter;
    private Vector3 dashVelocity;
    private Vector3 coverNormal;
    private Vector3 coverAnchorPos;
    private static Material iceBladeMat;
    private static Material hiltMat;

    void Start()
    {
        controller = GetComponent<CharacterController>();
        anim = GetComponent<AnimalAnimations>();
        defaultHeight = controller.height;
        defaultCenter = controller.center;

        if (!GetComponent<Health>())
            gameObject.AddComponent<Health>();

        if (!cameraTransform && Camera.main)
            cameraTransform = Camera.main.transform;

        if (cameraTransform)
        {
            mainCam = cameraTransform.GetComponent<Camera>();
            tpsCamera = cameraTransform.GetComponent<TPSCamera>();
        }

        foreach (Transform t in GetComponentsInChildren<Transform>(true))
        {
            if (!t || t == transform) continue;
            string n = t.name.ToLower();
            if (n.Contains("gun") || n.Contains("rifle") || n.Contains("shotgun") || n.Contains("pistol") || n.Contains("muzzle"))
                Destroy(t.gameObject);
        }

        BuildSnowSword();

        if (RogueliteManager.Instance)
            RogueliteManager.Instance.ApplyRunStatsToPlayer();
    }
    private void BuildSnowSword()
    {
        if (snowSwordTransform) return;

        Transform handBone = anim && anim.rightFlipperBone ? anim.rightFlipperBone : null;
        if (!handBone)
        {
            foreach (Transform t in GetComponentsInChildren<Transform>(true))
            {
                string n = t.name.ToLower();
                if ((n.Contains("wing") || n.Contains("flipper") || n.Contains("arm")) && (n.EndsWith(".r") || n.Contains("_r") || n.Contains("right")))
                {
                    handBone = t;
                    break;
                }
            }
        }

        Shader s = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard") ?? Shader.Find("Sprites/Default");
        if (!iceBladeMat)
        {
            iceBladeMat = new Material(s) { color = new Color(0.58f, 0.94f, 1f, 1f) };
            if (iceBladeMat.HasProperty("_Metallic")) iceBladeMat.SetFloat("_Metallic", 0.3f);
            if (iceBladeMat.HasProperty("_Smoothness")) iceBladeMat.SetFloat("_Smoothness", 0.95f);
            if (iceBladeMat.HasProperty("_EmissionColor"))
            {
                iceBladeMat.EnableKeyword("_EMISSION");
                iceBladeMat.SetColor("_EmissionColor", new Color(0.16f, 0.68f, 0.98f, 1f));
            }

            hiltMat = new Material(s) { color = new Color(0.14f, 0.24f, 0.42f, 1f) };
            if (hiltMat.HasProperty("_Metallic")) hiltMat.SetFloat("_Metallic", 0.75f);
        }

        Material coreMat = new Material(s) { color = new Color(0.88f, 0.98f, 1f, 1f) };
        Material goldTrimMat = new Material(s) { color = new Color(0.95f, 0.78f, 0.22f, 1f) };

        GameObject swordRoot = new GameObject("SnowSword");
        if (handBone)
        {
            float boneScale = Mathf.Max(handBone.lossyScale.x, 0.001f);
            swordRoot.transform.SetParent(handBone, false);
            swordRoot.transform.localScale = Vector3.one * (0.62f / boneScale);
            swordRoot.transform.localPosition = new Vector3(-0.06f / boneScale, 0.24f / boneScale, 0.06f / boneScale);
            swordRoot.transform.localRotation = Quaternion.Euler(18f, 12f, -72f);
        }
        else
        {
            swordRoot.transform.SetParent(transform, false);
            swordRoot.transform.localScale = Vector3.one * 0.62f;
            swordRoot.transform.localPosition = new Vector3(0.36f, 0.92f, 0.38f);
            swordRoot.transform.localRotation = Quaternion.Euler(48f, 0f, 0f);
        }

        CreateCosmeticPart(PrimitiveType.Sphere, swordRoot.transform, new Vector3(0f, -0.11f, 0f), Quaternion.identity, Vector3.one * 0.075f, goldTrimMat);
        CreateCosmeticPart(PrimitiveType.Cylinder, swordRoot.transform, Vector3.zero, Quaternion.identity, new Vector3(0.044f, 0.10f, 0.044f), hiltMat);
        CreateCosmeticPart(PrimitiveType.Cube, swordRoot.transform, new Vector3(0f, 0.11f, 0f), Quaternion.identity, new Vector3(0.24f, 0.036f, 0.065f), goldTrimMat);
        CreateCosmeticPart(PrimitiveType.Cube, swordRoot.transform, new Vector3(-0.12f, 0.125f, 0f), Quaternion.Euler(0f, 0f, 22f), new Vector3(0.06f, 0.03f, 0.055f), goldTrimMat);
        CreateCosmeticPart(PrimitiveType.Cube, swordRoot.transform, new Vector3(0.12f, 0.125f, 0f), Quaternion.Euler(0f, 0f, -22f), new Vector3(0.06f, 0.03f, 0.055f), goldTrimMat);
        CreateCosmeticPart(PrimitiveType.Sphere, swordRoot.transform, new Vector3(0f, 0.11f, 0f), Quaternion.identity, Vector3.one * 0.065f, iceBladeMat);
        CreateCosmeticPart(PrimitiveType.Cube, swordRoot.transform, new Vector3(0f, 0.46f, 0f), Quaternion.identity, new Vector3(0.095f, 0.66f, 0.022f), iceBladeMat);
        CreateCosmeticPart(PrimitiveType.Cube, swordRoot.transform, new Vector3(0f, 0.44f, 0f), Quaternion.identity, new Vector3(0.036f, 0.58f, 0.030f), coreMat);
        CreateCosmeticPart(PrimitiveType.Cube, swordRoot.transform, new Vector3(0f, 0.79f, 0f), Quaternion.Euler(0f, 0f, 45f), new Vector3(0.067f, 0.067f, 0.021f), iceBladeMat);

        snowSwordTransform = swordRoot.transform;
        snowSwordTransform.gameObject.SetActive(hasSnowSword && swordDrawn);
    }
    public void UnlockAndDrawSnowSword()
    {
        hasSnowSword = true;
        SetSwordDrawn(true);
    }

    public void SetSwordDrawn(bool drawn)
    {
        if (!hasSnowSword) drawn = false;
        swordDrawn = drawn;
        if (anim) anim.isSwordDrawn = swordDrawn;
        if (!snowSwordTransform) BuildSnowSword();
        if (snowSwordTransform) snowSwordTransform.gameObject.SetActive(swordDrawn);
    }

    public void AddSnowballs(int amount)
    {
        currentAmmo = Mathf.Min(magazineSize, currentAmmo + amount);
    }

    public void ApplyCosmetic(CosmeticType cos)
    {
        if (activeCosmeticObj) Destroy(activeCosmeticObj);
        if (cos == CosmeticType.None) return;

        Transform headBone = null;
        foreach (Transform t in GetComponentsInChildren<Transform>(true))
        {
            string n = t.name.ToLower();
            if ((n.Contains("head") || n.Contains("neck")) && !n.Contains("mch") && !n.Contains("org"))
            {
                headBone = t;
                if (n.Contains("head")) break;
            }
        }

        Transform parent = headBone ? headBone : transform;
        float s = headBone ? (1f / Mathf.Max(headBone.lossyScale.x, 0.001f)) : 1f;
        activeCosmeticObj = new GameObject("EquippedCosmetic");
        activeCosmeticObj.transform.SetParent(parent, false);
        activeCosmeticObj.transform.localScale = Vector3.one * s;
        activeCosmeticObj.transform.localPosition = headBone ? new Vector3(0f, 0.14f / s, 0f) : new Vector3(0f, 1.46f, 0f);

        Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard") ?? Shader.Find("Sprites/Default");
        Material redMat = new Material(sh) { color = new Color(0.88f, 0.10f, 0.12f, 1f) };
        Material whiteMat = new Material(sh) { color = new Color(0.97f, 0.98f, 1f, 1f) };
        Material iceMat = new Material(sh) { color = new Color(0.32f, 0.92f, 1f, 1f) };
        Material silverMat = new Material(sh) { color = new Color(0.75f, 0.85f, 0.95f, 1f) };
        Material darkMat = new Material(sh) { color = new Color(0.05f, 0.06f, 0.09f, 1f) };
        Material lensHighlightMat = new Material(sh) { color = new Color(0.45f, 0.78f, 0.95f, 1f) };

        if (cos == CosmeticType.SantaHat)
        {
            for (int i = 0; i != 12; i++)
            {
                float a = i * 30f * Mathf.Deg2Rad;
                Vector3 puffPos = new Vector3(Mathf.Sin(a) * 0.145f, 0.01f, Mathf.Cos(a) * 0.145f);
                CreateCosmeticPart(PrimitiveType.Sphere, activeCosmeticObj.transform, puffPos, Quaternion.identity, Vector3.one * 0.075f, whiteMat);
            }
            CreateCosmeticPart(PrimitiveType.Cylinder, activeCosmeticObj.transform, new Vector3(0f, 0.08f, -0.01f), Quaternion.Euler(-10f, 0f, 0f), new Vector3(0.26f, 0.07f, 0.26f), redMat);
            CreateCosmeticPart(PrimitiveType.Cylinder, activeCosmeticObj.transform, new Vector3(0.02f, 0.19f, -0.05f), Quaternion.Euler(-28f, 0f, -12f), new Vector3(0.18f, 0.08f, 0.18f), redMat);
            CreateCosmeticPart(PrimitiveType.Sphere, activeCosmeticObj.transform, new Vector3(0.06f, 0.28f, -0.11f), Quaternion.identity, new Vector3(0.12f, 0.13f, 0.12f), redMat);
            CreateCosmeticPart(PrimitiveType.Sphere, activeCosmeticObj.transform, new Vector3(0.10f, 0.24f, -0.17f), Quaternion.identity, Vector3.one * 0.085f, whiteMat);
        }
        else if (cos == CosmeticType.IceCrown)
        {
            CreateCosmeticPart(PrimitiveType.Cylinder, activeCosmeticObj.transform, Vector3.zero, Quaternion.identity, new Vector3(0.31f, 0.032f, 0.31f), silverMat);
            for (int i = 0; i != 8; i++)
            {
                float a = i * 45f * Mathf.Deg2Rad;
                float spireH = (i % 2 == 0) ? 0.16f : 0.10f;
                Vector3 p = new Vector3(Mathf.Sin(a) * 0.14f, spireH * 0.5f + 0.01f, Mathf.Cos(a) * 0.14f);
                Quaternion rot = Quaternion.LookRotation(new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a))) * Quaternion.Euler(14f, 0f, 0f);
                CreateCosmeticPart(PrimitiveType.Cube, activeCosmeticObj.transform, p, rot, new Vector3(0.038f, spireH, 0.025f), iceMat);
            }
            CreateCosmeticPart(PrimitiveType.Sphere, activeCosmeticObj.transform, new Vector3(0f, 0.01f, 0.155f), Quaternion.identity, Vector3.one * 0.055f, iceMat);
        }
        else if (cos == CosmeticType.RedScarf)
        {
            CreateCosmeticPart(PrimitiveType.Cylinder, activeCosmeticObj.transform, new Vector3(0f, -0.22f, 0f), Quaternion.Euler(4f, 0f, 0f), new Vector3(0.38f, 0.045f, 0.38f), redMat);
            CreateCosmeticPart(PrimitiveType.Cylinder, activeCosmeticObj.transform, new Vector3(0f, -0.26f, 0.01f), Quaternion.Euler(-4f, 0f, 0f), new Vector3(0.36f, 0.04f, 0.36f), whiteMat);
            CreateCosmeticPart(PrimitiveType.Sphere, activeCosmeticObj.transform, new Vector3(0.13f, -0.25f, 0.13f), Quaternion.identity, Vector3.one * 0.09f, redMat);
            CreateCosmeticPart(PrimitiveType.Cube, activeCosmeticObj.transform, new Vector3(0.14f, -0.39f, 0.15f), Quaternion.Euler(-12f, 15f, -8f), new Vector3(0.075f, 0.24f, 0.024f), redMat);
            CreateCosmeticPart(PrimitiveType.Cube, activeCosmeticObj.transform, new Vector3(0.17f, -0.37f, -0.12f), Quaternion.Euler(18f, -10f, -14f), new Vector3(0.07f, 0.26f, 0.024f), redMat);
        }
        else if (cos == CosmeticType.CoolShades)
        {
            CreateCosmeticPart(PrimitiveType.Cube, activeCosmeticObj.transform, new Vector3(-0.072f, -0.055f, 0.165f), Quaternion.Euler(0f, -8f, 0f), new Vector3(0.115f, 0.06f, 0.022f), darkMat);
            CreateCosmeticPart(PrimitiveType.Cube, activeCosmeticObj.transform, new Vector3(0.072f, -0.055f, 0.165f), Quaternion.Euler(0f, 8f, 0f), new Vector3(0.115f, 0.06f, 0.022f), darkMat);
            CreateCosmeticPart(PrimitiveType.Cube, activeCosmeticObj.transform, new Vector3(-0.085f, -0.042f, 0.177f), Quaternion.Euler(0f, -8f, -25f), new Vector3(0.045f, 0.012f, 0.005f), lensHighlightMat);
            CreateCosmeticPart(PrimitiveType.Cube, activeCosmeticObj.transform, new Vector3(0.058f, -0.042f, 0.177f), Quaternion.Euler(0f, 8f, -25f), new Vector3(0.045f, 0.012f, 0.005f), lensHighlightMat);
            CreateCosmeticPart(PrimitiveType.Cube, activeCosmeticObj.transform, new Vector3(0f, -0.042f, 0.17f), Quaternion.identity, new Vector3(0.26f, 0.016f, 0.02f), silverMat);
            CreateCosmeticPart(PrimitiveType.Cube, activeCosmeticObj.transform, new Vector3(-0.135f, -0.045f, 0.07f), Quaternion.identity, new Vector3(0.016f, 0.016f, 0.20f), darkMat);
            CreateCosmeticPart(PrimitiveType.Cube, activeCosmeticObj.transform, new Vector3(0.135f, -0.045f, 0.07f), Quaternion.identity, new Vector3(0.016f, 0.016f, 0.20f), darkMat);
        }
    }

    private void CreateCosmeticPart(PrimitiveType shape, Transform parent, Vector3 pos, Quaternion rot, Vector3 scale, Material mat)
    {
        GameObject obj = GameObject.CreatePrimitive(shape);
        Destroy(obj.GetComponent<Collider>());
        obj.transform.SetParent(parent, false);
        obj.transform.localPosition = pos;
        obj.transform.localRotation = rot;
        obj.transform.localScale = scale;
        obj.GetComponent<MeshRenderer>().material = mat;
    }
    void Update()
    {
        if (Keyboard.current == null) return;
        if (tpsCamera && tpsCamera.IsAnyMenuOpen) return;

        if (overdriveTimer > 0f) overdriveTimer -= Time.deltaTime;
        if (dashTimer > 0f) dashTimer -= Time.deltaTime;
        if (blindFireTimer > 0f) blindFireTimer -= Time.deltaTime;

        bool rightClickHeld = Mouse.current != null && Mouse.current.rightButton.isPressed;
        bool shiftHeld = Keyboard.current.leftShiftKey.isPressed;

        float h = (Keyboard.current.dKey.isPressed ? 1f : 0f) - (Keyboard.current.aKey.isPressed ? 1f : 0f);
        float v = (Keyboard.current.wKey.isPressed ? 1f : 0f) - (Keyboard.current.sKey.isPressed ? 1f : 0f);

        if (Keyboard.current.qKey.wasPressedThisFrame)
            TryActivateAbility();

        if (Keyboard.current.digit1Key.wasPressedThisFrame)
            SetSwordDrawn(false);
        if (Keyboard.current.digit2Key.wasPressedThisFrame && hasSnowSword)
            SetSwordDrawn(true);

        bool swordInput = Keyboard.current.vKey.wasPressedThisFrame || (Mouse.current != null && Mouse.current.middleButton.wasPressedThisFrame);
        if (hasSnowSword && swordInput && Time.time >= nextSwordTime && !isReloading && !isClimbing)
        {
            if (!swordDrawn) SetSwordDrawn(true);
            nextSwordTime = Time.time + swordCooldown;
            SwingSnowSword();
        }

        if (Keyboard.current.cKey.wasPressedThisFrame && !isClimbing && !isReloading)
        {
            if (isInCover) ExitCover();
            else if (!TryEnterCover(Vector3.zero)) isCrouching = !isCrouching;
        }

        if (isReloading)
        {
            reloadProgress += Time.deltaTime / Mathf.Max(reloadDuration, 0.15f);
            if (reloadProgress >= 1f)
            {
                currentAmmo = magazineSize;
                isReloading = false;
                reloadProgress = 0f;
            }
        }
        else if (Keyboard.current.rKey.wasPressedThisFrame && currentAmmo != magazineSize && controller.isGrounded && !isClimbing)
        {
            StartSnowScoopReload();
        }

        bool fireInput = Mouse.current != null && (overdriveTimer > 0f ? Mouse.current.leftButton.isPressed : Mouse.current.leftButton.wasPressedThisFrame);
        if (fireInput && Time.time >= nextFireTime && !isReloading)
        {
            if (currentAmmo <= 0)
            {
                if (controller.isGrounded && !isClimbing)
                    StartSnowScoopReload();
            }
            else
            {
                if (overdriveTimer <= 0f) currentAmmo--;
                float cd = overdriveTimer > 0f ? fireCooldown * 0.45f : fireCooldown;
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
    private void SwingSnowSword()
    {
        if (isInCover) ExitCover();

        Vector3 camFlatForward = Vector3.ProjectOnPlane(cameraTransform.forward, Vector3.up).normalized;
        if (camFlatForward.sqrMagnitude > 0.01f)
            transform.rotation = Quaternion.LookRotation(camFlatForward);

        anim.PlaySwordSlash();
        CombatAudio.PlayPistolShot(transform.position + Vector3.up * 1.1f, 0.5f);

        if (iceBladeMat)
        {
            GameObject slashArc = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            Destroy(slashArc.GetComponent<Collider>());
            slashArc.transform.position = transform.position + Vector3.up * 1.05f + transform.forward * 1.15f;
            slashArc.transform.rotation = transform.rotation * Quaternion.Euler(0f, 0f, 22f);
            slashArc.transform.localScale = new Vector3(2.2f, 0.015f, 1.3f);
            slashArc.GetComponent<MeshRenderer>().material = iceBladeMat;
            Destroy(slashArc, 0.16f);
        }

        Vector3 slashCenter = transform.position + Vector3.up * 1.0f + transform.forward * (swordRange * 0.55f);
        float dmgMult = RogueliteManager.Instance ? RogueliteManager.Instance.SwordDamageMultiplier : 1f;
        float totalDmg = swordDamage * dmgMult;
        bool hitAny = false;

        foreach (Collider col in Physics.OverlapSphere(slashCenter, swordRange * 0.65f))
        {
            if (col.transform == transform || col.transform.IsChildOf(transform)) continue;
            Health hp = col.GetComponentInParent<Health>();
            if (!hp) continue;

            Vector3 toTarget = Vector3.ProjectOnPlane(col.transform.position - transform.position, Vector3.up).normalized;
            if (Vector3.Dot(transform.forward, toTarget) < 0.15f) continue;

            Vector3 hitPos = col.ClosestPoint(slashCenter);
            hp.TakeDamage(totalDmg, hitPos, (transform.forward + Vector3.up * 0.25f).normalized);
            SpawnFrostSlashImpact(hitPos);
            hitAny = true;
        }

        if (hitAny && tpsCamera)
            tpsCamera.TriggerHitMarker(new Color(0.35f, 0.95f, 1f, 1f));
    }

    private void SpawnFrostSlashImpact(Vector3 point)
    {
        if (!iceBladeMat) return;
        for (int i = 0; i != 10; i++)
        {
            GameObject shard = GameObject.CreatePrimitive(PrimitiveType.Cube);
            Destroy(shard.GetComponent<Collider>());
            shard.transform.position = point + Random.insideUnitSphere * 0.15f;
            shard.transform.rotation = Random.rotation;
            shard.transform.localScale = Vector3.one * Random.Range(0.04f, 0.09f);
            shard.GetComponent<MeshRenderer>().material = iceBladeMat;

            var rb = shard.AddComponent<Rigidbody>();
            rb.mass = 0.08f;
            rb.AddForce((transform.forward * 0.6f + Vector3.up * 0.7f + Random.insideUnitSphere * 0.8f).normalized * Random.Range(3f, 6.5f), ForceMode.Impulse);
            Destroy(shard, 1.2f);
        }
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
        rm.abilityTimer = rm.EffectiveAbilityCooldown;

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
            if (hit.collider.isTrigger) continue;
            if (Vector3.Dot(hit.point - spawnPos, camRay.direction) <= 0.1f) continue;
            aimTargetPoint = hit.point;
            break;
        }

        CombatAudio.PlayPistolShot(spawnPos, 0.65f);

        float gravityDrop = 8.5f;
        float distanceToTarget = Vector3.Distance(spawnPos, aimTargetPoint);
        float flightTime = distanceToTarget / Mathf.Max(throwSpeed, 1f);
        Vector3 compensatedTarget = aimTargetPoint + Vector3.up * (0.5f * gravityDrop * flightTime * flightTime);

        Vector3 baseDir = (compensatedTarget - spawnPos).normalized;
        if (blindFire)
            baseDir = (Quaternion.Euler(Random.Range(-3.8f, 3.8f), Random.Range(-3.8f, 3.8f), 0f) * baseDir).normalized;

        float dmgMult = RogueliteManager.Instance ? RogueliteManager.Instance.DamageMultiplier : 1f;

        GameObject ballObj = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        ballObj.name = "Snowball";
        Destroy(ballObj.GetComponent<Collider>());
        ballObj.transform.position = spawnPos;
        ballObj.transform.localScale = Vector3.one * snowballSize;

        var proj = ballObj.AddComponent<BulletProjectile>();
        proj.direction = baseDir;
        proj.speed = throwSpeed;
        proj.gravityDrop = gravityDrop;
        proj.airDrag = 0f;
        proj.baseDamage = 28f * dmgMult;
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
