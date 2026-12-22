using UnityEngine;
using UnityEngine.UI;

/// <summary>
/// ОБНОВЛЕНИЕ 90: меню выбора атрибута по макету progachka.png.
/// Заголовок «Выберите повышение атрибута, количество очков (N)»; 6 атрибутов в ДВЕ колонки
/// (левая: Сила, Живучесть, Выносливость; правая: Ловкость, Мудрость, Сила воли — порядок
/// AttrNames из HeroLevelAttributeRoller); у каждого — число и чёрная кнопка «+».
/// Выбор ВРУЧНОЙ, НЕ рандом. Фона-кнопок закрытия нет (как на макете): когда очки кончились,
/// меню закрывается само и снова виден end-экран.
/// Строится кодом, самобутстрап — вешать в сцену ничего не нужно.
/// </summary>
public class AttributeMenuUI : MonoBehaviour
{
    public static AttributeMenuUI Instance { get; private set; }

    [Header("Палитра империи")]
    public Color backgroundColor = new Color32(0xEF, 0xEF, 0xE9, 0xFF); // #EFEFE9
    public Color textColor = new Color32(0x2A, 0x2E, 0x3D, 0xFF);       // #2A2E3D
    public Color buttonColor = new Color32(0x2A, 0x2E, 0x3D, 0xFF);     // #2A2E3D
    public Color buttonText = new Color32(0xEF, 0xEF, 0xE9, 0xFF);      // #EFEFE9

    [Header("Размеры (референс 1920×1080)")]
    public float buttonSize = 80f;
    public float rowWidth = 560f;
    public float rowHeight = 90f;
    public float rowSpacing = 46f;
    public float columnOffsetX = 300f; // смещение колонок от центра

    private Canvas rootCanvas;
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
        Debug.Log($"{LogPrefix} Меню атрибутов открыто: очков на распределение — {points}");
    }

    /// <summary>Скрыть меню (end-экран под ним снова виден).</summary>
    public void Hide()
    {
        if (rootCanvas != null) rootCanvas.gameObject.SetActive(false);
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

        Font font = Resources.GetBuiltinResource(typeof(Font), "LegacyRuntime.ttf") as Font;

        // Светлый фон на весь экран (как на макете) — заодно блокирует клики в игру под меню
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

        // Сетка 2×3: левая колонка (Сила, Живучесть, Выносливость), правая (Ловкость, Мудрость, Сила воли)
        for (int row = 0; row < 3; row++)
        {
            float y = -260f - row * (rowHeight + rowSpacing);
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

        // Имя атрибута + число (тёмный текст на светлом фоне)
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

        // Чёрная кнопка «+» (Image #2A2E3D + текст «+»)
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
