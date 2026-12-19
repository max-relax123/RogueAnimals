using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

[RequireComponent(typeof(CharacterController))]
[RequireComponent(typeof(SoldierAnimations))]
[RequireComponent(typeof(Health))]
public class EnemyAI : MonoBehaviour
{
    public Transform playerTarget;
    public GameObject bulletPrefab;
    public Transform gunMuzzle;
    public float detectRange = 45f, preferredCombatRange = 14f, coverSearchRadius = 24f, moveSpeed = 3.4f, sprintSpeed = 6.0f, peekStepDistance = 0.28f, fireCooldown = 0.42f, bulletSpeed = 135f, bulletScale = 0.03f, aimSpread = 0.04f;
    public Vector3 bulletModelRotationOffset = new Vector3(90f, 0f, 0f);

    private CharacterController controller;
    private SoldierAnimations anim;
    private Health health;
    private float verticalVelocity, nextFireTime, stateTimer, defaultHeight, stuckTimer, lastHealth, avoidBias;
    private Vector3 defaultCenter, coverAnchorPos, coverNormal, lastProgressPos;
    private Collider currentCoverCollider, lastCoverCollider;
    private Vector2 currentPeekOffset;
    private bool hasCover, isPeeking;
    private int burstsAtCurrentCover;
    private Material particleMat, bloodMarkMat;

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
        gameObject.tag = "Enemy";
        controller = GetComponent<CharacterController>();
        anim = GetComponent<SoldierAnimations>();
        health = GetComponent<Health>();
        defaultHeight = controller.height;
        defaultCenter = controller.center;
        lastProgressPos = transform.position;
        lastHealth = health ? health.maxHealth : 100f;
        avoidBias = Random.value > 0.5f ? 1f : -1f;

        if (!playerTarget)
        {
            var player = FindFirstObjectByType<SoldierTPSController>();
            if (player) playerTarget = player.transform;
        }

        if (!gunMuzzle)
        {
            foreach (Transform t in GetComponentsInChildren<Transform>(true))
            {
                if (t.name.ToLower().Contains("gun") && t != transform)
                {
                    var muzzle = new GameObject("GunMuzzle");
                    muzzle.transform.SetParent(t, false);
                    muzzle.transform.localPosition = new Vector3(0f, 0.08f, 0.22f);
                    gunMuzzle = muzzle.transform;
                    break;
                }
            }
        }

