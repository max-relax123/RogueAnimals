using UnityEngine;

public class SnowballPickup : MonoBehaviour
{
    public int snowballAmount = 12;
    public float pickupRadius = 1.6f;
    public float respawnDelay = 10f;

    private Transform player;
    private TPSController playerCtrl;
    private float respawnTimer;
    private bool isAvailable = true;
    private Vector3 basePos;
    private static Material snowMat;

    public static void SpawnArenaPiles(Vector3 center, int count, float radius)
    {
        for (int i = 0; i < count; i++)
        {
            Vector2 r = Random.insideUnitCircle * radius;
            Vector3 pos = center + new Vector3(r.x, 3f, r.y);
            if (Physics.Raycast(pos, Vector3.down, out RaycastHit hit, 10f))
            {
                GameObject pile = CreatePileVisual(hit.point + Vector3.up * 0.18f);
                pile.AddComponent<SnowballPickup>();
            }
        }
    }

    private static GameObject CreatePileVisual(Vector3 pos)
    {
        if (!snowMat)
        {
            Shader s = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard") ?? Shader.Find("Sprites/Default");
            snowMat = new Material(s) { color = new Color(0.92f, 0.97f, 1f, 1f) };
            if (snowMat.HasProperty("_Smoothness")) snowMat.SetFloat("_Smoothness", 0.65f);
        }

        GameObject root = new GameObject("SnowballPile");
        root.transform.position = pos;

        Vector3[] offsets = { Vector3.zero, new Vector3(0.16f, -0.04f, 0.1f), new Vector3(-0.15f, -0.04f, 0.08f), new Vector3(0f, 0.12f, 0.02f) };
        for (int i = 0; i < offsets.Length; i++)
        {
            GameObject ball = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(ball.GetComponent<Collider>());
            ball.transform.SetParent(root.transform, false);
            ball.transform.localPosition = offsets[i];
            ball.transform.localScale = Vector3.one * (i == 3 ? 0.22f : 0.26f);
            ball.GetComponent<MeshRenderer>().material = snowMat;
        }
        return root;
    }

    void Start()
    {
        basePos = transform.position;
        playerCtrl = FindAnyObjectByType<TPSController>();
        if (playerCtrl) player = playerCtrl.transform;
    }

    void Update()
    {
        if (!isAvailable)
        {
            respawnTimer -= Time.deltaTime;
            if (respawnTimer <= 0f)
            {
                isAvailable = true;
                SetVisualsActive(true);
            }
            return;
        }

        transform.Rotate(0f, 65f * Time.deltaTime, 0f, Space.World);
        transform.position = basePos + Vector3.up * (Mathf.Sin(Time.time * 3.5f) * 0.08f);

        if (player && playerCtrl && Vector3.Distance(transform.position, player.position + Vector3.up * 0.6f) <= pickupRadius)
        {
            playerCtrl.AddSnowballs(snowballAmount);
            isAvailable = false;
            respawnTimer = respawnDelay;
            SetVisualsActive(false);
        }
    }

    private void SetVisualsActive(bool active)
    {
        foreach (Renderer r in GetComponentsInChildren<Renderer>(true))
            r.enabled = active;
    }
}
