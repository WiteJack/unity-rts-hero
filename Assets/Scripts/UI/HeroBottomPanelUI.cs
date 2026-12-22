using UnityEngine;
using UnityEngine.UI;
using UnityEngine.EventSystems;

/// <summary>
/// НИЖНЯЯ ПАНЕЛЬ ИНТЕРФЕЙСА (Обновление 20): единый КОНТЕЙНЕР в нижней панели —
/// скиллы → атрибуты → уникальный артефакт → уникальный шмот → обычный шмот (слева направо);
/// ХАРАКТЕРИСТИКИ — отдельный бар слева снизу.
/// Вешается на ЛЮБОЙ объект (проще всего на Main Camera, как HeroStatsBarsUI).
///
/// СЛЕВА внизу — КНОПКИ НАВЫКОВ АНДРОНА (5 штук, синие, идут 1 2 3 4 5 слева направо):
///   - иконка (нет картинки — БЕЛАЯ иконка, правило ТЗ),
///   - ЦИФРА АКТИВАЦИИ — уровень навыка "N/5" (у 5-й кнопки — нераспределённые очки),
///   - затемнение перезарядки у активных навыков,
///   - подсказка «качай!» на неизученном навыке (когда его уже можно учить),
///   - ОБНОВЛЕНИЕ 59: вместо «+» — синяя «огранка» (рамка вокруг иконки), когда навык можно прокачать.
///
///   - АТРИБУТЫ (в контейнере после скиллов, Обновления 47–48): ДВЕ колонки по 3 атрибута —
///     левая: Сила, Живучесть, Выносливость; правая: Ловкость, Мудрость, Сила воли;
///     БЕЗ заголовка, читаются прямо из HeroStats ПОСЛЕ всех дельт;
///     при наведении на строку — тултип с описанием эффекта каждого очка
///     (шмот + «+»-очки + уники), обновляются 5 раз/сек;
///   - ХАРАКТЕРИСТИКИ: 9 живых строк вынесены в ОТДЕЛЬНЫЙ БАР слева снизу (HeroCharPanel_Root), 5 раз/сек;
///   - порядок слотов шмота: уникальный артефакт «М» → уникальное снаряжение «Щ» → 6 обычных;
///   ВАЖНО: старый компонент HeroStatsPanel теперь можно ВЫКЛЮЧИТЬ на камере,
///   чтобы характеристики не рисовались дважды.
///
/// Клик по обычному слоту — снять предмет (он падает на пол сундучком).
/// Клик по активному навыку — использовать. Клик по 5-й кнопке — вложить 1 очко характеристик.
///
/// НА ГЕРОЕ должны висеть: AndronSkills (навыки), EquipmentSystem (6 слотов), AndronUniqueEquipment
/// (уники, опционально). Все они добавляются пользователем на префаб героя; панель ищет их сама.
/// Кнопки кликабельны (EventSystem создаётся автоматически); полоски HP/маны/опыта HeroStatsBarsUI
/// продолжают пропускать клики RTS.
/// </summary>
public class HeroBottomPanelUI : MonoBehaviour
{
    [Header("Слоты шмота (в контейнере: ун. артефакт, ун. шмот, 6 обычных)")]
    public float slotSize = 48f;
    public float slotGap = 6f;

    [Header("Кнопки навыков внутри контейнера (1 2 3 4 5, плюсик в конце)")]
    public float skillSize = 52f;
    public float skillGap = 10f;

    [Header("Обновление 20 — отдельный бар ХАРАКТЕРИСТИК слева снизу")]
    [Tooltip("Сдвиг панели характеристик от левого нижнего угла экрана")]
    public Vector2 charPanelOffset = new Vector2(20f, 20f);
    public float rowHeight = 18f;
    public int infoFontSize = 13;

    [Header("Контейнер: скиллы → атрибуты → ун. артефакт → ун. шмот → обычный шмот")]
    [Tooltip("Сдвиг контейнера от левого низа (ставится правее бара характеристик)")]
    public Vector2 containerOffset = new Vector2(270f, 20f);

    /// <summary>Корневой RectTransform полосы (HeroBottomPanel_Root); заполняется в BuildPanel — нужен стекингу других панелей (Обновление 38).</summary>
    public RectTransform RootRect { get; private set; }
    [Tooltip("Зазор между секциями контейнера (скиллы / атрибуты / шмот)")]
    public float sectionGap = 30f;
    public float colWidth = 200f;

    [Header("Цвета")]
    public Color panelBackColor = new Color(0.06f, 0.06f, 0.09f, 0.65f);
    public Color skillBackColor = new Color(0.07f, 0.33f, 0.45f, 0.95f);  // синий навык с мокапа
    public Color slotBackColor = new Color(0.12f, 0.14f, 0.25f, 0.95f);   // обычные слоты
    public Color uniqueSlotBackColor = new Color(0.18f, 0.14f, 0.05f, 0.95f);
    public Color upgradeColor = new Color(1f, 0.65f, 0.1f);               // оранжевый акцент (цифра уровня/очки)
    // ОБНОВЛЕНИЕ 59: синяя «огранка» кнопки навыка = навык можно прокачать (вместо «+»)
    public Color upgradeFrameColor = new Color(0.35f, 0.55f, 1f);
    public Color textColor = Color.white;
    public Color specialSlotColor = new Color(1f, 0.82f, 0.2f);           // золото — уники
    public Color headerColor = new Color(1f, 0.85f, 0.4f);                // заголовки колонок

    private HeroStats hero;
    private HeroExperience heroXP;
    private AndronSkills skills;
    private EquipmentSystem equipment;
    private AndronUniqueEquipment uniques;
    private BattleAI heroAI;
    private UnityEngine.AI.NavMeshAgent heroAgent;
    private float heroSearchTimer;
    private float infoRefreshTimer;
    private float panelRetryTimer; // ОБНОВЛЕНИЕ 85: ретрай BuildPanel, если Canvas появился позже

    private Font font;
    private Image[] slotBottoms;    // тонкая полоска-подсветка внизу слота (цвет тира)
    private Image[] slotIcons;      // иконка предмета (белая, если нет спрайта)
    private Text[]  slotTierTexts;  // "Т1".."Т4" / метки уников

    private SkillButton[] skillButtons;
    private Text[] attrValueTexts;  // ЖИВЫЕ цифры атрибутов (контейнер, после скиллов)
    private Text[] charValueTexts;  // живые цифры характеристик (отдельный бар слева снизу)
    private HeroSkillSet skillSet;      // ОБНОВЛЕНИЕ 42: провайдер скиллов текущего героя (висит на префабе героя)
    private bool skillSetApplied = false; // набор героя уже подсосан в кнопки
    private string heroIconId = "Andron"; // ид героя для папки иконок prefabHeroesPlayer/<id>/icon

    // Обновление 47: атрибуты в ДВУХ колонках по 3. attrValueTexts — единый массив на 6 значений:
    // 0..2 — левая колонка, 3..5 — правая (порядок обновления в RefreshInfo не меняется).
    private static readonly string[] AttrNamesLeft  = { "Сила", "Живучесть", "Выносливость" };
    private static readonly string[] AttrNamesRight = { "Ловкость", "Мудрость", "Сила воли" };

    // Обновление 48: описания для тултипов атрибутов (эффект ОДНОГО очка — по факту кода HeroStats).
    private static readonly string[] AttrTipsLeft =
    {
        "Каждое очко: +5 к урону атаки.",
        "Каждое очко: +25 к максимальному здоровью и +0.1 к защите.",
        "Каждое очко: +0.5 к регену здоровья/сек и +0.1 к защите."
    };
    private static readonly string[] AttrTipsRight =
    {
        "Каждое очко: +0.05 к скорости атаки (ударов/сек).\nИзбыток сверх капа 4.0/сек даёт +0.5% к шансу крита за очко.",
        "Каждое очко: +15 к максимальной мане.",
        "Каждое очко: +0.05 к скорости атаки и +0.5 к регену маны/сек.\nИзбыток скорости атаки сверх капа 4.0/сек даёт +0.5% к шансу крита за очко."
    };
    private static readonly string[] CharNames =
    {
        "Здоровье", "Реген. здоровья", "Атака", "Скор. атаки", "Дальн. атаки",
        "Скор. движения", "Защита", "Мана", "Реген. маны"
    };

