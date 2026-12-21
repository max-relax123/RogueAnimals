using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

[RequireComponent(typeof(CharacterController)), RequireComponent(typeof(AnimalAnimations)), RequireComponent(typeof(Health))]
public class EnemyAI : MonoBehaviour
{
    public Transform playerTarget, gunMuzzle;
    public GameObject bulletPrefab;
    public bool showDebugVision = false;
    public float viewDistance = 32f, viewAngle = 120f, standingDetectTime = 1.5f, crouchedDetectTime = 3.5f, patrolRadius = 12f, patrolSpeed = 2.2f;
    public float preferredCombatRange = 13f, moveSpeed = 3.8f, jumpForce = 5.4f, fireCooldown = 0.45f, bulletSpeed = 135f, bulletScale = 0.03f, aimSpread = 0.045f;
    public Vector3 bulletModelRotationOffset = new Vector3(90f, 0f, 0f);

    private CharacterController controller;
    private AnimalAnimations anim, playerAnim;
    private Health health;
    private float verticalVelocity, nextFireTime, defaultHeight, stuckTimer, lastHealth, avoidBias, detectionProgress, patrolWaitTimer, jumpCooldown, stageDamageMult = 1f;
    private Vector3 defaultCenter, lastProgressPos, spawnOrigin, patrolTarget;
    private bool isAlerted, canSeePlayer;
    private Material particleMat, bloodMarkMat;

#if UNITY_EDITOR
    void Reset() => AutoFindAssets();
    void OnValidate() { if (!bulletPrefab || !gunMuzzle) AutoFindAssets(); }
    private void AutoFindAssets()
    {
        if (!bulletPrefab) { var g = AssetDatabase.FindAssets("bullet_9_mm"); if (g.Length > 0) bulletPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(g[0])); }
        if (!gunMuzzle) foreach (Transform t in GetComponentsInChildren<Transform>(true)) if (t.name == "GunMuzzle") { gunMuzzle = t; break; }
    }
