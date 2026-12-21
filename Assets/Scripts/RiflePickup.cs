using UnityEngine;
#if UNITY_EDITOR
using UnityEditor;
#endif

public class RiflePickup : MonoBehaviour
{
    public GameObject riflePrefab;
    public int reserveAmmoGranted = 120;
    public float pickupRadius = 2.0f;
    public float spinSpeed = 75f;
    public float bobAmplitude = 0.08f;

    private Vector3 basePos;
    private GameObject visualInstance;
    private bool collected;
#if UNITY_EDITOR
    void Reset() => AutoFindRifle();
    void OnValidate() { if (!riflePrefab) AutoFindRifle(); }

    private void AutoFindRifle()
    {
        foreach (string guid in AssetDatabase.FindAssets("t:Prefab"))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (path.ToLower().Contains("rifle"))
            {
                riflePrefab = AssetDatabase.LoadAssetAtPath<GameObject>(path);
                break;
            }
        }
    }
#endif
    void Start()
    {
        basePos = transform.position;
        if (riflePrefab && transform.childCount == 0)
        {
            visualInstance = Instantiate(riflePrefab, transform);
            visualInstance.transform.localPosition = Vector3.zero;
            visualInstance.transform.localRotation = Quaternion.Euler(0f, 0f, -15f);
            foreach (Collider c in visualInstance.GetComponentsInChildren<Collider>()) Destroy(c);
        }
    }
    void Update()
    {
        if (collected) return;

        transform.Rotate(Vector3.up, spinSpeed * Time.deltaTime, Space.World);
        transform.position = basePos + Vector3.up * (Mathf.Sin(Time.time * 3f) * bobAmplitude);
        var player = FindAnyObjectByType<SoldierTPSController>();
        if (player && Vector3.Distance(transform.position, player.transform.position + Vector3.up * 1f) <= pickupRadius)
        {
            collected = true;
            player.UnlockAndEquipRifle(riflePrefab, reserveAmmoGranted);
            gameObject.SetActive(false);
        }
    }
}