    /// <summary>Кнопка навыка: фон, иконка, огранка-рамка, цифра уровня, затемнение перезарядки.</summary>
    private class SkillButton
    {
        public Image bg;
        public Image icon;
        public Text levelText;
        public Text hotkeyText;
        public Image frame; // ОБНОВЛЕНИЕ 59: синяя рамка = навык можно прокачать
        public SkillButtonClick click; // ОБНОВЛЕНИЕ 42: переозначается при подсосе набора героя
        public Image cooldown;
        public Text cooldownText;
        public AndronSkills.SkillId id;
        public string hotkey;
        public RectTransform root;
    }

    // ---------- БЕЛЫЙ СПРАЙТ (по уроку HeroStatsBarsUI: Filled без спрайта не работает) ----------
    private static Sprite _whiteSprite;
    private static Sprite WhiteSprite
    {
        get
        {
            if (_whiteSprite == null)
                _whiteSprite = Sprite.Create(Texture2D.whiteTexture, new Rect(0f, 0f, 4f, 4f),
                    new Vector2(0.5f, 0.5f), 100f);
            return _whiteSprite;
        }
    }

    // ОБНОВЛЕНИЕ 85: самобутстрап. Раньше панель надо было вешать на камеру вручную - если компонента
    // в сцене не было (новая сцена, пересозданная камера), скиллы/характеристики/шмот молча пропадали.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void EnsureExists()
    {
if (SceneKind.IsMenuScene) return; // в сцене меню игровые UI не создаём (ОБНОВЛЕНИЕ 92)
        if (Object.FindFirstObjectByType<HeroBottomPanelUI>() != null) return;
        var go = new GameObject("HeroBottomPanelUI (авто)");
        go.AddComponent<HeroBottomPanelUI>();
        Debug.Log("[НИЖНЯЯ ПАНЕЛЬ] Компонент не найден в сцене - создан автоматически (ОБНОВЛЕНИЕ 85)");
    }

    void Start()
    {
        font = Resources.GetBuiltinResource(typeof(Font), "LegacyRuntime.ttf") as Font;
        EnsureEventSystem();
        BuildPanel();
    }

    void Update()
    {
        // ОБНОВЛЕНИЕ 85: если панель так и не построена (например Canvas появился позже нашего Start) -
        // достраиваем с ретраем, а не молчим до перезапуска сцены
        if (RootRect == null)
        {
            panelRetryTimer -= Time.deltaTime;
            if (panelRetryTimer.CompareTo(0f) != 1)
            {
                panelRetryTimer = 0.5f;
                BuildPanel();
            }
            // ОБНОВЛЕНИЕ 86: панель ещё не построена - массивы кнопок/слотов ещё null,
            // RefreshPanel упал бы с NullReferenceException. Ждём построения.
            if (RootRect == null) return;
        }

        // герой спавнится в рантайме — ищем с ретраем (общий паттерн проекта)
        if (hero == null)
        {
            heroSearchTimer -= Time.deltaTime;
            if (heroSearchTimer <= 0f)
            {
                heroSearchTimer = 0.5f;
                hero = FindAnyObjectByType<HeroStats>();
                if (hero != null)
                {
                    heroXP = hero.GetComponent<HeroExperience>();
                    if (heroXP == null) heroXP = hero.GetComponentInChildren<HeroExperience>();
                    if (heroXP == null) heroXP = FindAnyObjectByType<HeroExperience>();
                    equipment = hero.GetComponent<EquipmentSystem>();
                    uniques = hero.GetComponent<AndronUniqueEquipment>();
                    skills = hero.GetComponent<AndronSkills>();
                    heroAI = hero.GetComponent<BattleAI>();
                    heroAgent = hero.GetComponent<UnityEngine.AI.NavMeshAgent>();
                    // ОБНОВЛЕНИЕ 42: набор скиллов подсасывается с героя (не зашит в интерфейс)
                    skillSet = hero.GetComponent<HeroSkillSet>();
                    ApplySkillSetToButtons();
                }
            }
            if (hero == null) return;
        }

        RefreshPanel();

        // ЖИВЫЕ цифры атрибутов/характеристик — 5 раз в секунду
        infoRefreshTimer -= Time.deltaTime;
        if (infoRefreshTimer <= 0f)
        {
            infoRefreshTimer = 0.2f;
            RefreshInfoValues();
        }
    }

    // ==================== ПОСТРОЕНИЕ UI ====================

