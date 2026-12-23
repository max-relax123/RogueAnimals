using System.Collections.Generic;
using UnityEngine;

public class Health : MonoBehaviour
{
    public float maxHealth = 100f;
    public float currentHealth;
    public bool isDead;
    public int coinDropAmount = 25;
    public int minCoinDrops = 3;
    public int maxCoinDrops = 8;
    public int expDropAmount = 50;
    public int expOrbCount = 10;
    public float bodyKnockbackForce = 12f;
    public float headshotKnockbackForce = 18f;
    public float corpseShotForce = 8f;
    public float hitFlinchAngle = 32f;
    public float flinchRecoverySpeed = 16f;
    public bool enableSnowMarks = true;

    private Vector3 lastHitPoint, lastHitDir;
    private bool ragdollBuilt, isPlayer;
    private Animator animComponent;
    private Material snowMarkMat;
    private readonly List<Transform> defBones = new List<Transform>();
    private readonly List<Rigidbody> ragdollBodies = new List<Rigidbody>();
    private readonly List<Collider> ragdollColliders = new List<Collider>();
    private readonly Dictionary<Transform, Quaternion> flinchOffsets = new Dictionary<Transform, Quaternion>();
    private readonly List<GameObject> spawnedSnowMarks = new List<GameObject>();

    void Start()
    {
        currentHealth = maxHealth;
        animComponent = GetComponent<Animator>();
        isPlayer = GetComponent<TPSController>() != null;

        Shader shader = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard") ?? Shader.Find("Sprites/Default");
        snowMarkMat = new Material(shader) { color = new Color(0.94f, 0.98f, 1f, 1f) };
        CollectWeightedBones();
    }

    public void TakeDamage(float amount, Vector3 hitPoint, Vector3 hitDir)
    {
        lastHitPoint = hitPoint;
        lastHitDir = hitDir.sqrMagnitude > 0.001f ? hitDir.normalized : transform.forward;

        if (enableSnowMarks)
            SpawnSnowMark(lastHitPoint, lastHitDir);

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

    private void SpawnSnowMark(Vector3 hitPoint, Vector3 hitDir)
    {
        if (spawnedSnowMarks.Count >= (isPlayer ? 8 : 22)) return;

        Transform nearestBone = FindNearestBone(hitPoint);
        GameObject mark = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        mark.name = "SnowSplatOnBody";
        Destroy(mark.GetComponent<Collider>());

        mark.transform.position = hitPoint - hitDir * 0.012f;
        mark.transform.rotation = Quaternion.LookRotation(hitDir);
        float size = Random.Range(0.07f, 0.12f);
        mark.transform.localScale = new Vector3(size, size, size * 0.38f);
        mark.transform.SetParent(nearestBone ? nearestBone : transform, true);

        var mr = mark.GetComponent<MeshRenderer>();
        mr.material = snowMarkMat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        spawnedSnowMarks.Add(mark);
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
            CoinPickup.SpawnBurst(transform.position, minCoinDrops, maxCoinDrops, coinDropAmount);
            ExpOrb.SpawnBurst(transform.position, expOrbCount, expDropAmount);
        }

        var player = GetComponent<TPSController>();
        if (player) player.enabled = false;

        var animalAnim = GetComponent<AnimalAnimations>();
        if (animalAnim) animalAnim.enabled = false;

        var cc = GetComponent<CharacterController>();
        if (cc) cc.enabled = false;

        if (animComponent) animComponent.enabled = false;

        BuildRigifyRagdoll();

        bool isHeadHit = hitPoint.y > transform.position.y + 1.05f;
        float force = isHeadHit ? headshotKnockbackForce : bodyKnockbackForce;
        ApplyImpulseToNearest(hitPoint, hitDir, force);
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
