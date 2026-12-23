using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;
#if UNITY_EDITOR
using UnityEditor;
#endif

public enum ChestRewardType { Coins, Shotgun, Rifle, Ammo, Medkit, Power, Ability }

public class LootChest : MonoBehaviour
{
    public ChestRewardType rewardType = ChestRewardType.Coins;
    public bool randomizeReward = true;
    public Transform lidTransform;
    public GameObject shotgunPrefab, riflePrefab;
    public float interactRange = 2.8f;
    public float openAngle = -110f;
    public int coinAmount = 35;

    private bool isOpened, playerInRange;
    private float lidProgress, popupTimer;
    private Quaternion closedLidRot, openLidRot;
    private Transform player;
    private string rewardText = "";
    private Color rewardColor = new Color(1f, 0.85f, 0.2f, 1f);
    private GUIStyle promptStyle, popupStyle;
    private readonly List<Rigidbody> flyingCoins = new List<Rigidbody>();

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

        if (!lidTransform)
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

        if (!lidTransform)
            BuildProceduralLid();

        if (lidTransform)
        {
            closedLidRot = lidTransform.localRotation;
            openLidRot = closedLidRot * Quaternion.Euler(openAngle, 0f, 0f);
        }
    }

    private void BuildProceduralLid()
    {
        Renderer r = GetComponentInChildren<Renderer>();
        Bounds b = r ? r.bounds : new Bounds(transform.position + Vector3.up * 0.4f, new Vector3(1.1f, 0.7f, 0.7f));

        GameObject pivot = new GameObject("ChestLidPivot");
        pivot.transform.position = new Vector3(b.center.x, b.max.y - b.size.y * 0.25f, b.min.z);
        pivot.transform.rotation = transform.rotation;
        pivot.transform.SetParent(transform, true);

        GameObject lid = GameObject.CreatePrimitive(PrimitiveType.Cube);
        lid.name = "ProceduralLid";
        Destroy(lid.GetComponent<Collider>());
        lid.transform.SetParent(pivot.transform, false);
        lid.transform.localScale = new Vector3(b.size.x * 1.02f, b.size.y * 0.26f, b.size.z * 1.02f);
        lid.transform.localPosition = new Vector3(0f, b.size.y * 0.13f, b.size.z * 0.5f);

        var mr = lid.GetComponent<MeshRenderer>();
        mr.material = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard"))
        {
            color = new Color(0.85f, 0.65f, 0.15f, 1f)
        };
        if (mr.material.HasProperty("_Metallic")) mr.material.SetFloat("_Metallic", 0.75f);

        lidTransform = pivot.transform;
    }

    void Update()
    {
        if (isOpened)
        {
            if (lidTransform && lidProgress < 1f)
            {
                lidProgress = Mathf.MoveTowards(lidProgress, 1f, 3.2f * Time.deltaTime);
                float ease = 1f - Mathf.Pow(1f - lidProgress, 3f);
                lidTransform.localRotation = Quaternion.Slerp(closedLidRot, openLidRot, ease);
            }
            if (popupTimer > 0f) popupTimer -= Time.deltaTime;
            return;
        }

        if (!player) return;
        playerInRange = Vector3.Distance(transform.position, player.position) <= interactRange;

        if (playerInRange && Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame)
            OpenChest();
    }

    private void OpenChest()
    {
        isOpened = true;
        playerInRange = false;
        popupTimer = 2.6f;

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
                if (rm) rm.AddCoins(total);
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
        var light = lightObj.AddComponent<Light>();
        light.color = rewardColor;
        light.intensity = 4.5f;
        light.range = 6f;
        Destroy(lightObj, 2.2f);

        Material goldMat = new Material(Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard")) { color = new Color(1f, 0.82f, 0.12f, 1f) };
        if (goldMat.HasProperty("_Metallic")) goldMat.SetFloat("_Metallic", 0.9f);
        if (goldMat.HasProperty("_Smoothness")) goldMat.SetFloat("_Smoothness", 0.85f);

        int coinCount = rewardType == ChestRewardType.Coins ? 14 : 6;
        for (int i = 0; i < coinCount; i++)
        {
            GameObject coin = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            coin.name = "GoldCoinVisual";
            coin.transform.position = origin + Random.insideUnitSphere * 0.18f;
            coin.transform.localScale = new Vector3(0.16f, 0.02f, 0.16f);
            coin.transform.rotation = Random.rotation;
            coin.GetComponent<MeshRenderer>().material = goldMat;

            var rb = coin.AddComponent<Rigidbody>();
            rb.mass = 0.2f;
            Vector3 pop = (Vector3.up * Random.Range(4.5f, 7.5f)) + new Vector3(Random.Range(-2.5f, 2.5f), 0f, Random.Range(-2.5f, 2.5f));
            rb.AddForce(pop, ForceMode.Impulse);
            rb.AddTorque(Random.insideUnitSphere * 22f, ForceMode.Impulse);
            Destroy(coin, 3.5f);
        }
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
