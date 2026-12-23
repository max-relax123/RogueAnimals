using UnityEngine;
using UnityEngine.InputSystem;

public class HubShopStation : MonoBehaviour
{
    public float interactRange = 3.2f;
    public string promptText = "[E] OPEN SHOP & WARDROBE";

    private Transform player;
    private TPSCamera tpsCamera;
    private bool playerInRange;
    private GUIStyle promptStyle;

    void Start()
    {
        var ctrl = FindAnyObjectByType<TPSController>();
        if (ctrl) player = ctrl.transform;
        tpsCamera = FindAnyObjectByType<TPSCamera>();
    }

    void Update()
    {
        if (!player) return;

        playerInRange = Vector3.Distance(transform.position, player.position) <= interactRange;

        if (playerInRange && Keyboard.current != null && Keyboard.current.eKey.wasPressedThisFrame)
        {
            if (tpsCamera) tpsCamera.ToggleHubShop();
        }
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

        GUI.Label(new Rect(Screen.width * 0.5f - 160f, Screen.height * 0.62f, 320f, 34f), promptText, promptStyle);
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(1f, 0.85f, 0.2f, 0.45f);
        Gizmos.DrawWireSphere(transform.position, interactRange);
    }
}
