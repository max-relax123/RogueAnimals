using UnityEngine;
using UnityEngine.Animations;
using UnityEngine.Playables;
#if UNITY_EDITOR
using UnityEditor;
#endif

[RequireComponent(typeof(Animator))]
public class AnimalAnimations : MonoBehaviour
{
    public AnimationClip idleClip, walkClip, jumpClip, fallClip;
    public Transform bodyAimBone, leftFlipperBone, rightFlipperBone;
    public float moveState;
    public bool isAiming;
    public bool isSwordDrawn;
    public bool isCrouching;
    public bool isClimbing;
    public bool isInCover;
    public bool isLowCover;
    public bool isPeekingCover;
    public bool isReloading;
    public float reloadProgress;
    public float coverMoveDir;
    public bool isGrounded = true;
    public float verticalSpeed;
    public float aimPitch;
    public float crouchScaleY = 0.72f;
    public float sprintAnimSpeed = 1.95f;
    public float waddleRollAngle = 4.0f;
    public float waddleFrequency = 10f;

    private Animator animator;
    private PlayableGraph graph;
    private AnimationMixerPlayable baseMixer;
    private AnimationClipPlayable walkPlayable, jumpPlayable;
    private float currentMoveState, crouchBlend, airBlend, coverBlend, peekBlend, reloadBlend, throwTimer, slashTimer, waddlePhase, waddleWeight;
    private int slashComboDir = 1;
    private bool wasGrounded = true;
    private Vector3 defaultBodyLocalScale = Vector3.one;

#if UNITY_EDITOR
    void Reset() => AutoFindAssets();
    void OnValidate() { if (!idleClip || !walkClip || !jumpClip) AutoFindAssets(); }

    private void AutoFindAssets()
    {
        foreach (string guid in AssetDatabase.FindAssets("t:AnimationClip"))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            foreach (Object obj in AssetDatabase.LoadAllAssetsAtPath(path))
            {
                if (!(obj is AnimationClip clip) || clip.name.StartsWith("__preview__")) continue;
                string l = clip.name.ToLower();
                if (!l.Contains("emp") && !l.Contains("pengu")) continue;
                if (l.Contains("swim")) continue;

                if (!idleClip && l.Contains("idle")) idleClip = clip;
                else if (!walkClip && l.Contains("walk")) walkClip = clip;
                else if (!jumpClip && l.Contains("jump")) jumpClip = clip;
                else if (!fallClip && (l.Contains("fall") || l.Contains("jump"))) fallClip = clip;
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
                if (l.Contains("swim")) continue;

                if (!idleClip && l.Contains("idle")) idleClip = clip;
                else if (!walkClip && l.Contains("walk")) walkClip = clip;
                else if (!jumpClip && l.Contains("jump")) jumpClip = clip;
                else if (!fallClip && (l.Contains("fall") || l.Contains("jump"))) fallClip = clip;
            }
        }

        foreach (Transform t in GetComponentsInChildren<Transform>(true))
        {
            if (t == transform) continue;
            string n = t.name.ToLower();
            if (!bodyAimBone && (n.Contains("spine") || n.Contains("chest") || n.Contains("body") || n.Contains("torso")))
                bodyAimBone = t;

            if ((n.Contains("wing") || n.Contains("flipper") || n.Contains("upper_arm") || n.Contains("arm")) && !n.Contains("mch") && !n.Contains("org"))
            {
                if (!leftFlipperBone && (n.EndsWith(".l") || n.Contains("_l") || n.Contains("left")))
                    leftFlipperBone = t;
                else if (!rightFlipperBone && (n.EndsWith(".r") || n.Contains("_r") || n.Contains("right")))
                    rightFlipperBone = t;
            }
        }

        if (bodyAimBone)
            defaultBodyLocalScale = bodyAimBone.localScale;

        animator.runtimeAnimatorController = null;
        animator.applyRootMotion = false;

        graph = PlayableGraph.Create("PenguinTPSGraph");
        graph.SetTimeUpdateMode(DirectorUpdateMode.GameTime);

        baseMixer = AnimationMixerPlayable.Create(graph, 3);

        AnimationClip activeIdle = idleClip ?? walkClip;
        AnimationClip activeWalk = walkClip ?? activeIdle;
        AnimationClip activeJump = jumpClip ?? fallClip ?? activeIdle;