#endif

    void Start()
    {
        gameObject.tag = "Enemy";
        controller = GetComponent<CharacterController>();
        anim = GetComponent<AnimalAnimations>();
        health = GetComponent<Health>();
        defaultHeight = controller.height; defaultCenter = controller.center;
        spawnOrigin = patrolTarget = lastProgressPos = transform.position;
        avoidBias = Random.value > 0.5f ? 1f : -1f;

        if (RogueliteManager.Instance && health)
        {
            int stage = RogueliteManager.Instance.currentStage;
            health.maxHealth *= (1f + (stage - 1) * 0.25f);
            health.currentHealth = health.maxHealth;
            health.coinDropAmount += (stage - 1) * 8;
            stageDamageMult = 1f + (stage - 1) * 0.15f;
        }
        lastHealth = health ? health.maxHealth : 100f;

        if (!playerTarget) { var p = FindAnyObjectByType<TPSController>(); if (p) playerTarget = p.transform; }
        if (playerTarget) playerAnim = playerTarget.GetComponent<AnimalAnimations>();

        if (!gunMuzzle)
            foreach (Transform t in GetComponentsInChildren<Transform>(true))
                if (t.name.ToLower().Contains("gun") && t != transform)
                {
                    var m = new GameObject("GunMuzzle"); m.transform.SetParent(t, false); m.transform.localPosition = new Vector3(0f, 0.08f, 0.22f); gunMuzzle = m.transform; break;
                }

        particleMat = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Particles/Standard Unlit") ?? Shader.Find("Sprites/Default"));
        bloodMarkMat = CreateBloodMarkMaterial();
        PickNewPatrolPoint();
    }
    void Update()
    {
        if (health && health.isDead)
        {
            enabled = false;
            return;
        }

        if (!playerTarget) return;
        var pHp = playerTarget.GetComponent<Health>();
        if (pHp && pHp.isDead) { isAlerted = canSeePlayer = false; detectionProgress = 0f; UpdatePatrol(); return; }

        if (jumpCooldown > 0f) jumpCooldown -= Time.deltaTime;

        verticalVelocity = (controller.isGrounded && verticalVelocity < 0f) ? -2f : verticalVelocity - 14f * Time.deltaTime;
        anim.isGrounded = controller.isGrounded;
        anim.verticalSpeed = verticalVelocity;

        if (health && health.currentHealth < lastHealth)
        {
            lastHealth = health.currentHealth;
            isAlerted = true;
            detectionProgress = 1f;
        }

        canSeePlayer = CheckFOV();

        if (!isAlerted)
        {
            if (canSeePlayer)
            {
                float req = (playerAnim && playerAnim.isCrouching) ? crouchedDetectTime : standingDetectTime;
                detectionProgress = Mathf.Clamp01(detectionProgress + Time.deltaTime / Mathf.Max(req, 0.1f));
                Vector3 look = Vector3.ProjectOnPlane(playerTarget.position - transform.position, Vector3.up);
                if (look.sqrMagnitude > 0.01f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(look.normalized), 5f * Time.deltaTime);

                if (detectionProgress >= 1f) isAlerted = true;
                else { anim.moveState = 0f; anim.isAiming = false; controller.Move(Vector3.up * (verticalVelocity * Time.deltaTime)); return; }
            }
            else { detectionProgress = Mathf.Clamp01(detectionProgress - Time.deltaTime * 0.35f); UpdatePatrol(); return; }
        }

        float dist = Vector3.Distance(transform.position, playerTarget.position);
        Vector3 toPlayer = Vector3.ProjectOnPlane(playerTarget.position - transform.position, Vector3.up).normalized;
        UpdateOpenCombat(toPlayer, dist);
    }

    private void TryJumpObstacle(Vector3 moveDir)
    {
        if (!controller.isGrounded || jumpCooldown > 0f || moveDir.sqrMagnitude < 0.01f) return;
        Vector3 lowOrigin = transform.position + Vector3.up * 0.35f;
        Vector3 highOrigin = transform.position + Vector3.up * 1.15f;
        if (Physics.Raycast(lowOrigin, moveDir, out RaycastHit lowHit, 1.0f) && Mathf.Abs(lowHit.normal.y) <= 0.3f)
        {
            if (!Physics.Raycast(highOrigin, moveDir, 1.15f))
            {
                verticalVelocity = jumpForce;
                jumpCooldown = 1.0f;
            }
        }
    }

    private bool CheckFOV()
    {
        Vector3 eye = transform.position + Vector3.up * 1.35f;
        float targetY = (playerAnim && playerAnim.isCrouching) ? 0.72f : 1.25f;
        Vector3 target = playerTarget.position + Vector3.up * targetY;
        Vector3 toP = target - eye;
        float dist = toP.magnitude;
        if (dist > viewDistance) return false;
        Vector3 flat = Vector3.ProjectOnPlane(toP, Vector3.up);
        if (flat.sqrMagnitude > 0.001f && Vector3.Angle(transform.forward, flat.normalized) > viewAngle * 0.5f) return false;
        return IsLineClear(eye, toP.normalized, Mathf.Max(0.1f, dist - 0.35f));
    }

    private void PickNewPatrolPoint()
    {
        for (int i = 0; i < 12; i++)
        {
            Vector2 r = Random.insideUnitCircle * patrolRadius;
            Vector3 c = spawnOrigin + new Vector3(r.x, 0f, r.y);
            if (Physics.Raycast(c + Vector3.up * 2f, Vector3.down, out RaycastHit h, 5f))
            {
                c.y = h.point.y;
                if (!Physics.CheckCapsule(c + Vector3.up * (controller.radius + 0.05f), c + Vector3.up * (defaultHeight - controller.radius), controller.radius * 0.95f))
                { patrolTarget = c; return; }
            }
        }
        patrolTarget = spawnOrigin;
    }

    private void UpdatePatrol()
    {
        anim.isAiming = anim.isCrouching = false;
        Vector3 flat = Vector3.ProjectOnPlane(patrolTarget - transform.position, Vector3.up);
        if (flat.magnitude <= 0.5f)
        {
            anim.moveState = 0f;
            if ((patrolWaitTimer -= Time.deltaTime) <= 0f) { patrolWaitTimer = Random.Range(1.2f, 2.5f); PickNewPatrolPoint(); }
            controller.Move(Vector3.up * (verticalVelocity * Time.deltaTime)); return;
        }
        if (CheckStuck(patrolSpeed)) { PickNewPatrolPoint(); return; }
        Vector3 dir = Steer(flat.normalized);
        anim.moveState = dir.sqrMagnitude > 0.05f ? 1f : 0f;
        if (dir.sqrMagnitude > 0.01f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir), 8f * Time.deltaTime);
        TryJumpObstacle(dir);
        controller.Move(((dir * patrolSpeed) + (Vector3.up * verticalVelocity)) * Time.deltaTime);
    }
    private void UpdateOpenCombat(Vector3 toPlayer, float dist)
    {
        anim.isCrouching = false; anim.isAiming = true;
        Vector3 strafe = Vector3.Cross(Vector3.up, toPlayer).normalized * avoidBias;
        Vector3 desired = dist > preferredCombatRange ? (toPlayer + strafe * 0.45f).normalized : (dist < 5f ? (-toPlayer + strafe * 0.6f).normalized : strafe);
        if (CheckStuck(moveSpeed)) avoidBias = -avoidBias;
        Vector3 dir = Steer(desired);
        anim.moveState = dir.sqrMagnitude > 0.05f ? 1f : 0f;
        if (toPlayer.sqrMagnitude > 0.01f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(toPlayer), 12f * Time.deltaTime);
        TryJumpObstacle(dir);
        controller.Move(((dir * moveSpeed) + (Vector3.up * verticalVelocity)) * Time.deltaTime);
        if (canSeePlayer && Time.time >= nextFireTime) { nextFireTime = Time.time + fireCooldown + Random.Range(0.1f, 0.35f); ShootAtPlayer(); }
    }

    private bool CheckStuck(float speed)
    {
        if ((stuckTimer += Time.deltaTime) < 0.4f) return false;
        float moved = Vector3.Distance(Vector3.ProjectOnPlane(transform.position, Vector3.up), Vector3.ProjectOnPlane(lastProgressPos, Vector3.up));
        lastProgressPos = transform.position; stuckTimer = 0f;
        if (moved < speed * 0.18f) { avoidBias = -avoidBias; return true; }
        return false;
    }

    private Vector3 Steer(Vector3 desired)
    {
        if (desired.sqrMagnitude < 0.001f) return Vector3.zero;
        Vector3 origin = transform.position + Vector3.up * 0.55f, d = desired.normalized;
        if (!IsBlocked(origin, d, 1.6f)) return d;
        for (int s = 1; s <= 8; s++)
        {
            Vector3 r = Quaternion.Euler(0f, s * 20f * avoidBias, 0f) * d; if (!IsBlocked(origin, r, 1.6f)) return r;
            Vector3 l = Quaternion.Euler(0f, -s * 20f * avoidBias, 0f) * d; if (!IsBlocked(origin, l, 1.6f)) return l;
        }
        return Quaternion.Euler(0f, 90f * avoidBias, 0f) * d;
    }

    private bool IsBlocked(Vector3 origin, Vector3 dir, float dist) =>
        Physics.SphereCast(origin, controller.radius * 0.85f, dir, out RaycastHit h, dist) && h.transform != transform && !h.transform.IsChildOf(transform) && Mathf.Abs(h.normal.y) <= 0.55f;

    private bool IsLineClear(Vector3 origin, Vector3 dir, float dist)
    {
        foreach (RaycastHit hit in Physics.RaycastAll(origin, dir, dist))
        {
            if (hit.transform == transform || hit.transform.IsChildOf(transform)) continue;
            if (playerTarget && (hit.transform == playerTarget || hit.transform.IsChildOf(playerTarget))) continue;
            if (hit.collider.CompareTag("Enemy") || hit.collider.CompareTag("Player")) continue;
            if (hit.collider.isTrigger) continue;
            return false;
        }
        return true;
    }

    private void ShootAtPlayer()
    {
        if ((health && health.isDead) || !bulletPrefab || !playerTarget) return;
        CombatAudio.PlayPistolShot(gunMuzzle ? gunMuzzle.position : transform.position + Vector3.up * 1.4f, 0.75f);
        anim.PlayShoot();
        Vector3 spawn = gunMuzzle ? gunMuzzle.position : transform.position + Vector3.up * 1.25f + transform.forward * 0.5f;

        float aimHeight = (playerAnim && playerAnim.isCrouching) ? 0.55f : 1.05f;
        Vector3 target = playerTarget.position + Vector3.up * aimHeight + Random.insideUnitSphere * (aimSpread * Vector3.Distance(spawn, playerTarget.position));
        Vector3 flat = Vector3.ProjectOnPlane(target - transform.position, Vector3.up);
        if (flat.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(flat.normalized);
        Vector3 dir = (target - spawn).normalized;
        anim.aimPitch = -Mathf.Asin(Mathf.Clamp(dir.y, -0.95f, 0.95f)) * Mathf.Rad2Deg;

        GameObject b = Instantiate(bulletPrefab, spawn, Quaternion.LookRotation(dir) * Quaternion.Euler(bulletModelRotationOffset));
        b.transform.localScale = Vector3.one * bulletScale;
        foreach (Collider c in b.GetComponentsInChildren<Collider>()) Destroy(c);

        var proj = b.AddComponent<BulletProjectile>();
        proj.direction = dir; proj.modelRotationOffset = bulletModelRotationOffset; proj.speed = bulletSpeed; proj.gravityDrop = 0f; proj.airDrag = 0f;
        proj.baseDamage = 12f * stageDamageMult; proj.owner = transform; proj.targetTag = "Player";
        proj.particleMat = particleMat; proj.bloodMarkMat = bloodMarkMat;
    }

    private Material CreateBloodMarkMaterial()
    {
        var tex = new Texture2D(64, 64, TextureFormat.RGBA32, false);
        var center = new Vector2(32f, 32f);
        for (int y = 0; y < 64; y++)
            for (int x = 0; x < 64; x++)
            {
                float d = Vector2.Distance(new Vector2(x, y), center), a = Mathf.Atan2(y - 32f, x - 32f), e = 28.8f + Mathf.Sin(a * 7f) * 3.5f + Mathf.Cos(a * 13f) * 2.5f;
                tex.SetPixel(x, y, d <= e ? new Color(Mathf.Lerp(0.32f, 0.58f, d / e), 0.01f, 0.01f, Mathf.Clamp01((e - d) / 4f) * 0.92f) : Color.clear);
            }
        tex.Apply();
        var mat = new Material(Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Sprites/Default")) { mainTexture = tex, color = new Color(0.75f, 0.02f, 0.02f, 0.95f) };
        if (mat.HasProperty("_Surface")) { mat.SetFloat("_Surface", 1f); mat.SetInt("_SrcBlend", 5); mat.SetInt("_DstBlend", 10); mat.SetInt("_ZWrite", 0); mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); mat.renderQueue = 3000; }
        return mat;
    }
}
