using UnityEngine;

public class BulletProjectile : MonoBehaviour
{
    public Vector3 direction;
    public float speed = 180f;
    public float gravityDrop = 0f;
    public float airDrag = 0f;
    public float maxLifeTime = 4f;
    public float baseDamage = 25f;
    public Transform owner;
    public TPSCamera tpsCamera;
    public string targetTag = "Enemy";
    public float headshotTopFraction = 0.08f;
    public float critChance = 0.25f;
    public Color bodyHitColor = Color.red;
    public Color headshotColor = Color.yellow;
    public Color critHitColor = Color.cyan;
    public Color bloodParticleColor = new Color(0.75f, 0.02f, 0.02f, 1f);
    public Material particleMat;
    public Material bloodMarkMat;

    private Vector3 velocity;
    private float spawnTime;
    private bool hasImpacted;

    void Start()
    {
        spawnTime = Time.time;
        velocity = direction.normalized * speed;
    }

    void Update()
    {
        if (hasImpacted) return;

        if (Time.time - spawnTime >= maxLifeTime)
        {
            Destroy(gameObject);
            return;
        }

        if (gravityDrop > 0f) velocity += Vector3.down * (gravityDrop * Time.deltaTime);

        Vector3 startPos = transform.position;
        Vector3 endPos = startPos + velocity * Time.deltaTime;
        Vector3 stepVec = endPos - startPos;
        float dist = stepVec.magnitude;
        if (dist <= 0.0001f) return;

        Vector3 moveDir = stepVec / dist;
        transform.rotation = Quaternion.LookRotation(moveDir) * Quaternion.Euler(90f, 0f, 0f);

        RaycastHit[] hits = Physics.RaycastAll(startPos, moveDir, dist);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        foreach (RaycastHit hit in hits)
        {
            if (owner != null && (hit.transform == owner || hit.transform.IsChildOf(owner))) continue;
            HandleImpact(hit.collider, hit.point, hit.normal, hit.transform, velocity);
            return;
        }

        transform.position = endPos;
    }

    private void HandleImpact(Collider hitCol, Vector3 hitPoint, Vector3 hitNormal, Transform hitTransform, Vector3 impactVel)
    {
        if (hasImpacted) return;
        hasImpacted = true;

        Health hp = hitCol.GetComponentInParent<Health>();
        bool isTarget = hp != null || hitCol.CompareTag(targetTag) || hitTransform.root.CompareTag(targetTag);

        if (isTarget)
        {
            Bounds bounds = hitCol.bounds;
            float headThresholdY = bounds.max.y - (bounds.size.y * headshotTopFraction);
            bool isHeadshot = hitPoint.y >= headThresholdY;
            bool isCrit = !isHeadshot && Random.value <= critChance;

            Color crosshairHitColor = isHeadshot ? headshotColor : (isCrit ? critHitColor : bodyHitColor);
            if (tpsCamera != null) tpsCamera.TriggerHitMarker(crosshairHitColor);

            if (hp != null)
            {
                float dmg = baseDamage * (isHeadshot ? 4f : (isCrit ? 2f : 1f));
                hp.TakeDamage(dmg, hitPoint, impactVel.normalized);
            }

            SpawnImpactParticles(hitPoint, hitNormal, bloodParticleColor, isHeadshot || isCrit ? 22 : 12);
            SpawnBloodMark(hitPoint, hitNormal, hitTransform);
        }
        else
        {
            SpawnImpactParticles(hitPoint, hitNormal, new Color(1f, 0.82f, 0.35f, 1f), 8);
        }

        Destroy(gameObject);
    }

    private void SpawnImpactParticles(Vector3 position, Vector3 normal, Color color, int count)
    {
        var fx = new GameObject("BulletImpactEffect");
        fx.transform.position = position + normal * 0.02f;
        fx.transform.rotation = Quaternion.LookRotation(normal);

        var ps = fx.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.duration = 0.25f;
        main.loop = false;
        main.startLifetime = 0.28f;
        main.startSpeed = 3.8f;
        main.startSize = 0.1f;
        main.startColor = color;
        main.gravityModifier = 0.65f;

        var emission = ps.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)count) });

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 35f;
        shape.radius = 0.02f;

        fx.GetComponent<ParticleSystemRenderer>().material = particleMat;
        ps.Play();
        Destroy(fx, 1f);
    }

    private void SpawnBloodMark(Vector3 position, Vector3 normal, Transform hitTarget)
    {
        GameObject mark = GameObject.CreatePrimitive(PrimitiveType.Quad);
        mark.name = "BloodMark";
        Destroy(mark.GetComponent<Collider>());

        mark.transform.position = position + normal * 0.005f;
        mark.transform.rotation = Quaternion.LookRotation(-normal) * Quaternion.Euler(0f, 0f, Random.Range(0f, 360f));
        float size = Random.Range(0.12f, 0.22f);
        mark.transform.localScale = new Vector3(size, size, 1f);
        mark.transform.SetParent(hitTarget, true);

        var mr = mark.GetComponent<MeshRenderer>();
        mr.material = bloodMarkMat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        Destroy(mark, 15f);
    }
}
