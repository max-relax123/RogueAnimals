using System.Collections.Generic;
using UnityEngine;

public class RoomZone : MonoBehaviour
{
    public int roomIndex = 1;
    public float triggerRadius = 12f;
    public GameObject exitDoor;
    public List<EnemyAI> roomEnemies = new List<EnemyAI>();

    public bool isRoomActive { get; private set; }
    public bool isRoomCleared { get; private set; }

    private Transform player;
    private Vector3 doorOpenPos;
    private float bannerTimer;
    private string bannerText = "";
    private GUIStyle bannerStyle;

    void Start()
    {
        var ctrl = FindAnyObjectByType<TPSController>();
        if (ctrl) player = ctrl.transform;

        if (roomEnemies.Count == 0)
        {
            foreach (EnemyAI e in FindObjectsByType<EnemyAI>(FindObjectsSortMode.None))
            {
                if (Vector3.Distance(transform.position, e.transform.position) <= triggerRadius)
                    roomEnemies.Add(e);
            }
        }

        foreach (EnemyAI e in roomEnemies)
        {
            if (e) e.gameObject.SetActive(false);
        }

        if (exitDoor)
            doorOpenPos = exitDoor.transform.position + Vector3.down * 4.5f;
    }

    void Update()
    {
        if (bannerTimer > 0f) bannerTimer -= Time.deltaTime;

        if (isRoomCleared)
        {
            if (exitDoor && exitDoor.activeSelf)
            {
                exitDoor.transform.position = Vector3.MoveTowards(exitDoor.transform.position, doorOpenPos, 4.5f * Time.deltaTime);
                if (Vector3.Distance(exitDoor.transform.position, doorOpenPos) < 0.05f)
                    exitDoor.SetActive(false);
            }
            return;
        }

        if (!isRoomActive)
        {
            if (player && Vector3.Distance(transform.position, player.position) <= triggerRadius)
                ActivateRoom();
            return;
        }

        bool anyAlive = false;
        for (int i = roomEnemies.Count - 1; i >= 0; i--)
        {
            EnemyAI e = roomEnemies[i];
            if (!e) continue;
            var hp = e.GetComponent<Health>();
            if (!hp || !hp.isDead)
            {
                anyAlive = true;
                break;
            }
        }

        if (!anyAlive)
            CompleteRoom();
    }

    private void ActivateRoom()
    {
        isRoomActive = true;
        foreach (EnemyAI e in roomEnemies)
        {
            if (e) e.gameObject.SetActive(true);
        }
        ShowBanner($"ROOM {roomIndex} — ELIMINATE ALL HOSTILES!");
    }

    private void CompleteRoom()
    {
        isRoomCleared = true;
        ShowBanner($"ROOM {roomIndex} CLEARED! PATH UNLOCKED");
    }

    private void ShowBanner(string text)
    {
        bannerText = text;
        bannerTimer = 2.6f;
    }

    void OnGUI()
    {
        if (bannerTimer <= 0f) return;
        if (bannerStyle == null)
            bannerStyle = new GUIStyle(GUI.skin.label) { fontSize = 22, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter };

        bannerStyle.normal.textColor = new Color(1f, 0.9f, 0.3f, Mathf.Clamp01(bannerTimer));
        GUI.Label(new Rect(Screen.width * 0.5f - 240f, 125f, 480f, 36f), bannerText, bannerStyle);
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.2f, 0.9f, 1f, 0.35f);
        Gizmos.DrawWireSphere(transform.position, triggerRadius);
    }
}