        if (activeIdle) graph.Connect(AnimationClipPlayable.Create(graph, activeIdle), 0, baseMixer, 0);
        if (activeWalk)
        {
            walkPlayable = AnimationClipPlayable.Create(graph, activeWalk);
            graph.Connect(walkPlayable, 0, baseMixer, 1);
        }
        if (activeJump)
        {
            jumpPlayable = AnimationClipPlayable.Create(graph, activeJump);
            graph.Connect(jumpPlayable, 0, baseMixer, 2);
        }

        baseMixer.SetInputWeight(0, 1f);

        var output = AnimationPlayableOutput.Create(graph, "Animation", animator);
        output.SetSourcePlayable(baseMixer);
        graph.Play();
    }
    void Update()
    {
        bool inAir = !isGrounded && !isClimbing;
        if (inAir && wasGrounded && jumpPlayable.IsValid())
            jumpPlayable.SetTime(0);
        wasGrounded = !inAir;

        float targetMove = isClimbing ? Mathf.Clamp01(Mathf.Abs(verticalSpeed) * 0.25f) : moveState;
        currentMoveState = Mathf.MoveTowards(currentMoveState, targetMove, 12f * Time.deltaTime);

        bool effectiveCrouch = isCrouching || (isInCover && isLowCover && !isPeekingCover);
        crouchBlend = (inAir || isClimbing) ? 0f : Mathf.MoveTowards(crouchBlend, effectiveCrouch ? 1f : 0f, 14f * Time.deltaTime);
        airBlend = Mathf.MoveTowards(airBlend, inAir ? 1f : 0f, 16f * Time.deltaTime);
        coverBlend = Mathf.MoveTowards(coverBlend, isInCover ? 1f : 0f, 14f * Time.deltaTime);
        peekBlend = Mathf.MoveTowards(peekBlend, (isInCover && isPeekingCover) ? 1f : 0f, 14f * Time.deltaTime);
        reloadBlend = Mathf.MoveTowards(reloadBlend, isReloading ? 1f : 0f, 14f * Time.deltaTime);

        float walkBlend = Mathf.Clamp01(currentMoveState);
        if (walkPlayable.IsValid())
        {
            float sprintRatio = Mathf.Clamp01(currentMoveState - 1f);
            float animSpeed = Mathf.Lerp(1.15f, sprintAnimSpeed, sprintRatio);
            if (isClimbing) animSpeed = 1.4f;
            else if (isInCover) animSpeed = 1.05f;
            walkPlayable.SetSpeed(animSpeed);
        }

        float groundWeight = 1f - airBlend;
        baseMixer.SetInputWeight(0, (1f - walkBlend) * groundWeight);
        baseMixer.SetInputWeight(1, walkBlend * groundWeight);
        baseMixer.SetInputWeight(2, airBlend);

        bool shouldWaddle = walkBlend > 0.05f && !inAir && !isReloading;
        waddleWeight = Mathf.MoveTowards(waddleWeight, shouldWaddle ? 1f : 0f, 14f * Time.deltaTime);
        if (waddleWeight > 0.01f)
        {
            float speedScale = Mathf.Lerp(1f, 1.45f, Mathf.Clamp01(currentMoveState - 1f));
            waddlePhase = (waddlePhase + Time.deltaTime * waddleFrequency * speedScale) % (Mathf.PI * 2f);
        }
        else
        {
            waddlePhase = 0f;
        }

        if (throwTimer > 0f) throwTimer -= Time.deltaTime;
        if (slashTimer > 0f) slashTimer -= Time.deltaTime;
    }

    void LateUpdate()
    {
        if (Camera.main && GetComponent<TPSController>() != null)
        {
            float p = Camera.main.transform.eulerAngles.x;
            aimPitch = p > 180f ? p - 360f : p;
        }

        float throwNorm = throwTimer > 0f ? 1f - Mathf.Clamp01(throwTimer / 0.24f) : 0f;
        float slashNorm = slashTimer > 0f ? 1f - Mathf.Clamp01(slashTimer / 0.34f) : 0f;
        float scoopWave = isReloading ? Mathf.Sin(Mathf.Clamp01(reloadProgress) * Mathf.PI) : 0f;
        float scoopGather = isReloading ? Mathf.Sin(reloadProgress * Mathf.PI * 4f) * 0.25f : 0f;

        float slashCurve = 0f;
        if (slashTimer > 0f)
        {
            if (slashNorm < 0.25f) slashCurve = Mathf.Lerp(0f, -0.45f, slashNorm / 0.25f);
            else if (slashNorm < 0.65f) slashCurve = Mathf.SmoothStep(-0.45f, 1.15f, (slashNorm - 0.25f) / 0.40f);
            else slashCurve = Mathf.Lerp(1.15f, 0f, (slashNorm - 0.65f) / 0.35f);
        }

        if (bodyAimBone)
        {
            float pitch = (isAiming || throwTimer > 0f) && !isReloading ? Mathf.Clamp(aimPitch, -40f, 40f) : 0f;
            float throwTorsoTwist = throwTimer > 0f ? Mathf.Lerp(-20f, 22f, throwNorm) : 0f;
            float throwTorsoPitch = throwTimer > 0f ? Mathf.Lerp(-10f, 14f, throwNorm) : 0f;
            float slashTorsoTwist = slashCurve * 36f * slashComboDir;
            float slashTorsoPitch = Mathf.Abs(slashCurve) * 14f;

            float sprintBoost = Mathf.Lerp(0.45f, 0.85f, Mathf.Clamp01(currentMoveState - 1f));
            float waddleZ = Mathf.Sin(waddlePhase) * waddleRollAngle * waddleWeight * sprintBoost;
            float waddleForward = Mathf.Abs(Mathf.Cos(waddlePhase)) * 1.5f * waddleWeight * sprintBoost;

            float coverBackLean = -12f * coverBlend * (1f - peekBlend);
            float peekLeanZ = -18f * coverMoveDir * peekBlend;
            float scoopArchPitch = (48f * scoopWave + scoopGather * 12f) * reloadBlend;

            Quaternion additiveOffset = Quaternion.Euler(
                pitch * 0.55f + throwTorsoPitch + slashTorsoPitch + waddleForward + coverBackLean + scoopArchPitch,
                throwTorsoTwist + slashTorsoTwist,
                waddleZ + peekLeanZ
            );
            bodyAimBone.localRotation = bodyAimBone.localRotation * additiveOffset;

            float crouchFactor = Mathf.Clamp01(crouchBlend + reloadBlend * 0.55f);
            bodyAimBone.localScale = new Vector3(
                defaultBodyLocalScale.x * (1f + 0.1f * crouchFactor),
                defaultBodyLocalScale.y * Mathf.Lerp(1f, crouchScaleY, crouchFactor),
                defaultBodyLocalScale.z * (1f + 0.1f * crouchFactor)
            );
        }

        if (leftFlipperBone)
        {
            float leftReachDown = (58f * scoopWave + scoopGather * 28f) * reloadBlend;
            float leftBalance = throwTimer > 0f ? Mathf.Lerp(15f, -20f, throwNorm) : (-slashCurve * 24f);
            leftFlipperBone.localRotation = leftFlipperBone.localRotation * Quaternion.Euler(leftReachDown, 0f, -leftReachDown * 0.65f + leftBalance);
        }

        if (rightFlipperBone)
        {
            float rightReachDown = (58f * scoopWave - scoopGather * 28f) * reloadBlend;
            float rightThrowSwing = throwTimer > 0f ? Mathf.Lerp(-65f, 75f, throwNorm) : 0f;
            float swordReadyPitch = (isSwordDrawn && !isReloading && slashTimer <= 0f) ? -18f : 0f;
            float swordReadyRoll = (isSwordDrawn && !isReloading && slashTimer <= 0f) ? 24f : 0f;
            float swordSlashPitch = slashCurve * 78f;
            float swordSlashYaw = slashCurve * 52f * slashComboDir;

            rightFlipperBone.localRotation = rightFlipperBone.localRotation * Quaternion.Euler(
                rightReachDown + rightThrowSwing + swordReadyPitch + swordSlashPitch,
                swordSlashYaw,
                rightReachDown * 0.65f + swordReadyRoll
            );
        }
    }

    public void PlayShoot() => throwTimer = 0.24f;

    public void PlaySwordSlash()
    {
        slashTimer = 0.34f;
        slashComboDir = -slashComboDir;
    }

    void OnDestroy()
    {
        if (graph.IsValid()) graph.Destroy();
    }
}