    private void BuildPanel()
    {
        var canvas = GetComponentInParent(typeof(Canvas)) as Canvas;
        if (canvas == null)
            canvas = FindAnyObjectByType(typeof(Canvas)) as Canvas;
        if (canvas == null)
        {
            // ОБНОВЛЕНИЕ 85: раньше здесь был выход с warning - и панель НЕ СТРОИЛАСЬ НИКОГДА.
            // Так скиллы/характеристики/шмот молча исчезали, если Canvas в сцене нет или
            // HeroStatsBarsUI ещё не успел его создать (порядок Start не гарантирован).
            // Теперь создаём Canvas сами - ровно как HeroStatsBarsUI.
            GameObject canvasObj = new GameObject("MainGame_HUD_Canvas");
            canvas = canvasObj.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;

            CanvasScaler scaler = canvasObj.AddComponent<CanvasScaler>();
            scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            scaler.referenceResolution = new Vector2(1920f, 1080f);

            canvasObj.AddComponent<GraphicRaycaster>();
            Debug.Log("[НИЖНЯЯ ПАНЕЛЬ] Canvas в сцене не найден - создан автоматически (ОБНОВЛЕНИЕ 85)");
        }

        // ОБНОВЛЕНИЕ 24: окно описания (тултип) — одно поверх всего HUD, создаётся кодом
        HeroTooltipUI.Ensure(canvas);

        // ---------- корень по низу экрана ----------
        var rootGO = new GameObject("HeroBottomPanel_Root", typeof(RectTransform));
        var root = (RectTransform)rootGO.transform;
        root.SetParent(canvas.transform, false);
        root.anchorMin = new Vector2(0f, 0f);
        root.anchorMax = new Vector2(1f, 0f);
        root.pivot = new Vector2(0.5f, 0f);
        root.anchoredPosition = Vector2.zero;
        root.sizeDelta = new Vector2(0f, 230f);
        RootRect = root; // для стекинга магазина над полосой (Обновление 38)

        // ОБНОВЛЕНИЕ 38: полоса держится на отступе 5% от низа экрана при любом разрешении
        var rootFitter = rootGO.AddComponent<UIMarginFitter>();
        rootFitter.bottomMargin = UIMargins.InsetFraction;
        rootFitter.Apply();

        // ---------- ОБНОВЛЕНИЕ 20: отдельный бар ХАРАКТЕРИСТИК слева снизу ----------
        BuildCharacteristicsBar(canvas);

        // ---------- единый КОНТЕЙНЕР: скиллы → атрибуты → ун. артефакт → ун. шмот → шмот ----------
        const int totalSlots = 8;
        float skillsWidth = 5 * skillSize + 4 * skillGap;              // блок скиллов (5 кнопок)
        float slotsWidth = totalSlots * slotSize + (totalSlots - 1) * slotGap;
        float attrX = 10f + skillsWidth + sectionGap;
        // Обновление 47: блок АТРИБУТЫ — две колонки по 3 строки; ширина блока = 2 × colWidth + зазор
        const float attrColGap = 12f;
        float attrBlockW = colWidth * 2f + attrColGap;
        float slotX0 = attrX + attrBlockW + sectionGap;
        float containerW = slotX0 + slotsWidth + 10f;
        float containerH = 8f + 3 * rowHeight + 8f;                    // по блоку АТРИБУТЫ (3 строки, без заголовка — Обновление 48)

        var contGO = new GameObject("HeroBottomPanel_Container", typeof(RectTransform));
        var contRect = (RectTransform)contGO.transform;
        contRect.SetParent(root, false);
        contRect.anchorMin = new Vector2(0f, 0f);
        contRect.anchorMax = new Vector2(0f, 0f);
        contRect.pivot = new Vector2(0f, 0f);
        contRect.anchoredPosition = containerOffset;
        contRect.sizeDelta = new Vector2(containerW, containerH);

        // лёгкий фон контейнера (клики RTS проходят насквозь)
        var contBg = contGO.AddComponent<Image>();
        contBg.sprite = WhiteSprite;
        contBg.color = panelBackColor;
        contBg.raycastTarget = false;

        // 1) СКИЛЛЫ (идут слева направо) — ОБНОВЛЕНИЕ 42: набор подсасывается с героя
        // (HeroSkillSet на префабе), а не зашит в интерфейс. Панель строится в Start раньше спавна
        // героя — пока ставим fallback (набор Андрона); когда герой найден, ApplySkillSetToButtons()
        // переозначит кнопки под его набор (ид, хоткеи, иконки).
        skillSet = hero != null ? hero.GetComponent<HeroSkillSet>() : null;
        HeroSkillSet.SkillUIDef[] skillsData = skillSet != null
            ? skillSet.GetSkillUIDefs()
            : AndronSkillSet.BuildDefs(); // fallback до спавна героя
        heroIconId = skillSet != null ? skillSet.HeroId : "Andron";

        skillButtons = new SkillButton[skillsData.Length];
        for (int i = 0; i < skillsData.Length; i++)
        {
            skillButtons[i] = CreateSkillButton(contRect, i, skillsData[i]);
        }

        // 2) АТРИБУТЫ — две колонки по 3 атрибута, живые цифры 5 раз/сек (Обновления 47–48):
        //    левая: Сила, Живучесть, Выносливость; правая: Ловкость, Мудрость, Сила воли.
        //    Заголовок «АТРИБУТЫ» убран по просьбе владельца; на строках — тултипы с описанием эффекта очка.
        var attrLeft = CreateStatColumn(contRect, "", AttrNamesLeft,
            new Vector2(attrX, -8f), colWidth, AttrTipsLeft);
        var attrRight = CreateStatColumn(contRect, "", AttrNamesRight,
            new Vector2(attrX + colWidth + attrColGap, -8f), colWidth, AttrTipsRight);
        attrValueTexts = new Text[6];
        attrLeft.CopyTo(attrValueTexts, 0);
        attrRight.CopyTo(attrValueTexts, 3);

        // 3..5) шмот по порядку: уникальный артефакт «М» → уникальный шмот «Щ» → 6 обычных
        slotBottoms = new Image[totalSlots];
        slotIcons = new Image[totalSlots];
        slotTierTexts = new Text[totalSlots];

        for (int i = 0; i < totalSlots; i++)
        {
            bool isUnique = i >= 6; // 6 = уникальный артефакт, 7 = уникальное снаряжение
            // визуальный порядок: уники (6, 7) идут ПЕРВЫМИ, затем обычные слоты 0..5
            int visualOrder = i >= 6 ? i - 6 : i + 2;
            float x = slotX0 + visualOrder * (slotSize + slotGap);
            Image bottom, icon; Text tier;
            CreateSlot(contRect, i, isUnique, x, out bottom, out icon, out tier);
            slotBottoms[i] = bottom;
            slotIcons[i] = icon;
            slotTierTexts[i] = tier;
        }
    }

    /// <summary>Обновление 20: ОТДЕЛЬНЫЙ бар ХАРАКТЕРИСТИК слева снизу (9 живых строк, 5 раз/сек).</summary>
    private void BuildCharacteristicsBar(Canvas canvas)
    {
        float colHeight = 20f + rowHeight * CharNames.Length;
        var barGO = new GameObject("HeroCharPanel_Root", typeof(RectTransform));
        var barRect = (RectTransform)barGO.transform;
        barRect.SetParent(canvas.transform, false);
        barRect.anchorMin = new Vector2(0f, 0f);
        barRect.anchorMax = new Vector2(0f, 0f);
        barRect.pivot = new Vector2(0f, 0f);
        barRect.anchoredPosition = charPanelOffset;
        barRect.sizeDelta = new Vector2(colWidth + 20f, colHeight + 20f);

        // ОБНОВЛЕНИЕ 38: бар характеристик — 5% от левого и нижнего края экрана
        var barFitter = barGO.AddComponent<UIMarginFitter>();
        barFitter.leftMargin = UIMargins.InsetFraction;
        barFitter.bottomMargin = UIMargins.InsetFraction;
        barFitter.Apply();

        // лёгкий фон панели (клики RTS проходят насквозь)
        var bg = barGO.AddComponent<Image>();
        bg.sprite = WhiteSprite;
        bg.color = panelBackColor;
        bg.raycastTarget = false;

        charValueTexts = CreateStatColumn(barRect, "ХАРАКТЕРИСТИКИ", CharNames,
            new Vector2(10f, -10f), colWidth);
    }

    /// <summary>
    /// Колонка живых цифр: заголовок (пустой = без шапки) + строки «имя … значение».
    /// rowTooltips (Обновление 48): описания строк для тултипов при наведении (null = без тултипов).
    /// Возвращает тексты значений.
    /// </summary>
    private Text[] CreateStatColumn(RectTransform parent, string header, string[] names,
                                    Vector2 anchorPos, float width, string[] rowTooltips = null)
    {
        float headH = string.IsNullOrEmpty(header) ? 0f : 20f;
        var colGO = new GameObject("Col_" + (string.IsNullOrEmpty(header) ? "БезЗаголовка" : header), typeof(RectTransform));
        var colRect = (RectTransform)colGO.transform;
        colRect.SetParent(parent, false);
        colRect.anchorMin = new Vector2(0f, 1f);
        colRect.anchorMax = new Vector2(0f, 1f);
        colRect.pivot = new Vector2(0f, 1f);
        colRect.anchoredPosition = anchorPos;
        colRect.sizeDelta = new Vector2(width, headH + rowHeight * names.Length);

        // заголовок (Обновление 48: пустой заголовок — шапки нет, строки начинаются с верха колонки)
        if (!string.IsNullOrEmpty(header))
        {
            var head = CreateLabel(colRect, "Header", infoFontSize + 1);
            head.alignment = TextAnchor.MiddleLeft;
            head.color = headerColor;
            head.fontStyle = FontStyle.Bold;
            head.text = header;
            head.rectTransform.anchorMin = new Vector2(0f, 1f);
            head.rectTransform.anchorMax = new Vector2(1f, 1f);
            head.rectTransform.pivot = new Vector2(0f, 1f);
            head.rectTransform.anchoredPosition = new Vector2(4f, 0f);
            head.rectTransform.sizeDelta = new Vector2(0f, 20f);
        }

        // строки «имя … значение»
        var values = new Text[names.Length];
        for (int i = 0; i < names.Length; i++)
        {
            var rowGO = new GameObject("Row_" + names[i], typeof(RectTransform));
            var rowRect = (RectTransform)rowGO.transform;
            rowRect.SetParent(colRect, false);
            rowRect.anchorMin = new Vector2(0f, 1f);
            rowRect.anchorMax = new Vector2(1f, 1f);
            rowRect.pivot = new Vector2(0f, 1f);
            rowRect.anchoredPosition = new Vector2(0f, -headH - i * rowHeight);
            rowRect.sizeDelta = new Vector2(0f, rowHeight);

            var n = CreateLabel(rowRect, "Name", infoFontSize);
            n.alignment = TextAnchor.LowerLeft;
            n.color = new Color(0.85f, 0.85f, 0.85f, 0.9f);
            n.text = names[i];
            n.rectTransform.anchorMin = new Vector2(0f, 0f);
            n.rectTransform.anchorMax = new Vector2(1f, 1f);
            n.rectTransform.pivot = new Vector2(0f, 0f);
            n.rectTransform.anchoredPosition = new Vector2(8f, 1f);
            n.rectTransform.sizeDelta = new Vector2(width * 0.6f, 0f);

            var v = CreateLabel(rowRect, "Value", infoFontSize);
            v.alignment = TextAnchor.LowerRight;
            v.fontStyle = FontStyle.Bold;
            v.text = "…";
            v.rectTransform.anchorMin = new Vector2(0f, 0f);
            v.rectTransform.anchorMax = new Vector2(1f, 1f);
            v.rectTransform.pivot = new Vector2(1f, 0f);
            v.rectTransform.anchoredPosition = new Vector2(-8f, 1f);
            v.rectTransform.sizeDelta = new Vector2(width * 0.5f, 0f);

            // Обновление 48: тултип-описание строки (эффект атрибута). Прозрачная Image с raycastTarget
            // ловит pointer-события на всей строке; наведение 0.2 с — как у скиллов и слотов шмота.
            if (rowTooltips != null && i < rowTooltips.Length && !string.IsNullOrEmpty(rowTooltips[i]))
            {
                var hoverBg = rowGO.AddComponent<Image>();
                hoverBg.sprite = WhiteSprite;
                hoverBg.color = new Color(0f, 0f, 0f, 0f);
                hoverBg.raycastTarget = true;
                var hover = rowGO.AddComponent<TooltipHover>();
                int idx = i; // локальная копия для замыкания лямбд
                hover.TitleFn = () => names[idx];
                hover.BodyFn = () => rowTooltips[idx];
            }

            values[i] = v;
        }
        return values;
    }

