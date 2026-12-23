using UnityEngine;
using UnityEngine.InputSystem;

public enum ChestRewardType { Coins, Exp }

public class LootChest : MonoBehaviour
{
    public ChestRewardType rewardType = ChestRewardType.Coins;
    public bool randomizeReward = true;
    public Transform lidTransform;
    public float interactRange = 2.8f;
    public float openAngle = -110f;
    public int coinAmount = 40;
    public int expAmount = 85;

    private bool isOpened, playerInRange, animFinished;
    private float lidProgress, popupTimer;
    private Quaternion closedLidRot, openLidRot;
    private Transform player;
    private Animator chestAnimator;
    private int openStateHash;
    private string rewardText = "";
    private Color rewardColor = new Color(1f, 0.85f, 0.2f, 1f);
    private GUIStyle promptStyle, popupStyle;

    void Start()
    {
        var ctrl = FindAnyObjectByType<TPSController>();
        if (ctrl) player = ctrl.transform;

        chestAnimator = GetComponentInChildren<Animator>();
        if (chestAnimator && chestAnimator.runtimeAnimatorController)
        {
            chestAnimator.enabled = true;
            chestAnimator.speed = 0f;

            foreach (AnimationClip clip in chestAnimator.runtimeAnimatorController.animationClips)
            {
                if (!clip) continue;
                string n = clip.name.ToLower();
                if (n.Contains("open") || openStateHash == 0)
                    openStateHash = Animator.StringToHash(clip.name);
            }

            if (openStateHash != 0)
            {
                chestAnimator.Play(openStateHash, 0, 0f);
                chestAnimator.Update(0f);
            }
        }
        else if (!lidTransform)
        {
            foreach (Transform t in GetComponentsInChildren<Transform>(true))
            {
                if (t != transform && (t.name.ToLower().Contains("lid") || t.name.ToLower().Contains("top") || t.name.ToLower().Contains("cover")))
                {
                    lidTransform = t;
                    break;
                }
            }
        }

        if (lidTransform)
        {
            closedLidRot = lidTransform.localRotation;
            openLidRot = closedLidRot * Quaternion.Euler(openAngle, 0f, 0f);
        }
    }

    void Update()
    {
        if (!isOpened)
        {
            if (!player) return;
            playerInRange = Vector3.Distance(transform.position, player.position) <= interactRange;

            if (playerInRange && Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame)
                OpenChest();
            return;
        }

        if (chestAnimator && !animFinished)
        {
            AnimatorStateInfo state = chestAnimator.GetCurrentAnimatorStateInfo(0);
            if (state.normalizedTime >= 0.95f)
            {
                chestAnimator.speed = 0f;
                animFinished = true;
            }
        }
        else if (lidTransform && lidProgress < 1f)
        {
            lidProgress = Mathf.MoveTowards(lidProgress, 1f, 3.2f * Time.deltaTime);
            float ease = 1f - Mathf.Pow(1f - lidProgress, 3f);
            lidTransform.localRotation = Quaternion.Slerp(closedLidRot, openLidRot, ease);
        }

        if (popupTimer > 0f) popupTimer -= Time.deltaTime;
    }

    private void OpenChest()
    {
        isOpened = true;
        playerInRange = false;
        popupTimer = 2.6f;

        if (chestAnimator)
        {
            chestAnimator.speed = 1.2f;
            if (openStateHash != 0)
                chestAnimator.Play(openStateHash, 0, 0f);
        }

        if (randomizeReward)
            rewardType = Random.value > 0.45f ? ChestRewardType.Coins : ChestRewardType.Exp;

        var rm = RogueliteManager.Instance;
        if (rewardType == ChestRewardType.Coins)
        {
            int total = coinAmount + (rm ? (rm.currentStage - 1) * 15 : 0);
            CoinPickup.SpawnBurst(transform.position + Vector3.up * 0.4f, 5, 10, total);
            rewardText = $"+{total} GOLD COINS!";
            rewardColor = new Color(1f, 0.85f, 0.15f, 1f);
        }
        else
        {
            int totalExp = expAmount + (rm ? (rm.currentStage - 1) * 25 : 0);
            ExpOrb.SpawnBurst(transform.position + Vector3.up * 0.4f, 12, totalExp);
            rewardText = $"+{totalExp} EXP ORBS!";
            rewardColor = new Color(0.2f, 0.96f, 0.8f, 1f);
        }

        Vector3 origin = transform.position + Vector3.up * 0.7f;
        GameObject lightObj = new GameObject("ChestGlow");
        lightObj.transform.position = origin + Vector3.up * 0.3f;
        var l = lightObj.AddComponent<Light>();
        l.color = rewardColor;
        l.intensity = 4.5f;
        l.range = 6f;
        Destroy(lightObj, 2.2f);
    }

    void OnGUI()
    {
        if (promptStyle == null)
        {
            promptStyle = new GUIStyle(GUI.skin.label) { fontSize = 15, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, normal = { textColor = Color.white } };
            popupStyle = new GUIStyle(GUI.skin.label) { fontSize = 20, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };
        }

        if (!isOpened && playerInRange)
        {
            GUI.Label(new Rect(Screen.width * 0.5f - 130f, Screen.height * 0.62f, 260f, 32f), "[E] OPEN LOOT CHEST", promptStyle);
        }
        else if (isOpened && popupTimer > 0f && Camera.main)
        {
            Vector3 screenPos = Camera.main.WorldToScreenPoint(transform.position + Vector3.up * (1.3f + (2.6f - popupTimer) * 0.35f));
            if (screenPos.z > 0f)
            {
                popupStyle.normal.textColor = new Color(rewardColor.r, rewardColor.g, rewardColor.b, Mathf.Clamp01(popupTimer));
                GUI.Label(new Rect(screenPos.x - 180f, Screen.height - screenPos.y - 20f, 360f, 36f), rewardText, popupStyle);
            }
        }
    }
}