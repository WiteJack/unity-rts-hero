using UnityEngine;
using UnityEngine.UI;
using System.Collections;

/// <summary>
/// ОБНОВЛЕНИЕ 89 (+ правка по макету endKatka.png): end-экран.
/// Композиция как на макете: ДВЕ горизонтальные линии во всю ширину экрана
/// (верхняя ~15% и нижняя ~46% высоты), весь контент — по центру между ними,
/// а ВНУТРИ линий затемнение (полупрозрачная тёмная полоса #2A2E3D).
/// Снаружи полос игра остаётся видимой (сплошной светлый фон убран).
/// Показывается один раз при победе (истечение таймера MatchTimer):
///   - заголовок «ВЫ ПРОДЕРЖАЛИСЬ ДОСТАТОЧНО»;
///   - два прогресс-бара «Прогрессия персонажа» и «Прогрессия игрока».
/// Пока бары декоративные (0%) — реальное начисление мета-прокачки
/// выполняет MetaProgression (Об.90) через SetProgressionBars(); текст значения на баре
/// («N / M») — дополнение сверх макета, для наглядности теста.
/// Экран строится кодом, создаётся сам (вешать в сцену ничего не нужно).
/// </summary>
public class EndOfRunScreen : MonoBehaviour
{
    [Header("ОБНОВЛЕНИЕ 89: полоса между линиями (макет endKatka)")]
    [Tooltip("Нижняя граница полосы — доля высоты экрана ОТ НИЗА (0.15 = линия на 15% высоты снизу)")]
    public float bandTop = 0.15f;

    [Tooltip("Верхняя граница полосы — доля высоты экрана ОТ НИЗА (0.46 = линия на 46% высоты снизу)")]
    public float bandBottom = 0.46f;

    [Tooltip("Затемнение ВНУТРИ линий (полупрозрачный тёмный цвет, палитра империи)")]
    public Color bandColor = new Color32(0x2A, 0x2E, 0x3D, 0x9E); // #2A2E3D ~62%

    [Tooltip("Цвет линий (тонкие, во всю ширину)")]
    public Color lineColor = new Color32(0x2A, 0x2E, 0x3D, 0xFF); // #2A2E3D

    [Tooltip("Толщина линий в пикселях (референс 1080)")]
    public float lineThickness = 5f;

    [Header("Текст и бары")]
    [Tooltip("Заголовок и подписи — светлые, т.к. внутри линий затемнение")]
    public Color titleColor = new Color32(0xEF, 0xEF, 0xE9, 0xFF); // #EFEFE9
    public Color labelColor = new Color32(0xEF, 0xEF, 0xE9, 0xFF); // #EFEFE9
    public Color trackColor = new Color32(0xD2, 0xD7, 0xDF, 0xFF); // #D2D7DF — трек бара
    public Color fillColor = new Color32(0x1A, 0x3B, 0x8B, 0xFF);  // #1A3B8B — заполнение

    [Header("Размеры (референс 1920×1080)")]
    public float barWidth = 520f;
    public float barHeight = 30f;

    [Header("ОБНОВЛЕНИЕ 90 (правка владельца №3): анимация баров")]
    [Tooltip("Длительность ПОЛНОГО закрашивания полоски (один мет-уровень), секунд; частичный сегмент — пропорционально расстоянию")]
    public float barSegmentDuration = 0.4f;

    private Canvas rootCanvas;
    private bool built;
    private bool shown;
    private Image characterFill; // ОБНОВЛЕНИЕ 90: сюда подключим реальную прогрессию персонажа
    private Image playerFill;    // ОБНОВЛЕНИЕ 90: сюда подключим реальную прогрессию игрока
    private Text characterValue; // ОБНОВЛЕНИЕ 90: текст значения на баре персонажа («N / M»)
    private Text playerValue;    // ОБНОВЛЕНИЕ 90: текст значения на баре игрока («N / M»)
    private Text characterLabel; // ОБНОВЛЕНИЕ 90 (правка владельца): подпись бара персонажа («... ур N»)
    private Text playerLabel;    // ОБНОВЛЕНИЕ 90 (правка владельца): подпись бара игрока («... ур M»)

    public static EndOfRunScreen Instance { get; private set; }

    // ПРАВКА ВЛАДЕЛЬЦА №3 (Об.90): false, пока идёт анимация заполнения баров прогрессии.
    // MetaProgression ждёт этого флага (+ паузу), прежде чем открыть меню атрибутов.
    public static bool ProgressionAnimationDone = true;
    private int runningAnims; // сколько корутин анимации ещё работает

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

        canvasGO.AddComponent<GraphicRaycaster>();

