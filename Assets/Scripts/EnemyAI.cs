using UnityEngine;

[RequireComponent(typeof(CharacterController)), RequireComponent(typeof(AnimalAnimations)), RequireComponent(typeof(Health))]
public class EnemyAI : MonoBehaviour
{
    public Transform playerTarget, gunMuzzle;
    public GameObject bulletPrefab;
    public bool showDebugVision = false;
    public float viewDistance = 32f, viewAngle = 120f, standingDetectTime = 1.5f, crouchedDetectTime = 3.5f, patrolRadius = 12f, patrolSpeed = 2.5f;
    public float preferredCombatRange = 13f, moveSpeed = 4.6f, jumpForce = 6.2f, fireCooldown = 0.65f, throwSpeed = 44f, snowballSize = 0.11f, aimSpread = 0.055f;

    private CharacterController controller;
    private AnimalAnimations anim, playerAnim;
    private Health health;
    private float verticalVelocity, nextFireTime, defaultHeight, stuckTimer, lastHealth, avoidBias, detectionProgress, patrolWaitTimer, jumpCooldown, coverTimer, peekTimer, stageDamageMult = 1f;
    private Vector3 defaultCenter, lastProgressPos, spawnOrigin, patrolTarget, coverPoint, coverWallNormal;
    private bool isAlerted, canSeePlayer, hasCoverSpot, inCover, isPeeking;

    void Start()
    {
        gameObject.tag = "Enemy";
        controller = GetComponent<CharacterController>();
        anim = GetComponent<AnimalAnimations>();
        health = GetComponent<Health>();
        defaultHeight = controller.height; defaultCenter = controller.center;
        spawnOrigin = patrolTarget = lastProgressPos = transform.position;
        avoidBias = Random.value > 0.5f ? 1f : -1f;

        foreach (Transform t in GetComponentsInChildren<Transform>(true))
        {
            if (t == transform) continue;
            string n = t.name.ToLower();
            if (n.Contains("gun") || n.Contains("rifle") || n.Contains("shotgun"))
                t.gameObject.SetActive(false);
        }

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

        PickNewPatrolPoint();
    }

    void Update()
    {
        if (health && health.isDead) { enabled = false; return; }
        if (!playerTarget) return;
        var pHp = playerTarget.GetComponent<Health>();
        if (pHp && pHp.isDead) { isAlerted = canSeePlayer = inCover = hasCoverSpot = false; detectionProgress = 0f; UpdatePatrol(); return; }

        if (jumpCooldown > 0f) jumpCooldown -= Time.deltaTime;
        verticalVelocity = (controller.isGrounded && verticalVelocity < 0f) ? -2f : verticalVelocity - 14f * Time.deltaTime;
        anim.isGrounded = controller.isGrounded;
        anim.verticalSpeed = verticalVelocity;

        if (health && health.currentHealth < lastHealth)
        {
            lastHealth = health.currentHealth;
            isAlerted = true;
            detectionProgress = 1f;
            if (!hasCoverSpot && !inCover) FindCoverNearSelf();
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

                if (detectionProgress >= 1f) { isAlerted = true; FindCoverNearSelf(); }
                else { anim.moveState = 0f; anim.isAiming = false; controller.Move(Vector3.up * (verticalVelocity * Time.deltaTime)); return; }
            }
            else { detectionProgress = Mathf.Clamp01(detectionProgress - Time.deltaTime * 0.35f); UpdatePatrol(); return; }
        }

        float dist = Vector3.Distance(transform.position, playerTarget.position);
        Vector3 toPlayer = Vector3.ProjectOnPlane(playerTarget.position - transform.position, Vector3.up).normalized;

        if (inCover) { UpdateInCover(toPlayer, dist); return; }

