using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

public enum RunPowerType { Vampirism, ExplosiveRounds, ChainLightning, DoubleCoins }
public enum ActiveAbilityType { None, Dash, Shockwave, Overdrive }

public class RogueliteManager : MonoBehaviour
{
    public static RogueliteManager Instance { get; private set; }

    public bool isHubScene = true;
    public string hubSceneName = "HubScene";
    public string runSceneName = "RunScene";

    public int totalCoins;
    public int runCoins;
    public int currentStage = 1;

    public int playerLevel = 1;
    public int currentExp = 0;
    public int expToNextLevel = 100;
    public float levelUpBannerTimer;

    public int hpUpgradeLevel;
    public int damageUpgradeLevel;
    public int speedUpgradeLevel;
    public int reloadUpgradeLevel;
    public int capacityUpgradeLevel;

    public float savedCurrentHealth = -1f;
    public bool savedHasShotgun, savedHasRifle;
    public int savedWeaponSlot;
    public int savedPistolAmmo = 5;
    public int savedShotgunAmmo = 3;
    public int savedRifleAmmo = 10;
    public GameObject cachedShotgunPrefab, cachedRiflePrefab;

    public List<RunPowerType> activePowers = new List<RunPowerType>();
    public ActiveAbilityType equippedAbility = ActiveAbilityType.None;
    public float abilityCooldown = 6f;
    public float abilityTimer;

    public float HealthMultiplier => 1f + hpUpgradeLevel * 0.2f + (playerLevel - 1) * 0.08f;
    public float DamageMultiplier => 1f + damageUpgradeLevel * 0.15f + (playerLevel - 1) * 0.06f;
    public float SpeedMultiplier => 1f + speedUpgradeLevel * 0.08f;
    public float ReloadSpeedMultiplier => 1f + reloadUpgradeLevel * 0.16f + (playerLevel - 1) * 0.05f;
    public int BonusSnowballCapacity => capacityUpgradeLevel + Mathf.FloorToInt((playerLevel - 1) * 0.5f);

