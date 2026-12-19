using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
#if UNITY_EDITOR
using UnityEditor;
#endif

[RequireComponent(typeof(Animator))]
public class SoldierAnimations : MonoBehaviour
{
    public AnimationClip idleClip, walkClip, sprintClip, crouchIdleClip, crouchWalkClip, gunAimClip, gunShootClip;
    public AvatarMask upperBodyMask;
    public float moveState;
    public bool isAiming;
    public bool isCrouching;
    public float aimPitch;
    public Vector3 leftHandOffsetFromRight = new Vector3(-0.02f, -0.04f, 0.04f);

    private Animator animator;
    private PlayableGraph graph;
    private AnimationLayerMixerPlayable layerMixer;
    private AnimationMixerPlayable baseMixer, upperMixer;
    private AnimationClipPlayable shootPlayable;
    private float currentMoveState, aimBlend, crouchBlend, shootTimer, backShootTimer;
    private Transform hipsBone, spineBone, chestBone, rightUpperArm, rightLowerArm, rightHand;

#if UNITY_EDITOR
    void Reset() => AutoFindAssets();
    void OnValidate() { if (!idleClip || !walkClip || !sprintClip || !gunAimClip || !gunShootClip || !upperBodyMask) AutoFindAssets(); }

    private void AutoFindAssets()
    {
        foreach (string guid in AssetDatabase.FindAssets("t:AnimationClip", new[] { "Assets/Kevin Iglesias" }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (path.Contains("Female")) continue;
            foreach (Object obj in AssetDatabase.LoadAllAssetsAtPath(path))
            {
                if (!(obj is AnimationClip clip) || clip.name.StartsWith("__preview__")) continue;
                string l = clip.name.ToLower();
                if (!idleClip && (l.Contains("militaryidle01") || l == "humanm@idle01")) idleClip = clip;
                else if (!walkClip && l.Contains("walk") && l.Contains("forward") && !l.Contains("gun") && !l.Contains("rifle") && !l.Contains("crouch")) walkClip = clip;
                else if (!sprintClip && (l.Contains("sprint") || l.Contains("run")) && l.Contains("forward") && !l.Contains("gun") && !l.Contains("rifle") && !l.Contains("crouch")) sprintClip = clip;
                else if (!crouchIdleClip && l.Contains("crouch") && l.Contains("idle") && !l.Contains("gun") && !l.Contains("rifle")) crouchIdleClip = clip;
                else if (!crouchWalkClip && l.Contains("crouch") && l.Contains("walk") && l.Contains("forward") && !l.Contains("gun") && !l.Contains("rifle")) crouchWalkClip = clip;
                else if (!gunAimClip && l.Contains("gun") && l.Contains("aim") && !l.Contains("precise") && !l.Contains("dual")) gunAimClip = clip;
                else if (!gunShootClip && l.Contains("gun") && l.Contains("shoot01") && !l.Contains("precise") && !l.Contains("dual")) gunShootClip = clip;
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
        if (animator.runtimeAnimatorController)
        {
            foreach (AnimationClip clip in animator.runtimeAnimatorController.animationClips)
            {
                if (!clip) continue;
                string l = clip.name.ToLower();
                if (!idleClip && (l.Contains("militaryidle01") || l.Contains("idle01"))) idleClip = clip;
                if (!walkClip && l.Contains("walk") && l.Contains("forward") && !l.Contains("crouch")) walkClip = clip;
                if (!sprintClip && (l.Contains("sprint") || l.Contains("run")) && l.Contains("forward")) sprintClip = clip;
                if (!crouchIdleClip && l.Contains("crouch") && l.Contains("idle")) crouchIdleClip = clip;
                if (!crouchWalkClip && l.Contains("crouch") && l.Contains("walk") && l.Contains("forward")) crouchWalkClip = clip;
                if (!gunAimClip && l.Contains("gun") && l.Contains("aim") && !l.Contains("precise") && !l.Contains("dual")) gunAimClip = clip;
                if (!gunShootClip && l.Contains("gun") && l.Contains("shoot") && !l.Contains("precise") && !l.Contains("dual")) gunShootClip = clip;
            }
        }

        hipsBone = animator.GetBoneTransform(HumanBodyBones.Hips);
        spineBone = animator.GetBoneTransform(HumanBodyBones.Spine);
        chestBone = animator.GetBoneTransform(HumanBodyBones.UpperChest) ?? animator.GetBoneTransform(HumanBodyBones.Chest);
        rightUpperArm = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
        rightLowerArm = animator.GetBoneTransform(HumanBodyBones.RightLowerArm);
        rightHand = animator.GetBoneTransform(HumanBodyBones.RightHand);

        animator.runtimeAnimatorController = null;
        animator.applyRootMotion = false;

        graph = PlayableGraph.Create("SoldierTPSGraph");
        graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);
        layerMixer = AnimationLayerMixerPlayable.Create(graph, 2);

        baseMixer = AnimationMixerPlayable.Create(graph, 5);
        if (idleClip) graph.Connect(AnimationClipPlayable.Create(graph, idleClip), 0, baseMixer, 0);
        if (walkClip) graph.Connect(AnimationClipPlayable.Create(graph, walkClip), 0, baseMixer, 1);
        if (sprintClip ?? walkClip) graph.Connect(AnimationClipPlayable.Create(graph, sprintClip ?? walkClip), 0, baseMixer, 2);
        if (crouchIdleClip ?? idleClip) graph.Connect(AnimationClipPlayable.Create(graph, crouchIdleClip ?? idleClip), 0, baseMixer, 3);
        if (crouchWalkClip ?? walkClip) graph.Connect(AnimationClipPlayable.Create(graph, crouchWalkClip ?? walkClip), 0, baseMixer, 4);
        baseMixer.SetInputWeight(0, 1f);
        graph.Connect(baseMixer, 0, layerMixer, 0);
        layerMixer.SetInputWeight(0, 1f);

        upperMixer = AnimationMixerPlayable.Create(graph, 2);
        if (gunAimClip) graph.Connect(AnimationClipPlayable.Create(graph, gunAimClip), 0, upperMixer, 0);
        if (gunShootClip)
        {
            shootPlayable = AnimationClipPlayable.Create(graph, gunShootClip);
            graph.Connect(shootPlayable, 0, upperMixer, 1);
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
        currentMoveState = Mathf.MoveTowards(currentMoveState, moveState, 10f * Time.deltaTime);
        crouchBlend = Mathf.MoveTowards(crouchBlend, isCrouching ? 1f : 0f, 10f * Time.deltaTime);

        float standWeight = 1f - crouchBlend;
        float wIdle = Mathf.Clamp01(1f - currentMoveState) * standWeight;
        float wWalk = Mathf.Clamp01(1f - Mathf.Abs(currentMoveState - 1f)) * standWeight;
        float wSprint = Mathf.Clamp01(currentMoveState - 1f) * standWeight;

        float crouchMove = Mathf.Clamp01(currentMoveState);
        float wCrouchIdle = (1f - crouchMove) * crouchBlend;
        float wCrouchWalk = crouchMove * crouchBlend;

        baseMixer.SetInputWeight(0, wIdle);
        baseMixer.SetInputWeight(1, wWalk);
        baseMixer.SetInputWeight(2, wSprint);
        baseMixer.SetInputWeight(3, wCrouchIdle);
        baseMixer.SetInputWeight(4, wCrouchWalk);

        aimBlend = Mathf.MoveTowards(aimBlend, isAiming ? 1f : 0f, 12f * Time.deltaTime);
        float shootWeight = shootTimer > 0f ? Mathf.Clamp01((shootTimer -= Time.deltaTime) / 0.18f) : 0f;
        if (backShootTimer > 0f) backShootTimer -= Time.deltaTime;

        upperMixer.SetInputWeight(0, 1f - shootWeight);
        upperMixer.SetInputWeight(1, shootWeight);
        layerMixer.SetInputWeight(1, backShootTimer > 0f ? 0f : Mathf.Max(aimBlend, shootWeight));
    }

    void LateUpdate()
    {
        if (crouchBlend > 0.001f && !crouchIdleClip && hipsBone)
        {
            hipsBone.position -= Vector3.up * (0.42f * crouchBlend);
        }

        if (Camera.main)
        {
            float p = Camera.main.transform.eulerAngles.x;
            aimPitch = p > 180f ? p - 360f : p;
        }

        float shootWeight = shootTimer > 0f ? Mathf.Clamp01(shootTimer / 0.18f) : 0f;
        float activeAim = backShootTimer > 0f ? 0f : Mathf.Max(aimBlend, shootWeight);

        if (activeAim > 0.001f)
        {
            float pitch = Mathf.Clamp(aimPitch, -70f, 75f) * activeAim;
            if (spineBone) spineBone.Rotate(transform.right, pitch * 0.45f, Space.World);
            if (chestBone) chestBone.Rotate(transform.right, pitch * 0.55f, Space.World);

            Transform lUpper = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
            Transform lLower = animator.GetBoneTransform(HumanBodyBones.LeftLowerArm);
            Transform lHand = animator.GetBoneTransform(HumanBodyBones.LeftHand);

            if (rightHand && lUpper && lLower && lHand)
            {
                Quaternion aimRot = Quaternion.AngleAxis(pitch, transform.right) * transform.rotation;
                Vector3 gripPos = rightHand.position + (aimRot * leftHandOffsetFromRight);
                Quaternion origU = lUpper.rotation, origL = lLower.rotation, origH = lHand.rotation;

                Vector3 toGrip = gripPos - lUpper.position;
                Vector3 elbowHint = lUpper.position - transform.right * 0.25f - transform.up * 0.85f;
                Vector3 normal = Vector3.Cross(toGrip, elbowHint - lUpper.position).normalized;
                Vector3 upperDir = Quaternion.AngleAxis(-48f, normal) * toGrip.normalized;

                lUpper.rotation = Quaternion.FromToRotation((lLower.position - lUpper.position).normalized, upperDir) * lUpper.rotation;
                lLower.rotation = Quaternion.FromToRotation((lHand.position - lLower.position).normalized, (gripPos - lLower.position).normalized) * lLower.rotation;
                lHand.rotation = aimRot * Quaternion.Euler(0f, 0f, -90f);

                lUpper.rotation = Quaternion.Slerp(origU, lUpper.rotation, activeAim);
                lLower.rotation = Quaternion.Slerp(origL, lLower.rotation, activeAim);
                lHand.rotation = Quaternion.Slerp(origH, lHand.rotation, activeAim);
            }
        }

        if (backShootTimer <= 0f || !rightUpperArm) return;

        float t = 1f - Mathf.Clamp01(backShootTimer / 0.34f);
        float raise = t < 0.25f ? Mathf.SmoothStep(0f, 1f, t / 0.25f) : (t > 0.65f ? Mathf.SmoothStep(1f, 0f, (t - 0.65f) / 0.35f) : 1f);
        float kick = (t >= 0.25f && t <= 0.55f) ? Mathf.Sin(((t - 0.25f) / 0.3f) * Mathf.PI) : 0f;

        rightUpperArm.Rotate(transform.right, -55f * raise + 12f * kick, Space.World);
        rightUpperArm.Rotate(transform.forward, -18f * raise, Space.World);
        if (rightLowerArm) rightLowerArm.Rotate(transform.right, -85f * raise + 22f * kick, Space.World);
        if (rightHand) rightHand.Rotate(transform.right, -55f * raise + 18f * kick, Space.World);
    }

    public void PlayShoot() { if (shootPlayable.IsValid()) { shootPlayable.SetTime(0); shootTimer = 0.18f; } }
    public void PlayBackShoot() => backShootTimer = 0.34f;
    void OnDestroy() { if (graph.IsValid()) graph.Destroy(); }
}
