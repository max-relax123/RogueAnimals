using System.Collections.Generic;
using UnityEngine;

public class Health : MonoBehaviour
{
    public float maxHealth = 100f;
    public float currentHealth;
    public bool isDead;
    public int coinDropAmount = 20;
    public float bodyKnockbackForce = 12f;
    public float headshotKnockbackForce = 18f;
    public float corpseShotForce = 8f;
    public float hitFlinchAngle = 32f;
    public float flinchRecoverySpeed = 16f;
    public bool enableGore = true;

    private Vector3 lastHitPoint, lastHitDir;
    private bool ragdollBuilt, isPlayer;
    private Animator animComponent;
    private Material goreMat, darkBloodMat;
    private readonly List<Transform> defBones = new List<Transform>();
    private readonly List<Rigidbody> ragdollBodies = new List<Rigidbody>();
    private readonly List<Collider> ragdollColliders = new List<Collider>();
    private readonly Dictionary<Transform, Quaternion> flinchOffsets = new Dictionary<Transform, Quaternion>();
    private readonly List<GameObject> spawnedWounds = new List<GameObject>();

    void Start()
    {
        currentHealth = maxHealth;
        animComponent = GetComponent<Animator>();
        isPlayer = GetComponent<TPSController>() != null;
        CreateGoreMaterials();
        CollectWeightedBones();
    }

    private void CreateGoreMaterials()
    {
        Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard") ?? Shader.Find("Sprites/Default");
        goreMat = new Material(shader) { color = new Color(0.55f, 0.015f, 0.015f, 1f) };
        if (goreMat.HasProperty("_Smoothness")) goreMat.SetFloat("_Smoothness", 0.78f);

        darkBloodMat = new Material(shader) { color = new Color(0.28f, 0.005f, 0.005f, 1f) };
        if (darkBloodMat.HasProperty("_Smoothness")) darkBloodMat.SetFloat("_Smoothness", 0.85f);
    }

    public void TakeDamage(float amount, Vector3 hitPoint, Vector3 hitDir)
    {
        lastHitPoint = hitPoint;
        lastHitDir = hitDir.sqrMagnitude > 0.001f ? hitDir.normalized : transform.forward;

        if (enableGore)
            SpawnBattleDamage(lastHitPoint, lastHitDir, amount, isDead);

        if (isDead)
        {
            ApplyImpulseToNearest(lastHitPoint, lastHitDir, corpseShotForce * Mathf.Clamp(amount / 25f, 0.5f, 1.5f));
            return;
        }

        currentHealth -= amount;

        if (currentHealth <= 0f)
        {
            currentHealth = 0f;
            Die(lastHitPoint, lastHitDir);
        }
        else
        {
            TriggerHitFlinch(lastHitPoint, lastHitDir);
        }
    }

    private void SpawnBattleDamage(Vector3 hitPoint, Vector3 hitDir, float damage, bool alreadyDead)
    {
        Transform nearestBone = FindNearestBone(hitPoint);
        float intensity = isPlayer ? 0.45f : Mathf.Clamp(damage / 25f, 0.7f, 1.8f);

        if (spawnedWounds.Count < (isPlayer ? 8 : 28))
        {
            GameObject wound = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            wound.name = "FleshWound";
            Destroy(wound.GetComponent<Collider>());

            wound.transform.position = hitPoint - hitDir * 0.015f;
            wound.transform.rotation = Quaternion.LookRotation(hitDir) * Quaternion.Euler(Random.Range(0f, 360f), Random.Range(0f, 360f), 0f);
            float baseSize = Random.Range(0.065f, 0.115f) * intensity;
            wound.transform.localScale = new Vector3(baseSize * Random.Range(0.8f, 1.3f), baseSize * Random.Range(0.8f, 1.3f), baseSize * 0.45f);
            wound.transform.SetParent(nearestBone ? nearestBone : transform, true);

            var mr = wound.GetComponent<MeshRenderer>();
            mr.material = Random.value > 0.4f ? goreMat : darkBloodMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            spawnedWounds.Add(wound);
        }

        if (!isPlayer && nearestBone && damage >= 22f)
        {
            float dent = Mathf.Clamp(0.92f - (damage * 0.0015f), 0.76f, 0.94f);
            nearestBone.localScale = new Vector3(
                nearestBone.localScale.x * dent,
                nearestBone.localScale.y,
                nearestBone.localScale.z * dent
            );
        }

        int chunkCount = isPlayer ? (damage >= 35f ? 1 : 0) : Mathf.Clamp(Mathf.RoundToInt(damage / 16f), 1, 5);
        for (int i = 0; i < chunkCount; i++)
        {
            SpawnGoreChunk(hitPoint, hitDir, isPlayer ? 0.55f : 1f);
        }
    }

