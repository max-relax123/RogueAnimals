using UnityEngine;
using UnityEngine.SceneManagement;

public class RoomExitPortal : MonoBehaviour
{
    public string nextSceneName = "HubScene";
    public bool isFinalRoom = true;
    public Transform cageDoor;
    public bool disappearInstant = true;
    public Vector3 cageOpenOffset = new Vector3(0f, 3.5f, 0f);
    public float doorOpenSpeed = 3.5f;
    public float portalTriggerRadius = 1.6f;

    private bool isUnlocked, isTransitioning;
    private Vector3 closedPos, openPos;
    private Transform player;
    private Collider wallCollider;
    private Renderer wallRenderer;
    private float unlockBannerTimer;
    private GUIStyle bannerStyle;

    void Start()
    {
        var ctrl = FindAnyObjectByType<TPSController>();
        if (ctrl) player = ctrl.transform;

        wallCollider = GetComponent<Collider>();
        if (wallCollider) wallCollider.isTrigger = true;
        wallRenderer = GetComponent<Renderer>();

        if (cageDoor)
        {
            closedPos = cageDoor.position;
            openPos = closedPos + cageOpenOffset;
        }
    }

    void Update()
    {
        if (unlockBannerTimer > 0f) unlockBannerTimer -= Time.deltaTime;

        if (!isUnlocked)
        {
            EnemyAI[] enemies = FindObjectsByType<EnemyAI>(FindObjectsSortMode.None);
            foreach (EnemyAI e in enemies)
            {
                if (!e || !e.gameObject.activeInHierarchy) continue;
                var hp = e.GetComponent<Health>();
                if (!hp || !hp.isDead) return;
            }

            isUnlocked = true;
            unlockBannerTimer = 3.0f;
            if (cageDoor && disappearInstant)
                cageDoor.gameObject.SetActive(false);
        }

        if (cageDoor && !disappearInstant)
            cageDoor.position = Vector3.MoveTowards(cageDoor.position, openPos, doorOpenSpeed * Time.deltaTime);

        if (!isTransitioning && player)
        {
            Bounds b = wallCollider ? wallCollider.bounds : (wallRenderer ? wallRenderer.bounds : new Bounds(transform.position, Vector3.one * 2f));
            float sqrDist = b.SqrDistance(player.position + Vector3.up * 0.8f);
            if (sqrDist <= portalTriggerRadius * portalTriggerRadius)
                TriggerTransition();
        }
    }

    void OnTriggerEnter(Collider other)
    {
        if (!isUnlocked || isTransitioning) return;
        if (other.GetComponentInParent<TPSController>())
            TriggerTransition();
    }

    private void TriggerTransition()
    {
        isTransitioning = true;
        var rm = RogueliteManager.Instance;
        if (rm) rm.CapturePlayerState();

        string targetScene = isFinalRoom ? (rm ? rm.hubSceneName : nextSceneName) : nextSceneName;
        if (string.IsNullOrEmpty(targetScene)) targetScene = nextSceneName;

        if (isFinalRoom && rm)
        {
            rm.totalCoins += rm.runCoins;
            rm.runCoins = 0;
            rm.activePowers.Clear();
            rm.equippedAbility = ActiveAbilityType.None;
            rm.SaveProgress();
            rm.isHubScene = true;
        }
        else if (rm)
        {
            rm.currentStage++;
        }

        if (Application.CanStreamedLevelBeLoaded(targetScene))
        {
            SceneManager.LoadScene(targetScene);
        }
        else if (SceneManager.sceneCountInBuildSettings > 0)
        {
            Debug.LogWarning($"Scene '{targetScene}' was not in Build Settings — loading Build Index 0 instead.");
            SceneManager.LoadScene(0);
        }
    }

    void OnGUI()
    {
        if (unlockBannerTimer <= 0f) return;
        if (bannerStyle == null)
            bannerStyle = new GUIStyle(GUI.skin.label) { fontSize = 20, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };

        bannerStyle.normal.textColor = new Color(0.25f, 1f, 0.75f, Mathf.Clamp01(unlockBannerTimer));
        GUI.Label(new Rect(Screen.width * 0.5f - 240f, 125f, 480f, 34f), "ROOM CLEARED — GATE UNLOCKED! PROCEED FORWARD", bannerStyle);
    }
}
