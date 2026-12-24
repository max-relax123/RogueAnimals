using UnityEngine;
using UnityEngine.InputSystem;
#if UNITY_EDITOR
using UnityEditor;
#endif

public class HubShopStation : MonoBehaviour
{
    public static bool CosmeticsBlocked = true;
    public static bool PowersBlocked = true;

    public float interactRange = 2.8f;
    public string promptText = "[E] TALK TO PIP & OPEN SHOP";

    [Header("Debug / Feature Locks")]
    public bool disableAllCosmetics = true;
    public bool disablePowers = true;

    private Transform player;
    private TPSController playerController;
    private TPSCamera tpsCamera;
    private Collider shopCollider;
    private Renderer shopRenderer;
    private bool playerInRange;
    private GUIStyle promptStyle;

    void Awake()
    {
        CosmeticsBlocked = disableAllCosmetics;
        PowersBlocked = disablePowers;
    }

    void Start()
    {
        playerController = FindAnyObjectByType<TPSController>();
        if (playerController) player = playerController.transform;
        tpsCamera = FindAnyObjectByType<TPSCamera>();
        shopCollider = GetComponentInChildren<Collider>();
        shopRenderer = GetComponentInChildren<Renderer>();

        if (disableAllCosmetics)
            RemoveAllCosmetics();
    }

    void Update()
    {
        CosmeticsBlocked = disableAllCosmetics;
        PowersBlocked = disablePowers;

        if (disableAllCosmetics)
        {
            var rm = RogueliteManager.Instance;
            if (rm && rm.equippedCosmetic != CosmeticType.None)
                RemoveAllCosmetics();
        }

        if (!player) return;

        Bounds b = shopCollider ? shopCollider.bounds : (shopRenderer ? shopRenderer.bounds : new Bounds(transform.position, Vector3.one * 2f));
        float sqrDist = b.SqrDistance(player.position + Vector3.up * 0.8f);
        playerInRange = sqrDist <= interactRange * interactRange;

        if (!playerInRange && tpsCamera && tpsCamera.IsHubShopOpen)
        {
            tpsCamera.ToggleHubShop();
            return;
        }

        if (playerInRange && Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame)
        {
            if (tpsCamera) tpsCamera.ToggleHubShop();
        }
    }

    public void RemoveAllCosmetics()
    {
        if (!playerController) playerController = FindAnyObjectByType<TPSController>();
        if (playerController)
        {
            playerController.debugPreviewMode = false;
            playerController.ApplyCosmetic(CosmeticType.None);
            foreach (Transform t in playerController.GetComponentsInChildren<Transform>(true))
            {
                if (t && t.name == "EquippedCosmetic")
                {
                    if (Application.isPlaying) Destroy(t.gameObject);
                    else DestroyImmediate(t.gameObject);
                }
            }
        }

        var rm = RogueliteManager.Instance ? RogueliteManager.Instance : FindAnyObjectByType<RogueliteManager>();
        if (rm) rm.equippedCosmetic = CosmeticType.None;
    }

    void OnGUI()
    {
        if (!playerInRange) return;
        if (tpsCamera && tpsCamera.IsHubShopOpen) return;

        if (promptStyle == null)
        {
            promptStyle = new GUIStyle(GUI.skin.label)
            {
                fontSize = 16,
                fontStyle = FontStyle.Bold,
                alignment = TextAnchor.MiddleCenter,
                normal = { textColor = new Color(1f, 0.9f, 0.35f, 1f) }
            };
        }

        GUI.Label(new Rect(Screen.width * 0.5f - 170f, Screen.height * 0.62f, 340f, 34f), promptText, promptStyle);
    }
}

#if UNITY_EDITOR
[CustomEditor(typeof(HubShopStation))]
public class HubShopStationEditor : Editor
{
    public override void OnInspectorGUI()
    {
        DrawDefaultInspector();
        GUILayout.Space(6);
        if (GUILayout.Button("Remove All Cosmetics", GUILayout.Height(28)))
        {
            ((HubShopStation)target).RemoveAllCosmetics();
        }
    }
}
#endif