    void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Instance.isHubScene = isHubScene;
            Instance.ApplyRunStatsToPlayer();
            Destroy(gameObject);
            return;
        }
        Instance = this;
        DontDestroyOnLoad(gameObject);
        LoadProgress();
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    void OnDestroy()
    {
        if (Instance == this)
            SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode) => ApplyRunStatsToPlayer();
    void Start() => ApplyRunStatsToPlayer();

    void Update()
    {
        if (abilityTimer > 0f) abilityTimer -= Time.deltaTime;
        if (levelUpBannerTimer > 0f) levelUpBannerTimer -= Time.deltaTime;
    }

    public void LoadProgress()
    {
        totalCoins = PlayerPrefs.GetInt("RL_Coins", 0);
        hpUpgradeLevel = PlayerPrefs.GetInt("RL_HP", 0);
        damageUpgradeLevel = PlayerPrefs.GetInt("RL_DMG", 0);
        speedUpgradeLevel = PlayerPrefs.GetInt("RL_SPD", 0);
        reloadUpgradeLevel = PlayerPrefs.GetInt("RL_RLD", 0);
        capacityUpgradeLevel = PlayerPrefs.GetInt("RL_CAP", 0);
        playerLevel = Mathf.Max(1, PlayerPrefs.GetInt("RL_LVL", 1));
        currentExp = PlayerPrefs.GetInt("RL_EXP", 0);
        expToNextLevel = 100 + (playerLevel - 1) * 45;
    }

    public void SaveProgress()
    {
        PlayerPrefs.SetInt("RL_Coins", totalCoins);
        PlayerPrefs.SetInt("RL_HP", hpUpgradeLevel);
        PlayerPrefs.SetInt("RL_DMG", damageUpgradeLevel);
        PlayerPrefs.SetInt("RL_SPD", speedUpgradeLevel);
        PlayerPrefs.SetInt("RL_RLD", reloadUpgradeLevel);
        PlayerPrefs.SetInt("RL_CAP", capacityUpgradeLevel);
        PlayerPrefs.SetInt("RL_LVL", playerLevel);
        PlayerPrefs.SetInt("RL_EXP", currentExp);
        PlayerPrefs.Save();
    }
    public void CapturePlayerState()
    {
        var player = FindAnyObjectByType<TPSController>();
        if (player)
        {
            savedHasShotgun = player.hasShotgun;
            savedHasRifle = player.hasRifle;
            savedWeaponSlot = player.usingShotgun ? 1 : (player.usingRifle ? 2 : 0);

            savedPistolAmmo = player.currentAmmo;
            savedShotgunAmmo = player.shotgunAmmo;
            savedRifleAmmo = player.rifleAmmo;

            if (player.cachedShotgunPrefab) cachedShotgunPrefab = player.cachedShotgunPrefab;
            if (player.cachedRiflePrefab) cachedRiflePrefab = player.cachedRiflePrefab;
        }

        var hp = player ? player.GetComponent<Health>() : null;
        if (hp && !hp.isDead)
            savedCurrentHealth = hp.currentHealth;

        SaveProgress();
    }

    public void AddExp(int amount)
    {
        currentExp += amount;
        while (currentExp >= expToNextLevel)
        {
            currentExp -= expToNextLevel;
            playerLevel++;
            expToNextLevel = 100 + (playerLevel - 1) * 45;
            levelUpBannerTimer = 2.6f;
            savedCurrentHealth = -1f;
            ApplyRunStatsToPlayer(true);
        }
        SaveProgress();
    }

    public int GetUpgradeCost(int level) => 50 + level * 35;

    public bool BuyUpgrade(int type)
    {
        int level = type == 0 ? hpUpgradeLevel : (type == 1 ? damageUpgradeLevel : (type == 2 ? speedUpgradeLevel : (type == 3 ? reloadUpgradeLevel : capacityUpgradeLevel)));
        int cost = GetUpgradeCost(level);
        if (totalCoins < cost) return false;

        totalCoins -= cost;
        if (type == 0) hpUpgradeLevel++;
        else if (type == 1) damageUpgradeLevel++;
        else if (type == 2) speedUpgradeLevel++;
        else if (type == 3) reloadUpgradeLevel++;
        else capacityUpgradeLevel++;

        SaveProgress();
        ApplyRunStatsToPlayer(true);
        return true;
    }

    public void AddCoins(int amount)
    {
        if (HasPower(RunPowerType.DoubleCoins)) amount *= 2;
        if (isHubScene) { totalCoins += amount; SaveProgress(); }
        else runCoins += amount;
    }

    public bool HasPower(RunPowerType power) => activePowers.Contains(power);
    public void GrantPower(RunPowerType power) { if (!activePowers.Contains(power)) activePowers.Add(power); }
    public void GrantAbility(ActiveAbilityType ability) { equippedAbility = ability; abilityTimer = 0f; }

    private void ResetRunSnapshot()
    {
        savedCurrentHealth = -1f;
        savedHasShotgun = false;
        savedHasRifle = false;
        savedWeaponSlot = 0;
        savedPistolAmmo = 5 + BonusSnowballCapacity;
        savedShotgunAmmo = 3 + BonusSnowballCapacity;
        savedRifleAmmo = 10 + BonusSnowballCapacity * 2;
    }

    public void StartNewRun()
    {
        runCoins = 0;
        currentStage = 1;
        activePowers.Clear();
        equippedAbility = ActiveAbilityType.None;
        abilityTimer = 0f;
        ResetRunSnapshot();
        isHubScene = false;
        SceneManager.LoadScene(runSceneName);
    }

    public void AdvanceStage()
    {
        CapturePlayerState();
        currentStage++;
        SceneManager.LoadScene(runSceneName);
    }

    public void ReturnToHub(bool survived)
    {
        totalCoins += survived ? runCoins : Mathf.FloorToInt(runCoins * 0.5f);
        runCoins = 0;
        activePowers.Clear();
        equippedAbility = ActiveAbilityType.None;
        ResetRunSnapshot();
        SaveProgress();
        isHubScene = true;
        SceneManager.LoadScene(hubSceneName);
    }

    public void ApplyRunStatsToPlayer(bool refillOnUpgrade = false)
    {
        var player = FindAnyObjectByType<TPSController>();
        if (!player) return;

        player.moveSpeed = 6.5f * SpeedMultiplier;
        player.sprintSpeed = 11.5f * SpeedMultiplier;
        player.reloadDuration = Mathf.Max(0.35f, 1.35f / ReloadSpeedMultiplier);
        player.magazineSize = 5 + BonusSnowballCapacity;
        player.shotgunMagSize = 3 + BonusSnowballCapacity;
        player.rifleMagSize = 10 + BonusSnowballCapacity * 2;

        if (!isHubScene)
        {
            if (savedHasShotgun) player.UnlockAndEquipShotgun(cachedShotgunPrefab, 0);
            if (savedHasRifle) player.UnlockAndEquipRifle(cachedRiflePrefab, 0);

            player.currentAmmo = refillOnUpgrade ? player.magazineSize : Mathf.Clamp(savedPistolAmmo, 0, player.magazineSize);
            player.shotgunAmmo = refillOnUpgrade ? player.shotgunMagSize : Mathf.Clamp(savedShotgunAmmo, 0, player.shotgunMagSize);
            player.rifleAmmo = refillOnUpgrade ? player.rifleMagSize : Mathf.Clamp(savedRifleAmmo, 0, player.rifleMagSize);
            player.SwitchWeapon(savedWeaponSlot);
        }
        else
        {
            player.currentAmmo = player.magazineSize;
        }

        var hp = player.GetComponent<Health>();
        if (hp)
        {
            hp.maxHealth = 100f * HealthMultiplier;
            if (isHubScene || refillOnUpgrade || savedCurrentHealth < 0f)
                hp.currentHealth = hp.maxHealth;
            else
                hp.currentHealth = Mathf.Clamp(savedCurrentHealth, 1f, hp.maxHealth);
        }
    }
}
