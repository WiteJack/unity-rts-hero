using System;
using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// ОБНОВЛЕНИЕ 89: таймер катки 30:00 → 0.
/// Обратный отсчёт сверху по центру экрана в формате MM:SS.
/// При достижении нуля — победа: игра ставится на паузу (Time.timeScale = 0)
/// и показывается end-экран (EndOfRunScreen).
/// Начисление мета-прокачки будет подключено в следующем обновлении
/// (подписка на статическое событие MatchEnded).
/// Компонент сам себя создаёт при загрузке сцены — вешать вручную ничего не нужно.
/// </summary>
public class MatchTimer : MonoBehaviour
{
    [Header("ОБНОВЛЕНИЕ 89: настройки таймера")]
    [Tooltip("Длительность катки в секундах (по умолчанию 30 минут = 1800). Для быстрого теста поставьте 10.")]
    public float matchDuration = 1800f;

    [Tooltip("ОБНОВЛЕНИЕ 89: при истечении времени ставить игру на паузу (Time.timeScale = 0). Если хотите, чтобы игра шла дальше — снимите галку.")]
    public bool pauseOnFinish = true;

    [Header("Цвета (палитра империи)")]
    public Color backingColor = new Color32(0x2A, 0x2E, 0x3D, 0xC8); // #2A2E3D, полупрозрачная подложка
    public Color textColor = new Color32(0xEF, 0xEF, 0xE9, 0xFF);    // #EFEFE9

    // --- Состояние ---
    private float remaining;
    private bool finished;
    private Text timerText;
    private RectTransform textRect;

    // --- Доступ для будущих систем (мета-прокачка, Об.90) ---
    public static MatchTimer Instance { get; private set; }
    public bool Finished { get { return finished; } }
    public float RemainingTime { get { return Mathf.Max(0f, remaining); } }

    /// <summary>Событие срабатывает один раз при истечении таймера (для мета-начисления в Об.90).</summary>
    public static event Action MatchEnded;

    // --- Самобутстрап: если в сцене нет MatchTimer — создаём сами (как в CameraHealthBars) ---
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void EnsureExists()
    {
if (SceneKind.IsMenuScene) return; // в сцене меню игровые UI не создаём (ОБНОВЛЕНИЕ 92)
        if (UnityEngine.Object.FindFirstObjectByType<MatchTimer>() != null) return;
        var go = new GameObject("MatchTimer (авто)");
        go.AddComponent<MatchTimer>();
        Debug.Log("[ТАЙМЕР] Компонент не найден в сцене — создан автоматически (ОБНОВЛЕНИЕ 89)");
    }

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
        DontDestroyOnLoad(gameObject);
        BuildUI();
        remaining = matchDuration;
        int total = Mathf.Max(0, Mathf.RoundToInt(matchDuration));
        Debug.Log("[ТАЙМЕР] Старт: " + string.Format("{0:00}:{1:00}", total / 60, total % 60) + " (длительность " + matchDuration + " c)");
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    private void Update()
    {
        if (finished) return;

        // Аккумулятор по deltaTime: при паузе (timeScale = 0) deltaTime = 0, отсчёт сам замирает.
        remaining -= Time.deltaTime;
        UpdateLabel();

        if (remaining <= 0f)
        {
            remaining = 0f;
            finished = true;
            Finish();
        }
    }

    // --- Победа: пауза + end-экран + событие для будущей мета-прокачки ---
    private void Finish()
    {
        Debug.Log("[ТАЙМЕР] Время вышло — победа");

        if (pauseOnFinish)
        {
            Time.timeScale = 0f;
            Debug.Log("[ТАЙМЕР] Игра поставлена на паузу (Time.timeScale = 0)");
        }

        if (EndOfRunScreen.Instance == null)
        {
            var go = new GameObject("EndOfRunScreen (авто)");
            go.AddComponent<EndOfRunScreen>();
        }
        EndOfRunScreen.Instance.Show();

        if (MatchEnded != null) MatchEnded();
    }

    // --- Построение UI кодом (паттерн HeroStatsBarsUI) ---
    private void BuildUI()
    {
        var canvasGO = new GameObject("MatchTimer_Canvas");
        canvasGO.transform.SetParent(transform, false);

        var canvas = canvasGO.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 500; // над игрой, но под end-экраном (у него 1000)

        var scaler = canvasGO.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        canvasGO.AddComponent<GraphicRaycaster>();

        Font font = Resources.GetBuiltinResource(typeof(Font), "LegacyRuntime.ttf") as Font;

        // Тёмная подложка сверху по центру
        var backingGO = new GameObject("Timer_Backing");
        backingGO.transform.SetParent(canvasGO.transform, false);
        var backing = backingGO.AddComponent<Image>();
        backing.color = backingColor;
        backing.raycastTarget = false;
        var backingRect = backing.rectTransform;
        backingRect.anchorMin = new Vector2(0.5f, 1f);
        backingRect.anchorMax = new Vector2(0.5f, 1f);
        backingRect.pivot = new Vector2(0.5f, 1f);
        backingRect.anchoredPosition = new Vector2(0f, -10f);
        backingRect.sizeDelta = new Vector2(180f, 52f);

        // Текст MM:SS
        var textGO = new GameObject("Timer_Text");
        textGO.transform.SetParent(backingGO.transform, false);
        timerText = textGO.AddComponent<Text>();
        timerText.font = font;
        timerText.fontSize = 30;
        timerText.fontStyle = FontStyle.Bold;
        timerText.alignment = TextAnchor.MiddleCenter;
        timerText.color = textColor;
        timerText.raycastTarget = false;
        textRect = timerText.rectTransform;
        textRect.anchorMin = Vector2.zero;
        textRect.anchorMax = Vector2.one;
        textRect.offsetMin = Vector2.zero;
        textRect.offsetMax = Vector2.zero;

        UpdateLabel();
    }

    private void UpdateLabel()
    {
        if (timerText == null) return;
        int total = Mathf.Max(0, Mathf.CeilToInt(remaining));
        timerText.text = string.Format("{0:00}:{1:00}", total / 60, total % 60);
    }
}