        Font font = Resources.GetBuiltinResource(typeof(Font), "LegacyRuntime.ttf") as Font;

        // Невидимый блокер на весь экран: клики не проходят в игру под экраном
        var blockerGO = new GameObject("ClickBlocker");
        blockerGO.transform.SetParent(canvasGO.transform, false);
        var blocker = blockerGO.AddComponent<Image>();
        blocker.color = new Color(0f, 0f, 0f, 0f);
        blocker.raycastTarget = true;
        var blockerRect = blocker.rectTransform;
        blockerRect.anchorMin = Vector2.zero;
        blockerRect.anchorMax = Vector2.one;
        blockerRect.offsetMin = Vector2.zero;
        blockerRect.offsetMax = Vector2.zero;

        // Полоса между линиями: затемнение, игра за её пределами остаётся видимой.
        // Положение утверждено владельцем: полоса в НИЖНЕЙ части экрана.
        // В Unity якорь y=0 — это низ, поэтому bandTop=0.15/bandBottom=0.46 дают полосу от ~15% до ~46% высоты СНИЗУ.
        var bandGO = new GameObject("Band");
        bandGO.transform.SetParent(canvasGO.transform, false);
        var band = bandGO.AddComponent<Image>();
        band.color = bandColor;
        band.raycastTarget = false; // клики уже ловит блокер
        var bandRect = band.rectTransform;
        bandRect.anchorMin = new Vector2(0f, bandTop);
        bandRect.anchorMax = new Vector2(1f, bandBottom);
        bandRect.offsetMin = Vector2.zero;
        bandRect.offsetMax = Vector2.zero;

        // Верхняя линия — во всю ширину
        var lineTopGO = new GameObject("Line_Top");
        lineTopGO.transform.SetParent(bandGO.transform, false);
        var lineTop = lineTopGO.AddComponent<Image>();
        lineTop.color = lineColor;
        lineTop.raycastTarget = false;
        var lineTopRect = lineTop.rectTransform;
        lineTopRect.anchorMin = new Vector2(0f, 1f);
        lineTopRect.anchorMax = new Vector2(1f, 1f);
        lineTopRect.pivot = new Vector2(0.5f, 1f);
        lineTopRect.anchoredPosition = Vector2.zero;
        lineTopRect.sizeDelta = new Vector2(0f, lineThickness);

        // Нижняя линия — во всю ширину
        var lineBotGO = new GameObject("Line_Bottom");
        lineBotGO.transform.SetParent(bandGO.transform, false);
        var lineBot = lineBotGO.AddComponent<Image>();
        lineBot.color = lineColor;
        lineBot.raycastTarget = false;
        var lineBotRect = lineBot.rectTransform;
        lineBotRect.anchorMin = new Vector2(0f, 0f);
        lineBotRect.anchorMax = new Vector2(1f, 0f);
        lineBotRect.pivot = new Vector2(0.5f, 0f);
        lineBotRect.anchoredPosition = Vector2.zero;
        lineBotRect.sizeDelta = new Vector2(0f, lineThickness);

        // Заголовок «ВЫ ПРОДЕРЖАЛИСЬ ДОСТАТОЧНО» — верхняя часть полосы, по центру
        var titleGO = new GameObject("Title");
        titleGO.transform.SetParent(bandGO.transform, false);
        var title = titleGO.AddComponent<Text>();
        title.font = font;
        title.fontSize = 56;
        title.fontStyle = FontStyle.Bold;
        title.alignment = TextAnchor.UpperCenter;
        title.color = titleColor;
        title.raycastTarget = false;
        title.text = "ВЫ ПРОДЕРЖАЛИСЬ ДОСТАТОЧНО";
        var titleRect = title.rectTransform;
        titleRect.anchorMin = new Vector2(0.5f, 1f);
        titleRect.anchorMax = new Vector2(0.5f, 1f);
        titleRect.pivot = new Vector2(0.5f, 1f);
        titleRect.anchoredPosition = new Vector2(0f, -50f);
        titleRect.sizeDelta = new Vector2(1400f, 80f);

        // Бары прогрессии: персонаж → игрок, по центру полосы (без наезда на заголовок и друг на друга)
        characterFill = CreateProgressBar(bandGO.transform, "Bar_Character", font,
            "Прогрессия персонажа", new Vector2(0f, 12f), out characterValue, out characterLabel);
        playerFill = CreateProgressBar(bandGO.transform, "Bar_Player", font,
            "Прогрессия игрока", new Vector2(0f, -68f), out playerValue, out playerLabel);

