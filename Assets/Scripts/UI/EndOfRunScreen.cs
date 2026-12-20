using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// ОБНОВЛЕНИЕ 89: end-экран по макету docs/design (end.png).
/// Показывается один раз при победе (истечение таймера MatchTimer):
///   - крупный заголовок «ВЫ ПРОДЕРЖАЛИСЬ ДОСТАТОЧНО»;
///   - два прогресс-бара «Прогрессия персонажа» и «Прогрессия игрока».
/// Пока бары декоративные (0%) — реальное начисление мета-прокачки
/// и меню выбора атрибута будут в следующем обновлении (Об.90).
/// Кнопок на макете нет — поэтому их пока не ставим.
/// Экран строится кодом, создаётся сам (вешать в сцену ничего не нужно).
/// </summary>
public class EndOfRunScreen : MonoBehaviour
{
    [Header("Цвета (палитра империи, как на макете)")]
    public Color backdropColor = new Color32(0xEF, 0xEF, 0xE9, 0xFF); // #EFEFE9 — светлый фон макета
    public Color titleColor = new Color32(0x2A, 0x2E, 0x3D, 0xFF);    // #2A2E3D — тёмный текст
    public Color labelColor = new Color32(0x2A, 0x2E, 0x3D, 0xFF);    // #2A2E3D
    public Color trackColor = new Color32(0xD2, 0xD7, 0xDF, 0xFF);    // #D2D7DF — фон (трек) бара
    public Color fillColor = new Color32(0x1A, 0x3B, 0x8B, 0xFF);     // #1A3B8B — заполнение бара

    [Header("Размеры (референс 1920×1080)")]
    public float barWidth = 700f;
    public float barHeight = 36f;

    private Canvas rootCanvas;
    private bool built;
    private bool shown;
    private Image characterFill; // ОБНОВЛЕНИЕ 90: сюда подключим реальную прогрессию персонажа
    private Image playerFill;    // ОБНОВЛЕНИЕ 90: сюда подключим реальную прогрессию игрока

    public static EndOfRunScreen Instance { get; private set; }

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
        DontDestroyOnLoad(gameObject);
        EnsureCanvas();
        rootCanvas.gameObject.SetActive(false); // до победы экран скрыт
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    /// <summary>Показать end-экран (вызывает MatchTimer при истечении времени).</summary>
    public void Show()
    {
        if (shown) return;
        shown = true;
        EnsureCanvas();
        rootCanvas.gameObject.SetActive(true);
        Debug.Log("[ЭКРАН-КОНЦА] End-экран показан (победа по таймеру) — прогресс-бары пока заглушки, мета-начисление в ОБНОВЛЕНИИ 90");
    }

    private void EnsureCanvas()
    {
        if (built && rootCanvas != null) return;

        var canvasGO = new GameObject("EndOfRunScreen_Canvas");
        canvasGO.transform.SetParent(transform, false);

        rootCanvas = canvasGO.AddComponent<Canvas>();
        rootCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        rootCanvas.sortingOrder = 1000; // поверх всего, включая таймер

        var scaler = canvasGO.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        // Полноэкранная подложка перехватывает клики (GraphicRaycaster + Image как блокер)
        canvasGO.AddComponent<GraphicRaycaster>();

        Font font = Resources.GetBuiltinResource(typeof(Font), "LegacyRuntime.ttf") as Font;

        // Светлый фон на весь экран (как на макете)
        var backdropGO = new GameObject("Backdrop");
        backdropGO.transform.SetParent(canvasGO.transform, false);
        var backdrop = backdropGO.AddComponent<Image>();
        backdrop.color = backdropColor;
        backdrop.raycastTarget = true; // блокирует клики в игру под экраном
        var backdropRect = backdrop.rectTransform;
        backdropRect.anchorMin = Vector2.zero;
        backdropRect.anchorMax = Vector2.one;
        backdropRect.offsetMin = Vector2.zero;
        backdropRect.offsetMax = Vector2.zero;

        // Заголовок «ВЫ ПРОДЕРЖАЛИСЬ ДОСТАТОЧНО» — центр, верхняя часть
        var titleGO = new GameObject("Title");
        titleGO.transform.SetParent(canvasGO.transform, false);
        var title = titleGO.AddComponent<Text>();
        title.font = font;
        title.fontSize = 64;
        title.fontStyle = FontStyle.Bold;
        title.alignment = TextAnchor.UpperCenter;
        title.color = titleColor;
        title.raycastTarget = false;
        title.text = "ВЫ ПРОДЕРЖАЛИСЬ ДОСТАТОЧНО";
        var titleRect = title.rectTransform;
        titleRect.anchorMin = new Vector2(0.5f, 1f);
        titleRect.anchorMax = new Vector2(0.5f, 1f);
        titleRect.pivot = new Vector2(0.5f, 1f);
        titleRect.anchoredPosition = new Vector2(0f, -160f);
        titleRect.sizeDelta = new Vector2(1400f, 120f);

        // Бары прогрессии: персонаж → игрок, ниже центра
        characterFill = CreateProgressBar(canvasGO.transform, "Bar_Character", font,
            "Прогрессия персонажа", new Vector2(0f, -60f));
        playerFill = CreateProgressBar(canvasGO.transform, "Bar_Player", font,
            "Прогрессия игрока", new Vector2(0f, -160f));

        built = true;
    }

