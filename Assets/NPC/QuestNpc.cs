using Unity.Collections;
using Unity.Netcode;
using UnityEngine;

/// <summary>
/// Логика квеста «Доведите Майкла до точки».
/// Всё решает сервер (хост): принимает квест, выбирает точку, двигает NPC.
/// Клиенты получают готовое состояние через сетевые сообщения.
/// </summary>
public partial class QuestNpc : MonoBehaviour
{
    private enum QuestState : byte { Waiting, Following, Completed }

    private const string AcceptMessage = "npc_quest_accept";
    private const string StateMessage = "npc_quest_state";
    private const float SendInterval = 1f / 30f;

    [Header("Внешний вид")]
    [SerializeField] private string npcName = "Майкл";
    [SerializeField] private GameObject model;
    [SerializeField] private AnimationClip walkClip;
    [SerializeField] private float height = 1.9f;
    [SerializeField] private float modelYawOffset = 0f;

    [Header("Позиция")]
    [SerializeField] private Vector3 spawnPosition = new Vector3(-5f, -3f, 10.7f);

    [Header("Следование")]
    [SerializeField] private float talkDistance = 3.5f;
    [SerializeField] private float followDistance = 2.5f;
    [SerializeField] private float walkSpeed = 5f;
    [SerializeField] private float catchUpSpeed = 7.5f;

    [Header("Точка назначения")]
    [SerializeField] private float minDestinationDistance = 35f;
    [SerializeField] private float maxDestinationDistance = 70f;
    [SerializeField] private float arriveRadius = 4f;

    private readonly NpcTrail trail = new NpcTrail();
    private NpcVisual visual;

    private QuestState state;
    private ulong escortId;
    private Vector3 npcPosition;
    private float npcYaw;
    private bool npcMoving;
    private Vector3 destination;

    private CustomMessagingManager messaging;
    private float sendTimer;

    private static NetworkManager Network => NetworkManager.Singleton;
    private bool Online => Network != null && Network.IsListening;

    private void Start()
    {
        visual = new GameObject(npcName).AddComponent<NpcVisual>();
        visual.transform.SetParent(transform, false);
        visual.Build(model, walkClip, height, modelYawOffset);
        ResetQuest();
    }

    private void Update()
    {
        SyncNetworkSession();

        if (Online && Network.IsServer)
            UpdateServer();

        UpdateVisual();
        UpdateLocalPlayer();
    }

    private void OnDestroy()
    {
        Unsubscribe();
        ReleasePlayer();
    }

    // ---------------- Сеть ----------------

    // При каждом новом подключении Netcode создаёт новый менеджер сообщений.
    private void SyncNetworkSession()
    {
        CustomMessagingManager current = Online ? Network.CustomMessagingManager : null;
        if (current == messaging)
            return;

        Unsubscribe();
        messaging = current;
        ResetQuest();

        if (messaging == null)
            return;

        messaging.RegisterNamedMessageHandler(AcceptMessage, OnAcceptMessage);
        messaging.RegisterNamedMessageHandler(StateMessage, OnStateMessage);
    }

    private void Unsubscribe()
    {
        if (messaging == null)
            return;

        messaging.UnregisterNamedMessageHandler(AcceptMessage);
        messaging.UnregisterNamedMessageHandler(StateMessage);
        messaging = null;
    }

    private void RequestAccept()
    {
        if (!Online)
            return;

        if (Network.IsServer)
        {
            ServerAccept(Network.LocalClientId);
            return;
        }

        using FastBufferWriter writer = new FastBufferWriter(4, Allocator.Temp);
        writer.WriteValueSafe((byte)1);
        messaging.SendNamedMessage(AcceptMessage, NetworkManager.ServerClientId, writer);
    }

    private void OnAcceptMessage(ulong senderId, FastBufferReader reader)
    {
        if (Network.IsServer)
            ServerAccept(senderId);
    }

    private void OnStateMessage(ulong senderId, FastBufferReader reader)
    {
        if (Network.IsServer || senderId != NetworkManager.ServerClientId)
            return;

        reader.ReadValueSafe(out byte newState);
        reader.ReadValueSafe(out escortId);
        reader.ReadValueSafe(out npcPosition);
        reader.ReadValueSafe(out npcYaw);
        reader.ReadValueSafe(out npcMoving);
        reader.ReadValueSafe(out destination);
        state = (QuestState)newState;
    }