        if (hasCoverSpot)
        {
            Vector3 toCover = Vector3.ProjectOnPlane(coverPoint - transform.position, Vector3.up);
            if (toCover.magnitude <= 0.65f)
            {
                if (IsPhysicallyBehindCover(transform.position, toPlayer))
                {
                    inCover = true; hasCoverSpot = false; isPeeking = false;
                    coverTimer = Random.Range(2.2f, 4.0f);
                    peekTimer = Random.Range(0.8f, 1.4f);
                    return;
                }
                hasCoverSpot = false;
            }
            else if (CheckStuck(moveSpeed))
            {
                hasCoverSpot = false;
            }
            else
            {
                Vector3 dir = Steer(toCover.normalized);
                anim.moveState = 2f; anim.isAiming = false;
                if (dir.sqrMagnitude > 0.01f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir), 12f * Time.deltaTime);
                TryJumpObstacle(dir);
                controller.Move(((dir * (moveSpeed * 1.25f)) + (Vector3.up * verticalVelocity)) * Time.deltaTime);
                return;
            }
        }

        UpdateOpenCombat(toPlayer, dist);
    }

    private bool IsPhysicallyBehindCover(Vector3 pos, Vector3 toPlayer)
    {
        if (Physics.Raycast(pos + Vector3.up * 0.55f, toPlayer, out RaycastHit hit, 1.65f))
        {
            if (hit.transform != transform && !hit.transform.IsChildOf(transform)
                && !hit.collider.CompareTag("Enemy") && !hit.collider.CompareTag("Player") && !hit.collider.isTrigger)
                return true;
        }
        return false;
    }

    private void FindCoverNearSelf()
    {
        if (!playerTarget) return;
        Vector3 toPlayer = Vector3.ProjectOnPlane(playerTarget.position - transform.position, Vector3.up).normalized;
        Collider[] cols = Physics.OverlapSphere(transform.position, 10f);
        float bestScore = float.MaxValue;

        foreach (Collider c in cols)
        {
            if (c.transform == transform || c.transform.IsChildOf(transform)) continue;
            if (c.CompareTag("Enemy") || c.CompareTag("Player") || c.isTrigger) continue;
            if (c.bounds.size.y < 0.75f || c.bounds.size.y > 3.5f) continue;

            Vector3 closest = c.ClosestPoint(transform.position);
            Vector3 awayFromPlayer = Vector3.ProjectOnPlane(closest - playerTarget.position, Vector3.up).normalized;
            Vector3 candidate = closest + awayFromPlayer * 0.75f;
            candidate.y = transform.position.y;

            if (Physics.Raycast(candidate + Vector3.up * 0.55f, toPlayer, out RaycastHit wallHit, 1.65f))
            {
                float d = Vector3.Distance(transform.position, candidate);
                if (d < bestScore) { bestScore = d; coverPoint = candidate; coverWallNormal = wallHit.normal; hasCoverSpot = true; }
            }
        }
    }

    private void UpdateInCover(Vector3 toPlayer, float dist)
    {
        coverTimer -= Time.deltaTime;
        peekTimer -= Time.deltaTime;

        bool stillBlocked = IsPhysicallyBehindCover(coverPoint, toPlayer);
        if (!stillBlocked || dist < 4.5f || coverTimer <= 0f || Vector3.Dot(coverWallNormal, toPlayer) > 0.25f)
        {
            inCover = isPeeking = anim.isInCover = anim.isPeekingCover = anim.isCrouching = false;
            return;
        }

        if (peekTimer <= 0f)
        {
            isPeeking = !isPeeking;
            peekTimer = isPeeking ? Random.Range(1.1f, 1.8f) : Random.Range(1.0f, 1.7f);
        }

        Vector3 side = Vector3.Cross(Vector3.up, coverWallNormal).normalized * avoidBias;
        Vector3 desiredPos = isPeeking ? (coverPoint + side * 0.85f) : coverPoint;
        Vector3 step = Vector3.ProjectOnPlane(desiredPos - transform.position, Vector3.up);

        bool isLow = !Physics.Raycast(coverPoint + Vector3.up * 1.25f, toPlayer, 1.65f);
        anim.isInCover = true;
        anim.isLowCover = isLow;
        anim.isPeekingCover = isPeeking;
        anim.isCrouching = isLow && !isPeeking;
        anim.isAiming = isPeeking;
        anim.moveState = step.magnitude > 0.1f ? 1f : 0f;

        if (toPlayer.sqrMagnitude > 0.01f)
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(toPlayer), 12f * Time.deltaTime);

        controller.Move(((step * 3.5f) + (Vector3.up * verticalVelocity)) * Time.deltaTime);

        if (isPeeking && canSeePlayer && Time.time >= nextFireTime)
        {
            nextFireTime = Time.time + fireCooldown + Random.Range(0.15f, 0.35f);
            ThrowSnowballAtPlayer();
        }
    }
    private void TryJumpObstacle(Vector3 moveDir)
    {
        if (!controller.isGrounded || jumpCooldown > 0f || moveDir.sqrMagnitude < 0.01f) return;
        Vector3 lowOrigin = transform.position + Vector3.up * 0.35f;
        Vector3 highOrigin = transform.position + Vector3.up * 1.15f;
        if (Physics.Raycast(lowOrigin, moveDir, out RaycastHit lowHit, 1.0f) && Mathf.Abs(lowHit.normal.y) <= 0.3f)
        {
            if (!Physics.Raycast(highOrigin, moveDir, 1.15f)) { verticalVelocity = jumpForce; jumpCooldown = 1.0f; }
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
        anim.isAiming = anim.isCrouching = anim.isInCover = anim.isPeekingCover = false;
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
        anim.isCrouching = anim.isInCover = anim.isPeekingCover = false;
        anim.isAiming = true;
        Vector3 strafe = Vector3.Cross(Vector3.up, toPlayer).normalized * avoidBias;
        Vector3 desired = dist > preferredCombatRange ? (toPlayer + strafe * 0.45f).normalized : (dist < 5f ? (-toPlayer + strafe * 0.6f).normalized : strafe);
        if (CheckStuck(moveSpeed)) avoidBias = -avoidBias;
        Vector3 dir = Steer(desired);
        anim.moveState = dir.sqrMagnitude > 0.05f ? 1f : 0f;
        if (toPlayer.sqrMagnitude > 0.01f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(toPlayer), 12f * Time.deltaTime);
        TryJumpObstacle(dir);
        controller.Move(((dir * moveSpeed) + (Vector3.up * verticalVelocity)) * Time.deltaTime);
        if (canSeePlayer && Time.time >= nextFireTime) { nextFireTime = Time.time + fireCooldown + Random.Range(0.15f, 0.35f); ThrowSnowballAtPlayer(); }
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

    private void ThrowSnowballAtPlayer()
    {
        if ((health && health.isDead) || !playerTarget) return;
        CombatAudio.PlayPistolShot(transform.position + Vector3.up * 1.2f, 0.55f);
        anim.PlayShoot();

        Vector3 spawn = transform.position + Vector3.up * 1.15f + transform.forward * 0.45f;
        float aimHeight = (playerAnim && playerAnim.isCrouching) ? 0.6f : 1.1f;
        float dist = Vector3.Distance(spawn, playerTarget.position);
        Vector3 target = playerTarget.position + Vector3.up * (aimHeight + dist * 0.04f) + Random.insideUnitSphere * (aimSpread * dist);

        Vector3 flat = Vector3.ProjectOnPlane(target - transform.position, Vector3.up);
        if (flat.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(flat.normalized);
        Vector3 dir = (target - spawn).normalized;
        anim.aimPitch = -Mathf.Asin(Mathf.Clamp(dir.y, -0.95f, 0.95f)) * Mathf.Rad2Deg;

        GameObject b = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        b.name = "EnemySnowball";
        Destroy(b.GetComponent<Collider>());
        b.transform.position = spawn;
        b.transform.localScale = Vector3.one * snowballSize;

        var proj = b.AddComponent<BulletProjectile>();
        proj.direction = dir;
        proj.speed = throwSpeed;
        proj.gravityDrop = 7.5f;
        proj.airDrag = 0.01f;
        proj.baseDamage = 12f * stageDamageMult;
        proj.owner = transform;
        proj.targetTag = "Player";
    }
}