    /// <summary>Создаёт подпись + трек + заполнение. Возвращает Image заполнения (для Об.90).</summary>
    private Image CreateProgressBar(Transform parent, string name, Font font,
        string label, Vector2 offsetFromCenter)
    {
        // Контейнер, центрированный по экрану
        var containerGO = new GameObject(name);
        containerGO.transform.SetParent(parent, false);
        var containerRect = containerGO.AddComponent<RectTransform>();
        containerRect.anchorMin = new Vector2(0.5f, 0.5f);
        containerRect.anchorMax = new Vector2(0.5f, 0.5f);
        containerRect.pivot = new Vector2(0.5f, 1f);
        containerRect.anchoredPosition = offsetFromCenter;
        containerRect.sizeDelta = new Vector2(barWidth, barHeight + 44f);

        // Подпись над баром
        var labelGO = new GameObject(name + "_Label");
        labelGO.transform.SetParent(containerGO.transform, false);
        var labelText = labelGO.AddComponent<Text>();
        labelText.font = font;
        labelText.fontSize = 28;
        labelText.fontStyle = FontStyle.Bold;
        labelText.alignment = TextAnchor.MiddleLeft;
        labelText.color = labelColor;
        labelText.raycastTarget = false;
        labelText.text = label;
        var labelRect = labelText.rectTransform;
        labelRect.anchorMin = new Vector2(0f, 1f);
        labelRect.anchorMax = new Vector2(1f, 1f);
        labelRect.pivot = new Vector2(0f, 0f);
        labelRect.anchoredPosition = new Vector2(0f, 0f);
        labelRect.sizeDelta = new Vector2(0f, 40f);

        // Трек (серый фон бара)
        var trackGO = new GameObject(name + "_Track");
        trackGO.transform.SetParent(containerGO.transform, false);
        var track = trackGO.AddComponent<Image>();
        track.color = trackColor;
        track.raycastTarget = false;
        var trackRect = track.rectTransform;
        trackRect.anchorMin = new Vector2(0f, 0f);
        trackRect.anchorMax = new Vector2(1f, 0f);
        trackRect.pivot = new Vector2(0f, 0f);
        trackRect.anchoredPosition = Vector2.zero;
        trackRect.sizeDelta = new Vector2(0f, barHeight);

        // Заполнение (пока 0 — заглушка до Об.90)
        var fillGO = new GameObject(name + "_Fill");
        fillGO.transform.SetParent(trackGO.transform, false);
        var fill = fillGO.AddComponent<Image>();
        fill.color = fillColor;
        fill.raycastTarget = false;
        var fillRect = fill.rectTransform;
        fillRect.anchorMin = new Vector2(0f, 0f);
        fillRect.anchorMax = new Vector2(0f, 1f);
        fillRect.pivot = new Vector2(0f, 0f);
        fillRect.anchoredPosition = Vector2.zero;
        fillRect.sizeDelta = new Vector2(0f, 0f);

        return fill;
    }
}