    private void SpawnGoreChunk(Vector3 pos, Vector3 hitDir, float scaleMult)
    {
        GameObject chunk = GameObject.CreatePrimitive(PrimitiveType.Cube);
        chunk.name = "GoreChunk";
        float s = Random.Range(0.035f, 0.075f) * scaleMult;
        chunk.transform.position = pos + Random.insideUnitSphere * 0.06f;
        chunk.transform.rotation = Random.rotation;
        chunk.transform.localScale = new Vector3(s * Random.Range(0.7f, 1.4f), s * Random.Range(0.5f, 1.1f), s * Random.Range(0.7f, 1.4f));

        var mr = chunk.GetComponent<MeshRenderer>();
        mr.material = Random.value > 0.35f ? goreMat : darkBloodMat;

        var rb = chunk.AddComponent<Rigidbody>();
        rb.mass = 0.25f;
        Vector3 scatter = (-hitDir * 0.4f + Vector3.up * Random.Range(0.5f, 1.2f) + Random.insideUnitSphere * 0.9f).normalized;
        rb.AddForce(scatter * Random.Range(2.5f, 6.5f), ForceMode.Impulse);
        rb.AddTorque(Random.insideUnitSphere * 18f, ForceMode.Impulse);

        foreach (Collider c in GetComponentsInChildren<Collider>(true))
            Physics.IgnoreCollision(chunk.GetComponent<Collider>(), c, true);

        Destroy(chunk, 18f);
    }
    private Transform FindNearestBone(Vector3 point)
    {
        if (defBones.Count == 0) return transform;
        Transform best = defBones[0];
        float bestDist = float.MaxValue;
        foreach (Transform b in defBones)
        {
            if (!b) continue;
            float d = Vector3.Distance(b.position, point);
            if (d < bestDist) { bestDist = d; best = b; }
        }
        return best;
    }

    private void TriggerHitFlinch(Vector3 hitPoint, Vector3 hitDir)
    {
        if (defBones.Count == 0) return;

        Transform hitBone = FindNearestBone(hitPoint);
        Vector3 bendAxis = Vector3.Cross(Vector3.up, hitDir).normalized;
        if (bendAxis.sqrMagnitude < 0.01f) bendAxis = transform.right;

        bool isTopHit = hitBone.position.y > transform.position.y + 1.0f;
        float angle = isTopHit ? hitFlinchAngle * 1.2f : hitFlinchAngle;
        AddBoneFlinch(hitBone, Quaternion.AngleAxis(angle, bendAxis));
    }

    private void AddBoneFlinch(Transform bone, Quaternion worldDelta)
    {
        if (!bone) return;
        Quaternion localDelta = Quaternion.Inverse(bone.rotation) * worldDelta * bone.rotation;
        if (flinchOffsets.ContainsKey(bone))
            flinchOffsets[bone] = Quaternion.Slerp(flinchOffsets[bone], localDelta, 0.75f);
        else
            flinchOffsets[bone] = localDelta;
    }

    void LateUpdate()
    {
        if (isDead || flinchOffsets.Count == 0) return;

        var keys = new List<Transform>(flinchOffsets.Keys);
        foreach (Transform bone in keys)
        {
            if (!bone) { flinchOffsets.Remove(bone); continue; }
            Quaternion offset = flinchOffsets[bone];
            bone.localRotation = bone.localRotation * offset;
            offset = Quaternion.Slerp(offset, Quaternion.identity, flinchRecoverySpeed * Time.deltaTime);
            if (Quaternion.Angle(offset, Quaternion.identity) < 0.4f)
                flinchOffsets.Remove(bone);
            else
                flinchOffsets[bone] = offset;
        }
    }

