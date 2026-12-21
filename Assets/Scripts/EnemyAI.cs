using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

[RequireComponent(typeof(CharacterController)), RequireComponent(typeof(SoldierAnimations)), RequireComponent(typeof(Health))]
public class EnemyAI : MonoBehaviour
{
    public Transform playerTarget, gunMuzzle;
    public GameObject bulletPrefab;
    public bool showDebugVision = true;
    public float viewDistance = 32f, viewAngle = 110f, standingDetectTime = 2.5f, crouchedDetectTime = 5.0f, patrolRadius = 12f, patrolSpeed = 2.0f;
    public float preferredCombatRange = 14f, coverSearchRadius = 24f, moveSpeed = 3.4f, sprintSpeed = 6.0f, climbSpeed = 3.0f, jumpForce = 5.4f, peekStepDistance = 0.28f, fireCooldown = 0.42f, bulletSpeed = 135f, bulletScale = 0.03f, aimSpread = 0.04f;
    public Vector3 bulletModelRotationOffset = new Vector3(90f, 0f, 0f);

    private CharacterController controller;
    private SoldierAnimations anim, playerAnim;
    private Health health;
    private float verticalVelocity, nextFireTime, stateTimer, defaultHeight, stuckTimer, lastHealth, avoidBias, detectionProgress, patrolWaitTimer, jumpCooldown;
    private Vector3 defaultCenter, coverAnchorPos, coverNormal, lastProgressPos, spawnOrigin, patrolTarget, ladderNormal;
    private Collider currentCoverCol, lastCoverCol, activeLadder;
    private Vector2 currentPeekOffset;
    private bool hasCover, isPeeking, isAlerted, canSeePlayer, isClimbing;
    private int burstsAtCover;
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
        anim = GetComponent<SoldierAnimations>();
        health = GetComponent<Health>();
        defaultHeight = controller.height; defaultCenter = controller.center;
        spawnOrigin = patrolTarget = lastProgressPos = transform.position;
        lastHealth = health ? health.maxHealth : 100f;
        avoidBias = Random.value > 0.5f ? 1f : -1f;

        if (!playerTarget) { var p = FindAnyObjectByType<SoldierTPSController>(); if (p) playerTarget = p.transform; }
        if (playerTarget) playerAnim = playerTarget.GetComponent<SoldierAnimations>();

        if (!gunMuzzle)
            foreach (Transform t in GetComponentsInChildren<Transform>(true))
                if (t.name.ToLower().Contains("gun") && t != transform)
                {
                    var m = new GameObject("GunMuzzle"); m.transform.SetParent(t, false); m.transform.localPosition = new Vector3(0f, 0.08f, 0.22f); gunMuzzle = m.transform; break;
                }

