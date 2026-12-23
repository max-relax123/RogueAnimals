using UnityEngine;

public class BulletProjectile : MonoBehaviour
{
    public Vector3 direction, modelRotationOffset;
    public float speed = 55f, baseDamage = 25f, headshotMultiplier = 2f, critMultiplier = 1.6f, maxLifetime = 4f, gravityDrop = 9.5f, airDrag = 0.01f;
    public float nearMissRadius = 2.8f;
    public Transform owner;
    public TPSCamera tpsCamera;
    public string targetTag = "Enemy";
    [Range(0f, 1f)] public float headshotTopFraction = 0.12f, critChance = 0.25f;
    public Color bodyHitColor = new Color(0.65f, 0.92f, 1f, 1f);
    public Color headshotColor = new Color(0.25f, 0.85f, 1f, 1f);
    public Color critHitColor = Color.white;
    public Color bloodParticleColor = new Color(0.92f, 0.97f, 1f, 1f);
    public Material particleMat, bloodMarkMat;

    private Vector3 velocity;
    private float spawnTime;
    private bool nearMissTriggered;
    private static Material snowBallMat, snowChunkMat;

    void Start()
    {
        velocity = direction.normalized * speed;
        spawnTime = Time.time;

        if (!snowBallMat)
        {
            Shader s = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard") ?? Shader.Find("Sprites/Default");
            snowBallMat = new Material(s) { color = new Color(0.94f, 0.98f, 1f, 1f) };
            if (snowBallMat.HasProperty("_Smoothness")) snowBallMat.SetFloat("_Smoothness", 0.55f);
        }

        foreach (MeshRenderer mr in GetComponentsInChildren<MeshRenderer>())
            mr.material = snowBallMat;
    }

    void Update()
    {
        if (Time.time - spawnTime >= maxLifetime) { Destroy(gameObject); return; }

        velocity -= velocity * (airDrag * Time.deltaTime);
        velocity += Vector3.down * (gravityDrop * Time.deltaTime);
        Vector3 step = velocity * Time.deltaTime;
        float dist = step.magnitude;

        if (dist > 0.0001f)
        {
            CheckPlayerNearMiss(transform.position, transform.position + step);
            RaycastHit[] hits = Physics.RaycastAll(transform.position, step / dist, dist);
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

            foreach (RaycastHit hit in hits)
            {
                if (owner && (hit.transform == owner || hit.transform.IsChildOf(owner))) continue;
                if (hit.collider.isTrigger) continue;

                HandleHit(hit);
                Destroy(gameObject);
                return;
            }
            transform.position += step;
            if (velocity.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.LookRotation(velocity.normalized);
        }
    }

    private void CheckPlayerNearMiss(Vector3 start, Vector3 end)
    {
        if (nearMissTriggered || targetTag != "Player") return;
        var playerCtrl = FindAnyObjectByType<TPSController>();
        if (!playerCtrl || (owner && playerCtrl.transform == owner)) return;

        Vector3 headPos = playerCtrl.transform.position + Vector3.up * 1.45f;
        Vector3 seg = end - start;
        float lenSq = seg.sqrMagnitude;
        float t = lenSq > 0.0001f ? Mathf.Clamp01(Vector3.Dot(headPos - start, seg) / lenSq) : 0f;
        float d = Vector3.Distance(headPos, start + seg * t);

        if (d <= nearMissRadius)
        {
            nearMissTriggered = true;
            var cam = Camera.main ? Camera.main.GetComponent<TPSCamera>() : null;
            if (cam) cam.TriggerNearMissEffect(1f - (d / nearMissRadius));
        }
    }

    private void HandleHit(RaycastHit hit)
    {
        SpawnSnowImpact(hit.point, hit.normal);

        Health hp = hit.collider.GetComponentInParent<Health>();
        if (hp && (!owner || !hp.transform.IsChildOf(owner)))
        {
            if (hp.isDead)
            {
                hp.TakeDamage(baseDamage, hit.point, velocity.normalized);
                return;
            }

            float topY = hit.collider.bounds.max.y;
            float height = Mathf.Max(hit.collider.bounds.size.y, 0.01f);
            bool isHeadshot = hit.point.y >= topY - (height * headshotTopFraction);
            bool isCrit = !isHeadshot && Random.value < critChance;

            float dmg = baseDamage * (isHeadshot ? headshotMultiplier : (isCrit ? critMultiplier : 1f));
            Color col = isHeadshot ? headshotColor : (isCrit ? critHitColor : bodyHitColor);

            hp.TakeDamage(dmg, hit.point, velocity.normalized);

            if (RogueliteManager.Instance && owner && owner.GetComponent<TPSController>() != null && RogueliteManager.Instance.HasPower(RunPowerType.Vampirism))
            {
                var ownerHp = owner.GetComponent<Health>();
                if (ownerHp) ownerHp.currentHealth = Mathf.Min(ownerHp.maxHealth, ownerHp.currentHealth + dmg * 0.12f);
            }

            if (tpsCamera) tpsCamera.TriggerHitMarker(col);
        }
    }

    private void SpawnSnowImpact(Vector3 point, Vector3 normal)
    {
        if (!snowChunkMat)
        {
            Shader s = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard") ?? Shader.Find("Sprites/Default");
            snowChunkMat = new Material(s) { color = new Color(0.95f, 0.99f, 1f, 1f) };
        }

        // Flying snow chunks & frost burst
        for (int i = 0; i < 8; i++)
        {
            GameObject puff = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            puff.name = "SnowChunk";
            Destroy(puff.GetComponent<Collider>());
            float sz = Random.Range(0.03f, 0.07f);
            puff.transform.position = point + normal * 0.03f;
            puff.transform.localScale = Vector3.one * sz;
            puff.GetComponent<MeshRenderer>().material = snowChunkMat;

            var rb = puff.AddComponent<Rigidbody>();
            rb.mass = 0.08f;
            Vector3 dir = (normal + Random.insideUnitSphere * 0.95f).normalized;
            rb.AddForce(dir * Random.Range(2.2f, 5.5f), ForceMode.Impulse);
            Destroy(puff, 1.4f);
        }

        // Frost splat decal on surface
        GameObject splat = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
        splat.name = "SnowSplat";
        Destroy(splat.GetComponent<Collider>());
        splat.transform.position = point + normal * 0.008f;
        splat.transform.rotation = Quaternion.FromToRotation(Vector3.up, normal);
        float rad = Random.Range(0.22f, 0.38f);
        splat.transform.localScale = new Vector3(rad, 0.004f, rad);
        var mr = splat.GetComponent<MeshRenderer>();
        mr.material = snowChunkMat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        Destroy(splat, 12f);
    }
}