        built = true;
    }

    /// <summary>Создаёт подпись + трек + заполнение + текст значения. Возвращает Image заполнения, Text значения и Text подписи (для Об.90).</summary>
    private Image CreateProgressBar(Transform parent, string name, Font font,
        string label, Vector2 offsetFromBandCenter, out Text valueText, out Text labelText)
    {
        // Контейнер, центрированный по полосе
        var containerGO = new GameObject(name);
        containerGO.transform.SetParent(parent, false);
        var containerRect = containerGO.AddComponent<RectTransform>();
        containerRect.anchorMin = new Vector2(0.5f, 0.5f);
        containerRect.anchorMax = new Vector2(0.5f, 0.5f);
        containerRect.pivot = new Vector2(0.5f, 1f);
        containerRect.anchoredPosition = offsetFromBandCenter;
        containerRect.sizeDelta = new Vector2(barWidth, barHeight + 44f);

        // Подпись над баром
        var labelGO = new GameObject(name + "_Label");
        labelGO.transform.SetParent(containerGO.transform, false);
        labelText = labelGO.AddComponent<Text>(); // сразу в out-параметр (Об.90, правка владельца: подпись обновляемая)
        labelText.font = font;
        labelText.fontSize = 24;
        labelText.fontStyle = FontStyle.Bold;
        labelText.alignment = TextAnchor.MiddleLeft;
        labelText.color = labelColor;
        labelText.raycastTarget = false;
        labelText.text = label;
        var labelRect = labelText.rectTransform;
        labelRect.anchorMin = new Vector2(0f, 1f);
        labelRect.anchorMax = new Vector2(1f, 1f);
        labelRect.pivot = new Vector2(0f, 1f); // верх подписи прижат к верху контейнера — подпись ВНУТРИ, ровно над баром
        labelRect.anchoredPosition = new Vector2(0f, 0f);
        labelRect.sizeDelta = new Vector2(0f, 38f);

        // Трек (светлый фон бара)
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

        // ОБНОВЛЕНИЕ 90: текст значения на баре («N / M») — мелкий тёмный, по центру трека.
        // Дополнение сверх макета endKatka.png (для наглядности теста) — можно убрать безболезненно.
        var valueGO = new GameObject(name + "_Value");
        valueGO.transform.SetParent(trackGO.transform, false);
        valueText = valueGO.AddComponent<Text>();
        valueText.font = font;
        valueText.fontSize = 18;
        valueText.fontStyle = FontStyle.Bold;
        valueText.alignment = TextAnchor.MiddleCenter;
        valueText.color = new Color32(0x2A, 0x2E, 0x3D, 0xFF); // #2A2E3D
        valueText.raycastTarget = false;
        valueText.text = "";
        var valueRect = valueText.rectTransform;
        valueRect.anchorMin = new Vector2(0f, 0f);
        valueRect.anchorMax = new Vector2(1f, 1f);
        valueRect.offsetMin = Vector2.zero;
        valueRect.offsetMax = Vector2.zero;

        return fill;
    }

    /// <summary>
    /// ОБНОВЛЕНИЕ 90: заполнить бары реальной метой-прогрессией (вызывает MetaProgression при победе).
    /// Доли 0..1; подписи — с мет-уровнем («Прогрессия персонажа ур N», правка владельца);
    /// value-строки вида «N / M» (опыт / стоимость следующего мет-уровня).
    /// </summary>
    public void SetProgressionBars(float characterFraction, string characterLabelText, string characterValue,
        float playerFraction, string playerLabelText, string playerValue)
    {
        EnsureCanvas();
        if (characterFill != null)
            characterFill.rectTransform.sizeDelta = new Vector2(barWidth * Mathf.Clamp01(characterFraction), 0f);
        if (playerFill != null)
            playerFill.rectTransform.sizeDelta = new Vector2(barWidth * Mathf.Clamp01(playerFraction), 0f);
        if (this.characterValue != null) this.characterValue.text = characterValue ?? "";
        if (this.playerValue != null) this.playerValue.text = playerValue ?? "";
        if (characterLabel != null && !string.IsNullOrEmpty(characterLabelText)) characterLabel.text = characterLabelText;
        if (playerLabel != null && !string.IsNullOrEmpty(playerLabelText)) playerLabel.text = playerLabelText;
        Debug.Log($"[ЭКРАН-КОНЦА] Бары прогрессии обновлены: персонаж {characterFraction:P0}, игрок {playerFraction:P0}");
    }

    /// <summary>
    /// ОБНОВЛЕНИЕ 90 (правка владельца №3): АНИМАЦИЯ заполнения баров прогрессии.
    /// Полоска закрашивается плавно; если за катку куплено несколько мет-уровней —
    /// закрашивается НЕСКОЛЬКО РАЗ (до 100%, сброс на 0, снова) — один цикл на каждый
    /// купленный уровень, в конце — финальный остаток. Уровень в подписи («... ур N»)
    /// тикает ДИНАМИЧЕСКИ после каждого полного закрашивания. Работает при timeScale=0
    /// (движение по Time.unscaledDeltaTime). labelOf(уровень) собирает текст подписи,
    /// например ур => $"Прогрессия персонажа ур {ур}". Мгновенный вариант — SetProgressionBars.
    /// </summary>
    public void AnimateProgression(
        float characterStartFraction, int characterLevelsBought, float characterEndFraction,
        int characterStartLevel, System.Func<int, string> characterLabelOf, string characterValueText,
        float playerStartFraction, int playerLevelsBought, float playerEndFraction,
        int playerStartLevel, System.Func<int, string> playerLabelOf, string playerValueText)
    {
        EnsureCanvas();
        // Подписи стартуют с НАЧАЛЬНЫХ уровней — дальше их тикают корутины
        if (characterLabel != null && characterLabelOf != null)
            characterLabel.text = characterLabelOf(characterStartLevel);
        if (playerLabel != null && playerLabelOf != null)
            playerLabel.text = playerLabelOf(playerStartLevel);
        if (characterValue != null) characterValue.text = characterValueText ?? "";
        if (playerValue != null) playerValue.text = playerValueText ?? "";
        Debug.Log($"[ЭКРАН-КОНЦА] Анимация прогрессии: персонаж +{characterLevelsBought} мет-ур ({characterStartFraction:P0} → {characterEndFraction:P0}), игрок +{playerLevelsBought} мет-ур ({playerStartFraction:P0} → {playerEndFraction:P0})");

        ProgressionAnimationDone = false;
        runningAnims = 2;
        StartCoroutine(AnimateBarRoutine(characterFill, characterLabel, characterStartFraction,
            characterLevelsBought, characterEndFraction, characterStartLevel, characterLabelOf));
        StartCoroutine(AnimateBarRoutine(playerFill, playerLabel, playerStartFraction,
            playerLevelsBought, playerEndFraction, playerStartLevel, playerLabelOf));
    }

    /// <summary>Один бар: сегменты полных уровней (каждый с 0 до 100%) + финальный остаток.</summary>
    private IEnumerator AnimateBarRoutine(Image fill, Text label, float startFraction, int levelsBought,
        float endFraction, int startLevel, System.Func<int, string> labelOf)
    {
        try
        {
            if (fill != null)
            {
                if (levelsBought > 0)
                {
                    // Первый сегмент: от стартовой доли до 100% — это первый купленный уровень
                    yield return AnimateSegment(fill, startFraction, 1f);
                    if (label != null && labelOf != null) label.text = labelOf(startLevel + 1);
                    // Остальные купленные уровни: сброс на 0 и снова до 100% (по циклу на уровень)
                    for (int i = 2; i <= levelsBought; i++)
                    {
                        SetFillFraction(fill, 0f);
                        yield return AnimateSegment(fill, 0f, 1f);
                        if (label != null && labelOf != null) label.text = labelOf(startLevel + i);
                    }
                    // Финальный остаток опыта после последнего полного закрашивания
                    SetFillFraction(fill, 0f);
                    yield return AnimateSegment(fill, 0f, endFraction);
                }
                else
                {
                    // Уровней не куплено — просто плавно дотягиваем от стартовой доли к конечной
                    yield return AnimateSegment(fill, startFraction, endFraction);
                }
            }
        }
        finally
        {
            runningAnims--;
            if (runningAnims <= 0) ProgressionAnimationDone = true;
        }
    }

    /// <summary>Плавно закрасить сегмент от from к to (доли 0..1); длительность пропорциональна расстоянию.</summary>
    private IEnumerator AnimateSegment(Image fill, float from, float to)
    {
        float duration = Mathf.Max(0.05f, barSegmentDuration * Mathf.Abs(to - from));
        float t = 0f;
        SetFillFraction(fill, from);
        while (t < duration)
        {
            t += Time.unscaledDeltaTime; // после победы timeScale=0 — идём по РЕАЛЬНОМУ времени
            SetFillFraction(fill, Mathf.Lerp(from, to, Mathf.Clamp01(t / duration)));
            yield return null;
        }
        SetFillFraction(fill, to);
    }

    /// <summary>Установить заполнение бара долей 0..1.</summary>
    private void SetFillFraction(Image fill, float fraction)
    {
        if (fill != null)
            fill.rectTransform.sizeDelta = new Vector2(barWidth * Mathf.Clamp01(fraction), 0f);
    }
}
