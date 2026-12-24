using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

public enum ActiveAbilityType
{
    None = 0,
    Dash = 1,
    Shockwave = 2,
    Overdrive = 3
}

public enum CosmeticType
{
    None = 0,
    SantaHat = 1,
    IceCrown = 2,
    RedScarf = 3,
    CoolShades = 4
}

public enum RunPowerType
{
    None = 0,
    FrostPiercing = 1,
    DoubleSnowball = 2,
    IceShield = 3,
    VampiricSnow = 4,
    Vampirism = 5
}

public enum LevelPerkType
{
    MaxHealth = 0,
    MaxSnowballs = 1,
    AllDamage = 2,
    ReloadSpeed = 3,
    MoveSpeed = 4,
    CritChance = 5,
    Vampirism = 6,
    CoinMagnetGreed = 7,
    AbilityCooldown = 8,
    SwordDamage = 9
}

public class RogueliteManager : MonoBehaviour
{
    public static RogueliteManager Instance { get; private set; }

    [Header("Scene Flow")]
    public bool isHubScene = true;
    public string hubSceneName = "HubScene";
    public string runSceneName = "Room1";
    public int currentStage = 1;

    [Header("Currency & Progression")]
    public int totalCoins = 0;
    public int runCoins = 0;
    public int playerLevel = 1;
    public int currentExp = 0;
    public int expToNextLevel = 100;
    public int pendingLevelUpChoices = 0;
    public LevelPerkType[] currentPerkChoices = new LevelPerkType[3];

    [Header("Permanent Hub Upgrades")]
    public bool snowSwordPurchased = false;
    public int hpUpgradeLevel = 0;
    public int damageUpgradeLevel = 0;
    public int speedUpgradeLevel = 0;
    public int reloadUpgradeLevel = 0;

    [Header("Abilities & Run Powers")]
    public ActiveAbilityType equippedAbility = ActiveAbilityType.None;
    public float abilityTimer = 0f;
    public bool dashDiscovered = false;
    public bool dashUnlocked = false;
    public bool shockwaveDiscovered = false;
    public bool shockwaveUnlocked = false;
    public bool overdriveDiscovered = false;
    public bool overdriveUnlocked = false;
    public List<RunPowerType> activePowers = new List<RunPowerType>();

    [Header("Cosmetics")]
    public CosmeticType equippedCosmetic = CosmeticType.None;
    public bool santaHatOwned = false;
    public bool iceCrownOwned = false;
    public bool redScarfOwned = false;
    public bool coolShadesOwned = false;

    [Header("In-Run Perks")]
    public int perkMaxHealthStacks = 0;
    public int perkMaxSnowballsStacks = 0;
    public int perkAllDamageStacks = 0;
    public int perkReloadSpeedStacks = 0;
    public int perkMoveSpeedStacks = 0;
    public int perkCritChanceStacks = 0;
    public int perkVampirismStacks = 0;
    public int perkGreedStacks = 0;
    public int perkCooldownStacks = 0;
    public int perkSwordDamageStacks = 0;

    private float savedHealthRatio = 1f;

    public float HealthMultiplier => (1f + hpUpgradeLevel * 0.20f) * (1f + perkMaxHealthStacks * 0.25f);
    public float DamageMultiplier => (1f + damageUpgradeLevel * 0.15f) * (1f + perkAllDamageStacks * 0.20f);
    public float SwordDamageMultiplier => DamageMultiplier * (1f + perkSwordDamageStacks * 0.35f);
    public float MoveSpeedMultiplier => (1f + speedUpgradeLevel * 0.08f) * (1f + perkMoveSpeedStacks * 0.15f);
    public float ReloadDurationMultiplier => 1f / ((1f + reloadUpgradeLevel * 0.16f) * (1f + perkReloadSpeedStacks * 0.25f));
    public float BonusCritChance => perkCritChanceStacks * 0.15f;
    public float VampirismRatio => perkVampirismStacks * 0.12f;
    public float CoinMultiplier => 1f + perkGreedStacks * 0.50f;
    public float EffectiveAbilityCooldown => 8.0f * Mathf.Pow(0.75f, perkCooldownStacks);

