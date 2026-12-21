using UnityEngine;
using UnityEngine.InputSystem;

public class LootChest : MonoBehaviour
{
    public enum ChestRewardCategory { Random, MoneyOnly, PowerOnly, AbilityOnly }
    public ChestRewardCategory rewardType = ChestRewardCategory.Random;
    public float interactRange = 2.6f;
    public int baseCoinReward = 45;

    private bool opened;
    private string popupText = "";
    private float popupTimer;
    private TPSController player;

    void Start()
    {
        player = FindAnyObjectByType<TPSController>();
    }

    void Update()
    {
        if (popupTimer > 0f) popupTimer -= Time.deltaTime;
        if (opened || !player || Keyboard.current == null) return;

        float dist = Vector3.Distance(transform.position, player.transform.position);
        if (dist <= interactRange && Keyboard.current.eKey.wasPressedThisFrame)
        {
            OpenChest();
        }
    }

    private void OpenChest()
    {
        opened = true;
        transform.localScale = new Vector3(transform.localScale.x, transform.localScale.y * 0.65f, transform.localScale.z);

        var rm = RogueliteManager.Instance;
        if (!rm) return;

        int roll = rewardType == ChestRewardCategory.Random ? Random.Range(0, 3) :
                   (rewardType == ChestRewardCategory.MoneyOnly ? 0 : (rewardType == ChestRewardCategory.PowerOnly ? 1 : 2));

        if (roll == 0)
        {
            int coins = baseCoinReward + (rm.currentStage * 15);
            rm.AddCoins(coins);
            popupText = $"+{coins} COINS!";
        }
        else if (roll == 1)
        {
            RunPowerType[] powers = (RunPowerType[])System.Enum.GetValues(typeof(RunPowerType));
            RunPowerType chosen = powers[Random.Range(0, powers.Length)];
            rm.GrantPower(chosen);
            popupText = $"POWER UNLOCKED: {chosen.ToString().ToUpper()}!";
        }
        else
        {
            ActiveAbilityType[] abilities = { ActiveAbilityType.Dash, ActiveAbilityType.Shockwave, ActiveAbilityType.Overdrive };
            ActiveAbilityType chosen = abilities[Random.Range(0, abilities.Length)];
            rm.GrantAbility(chosen);
            popupText = $"ABILITY EQUIPPED [Q]: {chosen.ToString().ToUpper()}!";
        }

        popupTimer = 3f;
    }

    void OnGUI()
    {
        if (!Camera.main) return;

        if (!opened && player && Vector3.Distance(transform.position, player.transform.position) <= interactRange)
        {
            Vector3 sp = Camera.main.WorldToScreenPoint(transform.position + Vector3.up * 1.4f);
            if (sp.z > 0f)
            {
                GUIStyle style = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, fontSize = 15, normal = { textColor = Color.yellow } };
                GUI.Label(new Rect(sp.x - 100f, Screen.height - sp.y, 200f, 30f), "[E] OPEN CHEST", style);
            }
        }

        if (popupTimer > 0f)
        {
            GUIStyle popStyle = new GUIStyle(GUI.skin.label) { alignment = TextAnchor.MiddleCenter, fontStyle = FontStyle.Bold, fontSize = 22, normal = { textColor = Color.cyan } };
            GUI.Label(new Rect(Screen.width * 0.5f - 200f, Screen.height * 0.28f, 400f, 40f), popupText, popStyle);
        }
    }
}
