using UnityEngine;
using UnityEngine.UI;
using System.Collections;

/// <summary>
/// ОБНОВЛЕНИЕ 90: меню выбора атрибута по макету progachka.png.
/// Заголовок «Выберите повышение атрибута, количество очков (N)»; 6 атрибутов в ДВЕ колонки
/// (левая: Сила, Живучесть, Выносливость; правая: Ловкость, Мудрость, Сила воли — порядок
/// AttrNames из HeroLevelAttributeRoller); у каждого — число и чёрная кнопка «+».
/// Выбор ВРУЧНОЙ, НЕ рандом. Фона-кнопок закрытия нет (как на макете): когда очки кончились,
/// меню закрывается само и снова виден end-экран.
/// Строится кодом, самобутстрап — вешать в сцену ничего не нужно.
/// ПРАВКА ВЛАДЕЛЬЦА №3: стиль ТЁМНЫЙ, как у EndOfRunScreen (фон #2A2E3D, линии #D2D7DF,
/// светлые кнопки «+» — инверсия); меню появляется ПЛАВНО (fade-in ~0.5 с по реальному
/// времени — после победы timeScale=0) на месте end-экрана.
/// </summary>
public class AttributeMenuUI : MonoBehaviour
{
    public static AttributeMenuUI Instance { get; private set; }

    [Header("Палитра империи")]
    public Color backgroundColor = new Color32(0x2A, 0x2E, 0x3D, 0xF2); // #2A2E3D ~95% — тёмный фон, как у end-экрана
    public Color textColor = new Color32(0xEF, 0xEF, 0xE9, 0xFF);       // #EFEFE9 — светлый текст
    public Color buttonColor = new Color32(0xEF, 0xEF, 0xE9, 0xFF);     // #EFEFE9 — светлая кнопка (инверсия)
    public Color buttonText = new Color32(0x2A, 0x2E, 0x3D, 0xFF);      // #2A2E3D — тёмный «+» на светлой кнопке
    public Color lineColor = new Color32(0xD2, 0xD7, 0xDF, 0xFF);       // #D2D7DF — линии, как на end-экране
    public float lineThickness = 5f;                                    // толщина линий (как на end-экране)

    [Header("Размеры (референс 1920×1080)")]
    public float buttonSize = 80f;
    public float rowWidth = 560f;
    public float rowHeight = 90f;
    public float rowSpacing = 46f;
    public float columnOffsetX = 300f; // смещение колонок от центра

    private Canvas rootCanvas;
    private CanvasGroup canvasGroup; // ПРАВКА №3: плавное появление меню (fade-in)
    private Coroutine fadeRoutine;
    private bool built;
    private Text titleText;
    private readonly Text[] valueTexts = new Text[6];
    private readonly UnityEngine.UI.Button[] plusButtons = new UnityEngine.UI.Button[6];

