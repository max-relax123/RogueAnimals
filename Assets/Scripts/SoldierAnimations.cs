using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
#if UNITY_EDITOR
using UnityEditor;
#endif

[RequireComponent(typeof(Animator))]
public class SoldierAnimations : MonoBehaviour
{
    public AnimationClip idleClip, walkClip, sprintClip, jumpClip, fallClip, gunAimClip, gunShootClip;
    public AnimationClip rifleAimClip, rifleShootClip;
    public AvatarMask upperBodyMask;
    public float moveState;
    public bool isAiming;
    public bool isRifleEquipped;
    public bool isCrouching;
    public bool isClimbing;
    public bool isGrounded = true;
    public float verticalSpeed;
    public float climbVerticalInput;
    public float aimPitch;
    public Vector2 coverPeekOffset;
    public Vector3 leftHandOffsetFromRight = new Vector3(-0.02f, -0.04f, 0.04f);
    public Vector3 rifleLeftHandOffset = new Vector3(-0.04f, -0.02f, 0.28f);

    private Animator animator;
    private PlayableGraph graph;
    private AnimationLayerMixerPlayable layerMixer;
    private AnimationMixerPlayable baseMixer, upperMixer;
    private AnimationClipPlayable shootPlayable, rifleShootPlayable, jumpPlayable;
    private float currentMoveState, aimBlend, crouchBlend, climbBlend, airBlend, climbCycle, shootTimer, backShootTimer;
    private bool wasGrounded = true;
    private Vector2 currentPeek;
    private Transform hipsBone, spineBone, chestBone, rightUpperArm, rightLowerArm, rightHand;
    private Transform leftUpperArm, leftLowerArm, leftHand;
    private Transform leftUpperLeg, leftLowerLeg, leftFoot, rightUpperLeg, rightLowerLeg, rightFoot;
#if UNITY_EDITOR
    void Reset() { jumpClip = null; fallClip = null; AutoFindAssets(); }
    void OnValidate() { if (!idleClip || !walkClip || !sprintClip || !gunAimClip || !gunShootClip || !rifleAimClip || !rifleShootClip || !upperBodyMask) AutoFindAssets(); }

