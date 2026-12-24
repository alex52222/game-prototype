using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

/// <summary>Локальная часть: разговор, окно квеста, метка цели (только на своём экране).</summary>
public partial class QuestNpc
{
    private const string Greeting =
        "Привет, за мной погоня, отведи меня подальше отсюда, я заблудился";

    private Transform localPlayer;
    private Camera playerCamera;
    private PlayerMovement movement;
    private PlayerLook look;
    private bool dialogOpen;
    private bool canTalk;
    private int closeFrame = -1;
    private float completedUntil;
    private QuestState previousState;
    private GameObject beacon;

    private bool IsMyQuest => Online && escortId == Network.LocalClientId;

    private void UpdateLocalPlayer()
    {
        NetworkObject playerObject = Online && Network.LocalClient != null
            ? Network.LocalClient.PlayerObject
            : null;

        if (playerObject == null)
        {
            ReleasePlayer();
            localPlayer = null;
            canTalk = false;
            SetBeacon(false);
            previousState = state;
            return;
        }

        if (localPlayer != playerObject.transform)
        {
            localPlayer = playerObject.transform;
            playerCamera = localPlayer.GetComponentInChildren<Camera>(true);
            movement = localPlayer.GetComponent<PlayerMovement>();
            look = localPlayer.GetComponent<PlayerLook>();
        }

        if (state == QuestState.Completed && previousState == QuestState.Following && IsMyQuest)
            completedUntil = Time.time + 6f;
        previousState = state;

        SetBeacon(state == QuestState.Following && IsMyQuest);

        Keyboard keyboard = Keyboard.current;
        bool paused = GamePause.Instance != null && GamePause.Instance.IsPaused;
        canTalk = !dialogOpen
                  && !paused
                  && Cursor.lockState == CursorLockMode.Locked
                  && Vector3.Distance(localPlayer.position, npcPosition) <= talkDistance;

        if (keyboard == null)
            return;

        if (dialogOpen)
        {
            // Закрываем на следующем кадре, чтобы Esc не включил паузу в PlayerLook.
            if (closeFrame >= 0)
            {
                if (Time.frameCount > closeFrame)
                    ReleasePlayer();
            }
            else if (state == QuestState.Waiting &&
                     (keyboard.digit1Key.wasPressedThisFrame || keyboard.yKey.wasPressedThisFrame))
            {
                Answer(true);
            }
            else if (keyboard.digit2Key.wasPressedThisFrame || keyboard.nKey.wasPressedThisFrame ||
                     keyboard.escapeKey.wasPressedThisFrame)
            {
                Answer(false);
            }
        }
        else if (canTalk && keyboard.eKey.wasPressedThisFrame)
        {
            OpenDialog();
        }
    }

    private void OpenDialog()
    {
        dialogOpen = true;
        closeFrame = -1;
        if (movement != null) movement.enabled = false;
        if (look != null) look.enabled = false; // PlayerLook сам освободит курсор
        Cursor.lockState = CursorLockMode.None;
        Cursor.visible = true;
    }

    private void Answer(bool accepted)
    {
        if (closeFrame >= 0)
            return;

        if (accepted)
            RequestAccept();
        closeFrame = Time.frameCount;
    }

    private void ReleasePlayer()
    {
        if (!dialogOpen)
            return;

        dialogOpen = false;
        closeFrame = -1;
        if (movement != null) movement.enabled = true;
        if (look != null)
        {
            look.enabled = true;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }
    }

    // Высокий жёлтый столб в точке назначения.
    private void SetBeacon(bool visible)
    {
        if (beacon == null)
        {
            if (!visible)
                return;

            beacon = GameObject.CreatePrimitive(PrimitiveType.Cylinder);
            beacon.name = "QuestDestination";
            beacon.transform.SetParent(transform, false);
            beacon.transform.localScale = new Vector3(0.8f, 30f, 0.8f);
            Collider c = beacon.GetComponent<Collider>();
            c.enabled = false;
            Destroy(c);
            beacon.GetComponent<Renderer>().material.color = new Color(1f, 0.8f, 0.1f);
        }

        beacon.SetActive(visible);
        beacon.transform.position = destination + Vector3.up * 30f;
    }