    private void BroadcastState()
    {
        using FastBufferWriter writer = new FastBufferWriter(64, Allocator.Temp);
        writer.WriteValueSafe((byte)state);
        writer.WriteValueSafe(escortId);
        writer.WriteValueSafe(npcPosition);
        writer.WriteValueSafe(npcYaw);
        writer.WriteValueSafe(npcMoving);
        writer.WriteValueSafe(destination);

        foreach (ulong clientId in Network.ConnectedClientsIds)
        {
            if (clientId != NetworkManager.ServerClientId)
                messaging.SendNamedMessage(StateMessage, clientId, writer,
                    NetworkDelivery.ReliableSequenced);
        }
    }

    // ---------------- Сервер ----------------

    private void ServerAccept(ulong clientId)
    {
        if (state != QuestState.Waiting)
            return;

        Transform player = GetServerPlayer(clientId);
        if (player == null || Vector3.Distance(player.position, npcPosition) > talkDistance + 2f)
            return;

        destination = PickDestination(npcPosition);
        escortId = clientId;
        state = QuestState.Following;
        trail.Clear();
    }

    private void UpdateServer()
    {
        npcMoving = false;

        if (state == QuestState.Following)
        {
            Transform player = GetServerPlayer(escortId);
            if (player == null)
            {
                // Ведущий вышел из игры: квест снова свободен.
                state = QuestState.Waiting;
                trail.Clear();
            }
            else
            {
                Follow(player);
                CheckArrival(player);
            }
        }

        sendTimer += Time.deltaTime;
        if (sendTimer >= SendInterval)
        {
            sendTimer = 0f;
            BroadcastState();
        }
    }

    private void Follow(Transform player)
    {
        Vector3 feet = GetFeet(player);

        // В прыжке и падении точки не пишем.
        if (Physics.Raycast(player.position, Vector3.down, 1.3f, ~0, QueryTriggerInteraction.Ignore))
            trail.Record(feet);

        float distance = Vector3.Distance(npcPosition, feet);
        if (distance <= followDistance)
        {
            trail.Clear(); // игрок рядом, старые петли маршрута повторять незачем
            return;
        }

        float speed = distance > followDistance * 3f ? catchUpSpeed : walkSpeed;
        Vector3 next = trail.Advance(npcPosition, speed * Time.deltaTime);
        Vector3 direction = next - npcPosition;
        npcMoving = direction.sqrMagnitude > 0.000001f;

        direction.y = 0f;
        if (direction.sqrMagnitude > 0.000001f)
            npcYaw = Quaternion.LookRotation(direction).eulerAngles.y;

        npcPosition = next;
    }

    private void CheckArrival(Transform player)
    {
        bool playerThere = IsNear(GetFeet(player), destination, arriveRadius);
        bool npcThere = IsNear(npcPosition, destination, arriveRadius + followDistance);

        if (IsNear(npcPosition, destination, arriveRadius) || (playerThere && npcThere))
        {
            state = QuestState.Completed;
            npcMoving = false;
            trail.Clear();
        }
    }

    private Transform GetServerPlayer(ulong clientId)
    {
        if (Network.ConnectedClients.TryGetValue(clientId, out NetworkClient client) &&
            client.PlayerObject != null)
            return client.PlayerObject.transform;

        return null;
    }

    // ---------------- Мир ----------------

    private void ResetQuest()
    {
        state = QuestState.Waiting;
        escortId = 0;
        npcMoving = false;
        npcYaw = 0f;
        trail.Clear();
        npcPosition = SnapToGround(spawnPosition);
        if (visual != null)
            visual.transform.position = npcPosition;
    }

    private static Vector3 SnapToGround(Vector3 point)
    {
        return Physics.Raycast(point + Vector3.up, Vector3.down, out RaycastHit hit, 100f,
            ~0, QueryTriggerInteraction.Ignore)
            ? hit.point
            : point;
    }

