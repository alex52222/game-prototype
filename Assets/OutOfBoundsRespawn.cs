using UnityEngine;

[RequireComponent(typeof(BoxCollider))]
public class OutOfBoundsRespawn : MonoBehaviour
{
    [Tooltip("Если задано — телепортирует сюда. Иначе возвращает на стартовую точку игрока.")]
    [SerializeField] private Transform spawnPoint;
    [SerializeField] private bool usePlayerInitialSpawn = true;
    [SerializeField] private Vector3 fallbackSpawnPosition = new Vector3(-5.07f, -2.26f, 4.72f);

    private void Reset()
    {
        BoxCollider box = GetComponent<BoxCollider>();
        if (box != null)
        {
            box.isTrigger = true;
            box.size = new Vector3(2000f, 30f, 2000f);
        }
    }

    private void Awake()
    {
        BoxCollider box = GetComponent<BoxCollider>();
        if (box != null)
        {
            box.isTrigger = true;
        }
    }

    private void OnTriggerEnter(Collider other)
    {
        TryRespawn(other);
    }

    private void OnTriggerStay(Collider other)
    {
        TryRespawn(other);
    }

    private void TryRespawn(Collider other)
    {
        PlayerRagdoll ragdoll = PlayerRagdoll.FindFromCollider(other);
        if (ragdoll == null) return;

        Vector3 targetPos;
        if (spawnPoint != null)
        {
            targetPos = spawnPoint.position;
        }
        else if (usePlayerInitialSpawn)
        {
            targetPos = ragdoll.SpawnPosition;
        }
        else
        {
            targetPos = fallbackSpawnPosition;
        }

        ragdoll.RequestRespawn(targetPos);
    }
}
