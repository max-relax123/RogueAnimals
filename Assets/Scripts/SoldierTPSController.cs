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
    public Transform cameraTransform;
    public GameObject bulletPrefab;
    public Transform gunMuzzle;
    public float bulletScale = 0.03f;
    public Vector3 bulletModelRotationOffset = new Vector3(90f, 0f, 0f);
    public float bulletSpeed = 160f;
    public float moveSpeed = 3.5f;
    public float sprintSpeed = 6.5f;
    public float crouchSpeed = 1.8f;
    public float aimMoveSpeed = 2.0f;
    public float coverMoveSpeed = 2.2f;
    public float coverDetectRange = 1.25f;
    public float turnSpeed = 12f;
    public float aimTurnSpeed = 20f;
    public float gravity = -9.81f;
    public float shootRange = 100f;
    public float backShootMaxDistance = 3.5f;
    public float fireCooldown = 0.2f;
    public string targetTag = "Enemy";
    [Range(0f, 1f)] public float headshotTopFraction = 0.08f;
    [Range(0f, 1f)] public float critChance = 0.25f;
    public Color bodyHitColor = Color.red;
    public Color headshotColor = Color.yellow;
    public Color critHitColor = Color.cyan;
    public Color bloodParticleColor = new Color(0.75f, 0.02f, 0.02f, 1f);

    private CharacterController controller;
    private SoldierAnimations anim;
    private Camera mainCam;
    private TPSCamera tpsCamera;
    private float verticalVelocity;
    private float nextFireTime;
    private Material particleMat;
    private Material bloodMarkMat;

    private bool isCrouching;
    private bool isInCover;
    private Vector3 coverNormal;
    private float defaultHeight;
    private Vector3 defaultCenter;

#if UNITY_EDITOR
    void Reset() => AutoAssignReferences();
    void OnValidate() { if (bulletPrefab == null || gunMuzzle == null) AutoAssignReferences(); }

    private void AutoAssignReferences()
    {
        if (bulletPrefab == null)
        {
            string[] guids = AssetDatabase.FindAssets("bullet_9_mm");
            if (guids.Length > 0) bulletPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(guids[0]));
        }
        if (gunMuzzle == null)
        {
            foreach (Transform t in GetComponentsInChildren<Transform>(true))
            {
                if (t.name == "GunMuzzle") { gunMuzzle = t; break; }
            }
        }
    }