    private void AutoFindAssets()
    {
        foreach (string guid in AssetDatabase.FindAssets("t:AnimationClip", new[] { "Assets/Kevin Iglesias" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (path.Contains("Female")) continue;
            string pLow = path.ToLower();
            foreach (Object obj in AssetDatabase.LoadAllAssetsAtPath(path))
            {
                if (!(obj is AnimationClip clip) || clip.name.StartsWith("__preview__")) continue;
                string l = clip.name.ToLower();
                if (!idleClip && (l.Contains("militaryidle01") || l == "humanm@idle01")) idleClip = clip;
                else if (!walkClip && l.Contains("walk") && l.Contains("forward") && !l.Contains("gun") && !l.Contains("rifle") && !l.Contains("crouch")) walkClip = clip;
                else if (!sprintClip && (l.Contains("sprint") || l.Contains("run")) && l.Contains("forward") && !l.Contains("gun") && !l.Contains("rifle") && !l.Contains("crouch")) sprintClip = clip;
                else if (!jumpClip && pLow.Contains("jump") && l.Contains("midair")) jumpClip = clip;
                else if (!fallClip && pLow.Contains("jump") && l.Contains("fall") && !l.Contains("land")) fallClip = clip;
                else if (!gunAimClip && l.Contains("gun") && l.Contains("aim") && !l.Contains("precise") && !l.Contains("dual")) gunAimClip = clip;
                else if (!gunShootClip && l.Contains("gun") && l.Contains("shoot01") && !l.Contains("precise") && !l.Contains("dual")) gunShootClip = clip;
                else if (!rifleAimClip && l.Contains("rifle") && l.Contains("aim")) rifleAimClip = clip;
                else if (!rifleShootClip && l.Contains("rifle") && l.Contains("shoot")) rifleShootClip = clip;
            }
        }
        if (!upperBodyMask)
        {
            foreach (string guid in AssetDatabase.FindAssets("t:AvatarMask", new[] { "Assets/Kevin Iglesias" }))
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                if (path.ToLower().Contains("upper")) { upperBodyMask = AssetDatabase.LoadAssetAtPath<AvatarMask>(path); break; }
            }
        }
    }
#endif
    void Start()
    {
        animator = GetComponent<Animator>();
        if (jumpClip && !jumpClip.name.ToLower().Contains("midair")) jumpClip = null;
        if (fallClip && !fallClip.name.ToLower().Contains("midair")) fallClip = null;

        if (animator.runtimeAnimatorController)
        {
            foreach (AnimationClip clip in animator.runtimeAnimatorController.animationClips)
            {
                if (!clip) continue;
                string l = clip.name.ToLower();
                if (!idleClip && (l.Contains("militaryidle01") || l.Contains("idle01"))) idleClip = clip;
                if (!walkClip && l.Contains("walk") && l.Contains("forward") && !l.Contains("crouch")) walkClip = clip;
                if (!sprintClip && (l.Contains("sprint") || l.Contains("run")) && l.Contains("forward")) sprintClip = clip;
                if (!jumpClip && l.Contains("midair")) jumpClip = clip;
                if (!gunAimClip && l.Contains("gun") && l.Contains("aim") && !l.Contains("precise") && !l.Contains("dual")) gunAimClip = clip;
                if (!gunShootClip && l.Contains("gun") && l.Contains("shoot") && !l.Contains("precise") && !l.Contains("dual")) gunShootClip = clip;
                if (!rifleAimClip && l.Contains("rifle") && l.Contains("aim")) rifleAimClip = clip;
                if (!rifleShootClip && l.Contains("rifle") && l.Contains("shoot")) rifleShootClip = clip;
            }
        }

        hipsBone = animator.GetBoneTransform(HumanBodyBones.Hips);
        spineBone = animator.GetBoneTransform(HumanBodyBones.Spine);
        chestBone = animator.GetBoneTransform(HumanBodyBones.UpperChest) ?? animator.GetBoneTransform(HumanBodyBones.Chest);
        rightUpperArm = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
        rightLowerArm = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
        rightHand = animator.GetBoneTransform(HumanBodyBones.RightHand);
        leftUpperArm = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
        leftLowerArm = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
        leftHand = animator.GetBoneTransform(HumanBodyBones.LeftHand);
        leftUpperLeg = animator.GetBoneTransform(HumanBodyBones.LeftUpperLeg);
        leftLowerLeg = animator.GetBoneTransform(HumanBodyBones.LeftLowerLeg);
        leftFoot = animator.GetBoneTransform(HumanBodyBones.LeftFoot);
        rightUpperLeg = animator.GetBoneTransform(HumanBodyBones.RightUpperLeg);
        rightLowerLeg = animator.GetBoneTransform(HumanBodyBones.RightLowerLeg);
        rightFoot = animator.GetBoneTransform(HumanBodyBones.RightFoot);

        animator.runtimeAnimatorController = null;
        animator.applyRootMotion = false;

        graph = PlayableGraph.Create("SoldierTPSGraph");
        graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
        layerMixer = AnimationLayerMixerPlayable.Create(graph, 2);

        baseMixer = AnimationMixerPlayable.Create(graph, 5);
        if (idleClip) graph.Connect(AnimationClipPlayable.Create(graph, idleClip), 0, baseMixer, 0);
        if (walkClip) graph.Connect(AnimationClipPlayable.Create(graph, walkClip), 0, baseMixer, 1);
        if (sprintClip ?? walkClip) graph.Connect(AnimationClipPlayable.Create(graph, sprintClip ?? walkClip), 0, baseMixer, 2);
        AnimationClip activeJump = jumpClip ?? idleClip;
        AnimationClip activeFall = fallClip ?? jumpClip ?? idleClip;
        if (activeJump)
        {
            jumpPlayable = AnimationClipPlayable.Create(graph, activeJump);
            graph.Connect(jumpPlayable, 0, baseMixer, 3);
        }
        if (activeFall) graph.Connect(AnimationClipPlayable.Create(graph, activeFall), 0, baseMixer, 4);
        baseMixer.SetInputWeight(0, 1f);
        graph.Connect(baseMixer, 0, layerMixer, 0);
        layerMixer.SetInputWeight(0, 1f);

        upperMixer = AnimationMixerPlayable.Create(graph, 4);
        if (gunAimClip) graph.Connect(AnimationClipPlayable.Create(graph, gunAimClip), 0, upperMixer, 0);
        if (gunShootClip)
        {
            shootPlayable = AnimationClipPlayable.Create(graph, gunShootClip);
            graph.Connect(shootPlayable, 0, upperMixer, 1);
        }
        if (rifleAimClip ?? gunAimClip) graph.Connect(AnimationClipPlayable.Create(graph, rifleAimClip ?? gunAimClip), 0, upperMixer, 2);
        if (rifleShootClip ?? gunShootClip)
        {
            rifleShootPlayable = AnimationClipPlayable.Create(graph, rifleShootClip ?? gunShootClip);
            graph.Connect(rifleShootPlayable, 0, upperMixer, 3);
        }
        upperMixer.SetInputWeight(0, 1f);
        graph.Connect(upperMixer, 0, layerMixer, 1);
        layerMixer.SetLayerMaskFromAvatarMask(1, upperBodyMask ? upperBodyMask : CreateUpperBodyMask());

        var output = AnimationPlayableOutput.Create(graph, "Animation", animator);
        output.SetSourcePlayable(layerMixer);
        graph.Play();
    }
    private AvatarMask CreateUpperBodyMask()
    {
        var mask = new AvatarMask();
        for (int i = 0; i < (int)AvatarMaskBodyPart.LastBodyPart; i++)
        {
            var p = (AvatarMaskBodyPart)i;
            mask.SetHumanoidBodyPartActive(p, p == AvatarMaskBodyPart.Body || p == AvatarMaskBodyPart.Head ||
                p == AvatarMaskBodyPart.LeftArm || p == AvatarMaskBodyPart.RightArm ||
                p == AvatarMaskBodyPart.LeftFingers || p == AvatarMaskBodyPart.RightFingers);
        }
        return mask;
    }

    void Update()
    {
        bool isFalling = !isGrounded && !isClimbing && verticalSpeed < -1.2f;
        if (isFalling && wasGrounded && jumpPlayable.IsValid()) jumpPlayable.SetTime(0);
        wasGrounded = !isFalling;

        currentMoveState = Mathf.MoveTowards(currentMoveState, isClimbing ? 0f : moveState, 10f * Time.deltaTime);
        crouchBlend = isFalling ? 0f : Mathf.MoveTowards(crouchBlend, (isCrouching && !isClimbing) ? 1f : 0f, 12f * Time.deltaTime);
        climbBlend = Mathf.MoveTowards(climbBlend, isClimbing ? 1f : 0f, 12f * Time.deltaTime);
        airBlend = Mathf.MoveTowards(airBlend, isFalling ? 1f : 0f, 16f * Time.deltaTime);
        if (isClimbing) climbCycle += climbVerticalInput * 7.5f * Time.deltaTime;
        currentPeek = Vector2.MoveTowards(currentPeek, coverPeekOffset, 12f * Time.deltaTime);

        float groundWeight = 1f - airBlend;
        baseMixer.SetInputWeight(0, Mathf.Clamp01(1f - currentMoveState) * groundWeight);
        baseMixer.SetInputWeight(1, Mathf.Clamp01(1f - Mathf.Abs(currentMoveState - 1f)) * groundWeight);
        baseMixer.SetInputWeight(2, Mathf.Clamp01(currentMoveState - 1f) * groundWeight);
        baseMixer.SetInputWeight(3, 0f);
        baseMixer.SetInputWeight(4, airBlend);

        float effectiveAim = isRifleEquipped ? 1f : (isAiming ? 1f : 0f);
        aimBlend = Mathf.MoveTowards(aimBlend, effectiveAim, 12f * Time.deltaTime);
        float shootWeight = shootTimer > 0f ? Mathf.Clamp01((shootTimer -= Time.deltaTime) / 0.14f) : 0f;
        if (backShootTimer > 0f) backShootTimer -= Time.deltaTime;

        float rifleW = isRifleEquipped ? 1f : 0f;
        float pistolW = 1f - rifleW;
        upperMixer.SetInputWeight(0, (1f - shootWeight) * pistolW);
        upperMixer.SetInputWeight(1, shootWeight * pistolW);
        upperMixer.SetInputWeight(2, (1f - shootWeight) * rifleW);
        upperMixer.SetInputWeight(3, shootWeight * rifleW);
        layerMixer.SetInputWeight(1, backShootTimer > 0f ? 0f : Mathf.Max(aimBlend, shootWeight));
    }
    void LateUpdate()
    {
        if (crouchBlend > 0.001f && hipsBone && leftUpperLeg && leftLowerLeg && rightUpperLeg && rightLowerLeg)
        {
            hipsBone.position -= Vector3.up * (0.46f * crouchBlend);
            if (spineBone) spineBone.Rotate(transform.right, 16f * crouchBlend, Space.World);
            leftUpperLeg.Rotate(transform.right, -64f * crouchBlend, Space.World);
            leftLowerLeg.Rotate(transform.right, 108f * crouchBlend, Space.World);
            if (leftFoot) leftFoot.Rotate(transform.right, -44f * crouchBlend, Space.World);
            rightUpperLeg.Rotate(transform.right, -54f * crouchBlend, Space.World);
            rightLowerLeg.Rotate(transform.right, 96f * crouchBlend, Space.World);
            if (rightFoot) rightFoot.Rotate(transform.right, -42f * crouchBlend, Space.World);
        }

        if (airBlend > 0.001f && hipsBone && leftUpperLeg && leftLowerLeg && rightUpperLeg && rightLowerLeg)
        {
            if (spineBone) spineBone.Rotate(transform.right, 8f * airBlend, Space.World);
            if (chestBone) chestBone.Rotate(transform.right, 6f * airBlend, Space.World);

            leftUpperLeg.Rotate(transform.right, -22f * airBlend, Space.World);
            leftLowerLeg.Rotate(transform.right, 38f * airBlend, Space.World);
            if (leftFoot) leftFoot.Rotate(transform.right, 18f * airBlend, Space.World);

            rightUpperLeg.Rotate(transform.right, 10f * airBlend, Space.World);
            rightLowerLeg.Rotate(transform.right, 20f * airBlend, Space.World);
            if (rightFoot) rightFoot.Rotate(transform.right, 15f * airBlend, Space.World);

            if (leftUpperArm && leftLowerArm && aimBlend < 0.2f && shootTimer <= 0f)
            {
                leftUpperArm.Rotate(transform.right, -28f * airBlend, Space.World);
                leftUpperArm.Rotate(transform.forward, -22f * airBlend, Space.World);
                leftLowerArm.Rotate(transform.right, -24f * airBlend, Space.World);
            }
            if (rightUpperArm && rightLowerArm && aimBlend < 0.2f && shootTimer <= 0f)
            {
                rightUpperArm.Rotate(transform.right, -22f * airBlend, Space.World);
                rightUpperArm.Rotate(transform.forward, 22f * airBlend, Space.World);
                rightLowerArm.Rotate(transform.right, -24f * airBlend, Space.World);
            }
        }

        if (climbBlend > 0.001f && leftUpperLeg && leftLowerLeg && rightUpperLeg && rightLowerLeg)
        {
            float s = Mathf.Sin(climbCycle);
            float lLift = Mathf.Max(0f, s), rLift = Mathf.Max(0f, -s);
            leftUpperLeg.Rotate(transform.right, (-25f - 45f * lLift) * climbBlend, Space.World);
            leftLowerLeg.Rotate(transform.right, (35f + 65f * lLift) * climbBlend, Space.World);
            rightUpperLeg.Rotate(transform.right, (-25f - 45f * rLift) * climbBlend, Space.World);
            rightLowerLeg.Rotate(transform.right, (35f + 65f * rLift) * climbBlend, Space.World);

            if (leftUpperArm && leftLowerArm)
            {
                float armReach = -115f - 25f * Mathf.Cos(climbCycle);
                leftUpperArm.Rotate(transform.right, armReach * climbBlend, Space.World);
                leftLowerArm.Rotate(transform.right, -45f * climbBlend, Space.World);
            }
            if (rightUpperArm && rightLowerArm && aimBlend < 0.2f && shootTimer <= 0f)
            {
                float rArmReach = -115f + 25f * Mathf.Cos(climbCycle);
                rightUpperArm.Rotate(transform.right, rArmReach * climbBlend, Space.World);
                rightLowerArm.Rotate(transform.right, -45f * climbBlend, Space.World);
            }
        }

        if (Camera.main && GetComponent<SoldierTPSController>() != null)
        {
            float p = Camera.main.transform.eulerAngles.x;
            aimPitch = p > 180f ? p - 360f : p;
        }

        float shootWeight = shootTimer > 0f ? Mathf.Clamp01(shootTimer / 0.14f) : 0f;
        float activeAim = backShootTimer > 0f ? 0f : Mathf.Max(aimBlend, shootWeight);

        if (activeAim > 0.001f)
        {
            float maxUp = isClimbing ? -85f : -70f;
            float pitch = Mathf.Clamp(aimPitch, maxUp, 75f) * activeAim;
            if (spineBone)
            {
                spineBone.Rotate(transform.right, pitch * 0.45f, Space.World);
                spineBone.Rotate(transform.forward, -22f * currentPeek.x * activeAim, Space.World);
            }
            if (chestBone)
            {
                chestBone.Rotate(transform.right, pitch * 0.55f - 14f * currentPeek.y * activeAim, Space.World);
                chestBone.Rotate(transform.forward, -16f * currentPeek.x * activeAim, Space.World);
            }
            if (rightUpperArm && currentPeek.y > 0.01f)
            {
                rightUpperArm.Rotate(transform.right, -18f * currentPeek.y * activeAim, Space.World);
            }

            if (climbBlend < 0.3f && rightHand && leftUpperArm && leftLowerArm && leftHand)
            {
                Quaternion aimRot = Quaternion.AngleAxis(pitch, transform.right) * transform.rotation;
                Vector3 handOff = isRifleEquipped ? rifleLeftHandOffset : leftHandOffsetFromRight;
                Vector3 gripPos = rightHand.position + (aimRot * handOff);
                Quaternion origU = leftUpperArm.rotation, origL = leftLowerArm.rotation, origH = leftHand.rotation;

                Vector3 toGrip = gripPos - leftUpperArm.position;
                Vector3 elbowHint = leftUpperArm.position - transform.right * 0.25f - transform.up * 0.85f;
                Vector3 normal = Vector3.Cross(toGrip, elbowHint - leftUpperArm.position).normalized;
                Vector3 upperDir = Quaternion.AngleAxis(-48f, normal) * toGrip.normalized;

                leftUpperArm.rotation = Quaternion.FromToRotation((leftLowerArm.position - leftUpperArm.position).normalized, upperDir) * leftUpperArm.rotation;
                leftLowerArm.rotation = Quaternion.FromToRotation((leftHand.position - leftLowerArm.position).normalized, (gripPos - leftLowerArm.position).normalized) * leftLowerArm.rotation;
                leftHand.rotation = aimRot * Quaternion.Euler(0f, 0f, -90f);

                leftUpperArm.rotation = Quaternion.Slerp(origU, leftUpperArm.rotation, activeAim);
                leftLowerArm.rotation = Quaternion.Slerp(origL, leftLowerArm.rotation, activeAim);
                leftHand.rotation = Quaternion.Slerp(origH, leftHand.rotation, activeAim);
            }
        }

        if (backShootTimer <= 0f || !rightUpperArm) return;

        float t = 1f - Mathf.Clamp01(backShootTimer / 0.34f);
        float raise = t < 0.25f ? Mathf.SmoothStep(0f, 1f, t / 0.25f) : (t > 0.65f ? Mathf.SmoothStep(1f, 0f, (t - 0.65f) / 0.35f) : 1f);
        float kick = (t >= 0.25f && t <= 0.55f) ? Mathf.Sin(((t - 0.25f) / 0.3f) * Mathf.PI) : 0f;

        rightUpperArm.Rotate(transform.right, -68f * raise + 14f * kick, Space.World);
        rightUpperArm.Rotate(transform.forward, -16f * raise, Space.World);
        if (rightLowerArm) rightLowerArm.Rotate(transform.right, -105f * raise + 22f * kick, Space.World);
        if (rightHand) rightHand.Rotate(transform.right, -65f * raise + 18f * kick, Space.World);
    }

    public void PlayShoot()
    {
        if (isRifleEquipped && rifleShootPlayable.IsValid()) { rifleShootPlayable.SetTime(0); shootTimer = 0.14f; }
        else if (shootPlayable.IsValid()) { shootPlayable.SetTime(0); shootTimer = 0.18f; }
    }
    public void PlayBackShoot() => backShootTimer = 0.34f;
    void OnDestroy() { if (graph.IsValid()) graph.Destroy(); }
}
