using UnityEngine;

public class ExpOrb : MonoBehaviour
{
    public int expValue = 8;
    public float magnetRadius = 6.2f;
    public float collectRadius = 0.85f;
    public float moveSpeed = 17f;

    private Transform player;
    private Vector3 velocity, baseScale;
    private float spawnTime, pulseOffset;
    private bool grounded;
    private static Material sharedMat;

    public static void SpawnBurst(Vector3 origin, int orbCount, int totalExp)
    {
        if (!sharedMat)
        {
            Shader s = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard") ?? Shader.Find("Sprites/Default");
            sharedMat = new Material(s) { color = new Color(0.2f, 1f, 0.85f, 1f) };
            if (sharedMat.HasProperty("_Metallic")) sharedMat.SetFloat("_Metallic", 0.85f);
            if (sharedMat.HasProperty("_Smoothness")) sharedMat.SetFloat("_Smoothness", 0.96f);
            if (sharedMat.HasProperty("_EmissionColor"))
            {
                sharedMat.EnableKeyword("_EMISSION");
                sharedMat.SetColor("_EmissionColor", new Color(0.25f, 2.2f, 1.85f, 1f));
            }
        }

        int count = Mathf.Max(8, orbCount);
        int perOrb = Mathf.Max(1, Mathf.RoundToInt((float)totalExp / count));
        for (int i = 0; i < count; i++)
        {
            GameObject obj = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            obj.name = "ExpOrb";
            Destroy(obj.GetComponent<Collider>());

            obj.transform.position = origin + Vector3.up * 0.65f + Random.insideUnitSphere * 0.35f;
            float sz = Random.Range(0.14f, 0.23f);
            obj.transform.localScale = Vector3.one * sz;

            var mr = obj.GetComponent<MeshRenderer>();
            mr.material = sharedMat;
            mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            var orb = obj.AddComponent<ExpOrb>();
            orb.expValue = perOrb;
            orb.baseScale = Vector3.one * sz;
            orb.pulseOffset = Random.Range(0f, 6.28f);
            orb.velocity = new Vector3(Random.Range(-3.4f, 3.4f), Random.Range(3.8f, 6.6f), Random.Range(-3.4f, 3.4f));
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
        transform.Rotate(0f, 220f * Time.deltaTime, 0f, Space.World);
        float pulse = 1f + Mathf.Sin(Time.time * 8f + pulseOffset) * 0.16f;
        transform.localScale = baseScale * pulse;

        if (!grounded)
        {
            velocity.y -= 14f * Time.deltaTime;
            transform.position += velocity * Time.deltaTime;
            if (Physics.Raycast(transform.position + Vector3.up * 0.2f, Vector3.down, out RaycastHit hit, 0.35f) && velocity.y <= 0f)
            {
                transform.position = hit.point + Vector3.up * 0.22f;
                grounded = true;
            }
        }
        else
        {
            Vector3 p = transform.position;
            p.y += Mathf.Sin((Time.time - spawnTime) * 5f + pulseOffset) * 0.16f * Time.deltaTime;
            transform.position = p;
        }

        if (!player || Time.time - spawnTime < 0.35f) return;

        Vector3 targetPos = player.position + Vector3.up * 0.7f;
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
                RogueliteManager.Instance.AddExp(expValue);
            Destroy(gameObject);
        }
    }
}