#endif

    void Start()
    {
        controller = GetComponent<CharacterController>();
        anim = GetComponent<SoldierAnimations>();
        defaultHeight = controller.height;
        defaultCenter = controller.center;

        if (cameraTransform == null && Camera.main != null) cameraTransform = Camera.main.transform;
        if (cameraTransform != null)
        {
            mainCam = cameraTransform.GetComponent<Camera>();
            tpsCamera = cameraTransform.GetComponent<TPSCamera>();
        }
        if (gunMuzzle == null)
        {
            foreach (Transform t in GetComponentsInChildren<Transform>(true))
            {
                if (t.name.ToLower().Contains("gun") && t != transform)
                {
                    GameObject muzzle = new GameObject("GunMuzzle");
                    muzzle.transform.SetParent(t, false);
                    muzzle.transform.localPosition = new Vector3(0f, 0.08f, 0.22f);
                    gunMuzzle = muzzle.transform;
                    break;
                }
            }
        }
        Shader pShader = Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Particles/Standard Unlit") ?? Shader.Find("Sprites/Default");
        particleMat = new Material(pShader);
        bloodMarkMat = CreateBloodMarkMaterial();
    }
    void Update()
    {
        if (Keyboard.current == null) return;
        if (controller.isGrounded && verticalVelocity < 0f) verticalVelocity = -2f;
        verticalVelocity += gravity * Time.deltaTime;

        bool rightClickHeld = Mouse.current != null && Mouse.current.rightButton.isPressed;
        bool shiftHeld = Keyboard.current.leftShiftKey.isPressed;

        if (Keyboard.current.cKey.wasPressedThisFrame)
        {
            if (isInCover)
            {
                ExitCover();
                isCrouching = false;
            }
            else if (isCrouching)
            {
                isCrouching = false;
            }
            else if (!TryEnterCover())
            {
                isCrouching = true;
            }
        }

        if (shiftHeld && !rightClickHeld)
        {
            if (isInCover) ExitCover();
            isCrouching = false;
        }

        bool lowered = isCrouching || (isInCover && !rightClickHeld);
        anim.isAiming = rightClickHeld;
        anim.isCrouching = lowered;

        float targetHeight = lowered ? defaultHeight * 0.6f : defaultHeight;
        controller.height = Mathf.Lerp(controller.height, targetHeight, 12f * Time.deltaTime);
        controller.center = new Vector3(defaultCenter.x, controller.height * 0.5f, defaultCenter.z);

        if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame && Time.time >= nextFireTime)
        {
            nextFireTime = Time.time + fireCooldown;
            Shoot();
        }

        float h = (Keyboard.current.dKey.isPressed ? 1f : 0f) - (Keyboard.current.aKey.isPressed ? 1f : 0f);
        float v = (Keyboard.current.wKey.isPressed ? 1f : 0f) - (Keyboard.current.sKey.isPressed ? 1f : 0f);

        Vector3 camForward = Vector3.ProjectOnPlane(cameraTransform.forward, Vector3.up).normalized;
        Vector3 camRight = Vector3.ProjectOnPlane(cameraTransform.right, Vector3.up).normalized;

        if (isInCover)
        {
            HandleCoverMovement(h, rightClickHeld, camForward);
            return;
        }

        Vector3 moveDir = (camForward * v + camRight * h).normalized;
        bool isMoving = moveDir.magnitude >= 0.1f;
        bool isSprinting = isMoving && shiftHeld && !rightClickHeld && !isCrouching;

        anim.moveState = !isMoving ? 0f : (isSprinting ? 2f : 1f);

        float currentSpeed = isCrouching ? crouchSpeed : (rightClickHeld ? aimMoveSpeed : (isSprinting ? sprintSpeed : moveSpeed));

        if (rightClickHeld && rotateToCameraWhenAiming)
        {
            if (camForward.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(camForward), aimTurnSpeed * Time.deltaTime);
        }
        else if (isMoving)
        {
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(moveDir), turnSpeed * Time.deltaTime);
        }

        controller.Move(((moveDir * currentSpeed) + (Vector3.up * verticalVelocity)) * Time.deltaTime);
    }

    private bool TryEnterCover()
    {
        Vector3 origin = transform.position + Vector3.up * 0.6f;
        float closestDist = coverDetectRange;
        RaycastHit bestHit = default;
        bool found = false;

        for (int i = 0; i < 12; i++)
        {
            float angle = i * 30f;
            Vector3 dir = Quaternion.Euler(0f, angle, 0f) * Vector3.forward;
            if (Physics.Raycast(origin, dir, out RaycastHit hit, coverDetectRange))
            {
                if (hit.transform == transform || hit.transform.IsChildOf(transform)) continue;
                if (hit.collider.CompareTag(targetTag)) continue;
                if (hit.distance < closestDist)
                {
                    closestDist = hit.distance;
                    bestHit = hit;
                    found = true;
                }
            }
        }

        if (found)
        {
            isInCover = true;
            isCrouching = true;
            coverNormal = Vector3.ProjectOnPlane(bestHit.normal, Vector3.up).normalized;
            Vector3 snapPos = bestHit.point + coverNormal * (controller.radius + 0.05f);
            snapPos.y = transform.position.y;
            controller.enabled = false;
            transform.position = snapPos;
            controller.enabled = true;
            return true;
        }
        return false;
    }

    private void ExitCover()
    {
        isInCover = false;
    }

    private void HandleCoverMovement(float h, bool rightClickHeld, Vector3 camForward)
    {
        Vector3 wallRight = Vector3.Cross(Vector3.up, coverNormal).normalized;
        Vector3 wallCheckOrigin = transform.position + Vector3.up * 0.6f;

        if (Physics.Raycast(wallCheckOrigin, -coverNormal, out RaycastHit wallHit, coverDetectRange))
        {
            coverNormal = Vector3.ProjectOnPlane(wallHit.normal, Vector3.up).normalized;
        }
        else
        {
            ExitCover();
            isCrouching = false;
            return;
        }

        Vector3 slideDir = wallRight * h;
        bool sliding = Mathf.Abs(h) > 0.1f;

        if (sliding)
        {
            Vector3 nextCheckOrigin = wallCheckOrigin + slideDir * 0.35f;
            if (!Physics.Raycast(nextCheckOrigin, -coverNormal, coverDetectRange))
            {
                slideDir = Vector3.zero;
                sliding = false;
            }
        }

        anim.moveState = sliding ? 1f : 0f;

        if (rightClickHeld && rotateToCameraWhenAiming && camForward.sqrMagnitude > 0.01f)
        {
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(camForward), aimTurnSpeed * Time.deltaTime);
        }
        else if (coverNormal.sqrMagnitude > 0.01f)
        {
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(coverNormal), turnSpeed * Time.deltaTime);
        }

        Vector3 move = (slideDir * coverMoveSpeed) + (-coverNormal * 1.5f) + (Vector3.up * verticalVelocity);
        controller.Move(move * Time.deltaTime);
    }

    private void Shoot()
    {
        Vector3 frontSpawnPos = gunMuzzle != null ? gunMuzzle.position : transform.position + Vector3.up * 1.42f + transform.forward * 0.55f + transform.right * 0.18f;
        Ray camRay = mainCam != null ? mainCam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f)) : new Ray(cameraTransform.position, cameraTransform.forward);
        Vector3 aimTargetPoint = camRay.origin + camRay.direction * shootRange;
        bool isBackShot = false;

        RaycastHit[] camHits = Physics.RaycastAll(camRay, shootRange);
        System.Array.Sort(camHits, (a, b) => a.distance.CompareTo(b.distance));
        foreach (RaycastHit hit in camHits)
        {
            if (hit.transform == transform || hit.transform.IsChildOf(transform)) continue;

            Vector3 toHitFlat = Vector3.ProjectOnPlane(hit.point - transform.position, Vector3.up);
            bool behindSoldier = Vector3.Dot(toHitFlat, transform.forward) < -0.05f;
            if (behindSoldier && Vector3.Distance(transform.position, hit.point) > backShootMaxDistance) continue;

            aimTargetPoint = hit.point;
            isBackShot = behindSoldier;
            break;
        }

        Vector3 spawnPos;
        if (isBackShot)
        {
            anim.PlayBackShoot();
            spawnPos = transform.position + Vector3.up * 1.68f + transform.right * 0.25f - transform.forward * 0.15f;
        }
        else
        {
            anim.PlayShoot();
            if (rotateToCameraWhenAiming)
            {
                Vector3 flatForward = Vector3.ProjectOnPlane(cameraTransform.forward, Vector3.up);
                if (flatForward.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(flatForward.normalized);
            }
            spawnPos = frontSpawnPos;
        }

        Vector3 bulletDir = (aimTargetPoint - spawnPos).normalized;
        if (bulletPrefab == null) return;

        GameObject bulletObj = Instantiate(bulletPrefab, spawnPos, Quaternion.LookRotation(bulletDir) * Quaternion.Euler(bulletModelRotationOffset));
        bulletObj.transform.localScale = Vector3.one * bulletScale;
        foreach (Collider col in bulletObj.GetComponentsInChildren<Collider>()) Destroy(col);

        BulletProjectile proj = bulletObj.AddComponent<BulletProjectile>();
        proj.direction = bulletDir;
        proj.speed = bulletSpeed;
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
        Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        Vector2 center = new Vector2(size * 0.5f, size * 0.5f);
        float maxR = size * 0.45f;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dist = Vector2.Distance(new Vector2(x, y), center);
                float angle = Mathf.Atan2(y - center.y, x - center.x);
                float edge = maxR + Mathf.Sin(angle * 7f) * 3.5f + Mathf.Cos(angle * 13f) * 2.5f;
                tex.SetPixel(x, y, dist <= edge ? new Color(Mathf.Lerp(0.32f, 0.58f, dist / edge), 0.01f, 0.01f, Mathf.Clamp01((edge - dist) / 4f) * 0.92f) : Color.clear);
            }
        }
        tex.Apply();

        Material mat = new Material(Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default"));
        mat.mainTexture = tex;
        mat.color = new Color(0.75f, 0.02f, 0.02f, 0.95f);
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