    private void CreateSlot(RectTransform parent, int index, bool isUnique, float x,
                            out Image bottom, out Image icon, out Text tierText)
    {
        var slotGO = new GameObject("Slot_" + index, typeof(RectTransform));
        var rect = (RectTransform)slotGO.transform;
        rect.SetParent(parent, false);
        rect.anchorMin = new Vector2(0f, 0f);
        rect.anchorMax = new Vector2(0f, 0f);
        rect.pivot = new Vector2(0f, 0f);
        // позиция внутри контейнера: уники (6, 7) первыми, затем обычные 0..5
        rect.anchoredPosition = new Vector2(x, 8f);
        rect.sizeDelta = new Vector2(slotSize, slotSize);

        // фон слота (кликается — снять предмет)
        var bg = slotGO.AddComponent<Image>();
        bg.sprite = WhiteSprite;
        bg.color = isUnique ? uniqueSlotBackColor : slotBackColor;
        bg.raycastTarget = true;

        // тонкая полоска-подсветка ВНИЗУ слота цветом тира (как красятся сундуки)
        var bottomGO = new GameObject("TierStrip", typeof(RectTransform));
        bottom = bottomGO.AddComponent<Image>();
        bottom.sprite = WhiteSprite;
        bottom.color = new Color(0f, 0f, 0f, 0f); // пустой слот — прозрачная
        bottom.raycastTarget = false;
        var bRect = (RectTransform)bottomGO.transform;
        bRect.SetParent(rect, false);
        bRect.anchorMin = new Vector2(0f, 0f);
        bRect.anchorMax = new Vector2(1f, 0f);
        bRect.pivot = new Vector2(0.5f, 0f);
        bRect.offsetMin = new Vector2(2f, 2f);
        bRect.offsetMax = new Vector2(-2f, 6f); // высота 4px

        // иконка (белая, если нет спрайта у предмета)
        var iconGO = new GameObject("Icon", typeof(RectTransform));
        icon = iconGO.AddComponent<Image>();
        icon.sprite = WhiteSprite;
        icon.color = new Color(0f, 0f, 0f, 0f); // пустой слот — прозрачный
        icon.raycastTarget = false;
        var iRect = (RectTransform)iconGO.transform;
        iRect.SetParent(rect, false);
        iRect.anchorMin = new Vector2(0f, 0f); iRect.anchorMax = new Vector2(1f, 1f);
        iRect.offsetMin = new Vector2(6f, 8f);
        iRect.offsetMax = new Vector2(-6f, -10f);

        // подпись: тир "Т1".."Т4" слева сверху, метка уника вместо тира
        tierText = CreateLabel(rect, "TierText", 13);
        tierText.alignment = TextAnchor.UpperLeft;
        var tRect = tierText.rectTransform;
        tRect.offsetMin = new Vector2(3f, 3f);
        tRect.offsetMax = new Vector2(-3f, -2f);

        // клик по слоту — снять предмет (уники не снимаются)
        var click = slotGO.AddComponent<SlotClick>();
        click.slotIndex = index;
        click.owner = this;

        // ОБНОВЛЕНИЕ 24: тултип — наведение 0.2 сек показывает описание, уход курсора закрывает
        var hover = slotGO.AddComponent<TooltipHover>();
        int idx = index;
        hover.TitleFn = () => SlotTooltipTitle(idx);
        hover.BodyFn = () => SlotTooltipBody(idx);
    }

