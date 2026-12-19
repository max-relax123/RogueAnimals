using UnityEngine;

public class BulletProjectile : MonoBehaviour
{
    public Vector3 direction;
    public float speed = 160f;
    public float maxLifeTime = 2f;
    public Transform owner;
    public TPSCamera tpsCamera;
    public string targetTag = "Enemy";
    public float headshotTopFraction = 0.05f;
    public float critChance = 0.25f;
    public Color bodyHitColor = Color.red;
    public Color headshotColor = Color.yellow;
    public Color critHitColor = Color.cyan;
    public Color bloodParticleColor = new Color(0.75f, 0.02f, 0.02f, 1f);
    public Material particleMat;
    public Material bloodMarkMat;

    private float spawnTime;

    void Start()
    {
        spawnTime = Time.time;
    }

    void Update()
    {
        if (Time.time - spawnTime >= maxLifeTime)
        {
            Destroy(gameObject);
            return;
        }

        float step = speed * Time.deltaTime;
        RaycastHit[] hits = Physics.RaycastAll(transform.position, direction, step);
        System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));

        foreach (RaycastHit hit in hits)
        {
            if (owner != null && (hit.transform == owner || hit.transform.IsChildOf(owner)))
            {
                continue;
            }

            if (hit.collider.CompareTag(targetTag) || hit.transform.root.CompareTag(targetTag))
            {
                Bounds bounds = hit.collider.bounds;
                float headThresholdY = bounds.max.y - (bounds.size.y * headshotTopFraction);
                bool isHeadshot = hit.point.y >= headThresholdY;
                bool isCrit = !isHeadshot && Random.value <= critChance;

                Color crosshairHitColor = bodyHitColor;
                if (isHeadshot) crosshairHitColor = headshotColor;
                else if (isCrit) crosshairHitColor = critHitColor;

                if (tpsCamera != null)
                {
                    tpsCamera.TriggerHitMarker(crosshairHitColor);
                }

                SpawnBloodEffect(hit.point, hit.normal, isHeadshot || isCrit);
                SpawnBloodMark(hit.point, hit.normal, hit.transform);
            }

            Destroy(gameObject);
            return;
        }

        transform.position += direction * step;
    }

    private void SpawnBloodEffect(Vector3 position, Vector3 normal, bool largeBurst)
    {
        GameObject fx = new GameObject("BloodHitEffect");
        fx.transform.position = position + normal * 0.02f;
        fx.transform.rotation = Quaternion.LookRotation(normal);

        ParticleSystem ps = fx.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        var main = ps.main;
        main.duration = 0.25f;
        main.loop = false;
        main.startLifetime = largeBurst ? 0.35f : 0.25f;
        main.startSpeed = largeBurst ? 4.5f : 3f;
        main.startSize = largeBurst ? 0.14f : 0.09f;
        main.startColor = bloodParticleColor;
        main.gravityModifier = 0.6f;

        var emission = ps.emission;
        emission.rateOverTime = 0f;
        emission.SetBursts(new ParticleSystem.Burst[] {
            new ParticleSystem.Burst(0f, largeBurst ? (short)22 : (short)12)
        });

        var shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Cone;
        shape.angle = 35f;
        shape.radius = 0.02f;

        ParticleSystemRenderer renderer = fx.GetComponent<ParticleSystemRenderer>();
        renderer.material = particleMat;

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

        MeshRenderer mr = mark.GetComponent<MeshRenderer>();
        mr.material = bloodMarkMat;
        mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

        Destroy(mark, 15f);
    }
}
