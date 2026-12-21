using System.Collections.Generic;
using UnityEngine;

public class Health : MonoBehaviour
{
    public float maxHealth = 100f;
    public float currentHealth;
    public bool isDead;
    public float respawnDelay = 4f;
    public float bodyKnockbackForce = 18f;
    public float headshotKnockbackForce = 38f;
    public float hitFlinchAngle = 32f;
    public float flinchRecoverySpeed = 10f;

    private Vector3 startPos, lastHitPoint, lastHitDir;
    private Quaternion startRot;
    private bool ragdollBuilt;
    private Animator animComponent;
    private readonly List<Rigidbody> ragdollBodies = new List<Rigidbody>();
    private readonly List<Collider> ragdollColliders = new List<Collider>();
    private readonly Dictionary<Transform, Quaternion> bindRotations = new Dictionary<Transform, Quaternion>();
    private readonly Dictionary<Transform, Vector3> bindPositions = new Dictionary<Transform, Vector3>();
    private readonly Dictionary<Transform, Quaternion> flinchOffsets = new Dictionary<Transform, Quaternion>();

    void Start()
    {
        currentHealth = maxHealth;
        startPos = transform.position;
        startRot = transform.rotation;
        animComponent = GetComponent<Animator>();
        BuildRagdoll();
        SetRagdollActive(false);
    }

