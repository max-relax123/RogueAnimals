using UnityEngine;
using UnityEngine.InputSystem;
using KevinIglesias;

[RequireComponent(typeof(CharacterController))]
public class SoldierTPSController : MonoBehaviour
{
    public HumanSoldierController soldierController;
    public Transform cameraTransform;
    public GameObject bulletPrefab;
    public Transform gunMuzzle;
    public float bulletScale = 0.03f;
    public Vector3 bulletModelRotationOffset = new Vector3(90f, 0f, 0f);
    public float bulletSpeed = 160f;
    public float moveSpeed = 3.5f;
    public float aimMoveSpeed = 2.0f;
    public float turnSpeed = 12f;
    public float aimTurnSpeed = 20f;
    public float gravity = -9.81f;
    public float shootRange = 100f;
    public float fireCooldown = 0.2f;
    public string targetTag = "Enemy";
    [Range(0f, 1f)] public float headshotTopFraction = 0.05f;
    [Range(0f, 1f)] public float critChance = 0.25f;
    public Color bodyHitColor = Color.red;
    public Color headshotColor = Color.yellow;
    public Color critHitColor = Color.cyan;

    private CharacterController controller;
    private Camera mainCam;
    private float verticalVelocity;
    private float nextFireTime;
    private Material particleMat;
    private Material bloodMarkMat;

    void Start()
    {
        controller = GetComponent<CharacterController>();

        if (soldierController == null)
        {
            soldierController = GetComponent<HumanSoldierController>();
        }

        if (cameraTransform == null && Camera.main != null)
        {
            cameraTransform = Camera.main.transform;
        }

        if (cameraTransform != null)
        {
            mainCam = cameraTransform.GetComponent<Camera>();
        }

        Shader pShader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
        if (pShader == null) pShader = Shader.Find("Particles/Standard Unlit");
        if (pShader == null) pShader = Shader.Find("Sprites/Default");
        particleMat = new Material(pShader);

        bloodMarkMat = CreateBloodMarkMaterial();
    }

    void Update()
    {
        if (Keyboard.current == null || soldierController == null) return;

        if (controller.isGrounded && verticalVelocity < 0f)
        {
            verticalVelocity = -2f;
        }
        verticalVelocity += gravity * Time.deltaTime;

        bool rightClickHeld = Mouse.current != null && Mouse.current.rightButton.isPressed;
        soldierController.isAiming = rightClickHeld;

        if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame && Time.time >= nextFireTime)
        {
            nextFireTime = Time.time + fireCooldown;
            Shoot();
        }

        float h = 0f;
        float v = 0f;

        if (Keyboard.current.aKey.isPressed) h -= 1f;
        if (Keyboard.current.dKey.isPressed) h += 1f;
        if (Keyboard.current.wKey.isPressed) v += 1f;
        if (Keyboard.current.sKey.isPressed) v -= 1f;

        Vector3 camForward = cameraTransform.forward;
        Vector3 camRight = cameraTransform.right;
        camForward.y = 0f;
        camRight.y = 0f;
        camForward.Normalize();
        camRight.Normalize();

        Vector3 moveDir = (camForward * v + camRight * h).normalized;
        float currentMoveSpeed = rightClickHeld ? aimMoveSpeed : moveSpeed;

        if (moveDir.magnitude >= 0.1f)
        {
            soldierController.movement = SoldierMovement.Walk;
        }
        else
        {
            soldierController.movement = SoldierMovement.NoMovement;
        }

        if (rightClickHeld)
        {
            if (camForward.sqrMagnitude > 0.01f)
            {
                Quaternion targetRotation = Quaternion.LookRotation(camForward);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, aimTurnSpeed * Time.deltaTime);
            }
        }
        else if (moveDir.magnitude >= 0.1f)
        {
            Quaternion targetRotation = Quaternion.LookRotation(moveDir);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, turnSpeed * Time.deltaTime);
        }

        Vector3 finalMove = (moveDir * currentMoveSpeed) + (Vector3.up * verticalVelocity);
        controller.Move(finalMove * Time.deltaTime);
    }

    private void Shoot()
    {
        soldierController.action = SoldierAction.Shoot01;

        if (cameraTransform != null)
        {
            Vector3 flatForward = cameraTransform.forward;
            flatForward.y = 0f;
            if (flatForward.sqrMagnitude > 0.01f)
            {
                transform.rotation = Quaternion.LookRotation(flatForward.normalized);
            }
        }

        Ray camRay = mainCam != null
            ? mainCam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f))
            : new Ray(cameraTransform.position, cameraTransform.forward);

        Vector3 aimTargetPoint = camRay.origin + camRay.direction * shootRange;
        RaycastHit[] camHits = Physics.RaycastAll(camRay, shootRange);
        System.Array.Sort(camHits, (a, b) => a.distance.CompareTo(b.distance));

        foreach (RaycastHit hit in camHits)
        {
            if (hit.transform == transform || hit.transform.IsChildOf(transform))
            {
                continue;
            }
            aimTargetPoint = hit.point;
            break;
        }

        Vector3 spawnPos = gunMuzzle != null
            ? gunMuzzle.position
            : transform.position + Vector3.up * 1.42f + transform.forward * 0.55f + transform.right * 0.18f;

        Vector3 bulletDir = (aimTargetPoint - spawnPos).normalized;

        if (bulletPrefab != null)
        {
            Quaternion bulletRot = Quaternion.LookRotation(bulletDir) * Quaternion.Euler(bulletModelRotationOffset);
            GameObject bulletObj = Instantiate(bulletPrefab, spawnPos, bulletRot);
            bulletObj.transform.localScale = Vector3.one * bulletScale;

            foreach (Collider col in bulletObj.GetComponentsInChildren<Collider>())
            {
                Destroy(col);
            }

            BulletProjectile proj = bulletObj.AddComponent<BulletProjectile>();
            proj.direction = bulletDir;
            proj.speed = bulletSpeed;
            proj.owner = transform;
            proj.targetTag = targetTag;
            proj.headshotTopFraction = headshotTopFraction;
            proj.critChance = critChance;
            proj.bodyHitColor = bodyHitColor;
            proj.headshotColor = headshotColor;
            proj.critHitColor = critHitColor;
            proj.particleMat = particleMat;
            proj.bloodMarkMat = bloodMarkMat;
        }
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
                float splatter = Mathf.Sin(angle * 7f) * 3.5f + Mathf.Cos(angle * 13f) * 2.5f;
                float edge = maxR + splatter;

                if (dist <= edge)
                {
                    float alpha = Mathf.Clamp01((edge - dist) / 4f) * 0.92f;
                    float shade = Mathf.Lerp(0.32f, 0.58f, dist / edge);
                    tex.SetPixel(x, y, new Color(shade, 0.01f, 0.01f, alpha));
                }
                else
                {
                    tex.SetPixel(x, y, Color.clear);
                }
            }
        }
        tex.Apply();

        Shader shader = Shader.Find("Universal Render Pipeline/Unlit");
        if (shader == null) shader = Shader.Find("Sprites/Default");
        Material mat = new Material(shader);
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