    // Случайная точка на ровной проходимой земле поближе на карте (не за краем и не на крыше).
    private Vector3 PickDestination(Vector3 from)
    {
        // 1. Сначала пробуем в основном диапазоне (сначала предпочитаем Meadow, затем любую ровную землю)
        if (TryPickWalkablePoint(from, minDestinationDistance, maxDestinationDistance, true, out Vector3 point))
            return point;
        if (TryPickWalkablePoint(from, minDestinationDistance, maxDestinationDistance, false, out point))
            return point;

        // 2. Если карта компактная — ищем поближе
        float nearMin = Mathf.Min(5f, minDestinationDistance * 0.5f);
        float nearMax = Mathf.Max(nearMin + 3f, minDestinationDistance);
        if (TryPickWalkablePoint(from, nearMin, nearMax, false, out point))
            return point;

        Debug.LogWarning("QuestNpc: не найдена подходящая земля для точки назначения, беру точку рядом.");
        return SnapToGround(from + Vector3.forward * 6f);
    }

    private bool TryPickWalkablePoint(Vector3 from, float minDist, float maxDist, bool preferMeadow, out Vector3 result)
    {
        int layerMask = ~(1 << 3); // исключаем слой Player

        for (int i = 0; i < 300; i++)
        {
            Vector2 dir = Random.insideUnitCircle.normalized;
            float radius = Random.Range(minDist, maxDist);
            Vector3 probe = from + new Vector3(dir.x * radius, 10f, dir.y * radius);

            if (!Physics.Raycast(probe, Vector3.down, out RaycastHit hit, 25f, layerMask, QueryTriggerInteraction.Ignore))
                continue;

            if (preferMeadow && !IsGround(hit.transform))
                continue;

            if (hit.normal.y < 0.85f)
                continue;

            if (Mathf.Abs(hit.point.y - from.y) > 4.5f)
                continue;

            // Проверяем, что вокруг точки (4 стороны по 1.5 м) тоже есть ровный пол — не край карты и не узкая стена
            if (!HasGroundMargin(hit.point, layerMask))
                continue;

            // Над точкой должно быть свободно: не внутри камня, стены или дерева
            if (Physics.CheckCapsule(hit.point + Vector3.up * 0.6f, hit.point + Vector3.up * 1.9f,
                    0.5f, layerMask, QueryTriggerInteraction.Ignore))
                continue;

            result = hit.point;
            return true;
        }

        result = from;
        return false;
    }

    private static bool HasGroundMargin(Vector3 point, int layerMask)
    {
        const float margin = 1.5f;
        Vector3[] offsets =
        {
            new Vector3(margin, 0f, 0f),
            new Vector3(-margin, 0f, 0f),
            new Vector3(0f, 0f, margin),
            new Vector3(0f, 0f, -margin)
        };

        foreach (Vector3 off in offsets)
        {
            if (!Physics.Raycast(point + off + Vector3.up * 2f, Vector3.down, out RaycastHit h, 4f,
                    layerMask, QueryTriggerInteraction.Ignore))
                return false;

            if (h.normal.y < 0.8f || Mathf.Abs(h.point.y - point.y) > 1.5f)
                return false;
        }

        return true;
    }

    private static bool IsGround(Transform t)
    {
        for (; t != null; t = t.parent)
        {
            if (t.name.Contains("Meadow"))
                return true;
        }

        return false;
    }

    private static Vector3 GetFeet(Transform player)
    {
        CharacterController controller = player.GetComponent<CharacterController>();
        float offset = controller != null
            ? controller.height * 0.5f + controller.skinWidth - controller.center.y
            : 1f;
        return player.position + Vector3.down * offset;
    }

    private static bool IsNear(Vector3 a, Vector3 b, float radius)
    {
        Vector3 delta = a - b;
        return Mathf.Abs(delta.y) < 3f && new Vector2(delta.x, delta.z).magnitude <= radius;
    }

    private void UpdateVisual()
    {
        Transform body = visual.transform;
        float blend = 1f - Mathf.Exp(-15f * Time.deltaTime);
        bool teleport = Vector3.Distance(body.position, npcPosition) > 5f;

        body.position = teleport ? npcPosition : Vector3.Lerp(body.position, npcPosition, blend);
        body.rotation = Quaternion.Slerp(body.rotation, Quaternion.Euler(0f, npcYaw, 0f), blend);
        visual.Animate(npcMoving, Time.deltaTime);
    }
}
