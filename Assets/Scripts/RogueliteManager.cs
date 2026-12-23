using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

public enum RunPowerType { Vampirism, ExplosiveRounds, ChainLightning, DoubleCoins }
public enum ActiveAbilityType { None, Dash, Shockwave, Overdrive }

public enum LevelPerkType
{
    MaxHealth,
    MaxSnowballs,
    AllDamage,
    ReloadSpeed,
    MoveSpeed,
    CritChance,
    Vampirism,
    CoinMagnetGreed,
    AbilityCooldown,
    SwordDamage
}

public enum CosmeticType { None = 0, SantaHat = 1, IceCrown = 2, RedScarf = 3, CoolShades = 4 }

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
    public int pendingLevelUpChoices = 0;
    public LevelPerkType[] currentPerkChoices = new LevelPerkType[3];

    // Permanent Hub Upgrades & Purchases
    public int hpUpgradeLevel;
    public int damageUpgradeLevel;
    public int speedUpgradeLevel;
    public int reloadUpgradeLevel;
    public int capacityUpgradeLevel;
    public bool snowSwordPurchased;

    // Discovered vs Permanently Unlocked Abilities
    public bool dashDiscovered, dashUnlocked;
    public bool shockwaveDiscovered, shockwaveUnlocked;
    public bool overdriveDiscovered, overdriveUnlocked;

    // Cosmetics
    public bool santaHatOwned, iceCrownOwned, redScarfOwned, coolShadesOwned;
    public CosmeticType equippedCosmetic = CosmeticType.None;

    // In-Run Perk Stacks
    public int runHpStacks, runSnowballStacks, runDamageStacks, runReloadStacks, runSpeedStacks;
    public int runCritStacks, runGreedStacks, runCooldownStacks, runSwordStacks;

    public float savedCurrentHealth = -1f;
    public int savedSnowballAmmo = 5;

    public List<RunPowerType> activePowers = new List<RunPowerType>();
    public ActiveAbilityType equippedAbility = ActiveAbilityType.None;
    public float baseAbilityCooldown = 6f;
    public float abilityTimer;

    public float HealthMultiplier => 1f + hpUpgradeLevel * 0.2f + runHpStacks * 0.25f;
    public float DamageMultiplier => 1f + damageUpgradeLevel * 0.15f + runDamageStacks * 0.20f;
    public float SwordDamageMultiplier => DamageMultiplier * (1f + runSwordStacks * 0.35f);
    public float SpeedMultiplier => 1f + speedUpgradeLevel * 0.08f + runSpeedStacks * 0.15f;
    public float ReloadSpeedMultiplier => 1f + reloadUpgradeLevel * 0.16f + runReloadStacks * 0.25f;
    public int BonusSnowballCapacity => capacityUpgradeLevel + runSnowballStacks * 2;
    public float BonusCritChance => runCritStacks * 0.15f;
    public float CoinGainMultiplier => (HasPower(RunPowerType.DoubleCoins) ? 2f : 1f) * (1f + runGreedStacks * 0.5f);
    public float EffectiveAbilityCooldown => Mathf.Max(1.5f, baseAbilityCooldown * Mathf.Pow(0.75f, runCooldownStacks));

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
    }

    public void LoadProgress()
    {
        totalCoins = PlayerPrefs.GetInt("RL_Coins", 0);
        hpUpgradeLevel = PlayerPrefs.GetInt("RL_HP", 0);
        damageUpgradeLevel = PlayerPrefs.GetInt("RL_DMG", 0);
        speedUpgradeLevel = PlayerPrefs.GetInt("RL_SPD", 0);
        reloadUpgradeLevel = PlayerPrefs.GetInt("RL_RLD", 0);
        capacityUpgradeLevel = PlayerPrefs.GetInt("RL_CAP", 0);
        snowSwordPurchased = PlayerPrefs.GetInt("RL_Sword", 0) == 1;

        dashDiscovered = PlayerPrefs.GetInt("RL_Disc_Dash", 0) == 1;
        dashUnlocked = PlayerPrefs.GetInt("RL_Unl_Dash", 0) == 1;
        shockwaveDiscovered = PlayerPrefs.GetInt("RL_Disc_Shock", 0) == 1;
        shockwaveUnlocked = PlayerPrefs.GetInt("RL_Unl_Shock", 0) == 1;
        overdriveDiscovered = PlayerPrefs.GetInt("RL_Disc_Over", 0) == 1;
        overdriveUnlocked = PlayerPrefs.GetInt("RL_Unl_Over", 0) == 1;

        santaHatOwned = PlayerPrefs.GetInt("RL_Cos_Santa", 0) == 1;
        iceCrownOwned = PlayerPrefs.GetInt("RL_Cos_Crown", 0) == 1;
        redScarfOwned = PlayerPrefs.GetInt("RL_Cos_Scarf", 0) == 1;
        coolShadesOwned = PlayerPrefs.GetInt("RL_Cos_Shades", 0) == 1;
        equippedCosmetic = (CosmeticType)PlayerPrefs.GetInt("RL_Cos_Eq", 0);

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
        PlayerPrefs.SetInt("RL_Sword", snowSwordPurchased ? 1 : 0);

        PlayerPrefs.SetInt("RL_Disc_Dash", dashDiscovered ? 1 : 0);
        PlayerPrefs.SetInt("RL_Unl_Dash", dashUnlocked ? 1 : 0);
        PlayerPrefs.SetInt("RL_Disc_Shock", shockwaveDiscovered ? 1 : 0);
        PlayerPrefs.SetInt("RL_Unl_Shock", shockwaveUnlocked ? 1 : 0);
        PlayerPrefs.SetInt("RL_Disc_Over", overdriveDiscovered ? 1 : 0);
        PlayerPrefs.SetInt("RL_Unl_Over", overdriveUnlocked ? 1 : 0);

        PlayerPrefs.SetInt("RL_Cos_Santa", santaHatOwned ? 1 : 0);
        PlayerPrefs.SetInt("RL_Cos_Crown", iceCrownOwned ? 1 : 0);
        PlayerPrefs.SetInt("RL_Cos_Scarf", redScarfOwned ? 1 : 0);
        PlayerPrefs.SetInt("RL_Cos_Shades", coolShadesOwned ? 1 : 0);
        PlayerPrefs.SetInt("RL_Cos_Eq", (int)equippedCosmetic);

        PlayerPrefs.SetInt("RL_LVL", playerLevel);
        PlayerPrefs.SetInt("RL_EXP", currentExp);
        PlayerPrefs.Save();
    }

    public void CapturePlayerState()
    {
        var player = FindAnyObjectByType<TPSController>();
        if (player) savedSnowballAmmo = player.currentAmmo;

        var hp = player ? player.GetComponent<Health>() : null;
        if (hp && !hp.isDead) savedCurrentHealth = hp.currentHealth;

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
            pendingLevelUpChoices++;
            if (pendingLevelUpChoices == 1)
                RollLevelUpChoices();
        }
        SaveProgress();
    }

    public void RollLevelUpChoices()
    {
        List<LevelPerkType> pool = new List<LevelPerkType>();
        for (int i = 0; i < 10; i++)
        {
            LevelPerkType perk = (LevelPerkType)i;
            if (perk == LevelPerkType.SwordDamage && !snowSwordPurchased) continue;
            pool.Add(perk);
        }

        for (int i = 0; i < 3; i++)
        {
            int idx = Random.Range(0, pool.Count);
            currentPerkChoices[i] = pool[idx];
            pool.RemoveAt(idx);
        }
    }

    public void SelectLevelUpPerk(int slotIndex)
    {
        if (pendingLevelUpChoices <= 0 || slotIndex < 0 || slotIndex >= 3) return;
        LevelPerkType chosen = currentPerkChoices[slotIndex];

        switch (chosen)
        {
            case LevelPerkType.MaxHealth: runHpStacks++; break;
            case LevelPerkType.MaxSnowballs: runSnowballStacks++; break;
            case LevelPerkType.AllDamage: runDamageStacks++; break;
            case LevelPerkType.ReloadSpeed: runReloadStacks++; break;
            case LevelPerkType.MoveSpeed: runSpeedStacks++; break;
            case LevelPerkType.CritChance: runCritStacks++; break;
            case LevelPerkType.Vampirism: GrantPower(RunPowerType.Vampirism); break;
            case LevelPerkType.CoinMagnetGreed: runGreedStacks++; break;
            case LevelPerkType.AbilityCooldown: runCooldownStacks++; break;
            case LevelPerkType.SwordDamage: runSwordStacks++; break;
        }

        pendingLevelUpChoices--;
        if (pendingLevelUpChoices > 0)
            RollLevelUpChoices();

        ApplyRunStatsToPlayer(chosen == LevelPerkType.MaxHealth || chosen == LevelPerkType.MaxSnowballs);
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

    public bool BuySnowSword(int cost = 200)
    {
        if (snowSwordPurchased || totalCoins < cost) return false;
        totalCoins -= cost;
        snowSwordPurchased = true;
        SaveProgress();
        ApplyRunStatsToPlayer();
        return true;
    }

    public bool BuyOrEquipAbility(ActiveAbilityType ability, int cost = 150)
    {
        if (ability == ActiveAbilityType.Dash)
        {
            if (!dashDiscovered) return false;
            if (!dashUnlocked) { if (totalCoins < cost) return false; totalCoins -= cost; dashUnlocked = true; }
        }
        else if (ability == ActiveAbilityType.Shockwave)
        {
            if (!shockwaveDiscovered) return false;
            if (!shockwaveUnlocked) { if (totalCoins < cost) return false; totalCoins -= cost; shockwaveUnlocked = true; }
        }
        else if (ability == ActiveAbilityType.Overdrive)
        {
            if (!overdriveDiscovered) return false;
            if (!overdriveUnlocked) { if (totalCoins < cost) return false; totalCoins -= cost; overdriveUnlocked = true; }
        }

        equippedAbility = ability;
        abilityTimer = 0f;
        SaveProgress();
        return true;
    }

    public bool BuyOrEquipCosmetic(CosmeticType cos, int cost)
    {
        if (cos == CosmeticType.SantaHat && !santaHatOwned) { if (totalCoins < cost) return false; totalCoins -= cost; santaHatOwned = true; }
        else if (cos == CosmeticType.IceCrown && !iceCrownOwned) { if (totalCoins < cost) return false; totalCoins -= cost; iceCrownOwned = true; }
        else if (cos == CosmeticType.RedScarf && !redScarfOwned) { if (totalCoins < cost) return false; totalCoins -= cost; redScarfOwned = true; }
        else if (cos == CosmeticType.CoolShades && !coolShadesOwned) { if (totalCoins < cost) return false; totalCoins -= cost; coolShadesOwned = true; }

        equippedCosmetic = (equippedCosmetic == cos) ? CosmeticType.None : cos;
        SaveProgress();
        ApplyRunStatsToPlayer();
        return true;
    }

    public void AddCoins(int amount)
    {
        int finalAmount = Mathf.RoundToInt(amount * CoinGainMultiplier);
        if (isHubScene) { totalCoins += finalAmount; SaveProgress(); }
        else runCoins += finalAmount;
    }

    public bool HasPower(RunPowerType power) => activePowers.Contains(power);
    public void GrantPower(RunPowerType power) { if (!activePowers.Contains(power)) activePowers.Add(power); }

    public void GrantAbility(ActiveAbilityType ability)
    {
        equippedAbility = ability;
        abilityTimer = 0f;
        if (ability == ActiveAbilityType.Dash) dashDiscovered = true;
        else if (ability == ActiveAbilityType.Shockwave) shockwaveDiscovered = true;
        else if (ability == ActiveAbilityType.Overdrive) overdriveDiscovered = true;
        SaveProgress();
    }

    private void ResetRunPerks()
    {
        runHpStacks = runSnowballStacks = runDamageStacks = runReloadStacks = runSpeedStacks = 0;
        runCritStacks = runGreedStacks = runCooldownStacks = runSwordStacks = 0;
        activePowers.Clear();
        pendingLevelUpChoices = 0;
    }

    public void StartNewRun()
    {
        runCoins = 0;
        currentStage = 1;
        ResetRunPerks();
        abilityTimer = 0f;
        savedCurrentHealth = -1f;
        savedSnowballAmmo = 5 + BonusSnowballCapacity;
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
        ResetRunPerks();

        // Losing strips unpurchased run abilities (they stay Discovered so you can buy them in the Hub Shop)
        if (!survived)
        {
            if (equippedAbility == ActiveAbilityType.Dash && !dashUnlocked) equippedAbility = ActiveAbilityType.None;
            if (equippedAbility == ActiveAbilityType.Shockwave && !shockwaveUnlocked) equippedAbility = ActiveAbilityType.None;
            if (equippedAbility == ActiveAbilityType.Overdrive && !overdriveUnlocked) equippedAbility = ActiveAbilityType.None;
        }

        savedCurrentHealth = -1f;
        savedSnowballAmmo = 5 + BonusSnowballCapacity;
        SaveProgress();
        isHubScene = true;
        SceneManager.LoadScene(hubSceneName);
    }

    public void ApplyRunStatsToPlayer(bool refill = false)
    {
        var player = FindAnyObjectByType<TPSController>();
        if (!player) return;

        player.moveSpeed = 6.5f * SpeedMultiplier;
        player.sprintSpeed = 11.5f * SpeedMultiplier;
        player.reloadDuration = Mathf.Max(0.35f, 1.35f / ReloadSpeedMultiplier);
        player.magazineSize = 5 + BonusSnowballCapacity;
        player.critChance = Mathf.Clamp01(0.25f + BonusCritChance);
        player.currentAmmo = (isHubScene || refill) ? player.magazineSize : Mathf.Clamp(savedSnowballAmmo, 0, player.magazineSize);

        if (snowSwordPurchased)
        {
            if (!player.hasSnowSword) player.UnlockAndDrawSnowSword();
        }
        else
        {
            player.hasSnowSword = false;
            player.SetSwordDrawn(false);
        }

        player.ApplyCosmetic(equippedCosmetic);

        var hp = player.GetComponent<Health>();
        if (hp)
        {
            hp.maxHealth = 100f * HealthMultiplier;
            if (isHubScene || refill || savedCurrentHealth < 0f)
                hp.currentHealth = hp.maxHealth;
            else
                hp.currentHealth = Mathf.Clamp(savedCurrentHealth, 1f, hp.maxHealth);
        }
    }
}