    private const string LogPrefix = "[АТРИБУТЫ]";
    private static readonly string[] AttrNames = { "Сила", "Живучесть", "Выносливость", "Ловкость", "Мудрость", "Сила воли" };
    // Сетка макета: левая колонка — индексы 0,1,2; правая — 3,4,5
    private static readonly int[] LeftColumn = { 0, 1, 2 };
    private static readonly int[] RightColumn = { 3, 4, 5 };

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
if (SceneKind.IsMenuScene) return; // в сцене меню игровые UI не создаём (ОБНОВЛЕНИЕ 92)
        if (Instance != null) return;
        var go = new GameObject("AttributeMenuUI (авто)");
        go.AddComponent<AttributeMenuUI>();
        DontDestroyOnLoad(go);
    }

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;
        EnsureCanvas();
        rootCanvas.gameObject.SetActive(false); // скрыто, пока нет очков на распределение
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    /// <summary>Показать меню для текущего героя (вызывает MetaProgression, если есть очки).</summary>
    public void ShowMenuForCurrentHero()
    {
        int points = MetaProgression.Instance != null ? MetaProgression.Instance.GetUnspentPoints() : 0;
        if (points <= 0)
        {
            Debug.Log($"{LogPrefix} Меню не показано: нет нераспределённых очков (причина: очков 0)");
            return;
        }
        EnsureCanvas();
        Refresh();
        rootCanvas.gameObject.SetActive(true);

        // ПРАВКА №3: меню появляется ПЛАВНО (fade-in ~0.5 с по реальному времени, timeScale=0)
        if (fadeRoutine != null) StopCoroutine(fadeRoutine);
        if (canvasGroup != null)
        {
            canvasGroup.alpha = 0f;
            canvasGroup.blocksRaycasts = false; // клики примем после конца fade
            fadeRoutine = StartCoroutine(FadeInRoutine());
        }
        Debug.Log($"{LogPrefix} Меню атрибутов открыто (плавное появление): очков на распределение — {points}");
    }

    /// <summary>Скрыть меню (end-экран под ним снова виден).</summary>
    public void Hide()
    {
        if (fadeRoutine != null) { StopCoroutine(fadeRoutine); fadeRoutine = null; }
        if (rootCanvas != null) rootCanvas.gameObject.SetActive(false);
    }

    /// <summary>ПРАВКА №3: плавное появление меню (alpha 0 → 1 за ~0.5 с по РЕАЛЬНОМУ времени).</summary>
    private IEnumerator FadeInRoutine()
    {
        const float duration = 0.5f;
        float t = 0f;
        while (t < duration)
        {
            t += Time.unscaledDeltaTime; // после победы timeScale=0 — идём по реальному времени
            if (canvasGroup != null) canvasGroup.alpha = Mathf.Clamp01(t / duration);
            yield return null;
        }
        if (canvasGroup != null)
        {
            canvasGroup.alpha = 1f;
            canvasGroup.blocksRaycasts = true; // меню готово принимать клики
        }
        fadeRoutine = null;
    }

    private void EnsureCanvas()
    {
        if (built && rootCanvas != null) return;

        var canvasGO = new GameObject("AttributeMenu_Canvas");
        canvasGO.transform.SetParent(transform, false);

        rootCanvas = canvasGO.AddComponent<Canvas>();
        rootCanvas.renderMode = RenderMode.ScreenSpaceOverlay;
        rootCanvas.sortingOrder = 1200; // НАД end-экраном (1000)

        var scaler = canvasGO.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;

        canvasGO.AddComponent<GraphicRaycaster>();

        // ПРАВКА №3: CanvasGroup для плавного появления (alpha 0 → 1) — по реальному времени
        canvasGroup = canvasGO.AddComponent<CanvasGroup>();
        canvasGroup.alpha = 0f;
        canvasGroup.blocksRaycasts = false;

        Font font = Resources.GetBuiltinResource(typeof(Font), "LegacyRuntime.ttf") as Font;

        // Тёмный фон на весь экран (стиль end-экрана, правка №3) — заодно блокирует клики в игру под меню
        var bgGO = new GameObject("Background");
        bgGO.transform.SetParent(canvasGO.transform, false);
        var bg = bgGO.AddComponent<Image>();
        bg.color = backgroundColor;
        bg.raycastTarget = true;
        var bgRect = bg.rectTransform;
        bgRect.anchorMin = Vector2.zero;
        bgRect.anchorMax = Vector2.one;
        bgRect.offsetMin = Vector2.zero;
        bgRect.offsetMax = Vector2.zero;

        // Заголовок «Выберите повышение атрибута, количество очков (N)»
        var titleGO = new GameObject("Title");
        titleGO.transform.SetParent(canvasGO.transform, false);
        titleText = titleGO.AddComponent<Text>();
        titleText.font = font;
        titleText.fontSize = 44;
        titleText.fontStyle = FontStyle.Bold;
        titleText.alignment = TextAnchor.UpperCenter;
        titleText.color = textColor;
        titleText.raycastTarget = false;
        var titleRect = titleText.rectTransform;
        titleRect.anchorMin = new Vector2(0.5f, 1f);
        titleRect.anchorMax = new Vector2(0.5f, 1f);
        titleRect.pivot = new Vector2(0.5f, 1f);
        titleRect.anchoredPosition = new Vector2(0f, -70f);
        titleRect.sizeDelta = new Vector2(1500f, 120f);

        // ПРАВКА №3: две горизонтальные линии во всю ширину — как на end-экране
        var lineTopGO = new GameObject("Line_Top");
        lineTopGO.transform.SetParent(canvasGO.transform, false);
        var lineTop = lineTopGO.AddComponent<Image>();
        lineTop.color = lineColor;
        lineTop.raycastTarget = false;
        var lineTopRect = lineTop.rectTransform;
        lineTopRect.anchorMin = new Vector2(0f, 1f);
        lineTopRect.anchorMax = new Vector2(1f, 1f);
        lineTopRect.pivot = new Vector2(0.5f, 1f);
        lineTopRect.anchoredPosition = new Vector2(0f, -240f);
        lineTopRect.sizeDelta = new Vector2(0f, lineThickness);

        var lineBottomGO = new GameObject("Line_Bottom");
        lineBottomGO.transform.SetParent(canvasGO.transform, false);
        var lineBottom = lineBottomGO.AddComponent<Image>();
        lineBottom.color = lineColor;
        lineBottom.raycastTarget = false;
        var lineBottomRect = lineBottom.rectTransform;
        lineBottomRect.anchorMin = new Vector2(0f, 0f);
        lineBottomRect.anchorMax = new Vector2(1f, 0f);
        lineBottomRect.pivot = new Vector2(0.5f, 0f);
        lineBottomRect.anchoredPosition = new Vector2(0f, 120f);
        lineBottomRect.sizeDelta = new Vector2(0f, lineThickness);

        // Сетка 2×3: левая колонка (Сила, Живучесть, Выносливость), правая (Ловкость, Мудрость, Сила воли)
        for (int row = 0; row < 3; row++)
        {
            float y = -320f - row * (rowHeight + rowSpacing); // ПРАВКА №3: ниже — освобождаем место линии (-240)
            BuildRow(canvasGO.transform, font, LeftColumn[row], new Vector2(-columnOffsetX, y));
            BuildRow(canvasGO.transform, font, RightColumn[row], new Vector2(columnOffsetX, y));
        }

        built = true;
    }

    private void BuildRow(Transform parent, Font font, int attrIndex, Vector2 position)
    {
        var rowGO = new GameObject("Row_" + AttrNames[attrIndex]);
        rowGO.transform.SetParent(parent, false);
        var rowRect = rowGO.AddComponent<RectTransform>();
        rowRect.anchorMin = new Vector2(0.5f, 1f);
        rowRect.anchorMax = new Vector2(0.5f, 1f);
        rowRect.pivot = new Vector2(0.5f, 1f);
        rowRect.anchoredPosition = position;
        rowRect.sizeDelta = new Vector2(rowWidth, rowHeight);

        // Имя атрибута + число (светлый текст на тёмном фоне — правка №3)
        var nameGO = new GameObject("Name");
        nameGO.transform.SetParent(rowGO.transform, false);
        var nameText = nameGO.AddComponent<Text>();
        nameText.font = font;
        nameText.fontSize = 34;
        nameText.fontStyle = FontStyle.Bold;
        nameText.alignment = TextAnchor.MiddleLeft;
        nameText.color = textColor;
        nameText.raycastTarget = false;
        nameText.text = AttrNames[attrIndex];
        var nameRect = nameText.rectTransform;
        nameRect.anchorMin = new Vector2(0f, 0f);
        nameRect.anchorMax = new Vector2(1f, 1f);
        nameRect.offsetMin = new Vector2(0f, 0f);
        nameRect.offsetMax = new Vector2(-buttonSize - 150f, 0f); // справа место под число и кнопку

        // Число (текущее значение атрибута героя)
        var valueGO = new GameObject("Value");
        valueGO.transform.SetParent(rowGO.transform, false);
        var value = valueGO.AddComponent<Text>();
        value.font = font;
        value.fontSize = 34;
        value.alignment = TextAnchor.MiddleRight;
        value.color = textColor;
        value.raycastTarget = false;
        var valueRect = value.rectTransform;
        valueRect.anchorMin = new Vector2(1f, 0f);
        valueRect.anchorMax = new Vector2(1f, 1f);
        valueRect.pivot = new Vector2(1f, 0.5f);
        valueRect.anchoredPosition = new Vector2(-buttonSize - 18f, 0f);
        valueRect.sizeDelta = new Vector2(120f, rowHeight);
        valueTexts[attrIndex] = value;

        // Светлая кнопка «+» (Image #EFEFE9 + тёмный текст «+» — инверсия, правка №3)
        var btnGO = new GameObject("PlusButton");
        btnGO.transform.SetParent(rowGO.transform, false);
        var btnImage = btnGO.AddComponent<Image>();
        btnImage.color = buttonColor;
        var button = btnGO.AddComponent<UnityEngine.UI.Button>();
        button.targetGraphic = btnImage;
        var btnRect = btnImage.rectTransform;
        btnRect.anchorMin = new Vector2(1f, 0.5f);
        btnRect.anchorMax = new Vector2(1f, 0.5f);
        btnRect.pivot = new Vector2(1f, 0.5f);
        btnRect.anchoredPosition = Vector2.zero;
        btnRect.sizeDelta = new Vector2(buttonSize, buttonSize);

        var btnLabelGO = new GameObject("PlusLabel");
        btnLabelGO.transform.SetParent(btnGO.transform, false);
        var btnLabel = btnLabelGO.AddComponent<Text>();
        btnLabel.font = font;
        btnLabel.fontSize = 44;
        btnLabel.fontStyle = FontStyle.Bold;
        btnLabel.alignment = TextAnchor.MiddleCenter;
        btnLabel.color = buttonText;
        btnLabel.raycastTarget = false;
        btnLabel.text = "+";
        var btnLabelRect = btnLabel.rectTransform;
        btnLabelRect.anchorMin = Vector2.zero;
        btnLabelRect.anchorMax = Vector2.one;
        btnLabelRect.offsetMin = Vector2.zero;
        btnLabelRect.offsetMax = Vector2.zero;

        int capturedIndex = attrIndex; // замыкание для onClick
        button.onClick.AddListener(() => OnPlusClicked(capturedIndex));
        plusButtons[attrIndex] = button;
    }

    private void OnPlusClicked(int attrIndex)
    {
        if (MetaProgression.Instance == null) return;
        if (!MetaProgression.Instance.SpendAttributePoint(attrIndex)) return;

        int points = MetaProgression.Instance.GetUnspentPoints();
        if (points <= 0)
        {
            // Очки кончились — меню закрывается само, end-экран снова виден
            Debug.Log($"{LogPrefix} Все очки распределены — меню закрывается");
            Hide();
        }
        else
        {
            Refresh();
        }
    }

    /// <summary>Обновить заголовок (количество очков) и значения атрибутов героя.</summary>
    private void Refresh()
    {
        int points = MetaProgression.Instance != null ? MetaProgression.Instance.GetUnspentPoints() : 0;
        if (titleText != null)
            titleText.text = $"Выберите повышение атрибута, количество очков ({points})";

        // ПРАВКА ВЛАДЕЛЬЦА (Об.90): показываем ИЗНАЧАЛЬНЫЕ характеристики (база префаба)
        // + мета-очки — то, с чем герой СТАРТУЕТ катку. НЕ итоговые значения (там снаряжение,
        // навыки и случайные роллы — из-за них меню показывало 42/72 вместо стартовых).
        var heroStats = UnityEngine.Object.FindFirstObjectByType<HeroStats>();
        if (heroStats == null)
        {
            Debug.LogWarning($"{LogPrefix} Отказ: HeroStats не найден — значения атрибутов показать нечем");
            return;
        }

        int[] meta = MetaProgression.Instance != null ? MetaProgression.Instance.GetCurrentHeroMetaAttributes() : null;
        var equip = heroStats.GetComponent<EquipmentSystem>();
        float[] values;
        if (equip != null)
        {
            float bs, bv, be, ba, bw, bwl;
            equip.GetBaseAttributes(out bs, out bv, out be, out ba, out bw, out bwl);
            float[] baseAttrs = { bs, bv, be, ba, bw, bwl };
            values = new float[6];
            for (int i = 0; i < 6; i++)
                values[i] = baseAttrs[i] + (meta != null ? meta[i] : 0);
        }
        else
        {
            // Запасной путь: EquipmentSystem нет — базы не узнать, показываем текущие итоговые
            Debug.LogWarning($"{LogPrefix} EquipmentSystem не найден — показываю текущие итоговые значения (базу взять неоткуда)");
            values = new float[] { heroStats.strength, heroStats.vitality, heroStats.endurance, heroStats.agility, heroStats.wisdom, heroStats.willpower };
        }

        for (int i = 0; i < 6; i++)
            if (valueTexts[i] != null)
                valueTexts[i].text = Mathf.RoundToInt(values[i]).ToString();
    }
}