        particleMat = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Particles/Standard Unlit") ?? Shader.Find("Sprites/Default"));
        bloodMarkMat = CreateBloodMarkMaterial();
        stateTimer = Random.Range(0.2f, 0.8f);
        PickNewPatrolPoint();
    }

    public void ResetAI()
    {
        hasCover = isPeeking = isAlerted = canSeePlayer = isClimbing = false;
        detectionProgress = stuckTimer = 0f; burstsAtCover = 0;
        currentCoverCol = lastCoverCol = activeLadder = null; currentPeekOffset = Vector2.zero;
        lastProgressPos = transform.position;
        if (health) lastHealth = health.maxHealth;
        stateTimer = 0.2f; PickNewPatrolPoint();
    }
    void Update()
    {
        if (!playerTarget) return;
        var pHp = playerTarget.GetComponent<Health>();
        if (pHp && pHp.isDead) { isAlerted = canSeePlayer = isClimbing = false; detectionProgress = 0f; UpdatePatrol(); return; }

        if (jumpCooldown > 0f) jumpCooldown -= Time.deltaTime;

        if (isClimbing)
        {
            UpdateClimbing();
            return;
        }

        verticalVelocity = (controller.isGrounded && verticalVelocity < 0f) ? -2f : verticalVelocity - 14f * Time.deltaTime;
        anim.isGrounded = controller.isGrounded;
        anim.verticalSpeed = verticalVelocity;

        if (health && health.currentHealth < lastHealth)
        {
            lastHealth = health.currentHealth; isAlerted = true; detectionProgress = 1f;
            if (hasCover && isPeeking) { isPeeking = false; stateTimer = Random.Range(0.8f, 1.3f); if (Random.value < 0.5f) LeaveCover(); }
        }

        canSeePlayer = CheckFOV();

        if (!isAlerted)
        {
            if (canSeePlayer)
            {
                float req = (playerAnim && playerAnim.isCrouching) ? crouchedDetectTime : standingDetectTime;
                detectionProgress = Mathf.Clamp01(detectionProgress + Time.deltaTime / Mathf.Max(req, 0.1f));
                Vector3 look = Vector3.ProjectOnPlane(playerTarget.position - transform.position, Vector3.up);
                if (look.sqrMagnitude > 0.01f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(look.normalized), 4f * Time.deltaTime);

                if (detectionProgress >= 1f) { isAlerted = true; stateTimer = 0f; }
                else { anim.moveState = 0f; anim.isAiming = anim.isCrouching = anim.isClimbing = false; controller.Move(Vector3.up * (verticalVelocity * Time.deltaTime)); return; }
            }
            else { detectionProgress = Mathf.Clamp01(detectionProgress - Time.deltaTime * 0.35f); UpdatePatrol(); return; }
        }

        float heightDiff = playerTarget.position.y - transform.position.y;
        if (heightDiff > 1.8f && TryClimbNearbyLadder()) return;

        float dist = Vector3.Distance(transform.position, playerTarget.position);
        stateTimer -= Time.deltaTime;
        Vector3 toPlayer = Vector3.ProjectOnPlane(playerTarget.position - transform.position, Vector3.up).normalized;

        if (hasCover && (Vector3.Dot(coverNormal, toPlayer) > 0.15f || dist > preferredCombatRange * 1.9f || burstsAtCover >= 2)) LeaveCover();

        if (!hasCover && stateTimer <= 0f)
        {
            if (FindBestCover(out coverAnchorPos, out coverNormal, out currentCoverCol))
            {
                hasCover = true; isPeeking = false; burstsAtCover = 0; stuckTimer = 0f;
                lastProgressPos = transform.position; stateTimer = Random.Range(1.0f, 1.8f);
            }
            else { lastCoverCol = null; stateTimer = 0.8f; }
        }

        if (hasCover) UpdateCover(toPlayer);
        else UpdateOpenCombat(toPlayer, dist);
    }
    private bool IsLadderObject(Collider col) => col != null && (col.CompareTag("Ladder") || col.name.ToLower().Contains("ladder") || col.transform.root.name.ToLower().Contains("ladder"));

    private Vector3 GetLadderFrontNormal(Collider col)
    {
        Vector3 n = col.bounds.size.x < col.bounds.size.z
            ? Vector3.ProjectOnPlane(col.transform.right, Vector3.up).normalized
            : Vector3.ProjectOnPlane(col.transform.forward, Vector3.up).normalized;
        if (n.sqrMagnitude < 0.01f) n = Vector3.forward;

        Vector3 topCheck = new Vector3(col.bounds.center.x, col.bounds.max.y - 0.25f, col.bounds.center.z);
        bool blockedNeg = Physics.Raycast(topCheck, -n, 1.2f);
        bool blockedPos = Physics.Raycast(topCheck, n, 1.2f);
        if (blockedNeg && !blockedPos) return n;
        if (blockedPos && !blockedNeg) return -n;

        Vector3 toEnemy = Vector3.ProjectOnPlane(transform.position - col.bounds.center, Vector3.up);
        return Vector3.Dot(n, toEnemy) >= 0f ? n : -n;
    }

    private Bounds GetLadderBounds(Collider col)
    {
        Transform root = col.transform.root != null && col.transform.root.name.ToLower().Contains("ladder") ? col.transform.root : col.transform;
        Bounds b = col.bounds;
        foreach (Collider c in root.GetComponentsInChildren<Collider>()) b.Encapsulate(c.bounds);
        return b;
    }

    private Vector3 GetLadderFrontNormal(Collider col, Bounds b)
    {
        Vector3 n = b.size.x < b.size.z
            ? Vector3.ProjectOnPlane(col.transform.right, Vector3.up).normalized
            : Vector3.ProjectOnPlane(col.transform.forward, Vector3.up).normalized;
        if (n.sqrMagnitude < 0.01f) n = Vector3.forward;

        Vector3 topCheck = new Vector3(b.center.x, b.max.y - 0.25f, b.center.z);
        bool blockedNeg = Physics.Raycast(topCheck, -n, 1.4f);
        bool blockedPos = Physics.Raycast(topCheck, n, 1.4f);
        if (blockedNeg && !blockedPos) return n;
        if (blockedPos && !blockedNeg) return -n;

        Vector3 toEnemy = Vector3.ProjectOnPlane(transform.position - b.center, Vector3.up);
        return Vector3.Dot(n, toEnemy) >= 0f ? n : -n;
    }

    private bool TryClimbNearbyLadder()
    {
        foreach (Collider col in Physics.OverlapSphere(transform.position, 20f))
        {
            if (!IsLadderObject(col)) continue;

            Bounds b = GetLadderBounds(col);
            Vector3 frontNormal = GetLadderFrontNormal(col, b);
            float halfThick = Mathf.Min(b.extents.x, b.extents.z);
            Vector3 frontEntryPos = new Vector3(b.center.x, transform.position.y, b.center.z) + frontNormal * (halfThick + controller.radius + 0.25f);
            Vector3 flatToEntry = Vector3.ProjectOnPlane(frontEntryPos - transform.position, Vector3.up);

            if (flatToEntry.magnitude <= 0.55f)
            {
                ladderNormal = frontNormal;
                isClimbing = true;
                hasCover = false;
                activeLadder = col;
                stuckTimer = 0f;
                lastProgressPos = transform.position;
                verticalVelocity = 0f;

                controller.enabled = false;
                transform.position = frontEntryPos;
                transform.rotation = Quaternion.LookRotation(-ladderNormal);
                controller.enabled = true;
                return true;
            }
            else
            {
                Vector3 dir = Steer(flatToEntry.normalized);
                anim.isClimbing = anim.isCrouching = anim.isAiming = false;
                anim.moveState = 2f;
                if (dir.sqrMagnitude > 0.01f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir), 12f * Time.deltaTime);
                controller.Move(((dir * sprintSpeed) + (Vector3.up * verticalVelocity)) * Time.deltaTime);
                return true;
            }
        }
        return false;
    }

    private void UpdateClimbing()
    {
        if (!activeLadder || !playerTarget) { isClimbing = false; anim.isClimbing = false; return; }

        Bounds b = GetLadderBounds(activeLadder);
        float climbDir = playerTarget.position.y > transform.position.y + 0.2f ? 1f : (playerTarget.position.y < transform.position.y - 1.2f ? -1f : 0f);

        if (climbDir > 0f && transform.position.y >= b.max.y - 0.35f)
        {
            MantleOntoRoof(b);
            return;
        }

        if (climbDir < 0f && controller.isGrounded)
        {
            isClimbing = false;
            anim.isClimbing = false;
            return;
        }

        if (Mathf.Abs(climbDir) > 0.1f)
        {
            if ((stuckTimer += Time.deltaTime) >= 0.5f)
            {
                float vertMoved = Mathf.Abs(transform.position.y - lastProgressPos.y);
                lastProgressPos = transform.position;
                stuckTimer = 0f;
                if (vertMoved < 0.12f)
                {
                    if (climbDir > 0f && transform.position.y >= b.max.y - 1.2f)
                        MantleOntoRoof(b);
                    else
                    {
                        isClimbing = false;
                        anim.isClimbing = false;
                        controller.Move(ladderNormal * 0.45f);
                    }
                    return;
                }
            }
        }

        anim.isClimbing = true;
        anim.isGrounded = true;
        anim.verticalSpeed = 0f;
        anim.isCrouching = false;
        anim.isAiming = canSeePlayer;
        anim.climbVerticalInput = climbDir;
        anim.moveState = 0f;

        if (-ladderNormal.sqrMagnitude > 0.01f)
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(-ladderNormal), 16f * Time.deltaTime);

        float thick = Mathf.Min(b.extents.x, b.extents.z);
        Vector3 targetHoriz = new Vector3(b.center.x, transform.position.y, b.center.z) + ladderNormal * (thick + controller.radius + 0.22f);
        Vector3 horizCorrection = (targetHoriz - transform.position) * (12f * Time.deltaTime);
        Vector3 move = new Vector3(horizCorrection.x, climbDir * climbSpeed, horizCorrection.z);
        controller.Move(move * Time.deltaTime);

        if (canSeePlayer && Time.time >= nextFireTime)
        {
            nextFireTime = Time.time + fireCooldown + Random.Range(0.05f, 0.25f);
            ShootAtPlayer();
        }
    }

    private void MantleOntoRoof(Bounds b)
    {
        isClimbing = false;
        anim.isClimbing = false;
        float halfThick = Mathf.Min(b.extents.x, b.extents.z);
        Vector3 roofStepPos = new Vector3(b.center.x, b.max.y + 0.25f, b.center.z) - ladderNormal * (halfThick + controller.radius + 1.05f);
        if (Physics.Raycast(roofStepPos + Vector3.up * 1.2f, Vector3.down, out RaycastHit roofHit, 2.5f))
            roofStepPos.y = roofHit.point.y + 0.05f;

        controller.enabled = false;
        transform.position = roofStepPos;
        controller.enabled = true;
    }




    private void TryJumpObstacle(Vector3 moveDir)
    {
        if (!controller.isGrounded || jumpCooldown > 0f || moveDir.sqrMagnitude < 0.01f) return;
        Vector3 lowOrigin = transform.position + Vector3.up * 0.35f;
        Vector3 highOrigin = transform.position + Vector3.up * 1.15f;
        if (Physics.Raycast(lowOrigin, moveDir, out RaycastHit lowHit, 1.0f) && Mathf.Abs(lowHit.normal.y) <= 0.3f && !IsLadderObject(lowHit.collider))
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
        Vector3 eye = transform.position + Vector3.up * (anim.isCrouching ? 0.95f : 1.55f);
        Vector3 target = playerTarget.position + Vector3.up * ((playerAnim && playerAnim.isCrouching) ? 0.65f : 1.35f);
        Vector3 toP = target - eye; float dist = toP.magnitude;
        if (dist > viewDistance) return false;
        Vector3 flat = Vector3.ProjectOnPlane(toP, Vector3.up);
        if (!isClimbing && flat.sqrMagnitude > 0.001f && Vector3.Angle(transform.forward, flat.normalized) > viewAngle * 0.5f) return false;
        return IsLineClear(eye, toP.normalized, dist);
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
        anim.isAiming = anim.isCrouching = anim.isClimbing = false; anim.coverPeekOffset = Vector2.zero; SetHeight(defaultHeight);
        Vector3 flat = Vector3.ProjectOnPlane(patrolTarget - transform.position, Vector3.up);
        if (flat.magnitude <= 0.5f)
        {
            anim.moveState = 0f;
            if ((patrolWaitTimer -= Time.deltaTime) <= 0f) { patrolWaitTimer = Random.Range(1.5f, 3.0f); PickNewPatrolPoint(); }
            controller.Move(Vector3.up * (verticalVelocity * Time.deltaTime)); return;
        }
        if (CheckStuck(patrolSpeed)) { PickNewPatrolPoint(); return; }
        Vector3 dir = Steer(flat.normalized);
        anim.moveState = dir.sqrMagnitude > 0.05f ? 1f : 0f;
        if (dir.sqrMagnitude > 0.01f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir), 8f * Time.deltaTime);
        TryJumpObstacle(dir);
        controller.Move(((dir * patrolSpeed) + (Vector3.up * verticalVelocity)) * Time.deltaTime);
    }

    private void LeaveCover() { lastCoverCol = currentCoverCol; currentCoverCol = null; hasCover = isPeeking = false; burstsAtCover = 0; stateTimer = 0.1f; }

    private void UpdateCover(Vector3 toPlayer)
    {
        Vector3 flat = Vector3.ProjectOnPlane(coverAnchorPos - transform.position, Vector3.up);
        if (flat.magnitude > 0.42f)
        {
            isPeeking = anim.isCrouching = anim.isAiming = anim.isClimbing = false;
            currentPeekOffset = Vector2.Lerp(currentPeekOffset, Vector2.zero, 12f * Time.deltaTime);
            anim.moveState = 2f; anim.coverPeekOffset = Vector2.zero; SetHeight(defaultHeight);
            if (CheckStuck(sprintSpeed)) { LeaveCover(); return; }
            Vector3 dir = Steer(flat.normalized);
            if (dir.sqrMagnitude > 0.01f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir), 14f * Time.deltaTime);
            TryJumpObstacle(dir);
            controller.Move(((dir * sprintSpeed) + (Vector3.up * verticalVelocity)) * Time.deltaTime); return;
        }

        stuckTimer = 0f;
        if (stateTimer <= 0f) { if (isPeeking) burstsAtCover++; isPeeking = !isPeeking; stateTimer = isPeeking ? Random.Range(1.4f, 2.2f) : Random.Range(0.9f, 1.6f); }

        Vector3 wRight = Vector3.Cross(Vector3.up, coverNormal).normalized;
        Vector2 peek = Vector2.zero;
        if (isPeeking)
        {
            Vector3 cChest = coverAnchorPos + Vector3.up * 0.95f, sChest = coverAnchorPos + Vector3.up * 1.55f;
            bool rOk = IsLineClear(cChest + wRight * peekStepDistance, toPlayer, 1.4f), lOk = IsLineClear(cChest - wRight * peekStepDistance, toPlayer, 1.4f), tOk = IsLineClear(sChest, toPlayer, 1.4f);
            if (rOk && !lOk) peek = Vector2.right;
            else if (lOk && !rOk) peek = Vector2.left;
            else if (rOk && lOk) peek = new Vector2(Vector3.Dot(toPlayer, wRight) >= 0f ? 1f : -1f, 0f);
            else if (tOk) peek = Vector2.up;
            else { LeaveCover(); return; }
        }

        currentPeekOffset = Vector2.Lerp(currentPeekOffset, peek, 10f * Time.deltaTime);
        bool lowered = !isPeeking || currentPeekOffset.y < 0.45f;
        anim.moveState = 0f; anim.isAiming = isPeeking; anim.isCrouching = lowered; anim.coverPeekOffset = currentPeekOffset;
        SetHeight(lowered ? defaultHeight * 0.6f : defaultHeight);

        Vector3 look = isPeeking ? toPlayer : coverNormal;
        if (look.sqrMagnitude > 0.01f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(look), 14f * Time.deltaTime);

        Vector3 targetPos = coverAnchorPos + wRight * (currentPeekOffset.x * peekStepDistance) - coverNormal * (currentPeekOffset.sqrMagnitude > 0.1f ? 0.04f : 0f);
        Vector3 delta = targetPos - transform.position; delta.y = -9.81f * Time.deltaTime;
        controller.Move(delta);

        if (isPeeking && currentPeekOffset.sqrMagnitude > 0.35f && Time.time >= nextFireTime) { nextFireTime = Time.time + fireCooldown + Random.Range(0f, 0.25f); ShootAtPlayer(); }
    }

    private void UpdateOpenCombat(Vector3 toPlayer, float dist)
    {
        anim.isCrouching = anim.isClimbing = false; anim.isAiming = true; anim.coverPeekOffset = Vector2.zero; SetHeight(defaultHeight);
        Vector3 strafe = Vector3.Cross(Vector3.up, toPlayer).normalized * avoidBias;
        Vector3 desired = dist > preferredCombatRange ? (toPlayer + strafe * 0.45f).normalized : (dist < 5f ? (-toPlayer + strafe * 0.6f).normalized : strafe);
        if (CheckStuck(moveSpeed)) avoidBias = -avoidBias;
        Vector3 dir = Steer(desired);
        anim.moveState = dir.sqrMagnitude > 0.05f ? 1f : 0f;
        if (toPlayer.sqrMagnitude > 0.01f) transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(toPlayer), 12f * Time.deltaTime);
        TryJumpObstacle(dir);
        controller.Move(((dir * moveSpeed) + (Vector3.up * verticalVelocity)) * Time.deltaTime);
        if (Time.time >= nextFireTime) { nextFireTime = Time.time + fireCooldown + Random.Range(0.1f, 0.35f); ShootAtPlayer(); }
    }

    private void SetHeight(float h)
    {
        float foot = defaultCenter.y - defaultHeight * 0.5f;
        controller.height = Mathf.Lerp(controller.height, h, 12f * Time.deltaTime);
        controller.center = new Vector3(defaultCenter.x, foot + controller.height * 0.5f, defaultCenter.z);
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
        Physics.SphereCast(origin, controller.radius * 0.85f, dir, out RaycastHit h, dist) && h.transform != transform && !h.transform.IsChildOf(transform) && !IsLadderObject(h.collider) && Mathf.Abs(h.normal.y) <= 0.55f;
    private bool FindBestCover(out Vector3 bestAnchor, out Vector3 bestNormal, out Collider bestCol)
    {
        bestAnchor = Vector3.zero; bestNormal = Vector3.forward; bestCol = null;
        float bestScore = float.MaxValue;
        foreach (Collider col in Physics.OverlapSphere(transform.position, coverSearchRadius))
        {
            if (col == lastCoverCol || col.transform == transform || col.transform.IsChildOf(transform) || col.CompareTag("Enemy") || col.CompareTag("Player") || IsLadderObject(col)) continue;
            if (col.bounds.size.y < 0.75f || (col.bounds.size.x < 0.6f && col.bounds.size.z < 0.6f)) continue;

            Vector3 dirToP = Vector3.ProjectOnPlane(playerTarget.position - col.bounds.center, Vector3.up).normalized;
            if (dirToP.sqrMagnitude < 0.01f) continue;
            Vector3 probe = col.bounds.center - dirToP * (col.bounds.extents.magnitude + 1.5f); probe.y = transform.position.y + 0.6f;

            if (Physics.Raycast(probe, dirToP, out RaycastHit hit, col.bounds.extents.magnitude + 2.5f) && hit.collider == col && Mathf.Abs(hit.normal.y) <= 0.3f)
            {
                Vector3 normal = Vector3.ProjectOnPlane(hit.normal, Vector3.up).normalized;
                if (Vector3.Dot(normal, dirToP) > -0.25f) continue;
                Vector3 cand = hit.point + normal * (controller.radius + 0.26f);
                if (!Physics.Raycast(cand + Vector3.up * 0.6f, Vector3.down, out RaycastHit gHit, 2.5f)) continue;
                cand.y = gHit.point.y;
                if (Physics.CheckCapsule(cand + Vector3.up * (controller.radius + 0.05f), cand + Vector3.up * (defaultHeight - controller.radius), controller.radius * 0.9f)) continue;

                float distPlayer = Vector3.Distance(playerTarget.position, cand);
                Vector3 toP = (playerTarget.position + Vector3.up * 0.9f) - (cand + Vector3.up * 0.85f);
                if (distPlayer < 3.5f || IsLineClear(cand + Vector3.up * 0.85f, toP.normalized, toP.magnitude)) continue;

                float score = Vector3.Distance(transform.position, cand) + Mathf.Abs(distPlayer - preferredCombatRange) * 0.5f;
                if (score < bestScore) { bestScore = score; bestAnchor = cand; bestNormal = normal; bestCol = col; }
            }
        }
        return bestCol != null;
    }

    private bool IsLineClear(Vector3 origin, Vector3 dir, float dist)
    {
        foreach (RaycastHit hit in Physics.RaycastAll(origin, dir, dist))
            if (hit.transform != transform && !hit.transform.IsChildOf(transform) && !hit.collider.CompareTag("Enemy") && !hit.collider.CompareTag("Player")) return false;
        return true;
    }

    private void ShootAtPlayer()
    {
        if (!bulletPrefab || !playerTarget) return;
        CombatAudio.PlayPistolShot(gunMuzzle ? gunMuzzle.position : transform.position + Vector3.up * 1.4f, 0.75f);
        anim.PlayShoot();
        Vector3 spawn = gunMuzzle ? gunMuzzle.position : transform.position + Vector3.up * 1.4f + transform.forward * 0.5f;
        if (isClimbing) spawn = transform.position + Vector3.up * 1.55f + transform.right * 0.25f + transform.forward * 0.35f;

        Vector3 target = playerTarget.position + Vector3.up * 1.15f + Random.insideUnitSphere * (aimSpread * Vector3.Distance(spawn, playerTarget.position));
        if (!isClimbing)
        {
            Vector3 flat = Vector3.ProjectOnPlane(target - transform.position, Vector3.up);
            if (flat.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(flat.normalized);
        }
        Vector3 dir = (target - spawn).normalized;
        anim.aimPitch = -Mathf.Asin(Mathf.Clamp(dir.y, -0.95f, 0.95f)) * Mathf.Rad2Deg;

        GameObject b = Instantiate(bulletPrefab, spawn, Quaternion.LookRotation(dir) * Quaternion.Euler(bulletModelRotationOffset));
        b.transform.localScale = Vector3.one * bulletScale;
        foreach (Collider c in b.GetComponentsInChildren<Collider>()) Destroy(c);

        var proj = b.AddComponent<BulletProjectile>();
        proj.direction = dir; proj.modelRotationOffset = bulletModelRotationOffset; proj.speed = bulletSpeed; proj.gravityDrop = 0f; proj.airDrag = 0f;
        proj.baseDamage = 12f; proj.owner = transform; proj.targetTag = "Player";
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

    void OnGUI()
    {
        if (!showDebugVision || !Camera.main || (health && health.isDead)) return;
        Vector3 sp = Camera.main.WorldToScreenPoint(transform.position + Vector3.up * 2.15f);
        if (sp.z <= 0f) return;
        float guiY = Screen.height - sp.y;
        bool crouched = playerAnim && playerAnim.isCrouching;
        string txt = isClimbing ? "CLIMBING [COMBAT]" : (isAlerted ? (canSeePlayer ? "COMBAT [SEES YOU]" : "COMBAT [SEARCHING]") :
            (canSeePlayer ? $"SPOTTING: {Mathf.RoundToInt(detectionProgress * 100f)}% ({(crouched ? "CROUCHED" : "STANDING")} {(crouched ? crouchedDetectTime : standingDetectTime):0.0}s)" :
            (detectionProgress > 0.01f ? $"PATROL [COOLING {Mathf.RoundToInt(detectionProgress * 100f)}%]" : "PATROL [UNAWARE]")));
        var style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, fontSize = 13 };
        style.normal.textColor = Color.black; GUI.Label(new Rect(sp.x - 149f, guiY - 11f, 300f, 24f), txt, style);
        style.normal.textColor = isAlerted || isClimbing ? Color.red : (canSeePlayer ? Color.yellow : Color.green);
        GUI.Label(new Rect(sp.x - 150f, guiY - 12f, 300f, 24f), txt, style);
    }

    void OnDrawGizmos()
    {
        if (!showDebugVision) return;
        Vector3 eye = transform.position + Vector3.up * 1.5f;
        Gizmos.color = isAlerted ? Color.red : (canSeePlayer ? Color.yellow : Color.green);
        Vector3 lRay = Quaternion.Euler(0f, -viewAngle * 0.5f, 0f) * transform.forward, rRay = Quaternion.Euler(0f, viewAngle * 0.5f, 0f) * transform.forward;
        Gizmos.DrawRay(eye, lRay * viewDistance); Gizmos.DrawRay(eye, rRay * viewDistance); Gizmos.DrawRay(eye, transform.forward * viewDistance);
        Vector3 prev = eye + lRay * viewDistance;
        for (int i = 1; i <= 16; i++) { Vector3 next = eye + (Quaternion.Euler(0f, -viewAngle * 0.5f + (viewAngle * i / 16f), 0f) * transform.forward) * viewDistance; Gizmos.DrawLine(prev, next); prev = next; }
        if (playerTarget) { Gizmos.color = canSeePlayer ? Color.red : new Color(0.5f, 0.5f, 0.5f, 0.35f); Gizmos.DrawLine(eye, playerTarget.position + Vector3.up * 1.1f); }
    }
}
