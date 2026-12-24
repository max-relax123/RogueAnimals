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

    [Header("Debug Cosmetic & Sword Tuner")]
    public bool debugPreviewMode = false;
    public CosmeticType debugPreviewCosmetic = CosmeticType.SantaHat;
    public bool debugForceShowSword = true;
    public Vector3 cosmeticPosOffset = Vector3.zero;
    public Vector3 cosmeticRotOffset = Vector3.zero;
    public float cosmeticScaleMult = 1.15f;
    public Vector3 swordPosOffset = Vector3.zero;
    public Vector3 swordRotOffset = Vector3.zero;
    public float swordScaleMult = 1.0f;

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
    private Vector3 cosmeticBaseLocalPos;
    private CosmeticType lastAppliedCosmetic = CosmeticType.None;
    private CosmeticType lastDebugCosmetic = CosmeticType.None;
    private bool wasDebugPreviewMode = false;
    private Vector3 swordBaseLocalPos;
    private Quaternion swordBaseLocalRot;
    private Vector3 swordBaseLocalScale;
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
        debugPreviewMode = false;
        controller = GetComponent<CharacterController>();
        anim = GetComponent<AnimalAnimations>();
        defaultHeight = controller.height;
        defaultCenter = controller.center;

        if (!GetComponent<Health>())
            gameObject.AddComponent<Health>();

        if (!cameraTransform)
        {
            if (Camera.main) cameraTransform = Camera.main.transform;
            else
            {
                var cam = FindAnyObjectByType<Camera>();
                if (cam) cameraTransform = cam.transform;
            }
        }

        if (cameraTransform)
        {
            mainCam = cameraTransform.GetComponent<Camera>();
            tpsCamera = cameraTransform.GetComponent<TPSCamera>();
            if (!tpsCamera) tpsCamera = cameraTransform.gameObject.AddComponent<TPSCamera>();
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
                if ((n.Contains("wing") || n.Contains("flipper") || n.Contains("arm")) && !n.Contains("mch") && !n.Contains("org"))
                {
                    if (n.EndsWith(".r") || n.Contains("_r") || n.Contains("right"))
                    {
                        handBone = t;
                        break;
                    }
                }
            }
        }

        Shader s = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard") ?? Shader.Find("Sprites/Default");
        if (!iceBladeMat)
        {
            iceBladeMat = new Material(s) { color = new Color(0.52f, 0.92f, 1f, 1f) };
            if (iceBladeMat.HasProperty("_Metallic")) iceBladeMat.SetFloat("_Metallic", 0.25f);
            if (iceBladeMat.HasProperty("_Smoothness")) iceBladeMat.SetFloat("_Smoothness", 0.96f);
            if (iceBladeMat.HasProperty("_EmissionColor"))
            {
                iceBladeMat.EnableKeyword("_EMISSION");
                iceBladeMat.SetColor("_EmissionColor", new Color(0.18f, 0.72f, 1f, 1f));
            }

            hiltMat = new Material(s) { color = new Color(0.14f, 0.24f, 0.42f, 1f) };
            if (hiltMat.HasProperty("_Metallic")) hiltMat.SetFloat("_Metallic", 0.75f);
        }

        Material coreMat = new Material(s) { color = new Color(0.90f, 0.99f, 1f, 1f) };
        Material goldMat = new Material(s) { color = new Color(0.96f, 0.78f, 0.22f, 1f) };

        GameObject swordRoot = new GameObject("SnowSword");
        if (handBone)
        {
            Vector3 worldGripPos = handBone.position + transform.forward * 0.08f + transform.right * 0.05f - transform.up * 0.22f;
            Quaternion worldGripRot = Quaternion.LookRotation(transform.up, transform.forward) * Quaternion.Euler(58f, -8f, -12f);

            swordRoot.transform.position = worldGripPos;
            swordRoot.transform.rotation = worldGripRot;
            swordRoot.transform.SetParent(handBone, true);

            float boneScale = Mathf.Max(handBone.lossyScale.x, 0.001f);
            swordRoot.transform.localScale = Vector3.one * (0.76f / boneScale);
        }
        else
        {
            swordRoot.transform.SetParent(transform, false);
            swordRoot.transform.localScale = Vector3.one * 0.76f;
            swordRoot.transform.localPosition = new Vector3(0.28f, 0.72f, 0.25f);
            swordRoot.transform.localRotation = Quaternion.Euler(65f, 0f, 0f);
        }

        AddMeshPart(BuildTorusMesh(0.068f, 0.018f, 16, 8), swordRoot.transform, new Vector3(0f, -0.02f, -0.04f), Quaternion.Euler(90f, 0f, 0f), Vector3.one, goldMat);
        AddMeshPart(BuildConeMesh(0.05f, 0.09f, 8), swordRoot.transform, new Vector3(0f, -0.10f, 0f), Quaternion.Euler(180f, 0f, 0f), Vector3.one, goldMat);
        CreateCosmeticPart(PrimitiveType.Cylinder, swordRoot.transform, Vector3.zero, Quaternion.identity, new Vector3(0.044f, 0.10f, 0.044f), hiltMat);

        CreateCosmeticPart(PrimitiveType.Cube, swordRoot.transform, new Vector3(0f, 0.11f, 0f), Quaternion.identity, new Vector3(0.26f, 0.036f, 0.068f), goldMat);
        AddMeshPart(BuildConeMesh(0.032f, 0.08f, 6), swordRoot.transform, new Vector3(-0.13f, 0.11f, 0f), Quaternion.Euler(0f, 0f, 75f), Vector3.one, goldMat);
        AddMeshPart(BuildConeMesh(0.032f, 0.08f, 6), swordRoot.transform, new Vector3(0.13f, 0.11f, 0f), Quaternion.Euler(0f, 0f, -75f), Vector3.one, goldMat);
        AddMeshPart(BuildDiamondCrystalMesh(0.048f, 0.09f, 6), swordRoot.transform, new Vector3(0f, 0.11f, 0f), Quaternion.identity, Vector3.one, iceBladeMat);

        AddMeshPart(BuildSwordBladeMesh(0.11f, 0.034f, 0.74f), swordRoot.transform, new Vector3(0f, 0.12f, 0f), Quaternion.identity, Vector3.one, iceBladeMat);
        AddMeshPart(BuildSwordBladeMesh(0.048f, 0.042f, 0.62f), swordRoot.transform, new Vector3(0f, 0.13f, 0f), Quaternion.identity, Vector3.one, coreMat);

        snowSwordTransform = swordRoot.transform;
        swordBaseLocalPos = snowSwordTransform.localPosition;
        swordBaseLocalRot = snowSwordTransform.localRotation;
        swordBaseLocalScale = snowSwordTransform.localScale;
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
        if (!debugPreviewMode) lastAppliedCosmetic = cos;
        if (activeCosmeticObj) Destroy(activeCosmeticObj);
        if (cos == CosmeticType.None || HubShopStation.CosmeticsBlocked) return;

        float headCrownY = defaultHeight * 0.84f;
        foreach (Transform t in GetComponentsInChildren<Transform>(true))
        {
            string n = t.name.ToLower();
            if (n.Contains("head") && !n.Contains("mch") && !n.Contains("org") && !n.Contains("ik"))
            {
                headCrownY = (t.position.y - transform.position.y) + 0.14f;
                break;
            }
        }

        activeCosmeticObj = new GameObject("EquippedCosmetic");
        activeCosmeticObj.transform.SetParent(transform, false);
        activeCosmeticObj.transform.localScale = Vector3.one * Mathf.Max(0.05f, cosmeticScaleMult);
        cosmeticBaseLocalPos = new Vector3(0f, headCrownY, 0.02f);
        activeCosmeticObj.transform.localPosition = cosmeticBaseLocalPos + cosmeticPosOffset;
        activeCosmeticObj.transform.localEulerAngles = cosmeticRotOffset;

        Shader sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard") ?? Shader.Find("Sprites/Default");
        Material redMat = new Material(sh) { color = new Color(0.90f, 0.09f, 0.12f, 1f) };
        Material whiteMat = new Material(sh) { color = new Color(0.98f, 0.99f, 1f, 1f) };
        Material iceMat = new Material(sh) { color = new Color(0.32f, 0.92f, 1f, 1f) };
        if (iceMat.HasProperty("_Smoothness")) iceMat.SetFloat("_Smoothness", 0.95f);
        Material silverMat = new Material(sh) { color = new Color(0.80f, 0.88f, 0.96f, 1f) };
        if (silverMat.HasProperty("_Metallic")) silverMat.SetFloat("_Metallic", 0.8f);
        Material darkLensMat = new Material(sh) { color = new Color(0.04f, 0.05f, 0.08f, 1f) };
        if (darkLensMat.HasProperty("_Smoothness")) darkLensMat.SetFloat("_Smoothness", 0.95f);
        Material frameMat = new Material(sh) { color = new Color(0.16f, 0.18f, 0.22f, 1f) };

        if (cos == CosmeticType.SantaHat)
        {
            AddMeshPart(BuildTorusMesh(0.145f, 0.036f, 24, 12), activeCosmeticObj.transform, new Vector3(0f, -0.02f, 0f), Quaternion.identity, Vector3.one, whiteMat);
            AddMeshPart(BuildBentConeMesh(0.140f, 0.36f, 0.12f, 20, 10), activeCosmeticObj.transform, new Vector3(0f, -0.01f, 0f), Quaternion.Euler(0f, 25f, 0f), Vector3.one, redMat);
            CreateCosmeticPart(PrimitiveType.Sphere, activeCosmeticObj.transform, new Vector3(0.045f, 0.33f, -0.11f), Quaternion.identity, Vector3.one * 0.085f, whiteMat);
        }
        else if (cos == CosmeticType.IceCrown)
        {
            AddMeshPart(BuildTorusMesh(0.138f, 0.024f, 24, 10), activeCosmeticObj.transform, new Vector3(0f, -0.02f, 0f), Quaternion.identity, Vector3.one, silverMat);
            for (int i = 0; i != 8; i++)
            {
                float a = i * 45f * Mathf.Deg2Rad;
                float spireH = (i % 2 == 0) ? 0.17f : 0.11f;
                Vector3 pos = new Vector3(Mathf.Sin(a) * 0.135f, -0.01f, Mathf.Cos(a) * 0.135f);
                Quaternion rot = Quaternion.LookRotation(new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a))) * Quaternion.Euler(14f, 0f, 0f);
                AddMeshPart(BuildConeMesh(0.026f, spireH, 6), activeCosmeticObj.transform, pos, rot, Vector3.one, iceMat);
            }
            AddMeshPart(BuildDiamondCrystalMesh(0.032f, 0.065f, 6), activeCosmeticObj.transform, new Vector3(0f, -0.015f, 0.155f), Quaternion.identity, Vector3.one, iceMat);
        }
        else if (cos == CosmeticType.RedScarf)
        {
            AddMeshPart(BuildTorusMesh(0.195f, 0.042f, 24, 12), activeCosmeticObj.transform, new Vector3(0f, -0.22f, 0f), Quaternion.Euler(5f, 0f, 0f), Vector3.one, redMat);
            AddMeshPart(BuildTorusMesh(0.190f, 0.036f, 24, 12), activeCosmeticObj.transform, new Vector3(0f, -0.26f, 0.005f), Quaternion.Euler(-4f, 0f, 0f), Vector3.one, whiteMat);
            CreateCosmeticPart(PrimitiveType.Sphere, activeCosmeticObj.transform, new Vector3(0.15f, -0.24f, 0.15f), Quaternion.identity, new Vector3(0.09f, 0.08f, 0.09f), redMat);
            AddMeshPart(BuildCurvedRibbonMesh(0.075f, 0.28f, 0.024f, 0.07f), activeCosmeticObj.transform, new Vector3(0.15f, -0.25f, 0.16f), Quaternion.Euler(-10f, 18f, -6f), Vector3.one, redMat);
            AddMeshPart(BuildCurvedRibbonMesh(0.070f, 0.30f, 0.024f, -0.08f), activeCosmeticObj.transform, new Vector3(0.17f, -0.24f, -0.14f), Quaternion.Euler(14f, -12f, -10f), Vector3.one, redMat);
        }
        else if (cos == CosmeticType.CoolShades)
        {
            AddMeshPart(BuildCurvedVisorMesh(0.158f, 0.052f, 66f), activeCosmeticObj.transform, new Vector3(0f, -0.085f, 0.01f), Quaternion.identity, Vector3.one, darkLensMat);
            AddMeshPart(BuildCurvedVisorMesh(0.161f, 0.015f, 72f), activeCosmeticObj.transform, new Vector3(0f, -0.056f, 0.012f), Quaternion.identity, Vector3.one, frameMat);
            CreateCosmeticPart(PrimitiveType.Cube, activeCosmeticObj.transform, new Vector3(-0.135f, -0.06f, 0.04f), Quaternion.Euler(0f, -8f, 0f), new Vector3(0.016f, 0.015f, 0.18f), frameMat);
            CreateCosmeticPart(PrimitiveType.Cube, activeCosmeticObj.transform, new Vector3(0.135f, -0.06f, 0.04f), Quaternion.Euler(0f, 8f, 0f), new Vector3(0.016f, 0.015f, 0.18f), frameMat);
        }
    }

    void LateUpdate()
    {
        if (debugPreviewMode)
        {
            if (!wasDebugPreviewMode || debugPreviewCosmetic != lastDebugCosmetic)
            {
                ApplyCosmetic(debugPreviewCosmetic);
                lastDebugCosmetic = debugPreviewCosmetic;
            }
            if (debugForceShowSword)
            {
                if (!snowSwordTransform) BuildSnowSword();
                if (snowSwordTransform && !snowSwordTransform.gameObject.activeSelf)
                    snowSwordTransform.gameObject.SetActive(true);
            }
        }
        else if (wasDebugPreviewMode)
        {
            ApplyCosmetic(lastAppliedCosmetic);
            if (snowSwordTransform)
                snowSwordTransform.gameObject.SetActive(hasSnowSword && swordDrawn);
        }
        wasDebugPreviewMode = debugPreviewMode;

        if (activeCosmeticObj)
        {
            float crouchDrop = (defaultHeight - controller.height) * 0.85f;
            activeCosmeticObj.transform.localPosition = cosmeticBaseLocalPos + cosmeticPosOffset - Vector3.up * crouchDrop;
            activeCosmeticObj.transform.localEulerAngles = cosmeticRotOffset;
            activeCosmeticObj.transform.localScale = Vector3.one * Mathf.Max(0.05f, cosmeticScaleMult);
        }

        if (snowSwordTransform && snowSwordTransform.gameObject.activeSelf)
        {
            snowSwordTransform.localPosition = swordBaseLocalPos + swordPosOffset;
            snowSwordTransform.localRotation = swordBaseLocalRot * Quaternion.Euler(swordRotOffset);
            snowSwordTransform.localScale = swordBaseLocalScale * Mathf.Max(0.05f, swordScaleMult);
        }
    }

    private void AddMeshPart(Mesh mesh, Transform parent, Vector3 pos, Quaternion rot, Vector3 scale, Material mat)
    {
        GameObject obj = new GameObject("MeshPart");
        obj.transform.SetParent(parent, false);
        obj.transform.localPosition = pos;
        obj.transform.localRotation = rot;
        obj.transform.localScale = scale;
        obj.AddComponent<MeshFilter>().sharedMesh = mesh;
        obj.AddComponent<MeshRenderer>().material = mat;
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
        if (debugPreviewMode) return;
        if (tpsCamera && tpsCamera.IsAnyMenuOpen) return;

        if (!cameraTransform)
        {
            var cam = Camera.main ? Camera.main : FindAnyObjectByType<Camera>();
            if (cam)
            {
                cameraTransform = cam.transform;
                mainCam = cam;
                tpsCamera = cam.GetComponent<TPSCamera>();
            }
            if (!cameraTransform) return;
        }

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

    private static Mesh BuildConeMesh(float radius, float height, int sides)
    {
        Mesh m = new Mesh();
        Vector3[] verts = new Vector3[sides + 2]; verts[0] = new Vector3(0f, height, 0f); verts[sides + 1] = Vector3.zero;
        for (int i = 0; i != sides; i++) { float a = i * Mathf.PI * 2f / sides; verts[i + 1] = new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius); }
        int[] tris = new int[sides * 6];
        for (int i = 0; i != sides; i++) { int n = (i + 1) % sides; tris[i * 3] = 0; tris[i * 3 + 1] = n + 1; tris[i * 3 + 2] = i + 1; int b = sides * 3 + i * 3; tris[b] = sides + 1; tris[b + 1] = i + 1; tris[b + 2] = n + 1; }
        m.vertices = verts; m.triangles = tris; m.RecalculateNormals();
        return m;
    }

    private static Mesh BuildBentConeMesh(float radius, float height, float bendBack, int sides, int rings)
    {
        Mesh m = new Mesh();
        Vector3[] verts = new Vector3[(rings + 1) * sides + 1];
        for (int r = 0; r != rings + 1; r++)
        {
            float t = (float)r / rings, rad = radius * (1f - t * 0.92f), y = height * Mathf.Sin(t * Mathf.PI * 0.5f), zOff = -bendBack * t * t;
            for (int s = 0; s != sides; s++) { float a = s * Mathf.PI * 2f / sides; verts[r * sides + s] = new Vector3(Mathf.Cos(a) * rad, y, Mathf.Sin(a) * rad + zOff); }
        }
        int tipIdx = verts.Length - 1;
        verts[tipIdx] = new Vector3(0f, height * 0.96f, -bendBack * 1.15f);
        var tris = new System.Collections.Generic.List<int>();
        for (int r = 0; r != rings; r++)
            for (int s = 0; s != sides; s++) { int ns = (s + 1) % sides, a = r * sides + s, b = r * sides + ns, c = (r + 1) * sides + s, d = (r + 1) * sides + ns; tris.Add(a); tris.Add(b); tris.Add(c); tris.Add(b); tris.Add(d); tris.Add(c); }
        for (int s = 0; s != sides; s++) { int ns = (s + 1) % sides; tris.Add(rings * sides + s); tris.Add(rings * sides + ns); tris.Add(tipIdx); }
        m.vertices = verts; m.triangles = tris.ToArray(); m.RecalculateNormals();
        return m;
    }

    private static Mesh BuildTorusMesh(float majorR, float minorR, int segs, int sides)
    {
        Mesh m = new Mesh();
        Vector3[] verts = new Vector3[segs * sides];
        for (int i = 0; i != segs; i++)
        {
            float u = i * Mathf.PI * 2f / segs; Vector3 center = new Vector3(Mathf.Cos(u) * majorR, 0f, Mathf.Sin(u) * majorR);
            for (int j = 0; j != sides; j++) { float v = j * Mathf.PI * 2f / sides; verts[i * sides + j] = center + new Vector3(Mathf.Cos(u) * Mathf.Cos(v) * minorR, Mathf.Sin(v) * minorR, Mathf.Sin(u) * Mathf.Cos(v) * minorR); }
        }
        int[] tris = new int[segs * sides * 6]; int idx = 0;
        for (int i = 0; i != segs; i++) { int ni = (i + 1) % segs; for (int j = 0; j != sides; j++) { int nj = (j + 1) % sides, a = i * sides + j, b = ni * sides + j, c = i * sides + nj, d = ni * sides + nj; tris[idx++] = a; tris[idx++] = c; tris[idx++] = b; tris[idx++] = b; tris[idx++] = c; tris[idx++] = d; } }
        m.vertices = verts; m.triangles = tris; m.RecalculateNormals();
        return m;
    }

    private static Mesh BuildDiamondCrystalMesh(float radius, float height, int sides)
    {
        Mesh m = new Mesh();
        Vector3[] verts = new Vector3[sides + 2]; verts[0] = new Vector3(0f, height * 0.5f, 0f); verts[sides + 1] = new Vector3(0f, -height * 0.5f, 0f);
        for (int i = 0; i != sides; i++) { float a = i * Mathf.PI * 2f / sides; verts[i + 1] = new Vector3(Mathf.Cos(a) * radius, 0f, Mathf.Sin(a) * radius); }
        int[] tris = new int[sides * 6];
        for (int i = 0; i != sides; i++) { int ni = (i + 1) % sides; tris[i * 3] = 0; tris[i * 3 + 1] = ni + 1; tris[i * 3 + 2] = i + 1; int b = sides * 3 + i * 3; tris[b] = sides + 1; tris[b + 1] = i + 1; tris[b + 2] = ni + 1; }
        m.vertices = verts; m.triangles = tris; m.RecalculateNormals();
        return m;
    }

    private static Mesh BuildSwordBladeMesh(float width, float thickness, float length)
    {
        Mesh m = new Mesh();
        float hw = width * 0.5f, ht = thickness * 0.5f, shoulder = length * 0.80f;
        m.vertices = new[] { new Vector3(-hw, 0f, 0f), new Vector3(0f, 0f, ht), new Vector3(hw, 0f, 0f), new Vector3(0f, 0f, -ht), new Vector3(-hw * 0.88f, shoulder, 0f), new Vector3(0f, shoulder, ht * 0.85f), new Vector3(hw * 0.88f, shoulder, 0f), new Vector3(0f, shoulder, -ht * 0.85f), new Vector3(0f, length, 0f) };
        m.triangles = new[] { 0, 1, 4, 1, 5, 4, 1, 2, 5, 2, 6, 5, 2, 3, 6, 3, 7, 6, 3, 0, 7, 0, 4, 7, 4, 5, 8, 5, 6, 8, 6, 7, 8, 7, 4, 8, 0, 2, 1, 0, 3, 2 };
        m.RecalculateNormals();
        return m;
    }

    private static Mesh BuildCurvedVisorMesh(float radius, float height, float arcDeg)
    {
        Mesh m = new Mesh(); int segs = 14; Vector3[] verts = new Vector3[(segs + 1) * 2];
        for (int i = 0; i != segs + 1; i++) { float a = ((float)i / segs - 0.5f) * arcDeg * Mathf.Deg2Rad; verts[i * 2] = new Vector3(Mathf.Sin(a) * radius, height * 0.5f, Mathf.Cos(a) * radius); verts[i * 2 + 1] = new Vector3(Mathf.Sin(a) * radius, -height * 0.5f, Mathf.Cos(a) * radius); }
        int[] tris = new int[segs * 6];
        for (int i = 0; i != segs; i++) { int a = i * 2, b = a + 1, c = a + 2, d = a + 3; tris[i * 6] = a; tris[i * 6 + 1] = c; tris[i * 6 + 2] = b; tris[i * 6 + 3] = b; tris[i * 6 + 4] = c; tris[i * 6 + 5] = d; }
        m.vertices = verts; m.triangles = tris; m.RecalculateNormals();
        return m;
    }
    private static Mesh BuildCurvedRibbonMesh(float width, float length, float thick, float curveZ)
    {
        Mesh m = new Mesh(); int segs = 6; Vector3[] verts = new Vector3[(segs + 1) * 2];
        for (int i = 0; i != segs + 1; i++) { float t = (float)i / segs; verts[i * 2] = new Vector3(-width * 0.5f, -length * t, curveZ * t * t); verts[i * 2 + 1] = new Vector3(width * 0.5f, -length * t, curveZ * t * t); }
        int[] tris = new int[segs * 12];
        for (int i = 0; i != segs; i++) { int a = i * 2, b = a + 1, c = a + 2, d = a + 3, o = i * 12; tris[o] = a; tris[o + 1] = b; tris[o + 2] = c; tris[o + 3] = b; tris[o + 4] = d; tris[o + 5] = c; tris[o + 6] = a; tris[o + 7] = c; tris[o + 8] = b; tris[o + 9] = b; tris[o + 10] = c; tris[o + 11] = d; }
        m.vertices = verts; m.triangles = tris; m.RecalculateNormals();
        return m;
    }
}