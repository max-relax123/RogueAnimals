using UnityEngine;

public class Health : MonoBehaviour
{
    public float maxHealth = 100f;
    public float currentHealth;
    public bool isDead;
    public float respawnDelay = 4f;

    private Vector3 startPos;
    private Quaternion startRot;

    void Start()
    {
        currentHealth = maxHealth;
        startPos = transform.position;
        startRot = transform.rotation;
    }

    public void TakeDamage(float amount, Vector3 hitPoint, Vector3 hitDir)
    {
        if (isDead) return;
        currentHealth -= amount;
        if (currentHealth <= 0f)
        {
            currentHealth = 0f;
            Die(hitDir);
        }
    }

    private void Die(Vector3 hitDir)
    {
        isDead = true;
        var enemy = GetComponent<EnemyAI>();
        if (enemy) enemy.enabled = false;
        var player = GetComponent<SoldierTPSController>();
        if (player) player.enabled = false;
        var anim = GetComponent<SoldierAnimations>();
        if (anim) anim.enabled = false;
        var cc = GetComponent<CharacterController>();
        if (cc) cc.enabled = false;

        Vector3 fallAxis = Vector3.Cross(Vector3.up, hitDir.sqrMagnitude > 0.01f ? hitDir.normalized : transform.forward);
        if (fallAxis.sqrMagnitude < 0.01f) fallAxis = transform.right;
        transform.Rotate(fallAxis.normalized, 85f, Space.World);
        transform.position += Vector3.up * 0.15f;

        if (enemy && respawnDelay > 0f)
            Invoke(nameof(Respawn), respawnDelay);
    }

    private void Respawn()
    {
        isDead = false;
        currentHealth = maxHealth;

        Vector3 safePos = startPos;
        if (Physics.Raycast(startPos + Vector3.up * 1.5f, Vector3.down, out RaycastHit hit, 4f))
            safePos.y = hit.point.y;

        transform.position = safePos;
        transform.rotation = startRot;

        var cc = GetComponent<CharacterController>();
        if (cc) cc.enabled = true;
        var anim = GetComponent<SoldierAnimations>();
        if (anim) anim.enabled = true;
        var enemy = GetComponent<EnemyAI>();
        if (enemy)
        {
            enemy.ResetAI();
            enemy.enabled = true;
        }
    }
}