    private SkillButton CreateSkillButton(RectTransform root, int index,
                                          HeroSkillSet.SkillUIDef def)
    {
        var btnGO = new GameObject("Skill_" + def.displayName.Replace(" ", "_"), typeof(RectTransform));
        var rect = (RectTransform)btnGO.transform;
        rect.SetParent(root, false);
        rect.anchorMin = new Vector2(0f, 0f);
        rect.anchorMax = new Vector2(0f, 0f);
        rect.pivot = new Vector2(0f, 0f);
        // кнопки идут слева направо: первая (цифра 1) — у левого края
        rect.anchoredPosition = new Vector2(10f + index * (skillSize + skillGap), 8f);
        rect.sizeDelta = new Vector2(skillSize, skillSize);

        var bg = btnGO.AddComponent<Image>();
        bg.sprite = WhiteSprite;
        bg.color = skillBackColor;
        bg.raycastTarget = true;

        var btn = new SkillButton { bg = bg, root = rect, id = def.id, hotkey = def.hotkey };

        // ОБНОВЛЕНИЕ 59: «огранка» — рамка ПОД иконкой (виден только бордюр ~3 px по краям кнопки,
        // центр перекрыт иконкой). Синяя = навык можно прокачать, прозрачная = обычный вид.
        var frameGO = new GameObject("Frame", typeof(RectTransform));
        var frame = frameGO.AddComponent<Image>();
        frame.sprite = WhiteSprite;
        frame.color = Color.clear;
        frame.raycastTarget = false;
        var fRect = (RectTransform)frameGO.transform;
        fRect.SetParent(rect, false);
        fRect.anchorMin = Vector2.zero; fRect.anchorMax = Vector2.one;
        fRect.offsetMin = Vector2.zero; fRect.offsetMax = Vector2.zero;
        btn.frame = frame;

        // иконка навыка (приглушённо-белая, пока нет своей картинки)
        var iconGO = new GameObject("Icon", typeof(RectTransform));
        var icon = iconGO.AddComponent<Image>();
        icon.sprite = WhiteSprite;
        icon.color = new Color(0.85f, 0.85f, 0.85f, 0.5f);
        icon.raycastTarget = false;
        var iRect = (RectTransform)iconGO.transform;
        iRect.SetParent(rect, false);
        // ОБНОВЛЕНИЕ 42: иконка на всю кнопку (как в WC3), а не маленькая в центре; оставляем рамку 3 px
        iRect.anchorMin = Vector2.zero; iRect.anchorMax = Vector2.one;
        iRect.pivot = new Vector2(0.5f, 0.5f);
        iRect.offsetMin = new Vector2(3f, 3f);
        iRect.offsetMax = new Vector2(-3f, -3f);
        btn.icon = icon;

        // ОБНОВЛЕНИЕ 41: своя иконка навыка из Assets/Resources/Icons
        // (если картинка есть — красим белым, если нет — остаётся приглушённая заглушка)
        var skillIcon = IconLibrary.GetForHero(heroIconId, def.iconName);
        if (skillIcon != null)
        {
            icon.sprite = skillIcon;
            icon.color = Color.white;
        }

        // цифра-хоткей по центру кнопки (видно, что это 1/2/3/4/5)
        var hk = CreateLabel(rect, "Hotkey", 18);
        hk.alignment = TextAnchor.MiddleCenter;
        hk.text = def.hotkey;
        btn.hotkeyText = hk;

        // ЦИФРА АКТИВАЦИИ: уровень навыка "N/5" (или очки у 5-й кнопки)
        var lvl = CreateLabel(rect, "Level", 13);
        lvl.alignment = TextAnchor.LowerLeft;
        lvl.rectTransform.offsetMin = new Vector2(3f, 2f);
        lvl.rectTransform.offsetMax = new Vector2(-3f, -2f);
        lvl.text = "0/5";
        btn.levelText = lvl;

        // ОБНОВЛЕНИЕ 59: «+» убран по просьбе владельца — факт «можно прокачать» показывает
        // синяя огранка (frame), а прокачка по-прежнему работает кликом по самой кнопке.

        // затемнение перезарядки (заливка сверху вниз, исчезает по мере готовности)
        var cdGO = new GameObject("Cooldown", typeof(RectTransform));
        var cd = cdGO.AddComponent<Image>();
        cd.sprite = WhiteSprite; // ОБЯЗАТЕЛЬНО для Image.Type.Filled (урок HeroStatsBarsUI)
        cd.type = Image.Type.Filled;
        cd.fillMethod = Image.FillMethod.Vertical;
        cd.fillOrigin = (int)Image.OriginVertical.Top;
        cd.color = new Color(0f, 0f, 0f, 0.55f);
        cd.raycastTarget = false;
        var cdRect = (RectTransform)cdGO.transform;
        cdRect.SetParent(rect, false);
        cdRect.anchorMin = Vector2.zero; cdRect.anchorMax = Vector2.one;
        cdRect.offsetMin = new Vector2(2f, 2f); cdRect.offsetMax = new Vector2(-2f, -2f);
        btn.cooldown = cd;

        var cdText = CreateLabel(cdGO.transform, "CDText", 12);
        cdText.alignment = TextAnchor.MiddleCenter;
        cdText.color = Color.white;
        btn.cooldownText = cdText;

        // клик по кнопке — использовать актив / вложить очко
        var click = btnGO.AddComponent<SkillButtonClick>();
        click.skillId = def.id;
        click.owner = this;
        btn.click = click; // ОБНОВЛЕНИЕ 42

        // ОБНОВЛЕНИЕ 24: тултип — наведение 0.2 сек показывает описание, уход курсора закрывает
        var hover = btnGO.AddComponent<TooltipHover>();
        var skillId = def.id;
        hover.TitleFn = () => SkillTooltipTitle(skillId);
        hover.BodyFn = () => SkillTooltipBody(skillId);

        return btn;
    }

