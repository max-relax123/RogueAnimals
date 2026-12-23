using UnityEngine;
using UnityEngine.InputSystem;
#if UNITY_EDITOR
using UnityEditor;
#endif

public enum ChestRewardType { Coins, Shotgun, Rifle, Ammo, Medkit, Power, Ability }

public class LootChest : MonoBehaviour
{
    public ChestRewardType rewardType = ChestRewardType.Coins;
    public bool randomizeReward = false;
    public Transform lidTransform;
    public GameObject shotgunPrefab, riflePrefab;
    public float interactRange = 2.8f;
    public float openAngle = -110f;
    public int coinAmount = 35;

    private bool isOpened, playerInRange, animFinished;
    private float lidProgress, popupTimer;
    private Quaternion closedLidRot, openLidRot;
    private Transform player;
    private Animator chestAnimator;
    private int openStateHash;
    private string rewardText = "";
    private Color rewardColor = new Color(1f, 0.85f, 0.2f, 1f);
    private GUIStyle promptStyle, popupStyle;

#if UNITY_EDITOR
    void Reset() => AutoFindWeaponPrefabs();
    void OnValidate() { if (!shotgunPrefab || !riflePrefab) AutoFindWeaponPrefabs(); }

    private void AutoFindWeaponPrefabs()
    {
        if (!shotgunPrefab)
        {
            string[] g = AssetDatabase.FindAssets("shotgun t:Prefab");
            if (g.Length > 0) shotgunPrefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(g[0]));
        }
        if (!riflePrefab)
        {
            string[] g = AssetDatabase.FindAssets("rifle t:Prefab");
            if (g.Length == 0) g = AssetDatabase.FindAssets("assault t:Prefab");
            if (g.Length > 0) riflePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(AssetDatabase.GUIDToAssetPath(g[0]));
        }
    }
#endif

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
            rewardType = (ChestRewardType)Random.Range(0, 7);

        GrantReward();
        SpawnOpenEffects();
    }

    private void GrantReward()
    {
        var ctrl = player ? player.GetComponent<TPSController>() : null;
        var hp = player ? player.GetComponent<Health>() : null;
        var rm = RogueliteManager.Instance;

        switch (rewardType)
        {
            case ChestRewardType.Coins:
                int total = coinAmount + (rm ? (rm.currentStage - 1) * 15 : 0);
                CoinPickup.SpawnBurst(transform.position + Vector3.up * 0.4f, 5, 10, total);
                rewardText = $"+{total} GOLD COINS!";
                rewardColor = new Color(1f, 0.85f, 0.15f, 1f);
                break;

            case ChestRewardType.Shotgun:
                if (ctrl) ctrl.UnlockAndEquipShotgun(shotgunPrefab, 18);
                rewardText = "12G BEAST SHOTGUN!";
                rewardColor = new Color(1f, 0.55f, 0.15f, 1f);
                break;

            case ChestRewardType.Rifle:
                if (ctrl) ctrl.UnlockAndEquipRifle(riflePrefab, 90);
                rewardText = "5.56 FURY RIFLE!";
                rewardColor = new Color(0.35f, 0.85f, 1f, 1f);
                break;

            case ChestRewardType.Ammo:
                if (ctrl) { ctrl.reserveAmmo += 45; ctrl.shotgunReserve += 12; ctrl.rifleReserve += 60; }
                rewardText = "+MAX AMMO PACK!";
                rewardColor = new Color(0.9f, 0.9f, 0.95f, 1f);
                break;

            case ChestRewardType.Medkit:
                if (hp) hp.currentHealth = Mathf.Min(hp.maxHealth, hp.currentHealth + hp.maxHealth * 0.5f);
                rewardText = "+50% HEALTH RESTORED!";
                rewardColor = new Color(0.25f, 0.95f, 0.45f, 1f);
                break;

            case ChestRewardType.Power:
                RunPowerType p = (RunPowerType)Random.Range(0, 4);
                if (rm) rm.GrantPower(p);
                rewardText = $"POWER: {p.ToString().ToUpper()}!";
                rewardColor = new Color(0.85f, 0.4f, 1f, 1f);
                break;

            case ChestRewardType.Ability:
                ActiveAbilityType ab = (ActiveAbilityType)Random.Range(1, 4);
                if (rm) rm.GrantAbility(ab);
                rewardText = $"[Q] ABILITY: {ab.ToString().ToUpper()}!";
                rewardColor = new Color(0.2f, 0.85f, 1f, 1f);
                break;
        }
    }

    private void SpawnOpenEffects()
    {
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