    public void TakeDamage(float amount, Vector3 hitPoint, Vector3 hitDir)
    {
        if (isDead) return;
        lastHitPoint = hitPoint;
        lastHitDir = hitDir.sqrMagnitude > 0.001f ? hitDir.normalized : transform.forward;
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

    private void TriggerHitFlinch(Vector3 hitPoint, Vector3 hitDir)
    {
        if (!animComponent || !animComponent.isHuman) return;

        Transform spine = animComponent.GetBoneTransform(HumanBodyBones.Spine);
        Transform chest = animComponent.GetBoneTransform(HumanBodyBones.UpperChest) ?? animComponent.GetBoneTransform(HumanBodyBones.Chest);
        Transform head = animComponent.GetBoneTransform(HumanBodyBones.Head);
        Transform lArm = animComponent.GetBoneTransform(HumanBodyBones.LeftUpperArm);
        Transform rArm = animComponent.GetBoneTransform(HumanBodyBones.RightUpperArm);
        Transform lLeg = animComponent.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
        Transform rLeg = animComponent.GetBoneTransform(HumanBodyBones.RightUpperLeg);

        Transform[] candidates = { head, chest, spine, lArm, rArm, lLeg, rLeg };
        Transform hitBone = chest ?? spine;
        float bestDist = float.MaxValue;

        foreach (Transform b in candidates)
        {
            if (!b) continue;
            float d = Vector3.Distance(b.position, hitPoint);
            if (d < bestDist) { bestDist = d; hitBone = b; }
        }

        Vector3 bendAxis = Vector3.Cross(Vector3.up, hitDir).normalized;
        if (bendAxis.sqrMagnitude < 0.01f) bendAxis = transform.right;

        float angle = hitBone == head ? hitFlinchAngle * 1.35f : hitFlinchAngle;
        AddBoneFlinch(hitBone, Quaternion.AngleAxis(angle, bendAxis));

        if (hitBone == head && chest)
            AddBoneFlinch(chest, Quaternion.AngleAxis(angle * 0.45f, bendAxis));
        else if (chest && hitBone != chest && spine)
            AddBoneFlinch(spine, Quaternion.AngleAxis(angle * 0.4f, bendAxis));
    }

    private void AddBoneFlinch(Transform bone, Quaternion worldDelta)
    {
        if (!bone) return;
        Quaternion localDelta = Quaternion.Inverse(bone.rotation) * worldDelta * bone.rotation;
        if (flinchOffsets.ContainsKey(bone))
            flinchOffsets[bone] = flinchOffsets[bone] * localDelta;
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
            if (Quaternion.Angle(offset, Quaternion.identity) < 0.25f)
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
        if (enemy) enemy.enabled = false;
        var player = GetComponent<SoldierTPSController>();
        if (player) player.enabled = false;
        var soldierAnim = GetComponent<SoldierAnimations>();
        if (soldierAnim) soldierAnim.enabled = false;
        var cc = GetComponent<CharacterController>();
        if (cc) cc.enabled = false;

        SetRagdollActive(true);
        ApplyHitImpulse(hitPoint, hitDir);

        if (enemy && respawnDelay > 0f)
            Invoke(nameof(Respawn), respawnDelay);
    }
    private void ApplyHitImpulse(Vector3 hitPoint, Vector3 hitDir)
    {
        if (ragdollBodies.Count == 0) return;

        Rigidbody closestRb = ragdollBodies[0];
        float bestDist = float.MaxValue;
        foreach (Rigidbody rb in ragdollBodies)
        {
            float d = Vector3.Distance(rb.worldCenterOfMass, hitPoint);
            if (d < bestDist) { bestDist = d; closestRb = rb; }
        }

        bool isHeadHit = animComponent && closestRb.transform == animComponent.GetBoneTransform(HumanBodyBones.Head);
        float force = isHeadHit ? headshotKnockbackForce : bodyKnockbackForce;
        Vector3 impulse = (hitDir + Vector3.up * (isHeadHit ? 0.25f : 0.12f)).normalized * force;

        closestRb.AddForceAtPosition(impulse, hitPoint, ForceMode.Impulse);

        Rigidbody chestRb = animComponent && animComponent.GetBoneTransform(HumanBodyBones.UpperChest)
            ? animComponent.GetBoneTransform(HumanBodyBones.UpperChest).GetComponent<Rigidbody>()
            : null;
        if (chestRb && chestRb != closestRb)
            chestRb.AddForce(impulse * 0.45f, ForceMode.Impulse);
    }

    private void BuildRagdoll()
    {
        if (ragdollBuilt || !animComponent || !animComponent.isHuman) return;
        ragdollBuilt = true;

        Transform hips = animComponent.GetBoneTransform(HumanBodyBones.Hips);
        Transform spine = animComponent.GetBoneTransform(HumanBodyBones.Spine);
        Transform chest = animComponent.GetBoneTransform(HumanBodyBones.UpperChest) ?? animComponent.GetBoneTransform(HumanBodyBones.Chest);
        Transform head = animComponent.GetBoneTransform(HumanBodyBones.Head);
        Transform lUpperLeg = animComponent.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
        Transform lLowerLeg = animComponent.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
        Transform rUpperLeg = animComponent.GetBoneTransform(HumanBodyBones.RightUpperLeg);
        Transform rLowerLeg = animComponent.GetBoneTransform(HumanBodyBones.RightLowerLeg);
        Transform lUpperArm = animComponent.GetBoneTransform(HumanBodyBones.LeftUpperArm);
        Transform lLowerArm = animComponent.GetBoneTransform(HumanBodyBones.LeftLowerArm);
        Transform rUpperArm = animComponent.GetBoneTransform(HumanBodyBones.RightUpperArm);
        Transform rLowerArm = animComponent.GetBoneTransform(HumanBodyBones.RightLowerArm);

        if (!hips) return;

        Rigidbody hipsRb = AddBonePhysics(hips, null, 14f, 0.14f, 0.22f, false, 0f, 0f);
        Rigidbody spineRb = AddBonePhysics(spine, hipsRb, 10f, 0.13f, 0.24f, true, 25f, 20f);
        Rigidbody chestRb = AddBonePhysics(chest, spineRb ?? hipsRb, 12f, 0.14f, 0.26f, true, 25f, 20f);
        AddBonePhysics(head, chestRb ?? spineRb ?? hipsRb, 4.5f, 0.1f, 0.2f, true, 45f, 35f);

        Rigidbody lThighRb = AddBonePhysics(lUpperLeg, hipsRb, 7f, 0.08f, 0.36f, true, 65f, 30f);
        AddBonePhysics(lLowerLeg, lThighRb, 4.5f, 0.065f, 0.36f, true, 85f, 10f);

        Rigidbody rThighRb = AddBonePhysics(rUpperLeg, hipsRb, 7f, 0.08f, 0.36f, true, 65f, 30f);
        AddBonePhysics(rLowerLeg, rThighRb, 4.5f, 0.065f, 0.36f, true, 85f, 10f);

        Rigidbody upperParent = chestRb ?? spineRb ?? hipsRb;
        Rigidbody lArmRb = AddBonePhysics(lUpperArm, upperParent, 3.5f, 0.06f, 0.26f, true, 75f, 45f);
        AddBonePhysics(lLowerArm, lArmRb, 2.5f, 0.05f, 0.24f, true, 90f, 15f);

        Rigidbody rArmRb = AddBonePhysics(rUpperArm, upperParent, 3.5f, 0.06f, 0.26f, true, 75f, 45f);
        AddBonePhysics(rLowerArm, rArmRb, 2.5f, 0.05f, 0.24f, true, 90f, 15f);

        for (int i = 0; i < ragdollColliders.Count; i++)
            for (int j = i + 1; j < ragdollColliders.Count; j++)
                Physics.IgnoreCollision(ragdollColliders[i], ragdollColliders[j], true);
    }

    private Rigidbody AddBonePhysics(Transform bone, Rigidbody parentRb, float mass, float radius, float height, bool addJoint, float swingLimit, float twistLimit)
    {
        if (!bone) return null;

        bindPositions[bone] = bone.localPosition;
        bindRotations[bone] = bone.localRotation;

        Collider col = bone.GetComponent<Collider>();
        if (!col)
        {
            var cap = bone.gameObject.AddComponent<CapsuleCollider>();
            cap.radius = radius;
            cap.height = height;
            cap.center = new Vector3(0f, height * 0.45f, 0f);
            col = cap;
        }
        ragdollColliders.Add(col);

        Rigidbody rb = bone.GetComponent<Rigidbody>();
        if (!rb) rb = bone.gameObject.AddComponent<Rigidbody>();
        rb.mass = mass;
        rb.linearDamping = 0.25f;
        rb.angularDamping = 2.5f;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        rb.collisionDetectionMode = CollisionDetectionMode.Continuous;
        ragdollBodies.Add(rb);

        if (addJoint && parentRb)
        {
            CharacterJoint joint = bone.GetComponent<CharacterJoint>();
            if (!joint) joint = bone.gameObject.AddComponent<CharacterJoint>();
            joint.connectedBody = parentRb;
            joint.axis = Vector3.right;
            joint.swingAxis = Vector3.forward;
            joint.lowTwistLimit = new SoftJointLimit { limit = -twistLimit };
            joint.highTwistLimit = new SoftJointLimit { limit = twistLimit };
            joint.swing1Limit = new SoftJointLimit { limit = swingLimit };
            joint.swing2Limit = new SoftJointLimit { limit = swingLimit * 0.75f };
            joint.enableProjection = true;
            joint.projectionDistance = 0.05f;
        }

        return rb;
    }

    private void SetRagdollActive(bool active)
    {
        if (animComponent) animComponent.enabled = !active;
        foreach (Rigidbody rb in ragdollBodies)
        {
            if (!rb) continue;
            rb.isKinematic = !active;
            if (active)
            {
                rb.linearVelocity = Vector3.zero;
                rb.angularVelocity = Vector3.zero;
            }
        }
        foreach (Collider col in ragdollColliders)
        {
            if (col) col.enabled = active;
        }
    }

    private void Respawn()
    {
        isDead = false;
        currentHealth = maxHealth;
        flinchOffsets.Clear();
        SetRagdollActive(false);

        foreach (var kvp in bindPositions)
            if (kvp.Key) kvp.Key.localPosition = kvp.Value;
        foreach (var kvp in bindRotations)
            if (kvp.Key) kvp.Key.localRotation = kvp.Value;

        Vector3 safePos = startPos;
        if (Physics.Raycast(startPos + Vector3.up * 1.5f, Vector3.down, out RaycastHit hit, 4f))
            safePos.y = hit.point.y;

        transform.position = safePos;
        transform.rotation = startRot;

        var cc = GetComponent<CharacterController>();
        if (cc) cc.enabled = true;
        var soldierAnim = GetComponent<SoldierAnimations>();
        if (soldierAnim) soldierAnim.enabled = true;
        var enemy = GetComponent<EnemyAI>();
        if (enemy)
        {
            enemy.ResetAI();
            enemy.enabled = true;
        }
    }
}
