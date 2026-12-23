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
    public Transform bodyAimBone;
    public float moveState;
    public bool isAiming;
    public bool isRifleEquipped;
    public bool isCrouching;
    public bool isClimbing;
    public bool isInCover;
    public bool isLowCover;
    public bool isPeekingCover;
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
    private float currentMoveState, crouchBlend, airBlend, coverBlend, peekBlend, shootTimer, waddlePhase, waddleWeight;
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

        if (!bodyAimBone)
        {
            foreach (Transform t in GetComponentsInChildren<Transform>(true))
            {
                string n = t.name.ToLower();
                if (t != transform && (n.Contains("spine") || n.Contains("chest") || n.Contains("body") || n.Contains("torso")))
                {
                    bodyAimBone = t;
                    break;
                }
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

        bool shouldWaddle = walkBlend > 0.05f && !inAir;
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

        if (shootTimer > 0f) shootTimer -= Time.deltaTime;
    }

    void LateUpdate()
    {
        if (Camera.main && GetComponent<TPSController>() != null)
        {
            float p = Camera.main.transform.eulerAngles.x;
            aimPitch = p > 180f ? p - 360f : p;
        }

        if (!bodyAimBone) return;

        float recoil = shootTimer > 0f ? Mathf.Clamp01(shootTimer / 0.16f) : 0f;
        float pitch = (isAiming || isRifleEquipped || recoil > 0f) ? Mathf.Clamp(aimPitch, -40f, 40f) : 0f;
        float recoilPitch = -12f * recoil;

        float sprintBoost = Mathf.Lerp(0.45f, 0.85f, Mathf.Clamp01(currentMoveState - 1f));
        float waddleZ = Mathf.Sin(waddlePhase) * waddleRollAngle * waddleWeight * sprintBoost;
        float waddleForward = Mathf.Abs(Mathf.Cos(waddlePhase)) * 1.5f * waddleWeight * sprintBoost;

        float coverBackLean = -12f * coverBlend * (1f - peekBlend);
        float peekLeanZ = -18f * coverMoveDir * peekBlend;

        Quaternion additiveOffset = Quaternion.Euler(pitch * 0.55f + recoilPitch + waddleForward + coverBackLean, 0f, waddleZ + peekLeanZ);
        bodyAimBone.localRotation = bodyAimBone.localRotation * additiveOffset;

        bodyAimBone.localScale = new Vector3(
            defaultBodyLocalScale.x * (1f + 0.1f * crouchBlend),
            defaultBodyLocalScale.y * Mathf.Lerp(1f, crouchScaleY, crouchBlend),
            defaultBodyLocalScale.z * (1f + 0.1f * crouchBlend)
        );
    }

    public void PlayShoot()
    {
        shootTimer = isRifleEquipped ? 0.12f : 0.18f;
    }

    void OnDestroy()
    {
        if (graph.IsValid()) graph.Destroy();
    }
}
