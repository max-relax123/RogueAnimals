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

    public int hpUpgradeLevel;
    public int damageUpgradeLevel;
    public int speedUpgradeLevel;

    public List<RunPowerType> activePowers = new List<RunPowerType>();
    public ActiveAbilityType equippedAbility = ActiveAbilityType.None;
    public float abilityCooldown = 6f;
    public float abilityTimer;

    public float HealthMultiplier => 1f + hpUpgradeLevel * 0.2f;
    public float DamageMultiplier => 1f + damageUpgradeLevel * 0.15f;
    public float SpeedMultiplier => 1f + speedUpgradeLevel * 0.08f;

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
    }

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
    }

    public void SaveProgress()
    {
        PlayerPrefs.SetInt("RL_Coins", totalCoins);
        PlayerPrefs.SetInt("RL_HP", hpUpgradeLevel);
        PlayerPrefs.SetInt("RL_DMG", damageUpgradeLevel);
        PlayerPrefs.SetInt("RL_SPD", speedUpgradeLevel);
        PlayerPrefs.Save();
    }

    public int GetUpgradeCost(int level) => 50 + level * 35;

    public bool BuyUpgrade(int type)
    {
        int level = type == 0 ? hpUpgradeLevel : (type == 1 ? damageUpgradeLevel : speedUpgradeLevel);
        int cost = GetUpgradeCost(level);
        if (totalCoins < cost) return false;

        totalCoins -= cost;
        if (type == 0) hpUpgradeLevel++;
        else if (type == 1) damageUpgradeLevel++;
        else speedUpgradeLevel++;

        SaveProgress();
        ApplyRunStatsToPlayer();
        return true;
    }

    public void AddCoins(int amount)
    {
        if (HasPower(RunPowerType.DoubleCoins)) amount *= 2;
        if (isHubScene)
        {
            totalCoins += amount;
            SaveProgress();
        }
        else
        {
            runCoins += amount;
        }
    }

    public bool HasPower(RunPowerType power) => activePowers.Contains(power);

    public void GrantPower(RunPowerType power)
    {
        if (!activePowers.Contains(power)) activePowers.Add(power);
    }

    public void GrantAbility(ActiveAbilityType ability)
    {
        equippedAbility = ability;
        abilityTimer = 0f;
    }

    public void StartNewRun()
    {
        runCoins = 0;
        currentStage = 1;
        activePowers.Clear();
        equippedAbility = ActiveAbilityType.None;
        abilityTimer = 0f;
        isHubScene = false;
        SceneManager.LoadScene(runSceneName);
    }

    public void AdvanceStage()
    {
        currentStage++;
        SceneManager.LoadScene(runSceneName);
    }

    public void ReturnToHub(bool survived)
    {
        totalCoins += survived ? runCoins : Mathf.FloorToInt(runCoins * 0.5f);
        runCoins = 0;
        activePowers.Clear();
        equippedAbility = ActiveAbilityType.None;
        SaveProgress();
        isHubScene = true;
        SceneManager.LoadScene(hubSceneName);
    }

    public void ApplyRunStatsToPlayer()
    {
        var player = FindAnyObjectByType<TPSController>();
        if (!player) return;

        player.moveSpeed = 4.2f * SpeedMultiplier;
        player.sprintSpeed = 7.2f * SpeedMultiplier;

        var hp = player.GetComponent<Health>();
        if (hp)
        {
            hp.maxHealth = 100f * HealthMultiplier;
            if (isHubScene || currentStage == 1) hp.currentHealth = hp.maxHealth;
        }
    }
}