        particleMat = new Material(Shader.Find("Universal Render Pipeline/Particles/Unlit") ?? Shader.Find("Particles/Standard Unlit") ?? Shader.Find("Sprites/Default"));
        bloodMarkMat = CreateBloodMarkMaterial();
        stateTimer = Random.Range(0.2f, 0.8f);
    }

    public void ResetAI()
    {
        hasCover = false;
        isPeeking = false;
        currentCoverCollider = null;
        lastCoverCollider = null;
        burstsAtCurrentCover = 0;
        stuckTimer = 0f;
        currentPeekOffset = Vector2.zero;
        lastProgressPos = transform.position;
        if (health) lastHealth = health.maxHealth;
        stateTimer = 0.2f;
    }

    void Update()
    {
        if (!playerTarget) return;
        var playerHp = playerTarget.GetComponent<Health>();
        if (playerHp && playerHp.isDead) { anim.moveState = 0f; anim.isAiming = false; return; }

        if (controller.isGrounded && verticalVelocity < 0f) verticalVelocity = -2f;
        verticalVelocity += -9.81f * Time.deltaTime;

        if (health && health.currentHealth < lastHealth)
        {
            lastHealth = health.currentHealth;
            if (hasCover && isPeeking)
            {
                isPeeking = false;
                stateTimer = Random.Range(0.8f, 1.3f);
                if (Random.value < 0.5f) LeaveCurrentCover();
            }
        }

        float distToPlayer = Vector3.Distance(transform.position, playerTarget.position);
        if (distToPlayer > detectRange)
        {
            anim.moveState = 0f;
            anim.isAiming = false;
            controller.Move(Vector3.up * (verticalVelocity * Time.deltaTime));
            return;
        }

        stateTimer -= Time.deltaTime;
        Vector3 toPlayerFlat = Vector3.ProjectOnPlane(playerTarget.position - transform.position, Vector3.up).normalized;

        if (hasCover)
        {
            bool coverFlanked = Vector3.Dot(coverNormal, toPlayerFlat) > 0.15f;
            if (coverFlanked || distToPlayer > preferredCombatRange * 1.9f || burstsAtCurrentCover >= 2)
            {
                LeaveCurrentCover();
            }
        }

        if (!hasCover && stateTimer <= 0f)
        {
            if (FindBestCover(toPlayerFlat, out Vector3 bestAnchor, out Vector3 bestNormal, out Collider bestCol))
            {
                coverAnchorPos = bestAnchor;
                coverNormal = bestNormal;
                currentCoverCollider = bestCol;
                hasCover = true;
                isPeeking = false;
                burstsAtCurrentCover = 0;
                stuckTimer = 0f;
                lastProgressPos = transform.position;
                stateTimer = Random.Range(1.0f, 1.8f);
            }
            else
            {
                lastCoverCollider = null;
                stateTimer = 0.8f;
            }
        }

        if (hasCover)
            UpdateCoverBehavior(toPlayerFlat);
        else
            UpdateOpenCombatBehavior(toPlayerFlat, distToPlayer);
    }

    private void LeaveCurrentCover()
    {
        lastCoverCollider = currentCoverCollider;
        currentCoverCollider = null;
        hasCover = false;
        isPeeking = false;
        burstsAtCurrentCover = 0;
        stateTimer = 0.1f;
    }
    private void UpdateCoverBehavior(Vector3 toPlayerFlat)
    {
        Vector3 flatToAnchor = Vector3.ProjectOnPlane(coverAnchorPos - transform.position, Vector3.up);
        float distToAnchor = flatToAnchor.magnitude;

        if (distToAnchor > 0.42f)
        {
            isPeeking = false;
            currentPeekOffset = Vector2.Lerp(currentPeekOffset, Vector2.zero, 12f * Time.deltaTime);
            anim.isCrouching = false;
            anim.isAiming = false;
            anim.moveState = 2f;
            anim.coverPeekOffset = Vector2.zero;

            float footOffsetMove = defaultCenter.y - defaultHeight * 0.5f;
            controller.height = Mathf.Lerp(controller.height, defaultHeight, 12f * Time.deltaTime);
            controller.center = new Vector3(defaultCenter.x, footOffsetMove + controller.height * 0.5f, defaultCenter.z);

            if (CheckStuck(sprintSpeed))
            {
                LeaveCurrentCover();
                return;
            }

            Vector3 steeredDir = ComputeSteeredDirection(flatToAnchor.normalized);
            if (steeredDir.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(steeredDir), 14f * Time.deltaTime);

            controller.Move(((steeredDir * sprintSpeed) + (Vector3.up * verticalVelocity)) * Time.deltaTime);
            return;
        }

        stuckTimer = 0f;

        if (stateTimer <= 0f)
        {
            if (isPeeking) burstsAtCurrentCover++;
            isPeeking = !isPeeking;
            stateTimer = isPeeking ? Random.Range(1.4f, 2.2f) : Random.Range(0.9f, 1.6f);
        }

        Vector3 wallRight = Vector3.Cross(Vector3.up, coverNormal).normalized;
        Vector2 desiredPeek = Vector2.zero;

        if (isPeeking)
        {
            Vector3 crouchChest = coverAnchorPos + Vector3.up * 0.95f;
            Vector3 standChest = coverAnchorPos + Vector3.up * 1.55f;
            bool rightOpen = IsLineClear(crouchChest + wallRight * peekStepDistance, toPlayerFlat, 1.4f);
            bool leftOpen = IsLineClear(crouchChest - wallRight * peekStepDistance, toPlayerFlat, 1.4f);
            bool topOpen = IsLineClear(standChest, toPlayerFlat, 1.4f);

            if (rightOpen && !leftOpen) desiredPeek = new Vector2(1f, 0f);
            else if (leftOpen && !rightOpen) desiredPeek = new Vector2(-1f, 0f);
            else if (rightOpen && leftOpen) desiredPeek = new Vector2(Vector3.Dot(toPlayerFlat, wallRight) >= 0f ? 1f : -1f, 0f);
            else if (topOpen) desiredPeek = new Vector2(0f, 1f);
            else
            {
                LeaveCurrentCover();
                return;
            }
        }

        currentPeekOffset = Vector2.Lerp(currentPeekOffset, desiredPeek, 10f * Time.deltaTime);
        bool lowered = !isPeeking || currentPeekOffset.y < 0.45f;

        anim.moveState = 0f;
        anim.isAiming = isPeeking;
        anim.isCrouching = lowered;
        anim.coverPeekOffset = currentPeekOffset;

        float footOffset = defaultCenter.y - defaultHeight * 0.5f;
        controller.height = Mathf.Lerp(controller.height, lowered ? defaultHeight * 0.6f : defaultHeight, 12f * Time.deltaTime);
        controller.center = new Vector3(defaultCenter.x, footOffset + controller.height * 0.5f, defaultCenter.z);

        Vector3 lookDir = isPeeking ? toPlayerFlat : coverNormal;
        if (lookDir.sqrMagnitude > 0.01f)
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(lookDir), 14f * Time.deltaTime);

        Vector3 targetPos = coverAnchorPos + wallRight * (currentPeekOffset.x * peekStepDistance) - coverNormal * (currentPeekOffset.sqrMagnitude > 0.1f ? 0.04f : 0f);
        Vector3 delta = targetPos - transform.position;
        delta.y = -9.81f * Time.deltaTime;
        controller.Move(delta);

        if (isPeeking && currentPeekOffset.sqrMagnitude > 0.35f && Time.time >= nextFireTime)
        {
            nextFireTime = Time.time + fireCooldown + Random.Range(0f, 0.25f);
            ShootAtPlayer();
        }
    }

    private void UpdateOpenCombatBehavior(Vector3 toPlayerFlat, float distToPlayer)
    {
        anim.isCrouching = false;
        anim.isAiming = true;
        anim.coverPeekOffset = Vector2.zero;

        float footOffset = defaultCenter.y - defaultHeight * 0.5f;
        controller.height = Mathf.Lerp(controller.height, defaultHeight, 12f * Time.deltaTime);
        controller.center = new Vector3(defaultCenter.x, footOffset + controller.height * 0.5f, defaultCenter.z);

        Vector3 strafeDir = Vector3.Cross(Vector3.up, toPlayerFlat).normalized * avoidBias;
        Vector3 desiredMove = distToPlayer > preferredCombatRange
            ? (toPlayerFlat + strafeDir * 0.45f).normalized
            : (distToPlayer < 5f ? (-toPlayerFlat + strafeDir * 0.6f).normalized : strafeDir);

        if (CheckStuck(moveSpeed)) avoidBias = -avoidBias;

        Vector3 steered = ComputeSteeredDirection(desiredMove);
        anim.moveState = steered.sqrMagnitude > 0.05f ? 1f : 0f;

        if (toPlayerFlat.sqrMagnitude > 0.01f)
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(toPlayerFlat), 12f * Time.deltaTime);

        Vector3 move = steered * moveSpeed;
        move.y = verticalVelocity;
        controller.Move(move * Time.deltaTime);

        if (Time.time >= nextFireTime)
        {
            nextFireTime = Time.time + fireCooldown + Random.Range(0.1f, 0.35f);
            ShootAtPlayer();
        }
    }
    private bool CheckStuck(float expectedSpeed)
    {
        stuckTimer += Time.deltaTime;
        if (stuckTimer < 0.4f) return false;

        float moved = Vector3.Distance(Vector3.ProjectOnPlane(transform.position, Vector3.up), Vector3.ProjectOnPlane(lastProgressPos, Vector3.up));
        lastProgressPos = transform.position;
        stuckTimer = 0f;

        if (moved < expectedSpeed * 0.18f)
        {
            avoidBias = -avoidBias;
            return true;
        }
        return false;
    }

    private Vector3 ComputeSteeredDirection(Vector3 desiredDir)
    {
        if (desiredDir.sqrMagnitude < 0.001f) return Vector3.zero;
        desiredDir.Normalize();

        Vector3 origin = transform.position + Vector3.up * 0.55f;
        float probeDist = 1.6f;

        if (!IsBlocked(origin, desiredDir, probeDist)) return desiredDir;

        for (int step = 1; step <= 8; step++)
        {
            float angle = step * 20f;
            Vector3 rightCand = Quaternion.Euler(0f, angle * avoidBias, 0f) * desiredDir;
            if (!IsBlocked(origin, rightCand, probeDist)) return rightCand;

            Vector3 leftCand = Quaternion.Euler(0f, -angle * avoidBias, 0f) * desiredDir;
            if (!IsBlocked(origin, leftCand, probeDist)) return leftCand;
        }

        return Quaternion.Euler(0f, 90f * avoidBias, 0f) * desiredDir;
    }

    private bool IsBlocked(Vector3 origin, Vector3 dir, float dist)
    {
        if (Physics.SphereCast(origin, controller.radius * 0.85f, dir, out RaycastHit hit, dist))
        {
            if (hit.transform == transform || hit.transform.IsChildOf(transform)) return false;
            if (Mathf.Abs(hit.normal.y) > 0.55f) return false;
            return true;
        }
        return false;
    }

    private bool FindBestCover(Vector3 toPlayerFlat, out Vector3 bestAnchor, out Vector3 bestNormal, out Collider bestCol)
    {
        bestAnchor = Vector3.zero;
        bestNormal = Vector3.forward;
        bestCol = null;
        float bestScore = float.MaxValue;
        bool found = false;

        Collider[] cols = Physics.OverlapSphere(transform.position, coverSearchRadius);
        foreach (Collider col in cols)
        {
            if (col == lastCoverCollider || col.transform == transform || col.transform.IsChildOf(transform) || col.CompareTag("Enemy") || col.CompareTag("Player")) continue;
            if (col.bounds.size.y < 0.75f || (col.bounds.size.x < 0.6f && col.bounds.size.z < 0.6f)) continue;

            Vector3 dirFromBlockToPlayer = Vector3.ProjectOnPlane(playerTarget.position - col.bounds.center, Vector3.up).normalized;
            if (dirFromBlockToPlayer.sqrMagnitude < 0.01f) continue;

            Vector3 probeStart = col.bounds.center - dirFromBlockToPlayer * (col.bounds.extents.magnitude + 1.5f);
            probeStart.y = transform.position.y + 0.6f;

            if (Physics.Raycast(probeStart, dirFromBlockToPlayer, out RaycastHit hit, col.bounds.extents.magnitude + 2.5f))
            {
                if (hit.collider != col || Mathf.Abs(hit.normal.y) > 0.3f) continue;
                Vector3 normal = Vector3.ProjectOnPlane(hit.normal, Vector3.up).normalized;
                if (Vector3.Dot(normal, dirFromBlockToPlayer) > -0.25f) continue;

                Vector3 candidate = hit.point + normal * (controller.radius + 0.26f);
                if (Physics.Raycast(candidate + Vector3.up * 0.6f, Vector3.down, out RaycastHit groundHit, 2.5f))
                    candidate.y = groundHit.point.y;
                else
                    continue;

                Vector3 p1 = candidate + Vector3.up * (controller.radius + 0.05f);
                Vector3 p2 = candidate + Vector3.up * (defaultHeight - controller.radius);
                if (Physics.CheckCapsule(p1, p2, controller.radius * 0.9f)) continue;

                float distToPlayer = Vector3.Distance(playerTarget.position, candidate);
                if (distToPlayer < 3.5f) continue;

                Vector3 toPlayerFromCandidate = (playerTarget.position + Vector3.up * 0.9f) - (candidate + Vector3.up * 0.85f);
                if (IsLineClear(candidate + Vector3.up * 0.85f, toPlayerFromCandidate.normalized, toPlayerFromCandidate.magnitude)) continue;

                float distToAi = Vector3.Distance(transform.position, candidate);
                float score = distToAi + Mathf.Abs(distToPlayer - preferredCombatRange) * 0.5f;
                if (score < bestScore)
                {
                    bestScore = score;
                    bestAnchor = candidate;
                    bestNormal = normal;
                    bestCol = col;
                    found = true;
                }
            }
        }
        return found;
    }

    private bool IsLineClear(Vector3 origin, Vector3 dir, float dist)
    {
        foreach (RaycastHit hit in Physics.RaycastAll(origin, dir, dist))
        {
            if (hit.transform == transform || hit.transform.IsChildOf(transform) || hit.collider.CompareTag("Enemy") || hit.collider.CompareTag("Player")) continue;
            return false;
        }
        return true;
    }

    private void ShootAtPlayer()
    {
        if (!bulletPrefab || !playerTarget) return;
        anim.PlayShoot();

        Vector3 spawnPos = gunMuzzle ? gunMuzzle.position : transform.position + Vector3.up * 1.4f + transform.forward * 0.5f;
        Vector3 targetPoint = playerTarget.position + Vector3.up * 1.15f;

        float dist = Vector3.Distance(spawnPos, targetPoint);
        float flightTime = dist / Mathf.Max(bulletSpeed, 1f);
        targetPoint += Vector3.up * (0.5f * 9.81f * flightTime * flightTime);
        targetPoint += Random.insideUnitSphere * (aimSpread * dist);

        Vector3 flatDir = Vector3.ProjectOnPlane(targetPoint - transform.position, Vector3.up);
        if (flatDir.sqrMagnitude > 0.01f)
            transform.rotation = Quaternion.LookRotation(flatDir.normalized);

        Vector3 dir = (targetPoint - spawnPos).normalized;
        anim.aimPitch = -Mathf.Asin(Mathf.Clamp(dir.y, -0.95f, 0.95f)) * Mathf.Rad2Deg;

        GameObject bulletObj = Instantiate(bulletPrefab, spawnPos, Quaternion.LookRotation(dir) * Quaternion.Euler(bulletModelRotationOffset));
        bulletObj.transform.localScale = Vector3.one * bulletScale;
        foreach (Collider col in bulletObj.GetComponentsInChildren<Collider>()) Destroy(col);

        var proj = bulletObj.AddComponent<BulletProjectile>();
        proj.direction = dir;
        proj.speed = bulletSpeed;
        proj.gravityDrop = 9.81f;
        proj.airDrag = 0.05f;
        proj.baseDamage = 12f;
        proj.owner = transform;
        proj.targetTag = "Player";
        proj.particleMat = particleMat;
        proj.bloodMarkMat = bloodMarkMat;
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