    /// <summary>Надпись по общему паттерну проекта (legacy Text, raycastTarget=false).</summary>
    private Text CreateLabel(Transform parent, string name, int fontSize)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var rect = (RectTransform)go.transform;
        rect.SetParent(parent, false);
        rect.anchorMin = Vector2.zero; rect.anchorMax = Vector2.one;
        rect.offsetMin = Vector2.zero; rect.offsetMax = Vector2.zero;
        var text = go.AddComponent<Text>();
        text.font = font;
        text.fontSize = fontSize;
        text.color = textColor;
        text.raycastTarget = false;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        return text;
    }

    // ==================== ОБНОВЛЕНИЕ UI ====================

    private void RefreshPanel()
    {
        // ОБНОВЛЕНИЕ 86: страховка от NullReferenceException - панель могла ещё не построиться
        // (герой найден раньше, чем Canvas/панель). Без массивов обновлять нечего.
        if (slotIcons == null || slotBottoms == null || slotTierTexts == null || skillButtons == null) return;

        // ---------- слоты 0..5 — обычные ----------
        if (equipment != null && equipment.Slots != null)
        {
            for (int i = 0; i < 6; i++)
            {
                var def = i < equipment.Slots.Length ? equipment.Slots[i] : null;
                RefreshSlot(slotIcons[i], slotBottoms[i], slotTierTexts[i], def);
            }
        }

        // ---------- слоты 6/7 — уники Андрона ----------
        if (uniques != null)
        {
            // 6 = уникальный артефакт «М» (первый в контейнере), 7 = уникальное снаряжение «Щ»
            RefreshUniqueSlot(slotIcons[6], slotBottoms[6], slotTierTexts[6],
                uniques.UniqueArtifactLevel, "М", !uniques.ArtifactUnlocked);
            RefreshUniqueSlot(slotIcons[7], slotBottoms[7], slotTierTexts[7],
                uniques.UniqueEquipLevel, "Щ", !uniques.ArtifactUnlocked);
        }

        // ---------- кнопки навыков ----------
        if (skills == null) return;
        foreach (var btn in skillButtons)
        {
            if (btn == null) continue;
            int lvl = skills.GetSkillLevel(btn.id);

            if (btn.id == AndronSkills.SkillId.Attributes)
            {
                // 5-я кнопка: нераспределённые очки; клик — ВСЕ 6 атрибутов +1
                int points = skills.UnspentPoints;
                btn.levelText.text = points + " " + (points == 1 ? "очко" : points < 5 ? "очка" : "очков");
                btn.levelText.color = points > 0 ? upgradeColor : textColor;
                // ОБНОВЛЕНИЕ 59: синяя огранка вместо «+», если есть очки
                btn.frame.color = points > 0 ? upgradeFrameColor : Color.clear;
                btn.cooldown.fillAmount = 0f;
                btn.cooldownText.text = "всем +1";
                continue;
            }

            // цифра активации
            btn.levelText.text = lvl + "/5";
            btn.levelText.color = lvl > 0 ? textColor : new Color(0.6f, 0.6f, 0.6f, 0.8f);

            // ОБНОВЛЕНИЕ 59: вместо «+» — огранка: синяя = можно прокачать, прозрачная = нельзя или максимум
            btn.frame.color = skills.CanUpgrade(btn.id) ? upgradeFrameColor : Color.clear;

            // перезарядка активных навыков
            if (btn.id == AndronSkills.SkillId.Rage || btn.id == AndronSkills.SkillId.ShieldBlast)
            {
                float cd = skills.GetCooldownRemaining(btn.id);
                float total = btn.id == AndronSkills.SkillId.Rage
                    ? skills.rageCooldown : skills.shieldBlastCooldown;
                btn.cooldown.fillAmount = lvl > 0 ? Mathf.Clamp01(cd / Mathf.Max(0.01f, total)) : 1f;
                if (lvl <= 0)
                {
                    btn.cooldown.fillAmount = 1f;
                    btn.cooldownText.text = skills.CanUpgrade(btn.id) ? "качай!" : "нужен ур. " + (lvl + 1) * 5;
                }
                else if (btn.cooldown.fillAmount > 0.02f)
                    btn.cooldownText.text = Mathf.CeilToInt(cd).ToString();
                else btn.cooldownText.text = "";
            }
            else
            {
                btn.cooldown.fillAmount = 0f;
                btn.cooldownText.text = lvl <= 0
                    ? (skills.CanUpgrade(btn.id) ? "качай!" : "нужен ур. " + (lvl + 1) * 5)
                    : "пассив";
            }
        }
    }

    /// <summary>ЖИВЫЕ ЦИФРЫ: атрибуты и характеристики читаются из HeroStats ПОСЛЕ всех дельт (шмот + плюсик + уники).</summary>
    private void RefreshInfoValues()
    {
        if (hero == null || attrValueTexts == null || charValueTexts == null) return;

        SetInfo(attrValueTexts, 0, hero.strength);
        SetInfo(attrValueTexts, 1, hero.vitality);
        SetInfo(attrValueTexts, 2, hero.endurance);
        SetInfo(attrValueTexts, 3, hero.agility);
        SetInfo(attrValueTexts, 4, hero.wisdom);
        SetInfo(attrValueTexts, 5, hero.willpower);

        SetInfo(charValueTexts, 0, hero.maxHP);
        SetInfo(charValueTexts, 1, hero.endurance * 0.5f);
        SetInfo(charValueTexts, 2, hero.strength * 5f);
        SetInfo(charValueTexts, 3, hero.GetCurrentAttackSpeed());
        SetInfo(charValueTexts, 4, heroAI != null ? heroAI.attackRange : 0f);
        SetInfo(charValueTexts, 5, heroAgent != null ? heroAgent.speed : 0f);
        SetInfo(charValueTexts, 6, hero.GetDefense());
        SetInfo(charValueTexts, 7, hero.maxMana);
        SetInfo(charValueTexts, 8, hero.willpower * 0.5f);
    }

    private static void SetInfo(Text[] arr, int i, float v)
    {
        if (arr == null || i < 0 || i >= arr.Length || arr[i] == null) return;
        arr[i].text = FormatNum(v);
    }

    private static string FormatNum(float v)
    {
        return Mathf.Abs(v - Mathf.Round(v)) < 0.05f ? v.ToString("0") : v.ToString("0.#");
    }

    private void RefreshSlot(Image icon, Image bottom, Text tierText, EquipmentDatabase.EquipmentDef def)
    {
        if (icon == null) return;
        if (def == null)
        {
            icon.color = new Color(0f, 0f, 0f, 0f);
            if (bottom != null) bottom.color = new Color(0f, 0f, 0f, 0f);
            if (tierText != null) tierText.text = "";
        }
        else
        {
            icon.sprite = def.icon != null ? def.icon : WhiteSprite; // нет картинки — БЕЛАЯ иконка
            icon.color = def.icon != null ? Color.white : new Color(1f, 1f, 1f, 0.85f);
            if (bottom != null) bottom.color = EquipmentDatabase.GetTierColor(def.tier);
            // ОБНОВЛЕНИЕ 49: секретный тег вместо тира — метка «С» (полоска снизу фиолетовая через GetTierColor)
            if (tierText != null) tierText.text = def.tier == EquipmentDatabase.Tier.Secret ? "С" : "Т" + (int)def.tier;
        }
    }

    private void RefreshUniqueSlot(Image icon, Image bottom, Text tierText, int level, string mark, bool locked)
    {
        if (icon == null) return;
        // ОБНОВЛЕНИЕ 42: иконка уника видна сразу фоном, но темно-серая (затемнение) —
        // сразу понятно, что слот занят уником, но он ещё не работает
        var dimIcon = IconLibrary.GetForHero(heroIconId,
            mark == "М" ? "icon_artifact_blessed_sword" : "icon_gear_shield_empire");
        if (locked)
        {
            icon.sprite = dimIcon != null ? dimIcon : WhiteSprite;
            icon.color = dimIcon != null
                ? new Color(0.45f, 0.45f, 0.45f, 0.65f)   // темно-серая иконка уника
                : new Color(0.5f, 0.5f, 0.5f, 0.2f);      // старая заглушка, если иконки нет
            if (tierText != null) tierText.text = mark; // "М" — нужна мета 10 уровня
            if (bottom != null) bottom.color = new Color(0.4f, 0.4f, 0.4f, 0.4f);
            return;
        }
        if (level <= 0)
        {
            icon.sprite = dimIcon != null ? dimIcon : WhiteSprite;
            icon.color = dimIcon != null
                ? new Color(0.45f, 0.45f, 0.45f, 0.65f)   // темно-серая иконка уника
                : new Color(0f, 0f, 0f, 0f);              // старое поведение, если иконки нет
            if (bottom != null) bottom.color = specialSlotColor;
            if (tierText != null) tierText.text = mark;
            return;
        }
        // уника качается — своя иконка уника + цифра уровня + золотая полоска
        // ОБНОВЛЕНИЕ 41: «М» — Благословленный меч, «Щ» — Щит империи
        var uniqueIcon = IconLibrary.GetForHero(heroIconId,
            mark == "М" ? "icon_artifact_blessed_sword" : "icon_gear_shield_empire");
        if (uniqueIcon != null)
        {
            icon.sprite = uniqueIcon;
            icon.color = Color.white;
        }
        else
        {
            icon.sprite = WhiteSprite;
            icon.color = new Color(1f, 1f, 1f, 0.9f);
        }
        if (bottom != null) bottom.color = specialSlotColor;
        if (tierText != null) tierText.text = "у" + level;
    }

    // ==================== ДЕЙСТВИЯ КЛИКОВ ====================

    /// <summary>ОБНОВЛЕНИЕ 42: герой заспавнился — переозначаем кнопки скиллов под его набор (HeroSkillSet).</summary>
    private void ApplySkillSetToButtons()
    {
        if (skillSet == null || skillSetApplied || skillButtons == null) return;
        skillSetApplied = true;
        heroIconId = skillSet.HeroId;
        var defs = skillSet.GetSkillUIDefs();
        if (defs.Length != skillButtons.Length)
            Debug.LogWarning("[UI] HeroSkillSet \"" + skillSet.HeroId + "\": скиллов " + defs.Length
                + ", а кнопок " + skillButtons.Length + " — применяю первые " + Mathf.Min(defs.Length, skillButtons.Length));
        int n = Mathf.Min(defs.Length, skillButtons.Length);
        for (int i = 0; i < n; i++)
        {
            var btn = skillButtons[i];
            var def = defs[i];
            if (btn == null) continue;
            btn.id = def.id;
            if (btn.hotkeyText != null) btn.hotkeyText.text = def.hotkey;
            if (btn.click != null) btn.click.skillId = def.id;
            var icon = IconLibrary.GetForHero(heroIconId, def.iconName);
            if (btn.icon != null && icon != null)
            {
                btn.icon.sprite = icon;
                btn.icon.color = Color.white;
            }
        }
        Debug.Log("[UI] Набор скиллов подсосан с героя: " + skillSet.HeroId + " (" + n + " шт.)");
    }


    public void OnSlotClicked(int slotIndex)
    {
        if (equipment == null) return;
        if (slotIndex < 0 || slotIndex >= 6) return; // уники не снимаются

        var removed = equipment.Unequip(slotIndex);
        if (removed == null)
        {
            Debug.Log("[СНАРЯЖЕНИЕ] Слот " + (slotIndex + 1) + " пуст — выкидывать нечего.");
            return;
        }
        if (hero == null)
        {
            Debug.LogWarning("[СНАРЯЖЕНИЕ] Герой ещё не найден — предмет снят, но уронить сундучок некуда.");
            return;
        }
        // снятый предмет падает на пол сундучком рядом с героем (красится как сундуки).
        // ОБНОВЛЕНИЕ 44: раньше бросали в 1.5 юнитах от героя, а радиус автоподбора 2.5 —
        // сундучок через 0.25 с мгновенно подбирался обратно и казалось, что «выкинуть нельзя».
        // Теперь бросок ЗА радиусом подбора: стоит на земле, пока герой сам не подойдёт.
        var dropPos = hero.transform.position + hero.transform.right * 3.5f;
        EquipmentPickup.SpawnExact(dropPos, removed);
        Debug.Log("[СНАРЯЖЕНИЕ] Выброшен «" + removed.displayName + "» (слот " + (slotIndex + 1) + ") — сундучок в 3.5 юнитах (радиус подбора 2.5).");
    }

    public void OnSkillButtonClicked(AndronSkills.SkillId id)
    {
        if (skills == null)
        {
            Debug.LogError("[НАВЫК] На герое НЕ найден компонент AndronSkills — кнопка работать не может!");
            return;
        }
        if (id == AndronSkills.SkillId.Attributes)
        {
            if (skills.UnspentPoints <= 0)
                Debug.Log("[НАВЫК] Нет нераспределённых очков — очки дают уровни героя (5-я кнопка, цифра 5).");
            skills.SpendAttributePoint();
            return;
        }

        int lvl = skills.GetSkillLevel(id);

        // ОБНОВЛЕНИЕ 24: ПРИОРИТЕТ ПО ЗАПРОСУ ВЛАДЕЛЬЦА:
        // «если есть очко способностей — качаю уровень навыка, если нету очков — использую навык».
        // Раньше клик по кнопке выученного навыка уходил в каст, и прокачать с кнопки было нельзя.
        if (lvl > 0 && lvl < 5 && skills.UnspentPoints > 0)
        {
            int before = lvl;
            if (skills.UpgradeSkill(id))
            {
                Debug.Log($"[НАВЫК] {id}: прокачан до {skills.GetSkillLevel(id)}/5 кликом по кнопке (было {before}; очков осталось: {skills.UnspentPoints}).");
                return;
            }
            Debug.Log($"[НАВЫК] {id}: прокачать не удалось — точная причина в логе [НАВЫК] выше.");
            return; // даже при отказе НЕ кастуем — игрок явно хотел прокачку (есть очки)
        }

        if (lvl <= 0)
        {
            // ОБНОВЛЕНИЕ 23/24: невыученный навык учится кликом по самой кнопке (раньше учил только крошечный «+»).
            // Если есть очки — приоритет выше уже сработал; сюда попадаем в тестовом режиме без очков (учение бесплатное).
            Debug.Log($"[НАВЫК] {id}: НЕ изучен — вживляю кликом по кнопке (для теста учить можно с ЛЮБОГО уровня; по диздоку — с 5-го).");
            if (skills.UpgradeSkill(id))
                Debug.Log($"[НАВЫК] {id}: ВЫУЧЕН (ур. 1/5). Теперь кнопка кастует навык.");
            else
                Debug.Log($"[НАВЫК] {id}: выучить не удалось — смотри причину выше/ниже в логе [НАВЫК].");
            return;
        }
        if (!skills.CastSkill(id))
        {
            // ОБНОВЛЕНИЕ 28: разбор причины отказа — нет маны или идёт перезарядка/герой мёртв
            float cost = skills.GetManaCost(id);
            float haveMana = hero != null ? hero.currentMana : 0f;
            if (cost > 0f && hero != null && haveMana < cost)
                Debug.Log($"[НАВЫК] {id}: каст отменён — НЕТ МАНЫ (нужно {cost:0}; есть {haveMana:0}). Качайте Мудрость (мана = 15×Мудрость) или ждите реген.");
            else
                Debug.Log($"[НАВЫК] {id}: сейчас нельзя — идёт перезарядка ({skills.GetCooldownRemaining(id):0.0} сек) или герой мёртв.");
        }
    }

    // ==================== ОБНОВЛЕНИЕ 24: КОНТЕНТ ТУЛТИПОВ ====================
    // Содержимое сверено с диздоком (герой Андрон) и КОДОМ: цифры собираются на месте → всегда живые и честные.

    public string SkillTooltipTitle(AndronSkills.SkillId id)
    {
        if (skills == null) return "Навык";
        if (id == AndronSkills.SkillId.Attributes) return "АТРИБУТЫ (очков: " + skills.UnspentPoints + ")";
        int lvl = skills.GetSkillLevel(id);
        string kind = (id == AndronSkills.SkillId.Rage || id == AndronSkills.SkillId.ShieldBlast) ? "активный" : "пассивный";
        return SkillName(id) + " — ур. " + lvl + "/5 (" + kind + ")";
    }

    public string SkillTooltipBody(AndronSkills.SkillId id)
    {
        if (skills == null) return "На герое нет компонента AndronSkills.";
        int lvl = skills.GetSkillLevel(id);
        float str = hero != null ? hero.strength : 0f;

        if (id == AndronSkills.SkillId.Attributes)
        {
            int p = skills.UnspentPoints;
            return "Нераспределённых очков: " + p + "\n" +
                   "Клик по кнопке (с синей обводкой, если есть очки): ВСЕ 6 атрибутов +1.\n\n" +
                   "Формулы: 1 Сила = 5 атаки; 1 Живучесть = 25 HP; 1 Выносливость = 0.5 HP/сек и 0.1 защиты; " +
                   "1 Ловкость = 0.1 ск. атаки (после капа 4.0 — идёт в шанс крита); 1 Мудрость = 15 магии; " +
                   "1 Сила воли = 0.5 маны/сек и 0.1 ск. атаки.\n" +
                   "Очки дают уровни героя (и мета-прокачка в будущем).";
        }

        string learn = lvl <= 0
            ? "\n\n⚠ НЕ ИЗУЧЕН — клик по кнопке выучит (тестовый режим: учение с любого уровня; по диздоку — с 5-го).\n"
            : "\n\nКлик по кнопке: есть очки — прокачка, нет очков — использование.\n";

        switch (id)
        {
            case AndronSkills.SkillId.Rage:
            {
                if (lvl <= 0)
                    return "Активный, горячая клавиша 1. Перезарядка " + skills.rageCooldown + " c.\n" +
                           "Мана за каст: " + skills.GetManaCost(id).ToString("0") + " (сейчас маны: " + (hero != null ? hero.currentMana.ToString("0") : "?") + ").\n" +
                           "Несколько ударов мечом, каждый — замах анимацией (интервал " + skills.rageStrikeInterval + " c).\n" +
                           "Каждый удар: 30 + сила×{1 / 1.5 / 2 / 2.5 / 3} на уровнях 1–5, волна 90° перед героем.\n" +
                           "Каждая волна ДАЛЬШЕ: +50% × номер удара к дальности атаки (+50%…+250%)." + learn;
                float mult = 0.5f + 0.5f * lvl;
                float dmg = 30f + mult * str;
                float range = heroAI != null ? heroAI.attackRange : 0f;
                return "Активный, горячая клавиша 1. Перезарядка " + skills.rageCooldown + " c.\n" +
                       "Мана за каст: " + skills.GetManaCost(id).ToString("0") + " (сейчас маны: " + (hero != null ? hero.currentMana.ToString("0") : "?") + ").\n" +
                       "Ударов сейчас: " + lvl + " (интервал " + skills.rageStrikeInterval + " c, замах анимацией — удар по кадру события анимации).\n" +
                       "Урон одного удара: 30 + сила×" + mult.ToString("0.##") + " = " + dmg.ToString("0") + " (сила сейчас " + str.ToString("0") + ").\n" +
                       "Каждый удар — волна 90° перед героем, каждая волна дальше:\n" +
                       "волна N = дальность×(1 + 0.5×N): " + (range * 1.5f).ToString("0.0") + " … " + (range * (1f + 0.5f * lvl)).ToString("0.0") + " м\n" +
                       "(дальность атаки " + range.ToString("0.0") + " м; по диздоку: +50%…+250%)." + learn;
            }
            case AndronSkills.SkillId.ShieldBlast:
            {
                float[] sM = { 1f, 1.5f, 1.5f, 2f, 2f };
                float[] eM = { 1f, 1f, 1.5f, 1.5f, 2f };
                float[] rM = { 7f, 9f, 11f, 13f, 16f };
                int i = Mathf.Clamp(lvl, 1, 5) - 1;
                float range = heroAI != null ? heroAI.attackRange : 0f;
                string statsLine = lvl <= 0
                    ? "Урон: 50 + сила×{1/1.5/1.5/2/2} + выносливость×{1/1/1.5/1.5/2} на уровнях 1–5.\n"
                    : "Урон сейчас: 50 + сила×" + sM[i].ToString("0.#") + " + выносливость×" + eM[i].ToString("0.#") +
                      " = " + (50f + sM[i] * str + eM[i] * (hero != null ? hero.endurance : 0f)).ToString("0") + " (сила " + str.ToString("0") + ", вын. " + (hero != null ? hero.endurance : 0f).ToString("0") + ").\n";
                return "Активный, горячая клавиша 2. Перезарядка " + skills.shieldBlastCooldown + " c (1 мин 20 с).\n" +
                       "Мана за каст: " + skills.GetManaCost(id).ToString("0") + " (сейчас маны: " + (hero != null ? hero.currentMana.ToString("0") : "?") + ").\n" +
                       statsLine +
                       "Радиус волны: +{(600,800,1000,1200,1500)}% к дальности атаки → сейчас " +
                       (range * rM[i]).ToString("0.0") + " м (дальность " + range.ToString("0.0") + " м).\n" +
                       "Бьёт ПРОТИВНИКОВ и НЕЙТРАЛОВ вокруг героя; противнику +20% общего урона (диздок)." + learn;
            }
            case AndronSkills.SkillId.EmpireShieldPassive:
            {
                return "Пассивный, кнопка 3 — «Щит империи».\n" +
                       "Отражает полученный урон обратно в противников и нейтралов:\n" +
                       "уровни 1–5 дают 10 / 20 / 30 / 40 / 50% отражения.\n" +
                       "Сейчас отражается: " + skills.TotalReflectPercent.ToString("0") + "%\n" +
                       "(включая +1%/мета-уровень от уникального шмота)." + learn;
            }
            case AndronSkills.SkillId.BloodlinePassive:
            {
                float[] b = { 5f, 10f, 20f, 35f, 50f };
                string now = lvl <= 0 ? "" : " Сейчас: +" + b[Mathf.Clamp(lvl,1,5)-1].ToString("0") + " сила и +" + b[Mathf.Clamp(lvl,1,5)-1].ToString("0") + " выносливость.";
                return "Пассивный, кнопка 4 — «Родословная».\n" +
                       "Повышает СИЛУ и ВЫНОСЛИВОСТЬ: 5 / 10 / 20 / 35 / 50 на уровнях 1–5." + now + learn;
            }
            default:
                return "Описание недоступно.";
        }
    }

    private static string SkillName(AndronSkills.SkillId id)
    {
        switch (id)
        {
            case AndronSkills.SkillId.Rage: return "Ярость короля";
            case AndronSkills.SkillId.ShieldBlast: return "Взрыв щита";
            case AndronSkills.SkillId.EmpireShieldPassive: return "Щит империи";
            case AndronSkills.SkillId.BloodlinePassive: return "Родословная";
            default: return "Атрибуты";
        }
    }

    /// <summary>Обычные слоты 0–5: показать надетый предмет или «пустой слот».</summary>
    public string SlotTooltipTitle(int index)
    {
        if (equipment == null || index < 0 || index >= equipment.Slots.Length) return "Слот";
        var def = equipment.Slots[index];
        if (def == null) return "Слот " + (index + 1) + " — пустой";
        // ОБНОВЛЕНИЕ 49: у секретных предметов вместо тира — тег «секретный»
        return def.displayName + (def.tier == EquipmentDatabase.Tier.Secret
            ? "  (секретный)" : "  (тир " + (int)def.tier + ")");
    }

    public string SlotTooltipBody(int index)
    {
        if (equipment == null) return "На герое нет EquipmentSystem.";
        if (index >= 6) return UniquesTooltipBody(index == 6);
        var def = index >= 0 && index < equipment.Slots.Length ? equipment.Slots[index] : null;
        if (def == null)
            return "Пустой слот обычного снаряжения.\n" +
                   "Подбери сундук с поля боя — цвет полоски снизу = тир предмета:\n" +
                   "Т1 дерево, Т2 жёлтый, Т3 оранжевый, Т4 красный.\n\n" +
                   "ЛКМ по слоту с предметом — снять (предмет упадёт рядом сундучком).";
        string t = def.BonusesText();
        // ОБНОВЛЕНИЕ 49: у секретных предметов вместо тира — тег «секретный»
        string tag = def.tier == EquipmentDatabase.Tier.Secret ? "секретный" : "тир " + (int)def.tier;
        return def.displayName + " (" + tag + ")\n\n" + (string.IsNullOrEmpty(t) ? "Нет статов." : t) +
               "\n\nЛКМ по слоту — снять предмет.";
    }

    /// <summary>Уники Андрона: слот 6 = арт. «М» (Благословенный меч), слот 7 = шмот «Щ» (Щит империи).</summary>
    public string UniquesTooltipBody(bool isArtifact)
    {
        if (uniques == null) return "На герое нет AndronUniqueEquipment.";
        if (isArtifact)
        {
            if (!uniques.ArtifactUnlocked)
                return "УНИКАЛЬНЫЙ АРТЕФАКТ — «Благословенный меч»\n\n" +
                       "Слот откроется на 10 мета-уровне (сейчас мето-ур. " + uniques.metaLevel + ").\n\n" +
                       "Что даст: +5 урона по ПРОТИВНИКАМ (не нейтралам) на 1-м уровне " +
                       "и +2 за каждый следующий уровень метовой прокачки;\n" +
                       "+25 HP на 1-м уровне и +10 за каждый следующий.";
            int lvl = uniques.UniqueArtifactLevel;
            return "УНИКАЛЬНЫЙ АРТЕФАКТ — «Благословенный меч», ур. " + lvl + " (мето-ур. " + uniques.metaLevel + ")\n\n" +
                   "Урон по противникам (не нейтралам): +" + uniques.SwordBonusDamage.ToString("0") +
                   " (5 на ур.1, +2 за каждый уровень).\n" +
                   "Здоровье: +" + uniques.SwordBonusHP.ToString("0") +
                   " HP (25 на ур.1, +10 за каждый уровень).\n\n" +
                   "Мета-прокачка пока заглушка: поменяй metaLevel в инспекторе.";
        }
        int ul = uniques.UniqueEquipLevel;
        return "УНИКАЛЬНОЕ СНАРЯЖЕНИЕ — «Щит империи»" + (ul > 0 ? ", ур. " + ul : "") + " (мето-ур. " + uniques.metaLevel + ")\n\n" +
               "+5 к защите" + (ul > 0 ? "" : " (когда уровень открыт)") + ".\n" +
               "Если атакует ПРОТИВНИК — ещё +5 к защите (не на нейтралов, заготовка).\n" +
               "Отражение урона: 10% на ур.1, +1% за каждый уровень → сейчас от уника " +
               uniques.ShieldReflectPercent.ToString("0") + "%\n" +
               "Суммарно с пассивкой: " + (skills != null ? skills.TotalReflectPercent.ToString("0") : "0") + "%.";
    }

    // ==================== EVENTSYSTEM ====================

    /// <summary>Кнопкам нужен EventSystem с модулем под Input System (проект на new Input System).</summary>
    private static void EnsureEventSystem()
    {
        if (FindAnyObjectByType(typeof(EventSystem)) != null) return;

        var esGO = new GameObject("EventSystem_HUD");
        esGO.AddComponent<EventSystem>();
#if ENABLE_INPUT_SYSTEM
        esGO.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>();
#else
        esGO.AddComponent<StandaloneInputModule>();
#endif
        Debug.Log("[НИЖНЯЯ ПАНЕЛЬ] Создан EventSystem для кликов по кнопкам навыков/слотам");
    }
}

// ==================== КЛИК-КОМПОНЕНТЫ (должны быть в одном файле с панелью — они крошечные) ====================

public class SlotClick : MonoBehaviour, IPointerClickHandler
{
    public int slotIndex;
    public HeroBottomPanelUI owner;

    public void OnPointerClick(PointerEventData eventData)
    {
        if (owner != null && eventData.button == PointerEventData.InputButton.Left)
            owner.OnSlotClicked(slotIndex);
    }
}

public class SkillButtonClick : MonoBehaviour, IPointerClickHandler
{
    public AndronSkills.SkillId skillId;
    public HeroBottomPanelUI owner;

    public void OnPointerClick(PointerEventData eventData)
    {
        if (owner != null && eventData.button == PointerEventData.InputButton.Left)
            owner.OnSkillButtonClicked(skillId);
    }
}