    void Awake()
    {
        if (Instance && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;
        DontDestroyOnLoad(gameObject);
        SceneManager.sceneLoaded += OnSceneLoaded;
    }

    void OnDestroy()
    {
        if (Instance == this)
            SceneManager.sceneLoaded -= OnSceneLoaded;
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        Time.timeScale = 1f;
        isHubScene = scene.name == hubSceneName;
        if (!isHubScene)
        {
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
        ApplyRunStatsToPlayer(isHubScene);
    }

    void Update()
    {
        if (abilityTimer > 0f)
            abilityTimer = Mathf.Max(0f, abilityTimer - Time.deltaTime);
    }
    public bool HasPower(RunPowerType power) => activePowers != null && activePowers.Contains(power);

    public void CapturePlayerState()
    {
        var ctrl = FindAnyObjectByType<TPSController>();
        if (!ctrl) return;
        var hp = ctrl.GetComponent<Health>();
        if (hp && hp.maxHealth > 0f)
            savedHealthRatio = Mathf.Clamp01(hp.currentHealth / hp.maxHealth);
    }

    public void SaveProgress()
    {
        PlayerPrefs.SetInt("TotalCoins", totalCoins);
        PlayerPrefs.SetInt("SnowSword", snowSwordPurchased ? 1 : 0);
        PlayerPrefs.SetInt("HpLvl", hpUpgradeLevel);
        PlayerPrefs.SetInt("DmgLvl", damageUpgradeLevel);
        PlayerPrefs.SetInt("SpdLvl", speedUpgradeLevel);
        PlayerPrefs.SetInt("RelLvl", reloadUpgradeLevel);
        PlayerPrefs.Save();
    }

    public void AddCoins(int amount)
    {
        int finalAmount = Mathf.RoundToInt(amount * CoinMultiplier);
        if (isHubScene) totalCoins += finalAmount;
        else runCoins += finalAmount;
    }

    public void AddExp(int amount)
    {
        if (isHubScene) return;
        currentExp += amount;
        while (currentExp >= expToNextLevel)
        {
            currentExp -= expToNextLevel;
            playerLevel++;
            expToNextLevel = Mathf.RoundToInt(expToNextLevel * 1.35f);
            pendingLevelUpChoices++;
            RollLevelUpPerks();
        }
    }

    private void RollLevelUpPerks()
    {
        List<LevelPerkType> pool = new List<LevelPerkType>
        {
            LevelPerkType.MaxHealth,
            LevelPerkType.MaxSnowballs,
            LevelPerkType.AllDamage,
            LevelPerkType.ReloadSpeed,
            LevelPerkType.MoveSpeed,
            LevelPerkType.CritChance,
            LevelPerkType.Vampirism,
            LevelPerkType.CoinMagnetGreed,
            LevelPerkType.AbilityCooldown
        };
        if (snowSwordPurchased) pool.Add(LevelPerkType.SwordDamage);

        for (int i = 0; i != 3; i++)
        {
            int idx = Random.Range(0, pool.Count);
            currentPerkChoices[i] = pool[idx];
            pool.RemoveAt(idx);
        }
    }

    public void SelectLevelUpPerk(int index)
    {
        if (pendingLevelUpChoices <= 0 || index < 0 || index > 2) return;
        LevelPerkType chosen = currentPerkChoices[index];
        pendingLevelUpChoices--;

        switch (chosen)
        {
            case LevelPerkType.MaxHealth: perkMaxHealthStacks++; break;
            case LevelPerkType.MaxSnowballs: perkMaxSnowballsStacks++; break;
            case LevelPerkType.AllDamage: perkAllDamageStacks++; break;
            case LevelPerkType.ReloadSpeed: perkReloadSpeedStacks++; break;
            case LevelPerkType.MoveSpeed: perkMoveSpeedStacks++; break;
            case LevelPerkType.CritChance: perkCritChanceStacks++; break;
            case LevelPerkType.Vampirism: perkVampirismStacks++; break;
            case LevelPerkType.CoinMagnetGreed: perkGreedStacks++; break;
            case LevelPerkType.AbilityCooldown: perkCooldownStacks++; break;
            case LevelPerkType.SwordDamage: perkSwordDamageStacks++; break;
        }

        if (chosen == LevelPerkType.MaxHealth) savedHealthRatio = 1f;
        ApplyRunStatsToPlayer(chosen == LevelPerkType.MaxHealth);
        if (pendingLevelUpChoices > 0) RollLevelUpPerks();
    }

    public int GetUpgradeCost(int level) => 60 + level * 45;

    public void BuySnowSword(int cost)
    {
        if (snowSwordPurchased || totalCoins < cost) return;
        totalCoins -= cost;
        snowSwordPurchased = true;
        SaveProgress();
        ApplyRunStatsToPlayer();
    }

    public void BuyUpgrade(int id)
    {
        int level = id == 0 ? hpUpgradeLevel : (id == 1 ? damageUpgradeLevel : (id == 2 ? speedUpgradeLevel : reloadUpgradeLevel));
        int cost = GetUpgradeCost(level);
        if (totalCoins < cost) return;
        totalCoins -= cost;

        if (id == 0) hpUpgradeLevel++;
        else if (id == 1) damageUpgradeLevel++;
        else if (id == 2) speedUpgradeLevel++;
        else if (id == 3) reloadUpgradeLevel++;

        SaveProgress();
        ApplyRunStatsToPlayer(true);
    }

    public void DiscoverAbility(ActiveAbilityType ability)
    {
        if (ability == ActiveAbilityType.Dash) dashDiscovered = true;
        else if (ability == ActiveAbilityType.Shockwave) shockwaveDiscovered = true;
        else if (ability == ActiveAbilityType.Overdrive) overdriveDiscovered = true;

        if (equippedAbility == ActiveAbilityType.None)
            equippedAbility = ability;
    }

    public void BuyOrEquipAbility(ActiveAbilityType ability, int cost)
    {
        if (ability == ActiveAbilityType.Dash && dashDiscovered)
        {
            if (!dashUnlocked) { if (totalCoins < cost) return; totalCoins -= cost; dashUnlocked = true; }
            equippedAbility = equippedAbility == ability ? ActiveAbilityType.None : ability;
        }
        else if (ability == ActiveAbilityType.Shockwave && shockwaveDiscovered)
        {
            if (!shockwaveUnlocked) { if (totalCoins < cost) return; totalCoins -= cost; shockwaveUnlocked = true; }
            equippedAbility = equippedAbility == ability ? ActiveAbilityType.None : ability;
        }
        else if (ability == ActiveAbilityType.Overdrive && overdriveDiscovered)
        {
            if (!overdriveUnlocked) { if (totalCoins < cost) return; totalCoins -= cost; overdriveUnlocked = true; }
            equippedAbility = equippedAbility == ability ? ActiveAbilityType.None : ability;
        }
    }

    public void BuyOrEquipCosmetic(CosmeticType cos, int cost)
    {
        if (cos == CosmeticType.SantaHat) { if (!santaHatOwned) { if (totalCoins < cost) return; totalCoins -= cost; santaHatOwned = true; } }
        else if (cos == CosmeticType.IceCrown) { if (!iceCrownOwned) { if (totalCoins < cost) return; totalCoins -= cost; iceCrownOwned = true; } }
        else if (cos == CosmeticType.RedScarf) { if (!redScarfOwned) { if (totalCoins < cost) return; totalCoins -= cost; redScarfOwned = true; } }
        else if (cos == CosmeticType.CoolShades) { if (!coolShadesOwned) { if (totalCoins < cost) return; totalCoins -= cost; coolShadesOwned = true; } }

        equippedCosmetic = equippedCosmetic == cos ? CosmeticType.None : cos;
        ApplyRunStatsToPlayer();
    }

    public void StartNewRun()
    {
        isHubScene = false;
        runCoins = 0;
        currentStage = 1;
        playerLevel = 1;
        currentExp = 0;
        expToNextLevel = 100;
        pendingLevelUpChoices = 0;
        savedHealthRatio = 1f;
        activePowers.Clear();
        perkMaxHealthStacks = perkMaxSnowballsStacks = perkAllDamageStacks = perkReloadSpeedStacks = 0;
        perkMoveSpeedStacks = perkCritChanceStacks = perkVampirismStacks = perkGreedStacks = 0;
        perkCooldownStacks = perkSwordDamageStacks = 0;

        Time.timeScale = 1f;
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
        SceneManager.LoadScene(runSceneName);
    }

    public void ReturnToHub(bool victory)
    {
        totalCoins += victory ? runCoins : Mathf.RoundToInt(runCoins * 0.5f);
        runCoins = 0;
        pendingLevelUpChoices = 0;
        savedHealthRatio = 1f;
        activePowers.Clear();
        isHubScene = true;
        SaveProgress();
        Time.timeScale = 1f;
        Cursor.lockState = CursorLockMode.Locked;
        Cursor.visible = false;
        SceneManager.LoadScene(hubSceneName);
    }

    public void ApplyRunStatsToPlayer(bool fullHeal = false)
    {
        var ctrl = FindAnyObjectByType<TPSController>();
        if (!ctrl) return;

        ctrl.hasSnowSword = snowSwordPurchased;
        ctrl.SetSwordDrawn(snowSwordPurchased);
        ctrl.magazineSize = 5 + perkMaxSnowballsStacks * 2;
        ctrl.currentAmmo = ctrl.magazineSize;
        ctrl.moveSpeed = 6.5f * MoveSpeedMultiplier;
        ctrl.sprintSpeed = 11.5f * MoveSpeedMultiplier;
        ctrl.reloadDuration = Mathf.Max(0.35f, 1.35f * ReloadDurationMultiplier);
        ctrl.critChance = Mathf.Clamp01(0.25f + BonusCritChance);
        ctrl.ApplyCosmetic(HubShopStation.CosmeticsBlocked ? CosmeticType.None : equippedCosmetic);

        var hp = ctrl.GetComponent<Health>();
        if (hp)
        {
            hp.maxHealth = 100f * HealthMultiplier;
            if (fullHeal)
                hp.currentHealth = hp.maxHealth;
            else
                hp.currentHealth = Mathf.Clamp(hp.maxHealth * savedHealthRatio, 1f, hp.maxHealth);
        }
    }
}