    private void OnGUI()
    {
        if (localPlayer == null)
            return;

        var label = new GUIStyle(GUI.skin.label)
            { fontSize = 18, wordWrap = true, alignment = TextAnchor.MiddleCenter };
        var box = new GUIStyle(GUI.skin.box) { fontSize = 18 };

        DrawWorldLabel(visual.transform.position + Vector3.up * (height + 0.4f),
            state == QuestState.Waiting ? npcName + " (!)" : npcName, label);

        DrawQuestTracker(box, label);

        if (dialogOpen)
            DrawDialog(box, label);
        else if (canTalk)
            GUI.Box(new Rect(Screen.width / 2f - 170, Screen.height - 110, 340, 34),
                state == QuestState.Waiting ? "[E] Попросить квест" : "[E] Поговорить", box);
    }

    private void DrawQuestTracker(GUIStyle box, GUIStyle label)
    {
        var area = new Rect(Screen.width - 340, 20, 320, 90);

        if (state == QuestState.Following && IsMyQuest)
        {
            float meters = Vector3.Distance(localPlayer.position, destination);
            GUI.Box(area, "КВЕСТ", box);
            GUI.Label(new Rect(area.x + 10, area.y + 28, area.width - 20, 55),
                $"Доведите Майкла до точки\n{meters:0} м", label);
            DrawWorldLabel(destination + Vector3.up * 3f, $"◆ Точка ({meters:0} м)", label);
        }
        else if (Time.time < completedUntil)
        {
            GUI.Box(area, "КВЕСТ ВЫПОЛНЕН", box);
            GUI.Label(new Rect(area.x + 10, area.y + 28, area.width - 20, 55),
                "Майкл в безопасности!", label);
        }
    }

    private void DrawDialog(GUIStyle box, GUIStyle label)
    {
        float width = Mathf.Min(620, Screen.width - 40);
        var area = new Rect((Screen.width - width) / 2f, Screen.height - 230, width, 190);
        GUI.Box(area, npcName, box);

        string text = state == QuestState.Waiting ? Greeting
            : state == QuestState.Completed ? "Спасибо! Здесь они меня не найдут."
            : IsMyQuest ? "Не останавливайся, я иду за тобой!"
            : "Меня уже провожают, спасибо.";

        GUI.Label(new Rect(area.x + 20, area.y + 35, width - 40, 80), text, label);

        var button = new GUIStyle(GUI.skin.button) { fontSize = 18 };
        float y = area.y + 130;

        if (state == QuestState.Waiting)
        {
            if (GUI.Button(new Rect(area.center.x - 170, y, 150, 42), "Да [1]", button))
                Answer(true);
            if (GUI.Button(new Rect(area.center.x + 20, y, 150, 42), "Нет [2]", button))
                Answer(false);
        }
        else if (GUI.Button(new Rect(area.center.x - 75, y, 150, 42), "Закрыть [2]", button))
        {
            Answer(false);
        }
    }

    // Текст над точкой в мире (виден с любого расстояния); если она за краем экрана, прижимается к краю.
    private void DrawWorldLabel(Vector3 world, string text, GUIStyle style)
    {
        if (playerCamera == null)
            return;

        Vector3 screen = playerCamera.WorldToScreenPoint(world);
        bool behind = screen.z < 0f;
        float x = behind ? (screen.x < Screen.width / 2f ? Screen.width : 0f) : screen.x;
        float y = behind ? Screen.height / 2f : Screen.height - screen.y;
        x = Mathf.Clamp(x, 100f, Screen.width - 100f);
        y = Mathf.Clamp(y, 130f, Screen.height - 130f);

        GUI.Label(new Rect(x - 100f, y - 15f, 200f, 30f), text, style);
    }
}
