using UnityEngine;

public class CoinPickup : MonoBehaviour
{
    public int coinValue = 5;
    public float magnetRadius = 6.0f;
    public float collectRadius = 0.9f;
    public float moveSpeed = 17f;

    private Transform player;
    private Vector3 velocity;
    private float spawnTime;
    private bool grounded;
    private static Material goldMat;

    public static void SpawnBurst(Vector3 origin, int minCoins, int maxCoins, int totalCoins)
    {
        if (!goldMat)
        {
            Shader s = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard") ?? Shader.Find("Sprites/Default");
            goldMat = new Material(s) { color = new Color(1f, 0.84f, 0.12f, 1f) };
            if (goldMat.HasProperty("_Metallic")) goldMat.SetFloat("_Metallic", 0.95f);
            if (goldMat.HasProperty("_Smoothness")) goldMat.SetFloat("_Smoothness", 0.92f);
            if (goldMat.HasProperty("_EmissionColor"))
            {
                goldMat.EnableKeyword("_EMISSION");
                goldMat.SetColor("_EmissionColor", new Color(0.65f, 0.45f, 0.02f, 1f));
            }
        }

        int count = Random.Range(minCoins, maxCoins + 1);
        int perCoin = Mathf.Max(1, Mathf.RoundToInt((float)totalCoins / Mathf.Max(1, count)));

        for (int i = 0; i < count; i++)
        {
            GameObject coin = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            coin.name = "GoldCoinDrop";
            Destroy(coin.GetComponent<Collider>());

            coin.transform.position = origin + Vector3.up * 0.7f + Random.insideUnitSphere * 0.25f;
            coin.transform.localScale = new Vector3(0.22f, 0.028f, 0.22f);
            coin.transform.rotation = Quaternion.Euler(90f, Random.Range(0f, 360f), 0f);

            var mr = coin.GetComponent<MeshRenderer>();
            mr.material = goldMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            var pickup = coin.AddComponent<CoinPickup>();
            pickup.coinValue = perCoin;
            pickup.velocity = new Vector3(Random.Range(-3.2f, 3.2f), Random.Range(4.2f, 6.8f), Random.Range(-3.2f, 3.2f));
        }
    }

    void Start()
    {
        spawnTime = Time.time;
        var ctrl = FindAnyObjectByType<TPSController>();
        if (ctrl) player = ctrl.transform;
    }

    void Update()
    {
        transform.Rotate(0f, 260f * Time.deltaTime, 0f, Space.World);

        if (!grounded)
        {
            velocity.y -= 15f * Time.deltaTime;
            transform.position += velocity * Time.deltaTime;
            if (Physics.Raycast(transform.position + Vector3.up * 0.2f, Vector3.down, out RaycastHit hit, 0.35f) && velocity.y <= 0f)
            {
                transform.position = hit.point + Vector3.up * 0.16f;
                grounded = true;
            }
        }
        else
        {
            Vector3 p = transform.position;
            p.y += Mathf.Sin((Time.time - spawnTime) * 5.2f) * 0.14f * Time.deltaTime;
            transform.position = p;
        }

        if (!player || Time.time - spawnTime < 0.35f) return;

        Vector3 targetPos = player.position + Vector3.up * 0.75f;
        float dist = Vector3.Distance(transform.position, targetPos);

        if (dist <= magnetRadius)
        {
            grounded = true;
            float speed = moveSpeed * (1f + (1f - dist / magnetRadius) * 1.6f);
            transform.position = Vector3.MoveTowards(transform.position, targetPos, speed * Time.deltaTime);
        }

        if (dist <= collectRadius)
        {
            if (RogueliteManager.Instance)
                RogueliteManager.Instance.AddCoins(coinValue);
            Destroy(gameObject);
        }
    }
}