    private void Die(Vector3 hitPoint, Vector3 hitDir)
    {
        isDead = true;
        flinchOffsets.Clear();

        var enemy = GetComponent<EnemyAI>();
        if (enemy)
        {
            enemy.enabled = false;
            if (RogueliteManager.Instance) RogueliteManager.Instance.AddCoins(coinDropAmount);
        }

        var player = GetComponent<TPSController>();
        if (player) player.enabled = false;

        var animalAnim = GetComponent<AnimalAnimations>();
        if (animalAnim) animalAnim.enabled = false;

        var cc = GetComponent<CharacterController>();
        if (cc) cc.enabled = false;

        if (animComponent) animComponent.enabled = false;

        if (enableGore && !isPlayer)
        {
            for (int i = 0; i < 6; i++)
                SpawnGoreChunk(hitPoint, hitDir, 1.25f);
            SpawnFloorBloodPool();
        }

        DropWeapons(hitDir);
        BuildRigifyRagdoll();

        bool isHeadHit = hitPoint.y > transform.position.y + 1.05f;
        float force = isHeadHit ? headshotKnockbackForce : bodyKnockbackForce;
        ApplyImpulseToNearest(hitPoint, hitDir, force);
    }

    private void SpawnFloorBloodPool()
    {
        Vector3 origin = transform.position + Vector3.up * 0.5f;
        if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, 3f))
        {
            GameObject pool = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            pool.name = "BloodPool";
            Destroy(pool.GetComponent<Collider>());
            pool.transform.position = hit.point + Vector3.up * 0.004f;
            pool.transform.rotation = Quaternion.FromToRotation(Vector3.up, hit.normal);
            float size = Random.Range(0.75f, 1.25f);
            pool.transform.localScale = new Vector3(size, 0.003f, size * Random.Range(0.8f, 1.2f));
            var mr = pool.GetComponent<MeshRenderer>();
            mr.material = darkBloodMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
    }

    private void ApplyImpulseToNearest(Vector3 hitPoint, Vector3 hitDir, float force)
    {
        if (ragdollBodies.Count == 0) return;

        Rigidbody closestRb = ragdollBodies[0];
        float bestDist = float.MaxValue;
        foreach (Rigidbody rb in ragdollBodies)
        {
            if (!rb) continue;
            float d = Vector3.Distance(rb.worldCenterOfMass, hitPoint);
            if (d < bestDist) { bestDist = d; closestRb = rb; }
        }

        Vector3 impulse = (hitDir + Vector3.up * 0.25f).normalized * force;
        closestRb.AddForceAtPosition(impulse, hitPoint, ForceMode.Impulse);
        if (ragdollBodies[0] != closestRb)
            ragdollBodies[0].AddForce(impulse * 0.6f, ForceMode.Impulse);
    }
    private void DropWeapons(Vector3 hitDir)
    {
        foreach (Transform t in GetComponentsInChildren<Transform>(true))
        {
            if (t == transform) continue;
            string n = t.name.ToLower();
            if (t.gameObject.activeSelf && (n.Contains("gun") || n.Contains("rifle") || n.Contains("shotgun")) && !n.Contains("muzzle"))
            {
                t.SetParent(null, true);
                var box = t.gameObject.AddComponent<BoxCollider>();
                box.size = Vector3.one * 0.25f;
                var rb = t.gameObject.AddComponent<Rigidbody>();
                rb.mass = 1.5f;
                rb.AddForce((hitDir + Vector3.up * 0.6f + Random.insideUnitSphere * 0.4f) * 3.5f, ForceMode.Impulse);
                rb.AddTorque(Random.insideUnitSphere * 6f, ForceMode.Impulse);
            }
        }
    }

    private void CollectWeightedBones()
    {
        defBones.Clear();
        var smr = GetComponentInChildren<SkinnedMeshRenderer>();
        if (!smr || smr.bones == null) return;

        foreach (Transform b in smr.bones)
        {
            if (!b) continue;
            string n = b.name.ToLower();
            if (n.Contains("eye") || n.Contains("beak") || n.Contains("gun") || n.Contains("rifle") || n.Contains("shotgun")) continue;
            defBones.Add(b);
        }
    }

    private void BuildRigifyRagdoll()
    {
        if (ragdollBuilt) return;
        ragdollBuilt = true;

        if (defBones.Count == 0) CollectWeightedBones();
        if (defBones.Count == 0) return;

        defBones.Sort((a, b) => GetHierarchyDepth(a).CompareTo(GetHierarchyDepth(b)));

        Transform rootDef = defBones[0];
        Dictionary<Transform, Rigidbody> boneToRb = new Dictionary<Transform, Rigidbody>();

        Rigidbody rootRb = CreateLockedRagdollNode(rootDef, null, 12f, 0.22f);
        boneToRb[rootDef] = rootRb;

        for (int i = 1; i < defBones.Count; i++)
        {
            Transform b = defBones[i];
            if (boneToRb.ContainsKey(b)) continue;

            Transform p = b.parent;
            Rigidbody parentRb = null;
            while (p != null)
            {
                if (boneToRb.TryGetValue(p, out parentRb)) break;
                p = p.parent;
            }
            if (!parentRb) parentRb = rootRb;

            if (Vector3.Distance(b.position, parentRb.transform.position) < 0.05f)
                continue;

            string n = b.name.ToLower();
            bool isLimb = n.Contains("wing") || n.Contains("flipper") || n.Contains("arm") || n.Contains("hand") || n.Contains("leg") || n.Contains("foot") || n.Contains("toe") || n.Contains("tail");
            float mass = isLimb ? 2.0f : 5.0f;
            float radius = isLimb ? 0.07f : 0.15f;

            Rigidbody rb = CreateLockedRagdollNode(b, parentRb, mass, radius);
            boneToRb[b] = rb;
        }

        for (int i = 0; i < ragdollColliders.Count; i++)
            for (int j = i + 1; j < ragdollColliders.Count; j++)
                Physics.IgnoreCollision(ragdollColliders[i], ragdollColliders[j], true);
    }

    private int GetHierarchyDepth(Transform t)
    {
        int d = 0;
        while (t.parent != null) { d++; t = t.parent; }
        return d;
    }

    private Rigidbody CreateLockedRagdollNode(Transform bone, Rigidbody parentRb, float mass, float worldRadius)
    {
        float scale = Mathf.Max(bone.lossyScale.x, bone.lossyScale.y, bone.lossyScale.z, 0.001f);

        var sph = bone.gameObject.AddComponent<SphereCollider>();
        sph.radius = worldRadius / scale;
        sph.center = Vector3.zero;
        ragdollColliders.Add(sph);

        var rb = bone.gameObject.AddComponent<Rigidbody>();
        rb.mass = mass;
        rb.isKinematic = false;
        rb.linearDamping = 0.65f;
        rb.angularDamping = 1.8f;
        rb.maxLinearVelocity = 15f;
        rb.maxAngularVelocity = 14f;
        rb.maxDepenetrationVelocity = 1.5f;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.Continuous;
        ragdollBodies.Add(rb);

        if (parentRb)
        {
            var joint = bone.gameObject.AddComponent<ConfigurableJoint>();
            joint.connectedBody = parentRb;
            joint.autoConfigureConnectedAnchor = true;

            joint.xMotion = ConfigurableJointMotion.Locked;
            joint.yMotion = ConfigurableJointMotion.Locked;
            joint.zMotion = ConfigurableJointMotion.Locked;

            joint.angularXMotion = ConfigurableJointMotion.Limited;
            joint.angularYMotion = ConfigurableJointMotion.Limited;
            joint.angularZMotion = ConfigurableJointMotion.Limited;

            joint.lowAngularXLimit = new SoftJointLimit { limit = -35f };
            joint.highAngularXLimit = new SoftJointLimit { limit = 35f };
            joint.angularYLimit = new SoftJointLimit { limit = 30f };
            joint.angularZLimit = new SoftJointLimit { limit = 25f };

            JointDrive drive = new JointDrive { positionSpring = 3f, positionDamper = 0.5f, maximumForce = 15f };
            joint.angularXDrive = drive;
            joint.angularYZDrive = drive;

            joint.projectionMode = JointProjectionMode.PositionAndRotation;
            joint.projectionDistance = 0.001f;
            joint.projectionAngle = 5f;
            joint.enablePreprocessing = false;
        }

        return rb;
    }
}
