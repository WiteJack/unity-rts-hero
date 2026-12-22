using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

/// <summary>
/// ОБНОВЛЕНИЕ 92: главное меню («ОБОРОНА») — отдельная сцена, тёмный стиль империи.
/// Создаётся автоматически в ЛЮБОЙ сцене, имя которой содержит "menu" или "меню"
/// (см. SceneKind.IsMenuScene) — компонент вручную вешать не надо.
///
/// Поток по макету solo.png / OdinochnayaIgra.png:
/// 1) Экран: большой заголовок-кнопка «ОБОРОНА», под ней пункты «По сети», «Локальная сеть»,
///    «Настройки», «Выход», внизу «Билд NNN».
/// 2) Нажатие «ОБОРОНА» (или «Локальная сеть» — пока та же логика для тестов) открывает
///    подменю на ЭТОМ ЖЕ экране: «Уровень игрока» (слева сверху), «Выберите персонажа» (рамка),
///    «Выберите карту» + кнопки «Доступная карта» / «Не доступная карта».
/// 3) Карты строятся АВТОМАТИЧЕСКИ из Build Settings (все включённые сцены, кроме сцены меню) —
///    вписывать имя сцены руками больше не нужно.
///    Клик по карточке карты — выделение обводкой, повторный клик по выделенной — старт катки.
///    Клик по рамке персонажа — выделение персонажа обводкой (правка №2).
///
/// «По сети» и «Настройки» пока показывают плашку «Скоро».
/// </summary>
public class MainMenuUI : MonoBehaviour
{
    private static MainMenuUI Instance;

    [Header("ОБНОВЛЕНИЕ 92: главное меню")]
    [Tooltip("УСТАРЕЛО (правка №2): карты теперь строятся автоматически из Build Settings, это поле больше не используется. Оставлено для совместимости.")]
    public string gameSceneName = "Пролог";

    // ==================== ПАЛИТРА ИМПЕРИИ ====================
    private static readonly Color ColPanel = HexColor("#2A2E3D");   // фон/панели
    private static readonly Color ColAccent = HexColor("#1A3B8B");  // акцент (синий)
    private static readonly Color ColLight = HexColor("#EFEFE9");   // светлый текст/кнопки
    private static readonly Color ColLine = HexColor("#D2D7DF");    // линии/вторичный текст
    private static readonly Color ColDisabled = new Color(0.24f, 0.26f, 0.31f); // приглушённый оттенок #2A2E3D для недоступных кнопок

    private Canvas canvas;
    private Text buildLabel;
    private Text playerLevelLabel;
    private GameObject soloMenu;      // подменю одиночной игры (скрыто до нажатия ОБОРОНА)
    private Text toastLabel;
    private CanvasGroup canvasGroup;
    private float levelPollTimer;
    private Image xpFill;             // ОБНОВЛЕНИЕ 92 правка №1: заполнение полосы опыта игрока
    private Text playerXPText;        // ОБНОВЛЕНИЕ 92 правка №1: подпись «опыт / стоимость» на полосе

    // -------- ОБНОВЛЕНИЕ 92 правка №2: выбор карты (Build Settings) и выбор персонажа --------
    private int selectedMapBuildIndex = -1;                     // build index выбранной карты (-1 = не выбрана)
    private bool characterSelected;                             // выделен ли персонаж
    private GameObject charFrameRoot;                           // рамка выбора персонажа (перекрашиваем её полосы)
    private Text mapHint;                                       // подсказка под заголовком «Выберите карту»
    private readonly List<int> mapBuildIndexes = new List<int>();       // build index каждой карточки карты
    private readonly List<string> mapSceneNames = new List<string>();   // имя сцены каждой карточки (для логов)
    private readonly List<Image> mapBackgrounds = new List<Image>();    // фон карточки (у выделенной — синий)
    private readonly List<Image[]> mapHighlights = new List<Image[]>(); // 4 полосы-обводки карточки (видны только у выделенной)

    private const string LogPrefix = "[МЕНЮ]";

    // ==================== СОЗДАНИЕ ====================
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void RuntimeBoot()
    {
        // Bootstrap должен срабатывать и при повторном входе в сцену меню, поэтому вешаемся на sceneLoaded
        SceneManager.sceneLoaded -= OnAnySceneLoaded;
        SceneManager.sceneLoaded += OnAnySceneLoaded;
        TryCreateInMenuScene();
    }

    private static void OnAnySceneLoaded(Scene scene, LoadSceneMode mode)
    {
        TryCreateInMenuScene();
    }

    private static void TryCreateInMenuScene()
    {
        if (!SceneKind.IsMenuScene) return; // игровые сцены не трогаем
        if (FindFirstObjectByType<MainMenuUI>() != null) return;
        var go = new GameObject("MainMenuUI (авто)");
        go.AddComponent<MainMenuUI>();
        Debug.Log(LogPrefix + " Сцена меню обнаружена — главное меню создано (ОБНОВЛЕНИЕ 92)");
    }

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;

        // при возврате в меню из катки игра не должна остаться на паузе (end-экран ставил 0)
        Time.timeScale = 1f;

        EnsureCamera();
        BuildUI();
        StartCoroutine(FadeInRoutine());
        Debug.Log(LogPrefix + " Главное меню готово. Карты берутся из Build Settings (сцены с menu/меню исключены).");
    }

    private void OnDestroy()
    {
        if (Instance == this) Instance = null;
    }

    /// <summary>Если в сцене нет камеры — создаём (иначе Game view показывает «No cameras rendering»).</summary>
    private void EnsureCamera()
    {
        if (FindFirstObjectByType<Camera>() != null) return;
        var camGO = new GameObject("MainMenu_Camera");
        var cam = camGO.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = ColPanel;
        cam.depth = -10;
        camGO.tag = "MainCamera";
    }

    private void BuildUI()
    {
        var canvasGO = new GameObject("MainMenu_Canvas");
        canvas = canvasGO.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        var scaler = canvasGO.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 0.5f;
        canvasGO.AddComponent<GraphicRaycaster>();
        canvasGroup = canvasGO.AddComponent<CanvasGroup>();
        canvasGroup.alpha = 0f;

        EnsureEventSystem();

        Font font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        // ---------- КОРНЕВОЙ ЭКРАН ----------
        // Заголовок-кнопка «ОБОРОНА» (открывает подменю)
        var defenseBtn = MakeTextButton(canvas.transform, "ОБОРОНА", 84f, ColLight,
            new Vector2(-640f, 190f), new Vector2(560f, 120f), TextAnchor.MiddleLeft, OnDefenseClicked);

        // Пункты меню под заголовком
        MakeTextButton(canvas.transform, "По сети", 44f, WithAlpha(ColLine, 0.55f),
            new Vector2(-640f, 40f), new Vector2(460f, 64f), TextAnchor.MiddleLeft, () => ShowToast("Скоро"));
        MakeTextButton(canvas.transform, "Локальная сеть", 44f, ColLight,
            new Vector2(-640f, -50f), new Vector2(460f, 64f), TextAnchor.MiddleLeft, OnDefenseClicked); // пока та же логика (для тестов), позже — лобби LAN
        MakeTextButton(canvas.transform, "Настройки", 44f, WithAlpha(ColLine, 0.55f),
            new Vector2(-640f, -140f), new Vector2(460f, 64f), TextAnchor.MiddleLeft, () => ShowToast("Скоро"));
        MakeTextButton(canvas.transform, "Выход", 44f, ColLight,
            new Vector2(-640f, -230f), new Vector2(460f, 64f), TextAnchor.MiddleLeft, OnExitClicked);

        // ---------- УРОВЕНЬ ИГРОКА (всегда виден при запуске, правка №1 ОБНОВЛЕНИЕ 92) ----------
        playerLevelLabel = MakeText(canvas.transform, "PlayerLevel", "Уровень игрока: 0", 36f, ColLight,
            new Vector2(-640f, 480f), new Vector2(560f, 48f), TextAnchor.MiddleLeft);
        // полоса опыта: тёмная подложка + синее заполнение + подпись «опыт / стоимость»
        var xpBg = MakeBar(canvas.transform, "XPBarBg", new Vector2(-640f, 438f), new Vector2(460f, 22f),
            new Color(0.12f, 0.13f, 0.17f));
        var fillGO = new GameObject("XPBarFill");
        fillGO.transform.SetParent(xpBg.transform, false);
        var frect = fillGO.AddComponent<RectTransform>();
        frect.anchorMin = Vector2.zero;
        frect.anchorMax = new Vector2(0f, 1f);
        frect.offsetMin = Vector2.zero;
        frect.offsetMax = Vector2.zero;
        xpFill = fillGO.AddComponent<Image>();
        xpFill.color = ColAccent;
        playerXPText = MakeText(xpBg.transform, "XPText", "", 15f, ColLine, Vector2.zero, Vector2.zero, TextAnchor.MiddleCenter);
        var ptrect = playerXPText.rectTransform;
        ptrect.anchorMin = Vector2.zero;
        ptrect.anchorMax = Vector2.one;
        ptrect.offsetMin = Vector2.zero;
        ptrect.offsetMax = Vector2.zero;

        // ---------- ПОДМЕНЮ ОДИНОЧНОЙ ИГРЫ (скрыто до нажатия ОБОРОНА) ----------
        soloMenu = new GameObject("SoloMenu");
        soloMenu.transform.SetParent(canvas.transform, false);
        soloMenu.SetActive(false);

        // «Выберите персонажа» + рамка-заглушка (герой пока один)
        MakeText(soloMenu.transform, "PickCharLabel", "Выберите персонажа", 34f, ColLight,
            new Vector2(330f, 470f), new Vector2(460f, 44f), TextAnchor.MiddleLeft);
        charFrameRoot = MakeFrame(soloMenu.transform, "CharFrame", new Vector2(330f, 180f), new Vector2(380f, 460f), 4f, ColLine);
        MakeCharFrameClickable(); // клик по рамке — выделение персонажа обводкой (правка №2)
        LoadHeroPortrait(); // портрет Андрона в рамке выбора (правка №1 ОБНОВЛЕНИЕ 92)
        MakeText(soloMenu.transform, "CharName", "Андрон", 32f, ColLight,
            new Vector2(330f, 25f), new Vector2(340f, 44f), TextAnchor.MiddleCenter);

        // «Выберите карту» + кнопки карт
        MakeText(soloMenu.transform, "PickMapLabel", "Выберите карту", 34f, ColLight,
            new Vector2(760f, 470f), new Vector2(460f, 44f), TextAnchor.MiddleLeft);
        mapHint = MakeText(soloMenu.transform, "MapHint", "Клик по карте — выбрать, повторный клик — начать бой", 20f, WithAlpha(ColLine, 0.7f),
            new Vector2(760f, 396f), new Vector2(460f, 30f), TextAnchor.MiddleLeft);
        BuildMapList(); // реальные карты из Build Settings (правка №2)

        // ---------- ОБЩЕЕ ----------
        // «Билд NNN» — внизу слева (номер из Player Settings → Version)
        buildLabel = MakeText(canvas.transform, "BuildLabel", "Билд " + Application.version, 26f, ColLine,
            new Vector2(-820f, -500f), new Vector2(420f, 40f), TextAnchor.MiddleLeft);

        // Плашка-тост (по центру снизу), скрыта
        toastLabel = MakeText(canvas.transform, "Toast", "", 34f, ColLine,
            new Vector2(0f, -260f), new Vector2(800f, 60f), TextAnchor.MiddleCenter);
        toastLabel.gameObject.SetActive(false);

        // сразу показываем актуальный уровень/опыт (поллинг догонит через 0.5 с)
        RefreshPlayerLevel();
    }

    // ==================== ОБРАБОТЧИКИ ====================
    private void OnDefenseClicked()
    {
        bool show = !soloMenu.activeSelf;
        soloMenu.SetActive(show);
        if (show) RefreshPlayerLevel();
        Debug.Log(LogPrefix + (show ? " Подменю одиночной игры открыто" : " Подменю закрыто"));
    }

    private void OnExitClicked()
    {
        Debug.Log(LogPrefix + " Выход из приложения");
        Application.Quit();
#if UNITY_EDITOR
        UnityEditor.EditorApplication.isPlaying = false;
#endif
    }

    private void StartGame()
    {
        if (selectedMapBuildIndex < 0)
        {
            Debug.Log(LogPrefix + " ОТКАЗ: карта не выбрана — кликни по карточке карты (выделится), затем ещё раз для старта");
            ShowToast("Сначала выбери карту");
            return;
        }
        string sceneName = GetBuildSceneName(selectedMapBuildIndex);
        Debug.Log(LogPrefix + " Старт катки: загружаю сцену \"" + sceneName + "\" (build index " + selectedMapBuildIndex + ")");
        Time.timeScale = 1f;
        SceneManager.LoadScene(selectedMapBuildIndex); // грузим по номеру в Build Settings — имя сцены может быть любым
    }

    // ==================== КАРТЫ ИЗ BUILD SETTINGS (правка №2) ====================
    /// <summary>
    /// Собираем список карт прямо из Build Settings (все включённые сцены, кроме сцены меню).
    /// Никаких жёстких имён вроде «Пролог» — что добавлено в Build Settings, то и в списке.
    /// </summary>
    private void BuildMapList()
    {
        mapBuildIndexes.Clear();
        mapSceneNames.Clear();
        mapBackgrounds.Clear();
        mapHighlights.Clear();

        int total = SceneManager.sceneCountInBuildSettings;
        for (int i = 0; i < total; i++)
        {
            string sceneName = GetBuildSceneName(i);
            if (string.IsNullOrEmpty(sceneName)) continue;
            string low = sceneName.ToLowerInvariant();
            if (low.Contains("menu") || low.Contains("меню")) continue; // сцена меню — не карта
            mapBuildIndexes.Add(i);
            mapSceneNames.Add(sceneName);
        }

        if (mapBuildIndexes.Count == 0)
        {
            Debug.Log(LogPrefix + " ОТКАЗ: в Build Settings нет ни одной сцены катки — добавь её (File → Build Profiles → Scene List → Add Current Scene), и она появится в меню сама");
            if (mapHint != null) mapHint.text = "Нет карт: добавь сцену катки в Build Settings";
            return;
        }

        float y = 230f;
        int maxCards = Mathf.Min(mapBuildIndexes.Count, 6); // по высоте влезает 6 карточек
        for (int k = 0; k < maxCards; k++)
        {
            MakeMapCard(mapSceneNames[k], mapBuildIndexes[k], new Vector2(760f, y));
            y -= 100f;
        }
        Debug.Log(LogPrefix + " Карты из Build Settings (" + maxCards + " шт.): " + string.Join(", ", mapSceneNames.GetRange(0, maxCards).ToArray()));
    }

    /// <summary>Карточка карты: тёмный фон + имя сцены + 4 полосы-обводки (видны только у выделенной).</summary>
    private void MakeMapCard(string sceneName, int buildIndex, Vector2 center)
    {
        var root = new GameObject("MapCard_" + sceneName);
        root.transform.SetParent(soloMenu.transform, false);
        var rect = root.AddComponent<RectTransform>();
        rect.sizeDelta = new Vector2(360f, 84f);
        rect.anchoredPosition = center;

        var bg = root.AddComponent<Image>();
        bg.color = ColDisabled; // фон карточки (у выделенной станет синим)

        var btn = root.AddComponent<Button>();
        btn.targetGraphic = bg;
        int idx = buildIndex; // локальная копия для замыкания
        btn.onClick.AddListener(() => OnMapClicked(idx));

        MakeText(root.transform, "Text", sceneName, 30f, ColLight,
            Vector2.zero, new Vector2(-24f, 0f), TextAnchor.MiddleCenter);

        // 4 полосы-обводки «как у скиллов»: прозрачные, пока карта не выделена
        var strips = new Image[4];
        strips[0] = MakeBar(root.transform, "HiTop", new Vector2(0f, 42f), new Vector2(360f, 5f), WithAlpha(ColLight, 0f));
        strips[1] = MakeBar(root.transform, "HiBottom", new Vector2(0f, -42f), new Vector2(360f, 5f), WithAlpha(ColLight, 0f));
        strips[2] = MakeBar(root.transform, "HiLeft", new Vector2(-180f, 0f), new Vector2(5f, 84f), WithAlpha(ColLight, 0f));
        strips[3] = MakeBar(root.transform, "HiRight", new Vector2(180f, 0f), new Vector2(5f, 84f), WithAlpha(ColLight, 0f));

        mapBackgrounds.Add(bg);
        mapHighlights.Add(strips);
    }

    /// <summary>Клик по карточке карты: первый клик — выделение, повторный по выделенной — старт катки.</summary>
    private void OnMapClicked(int buildIndex)
    {
        if (buildIndex == selectedMapBuildIndex)
        {
            StartGame(); // повторный клик по уже выделенной карте — запуск
            return;
        }
        selectedMapBuildIndex = buildIndex;
        RefreshMapHighlights();
        string sceneName = GetBuildSceneName(buildIndex);
        if (mapHint != null) mapHint.text = "Карта «" + sceneName + "» выбрана — нажми ещё раз, чтобы начать бой";
        Debug.Log(LogPrefix + " Выбрана карта: \"" + sceneName + "\" (build index " + buildIndex + "). Повторный клик по ней — старт.");
    }

    /// <summary>Подсветка: выделенная карточка — синий фон + светлая обводка, остальные — приглушённые.</summary>
    private void RefreshMapHighlights()
    {
        for (int k = 0; k < mapBuildIndexes.Count; k++)
        {
            bool selected = mapBuildIndexes[k] == selectedMapBuildIndex;
            if (mapBackgrounds[k] != null)
                mapBackgrounds[k].color = selected ? ColAccent : ColDisabled;
            if (mapHighlights[k] == null) continue;
            foreach (var strip in mapHighlights[k])
                if (strip != null) strip.color = selected ? ColLight : WithAlpha(ColLight, 0f);
        }
    }

    // ==================== ВЫБОР ПЕРСОНАЖА (правка №2) ====================
    /// <summary>Прозрачная зона клика поверх рамки персонажа: клик — выделение обводкой.</summary>
    private void MakeCharFrameClickable()
    {
        if (charFrameRoot == null) return;
        var clickZone = charFrameRoot.AddComponent<Image>();
        clickZone.color = Color.clear; // визуально невидима, ловит клики по всей рамке
        var btn = charFrameRoot.AddComponent<Button>();
        btn.targetGraphic = clickZone;
        btn.onClick.AddListener(OnCharacterClicked);
    }

    /// <summary>Выделение персонажа обводкой: полосы рамки перекрашиваются в акцентный синий (как обводка у скиллов).</summary>
    private void OnCharacterClicked()
    {
        characterSelected = !characterSelected;
        Color frameColor = characterSelected ? ColAccent : ColLine;
        if (charFrameRoot != null)
        {
            foreach (var strip in charFrameRoot.GetComponentsInChildren<Image>())
            {
                if (strip.raycastTarget) continue; // прозрачную зону клика не трогаем
                strip.color = frameColor;
            }
        }
        Debug.Log(LogPrefix + (characterSelected
            ? " Персонаж выбран: Андрон (рамка выделена)"
            : " Выбор персонажа снят"));
    }

    /// <summary>
    /// Имя сцены по её номеру среди ВКЛЮЧЁННЫХ сцен Build Settings (без пути и расширения).
    /// ВАЖНО: у SceneManager НЕТ метода GetScenePathByBuildIndex (CS0117) — в редакторе
    /// имена берём из UnityEditor.EditorBuildSettings (только включённые сцены), в собранной
    /// игре — через внутренний SceneUtility (reflection), а если и он недоступен — «Карта N».
    /// </summary>
    private static string GetBuildSceneName(int ordinal)
    {
        if (ordinal < 0 || ordinal >= SceneManager.sceneCountInBuildSettings) return null;
#if UNITY_EDITOR
        int enabledIndex = -1;
        foreach (var s in UnityEditor.EditorBuildSettings.scenes)
        {
            if (s == null || !s.enabled) continue; // выключенные/удалённые сцены пропускаем
            enabledIndex++;
            if (enabledIndex == ordinal)
                return System.IO.Path.GetFileNameWithoutExtension(s.path);
        }
        return null;
#else
        try
        {
            var sceneUtility = typeof(SceneManager).Assembly.GetType("UnityEngine.SceneManagement.SceneUtility");
            var method = sceneUtility != null ? sceneUtility.GetMethod("GetScenePathByBuildIndex") : null;
            if (method != null)
            {
                string path = method.Invoke(null, new object[] { ordinal }) as string;
                if (!string.IsNullOrEmpty(path))
                    return System.IO.Path.GetFileNameWithoutExtension(path);
            }
        }
        catch (System.Exception e)
        {
            Debug.Log(LogPrefix + " Имена сцен в собранной игре недоступны (" + e.Message + ") — карточки будут называться «Карта N»");
        }
        return "Карта " + (ordinal + 1); // публичного API имён сцен в собранной игре нет — безопасная заглушка
#endif
    }

    /// <summary>Портрет героя (правка №1 ОБНОВЛЕНИЕ 92): PNG из Assets/Resources/UI/AndronPortrait.png.</summary>
    private void LoadHeroPortrait()
    {
        var tex = Resources.Load<Texture2D>("UI/AndronPortrait");
        if (tex == null)
        {
            Debug.Log(LogPrefix + " Портрет не найден: Assets/Resources/UI/AndronPortrait.png — в рамке будет только имя");
            return;
        }
        var go = new GameObject("HeroPortrait");
        go.transform.SetParent(soloMenu.transform, false);
        var rect = go.AddComponent<RectTransform>();
        rect.sizeDelta = new Vector2(340f, 340f);
        rect.anchoredPosition = new Vector2(330f, 250f);
        var img = go.AddComponent<Image>();
        img.sprite = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height), new Vector2(0.5f, 0.5f), 100f, 0u, SpriteMeshType.FullRect);
        img.preserveAspect = true;
        img.raycastTarget = false;
    }

    private void RefreshPlayerLevel()
    {
        int level = 0;
        float frac = 0f;
        string xpText = "";
        var meta = MetaProgression.Instance;
        if (meta != null)
        {
            level = meta.GetMetaPlayerLevel();
            frac = meta.GetPlayerXPFraction();
            xpText = meta.GetPlayerXPText();
        }
        playerLevelLabel.text = "Уровень игрока: " + level;
        if (xpFill != null)
            xpFill.rectTransform.anchorMax = new Vector2(Mathf.Clamp01(frac), 1f);
        if (playerXPText != null) playerXPText.text = xpText;
    }

    private void ShowToast(string message)
    {
        StopCoroutine("ToastRoutine");
        toastLabel.text = message;
        toastLabel.gameObject.SetActive(true);
        StartCoroutine("ToastRoutine");
    }

    private IEnumerator ToastRoutine()
    {
        yield return new WaitForSecondsRealtime(1.2f);
        toastLabel.gameObject.SetActive(false);
    }

    private IEnumerator FadeInRoutine()
    {
        float t = 0f;
        while (t < 0.3f)
        {
            t += Time.unscaledDeltaTime;
            canvasGroup.alpha = Mathf.Clamp01(t / 0.3f);
            yield return null;
        }
        canvasGroup.alpha = 1f;
    }

    private void Update()
    {
        // уровень игрока + полоса опыта всегда видны — обновляем раз в 0.5 с (дешёвый поллинг, правка №1)
        levelPollTimer += Time.unscaledDeltaTime;
        if (levelPollTimer < 0.5f) return;
        levelPollTimer = 0f;
        RefreshPlayerLevel();
    }

    // ==================== UI-ХЕЛПЕРЫ ====================
    private Text MakeText(Transform parent, string name, string content, float size, Color color,
        Vector2 pos, Vector2 sizeDelta, TextAnchor anchor)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var rect = go.AddComponent<RectTransform>();
        rect.sizeDelta = sizeDelta;
        rect.anchoredPosition = pos;
        var text = go.AddComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        text.fontSize = Mathf.RoundToInt(size);
        text.color = color;
        text.alignment = anchor;
        text.text = content;
        text.horizontalOverflow = HorizontalWrapMode.Overflow;
        text.verticalOverflow = VerticalWrapMode.Overflow;
        text.raycastTarget = false;
        return text;
    }

    /// <summary>Прозрачная кнопка-текст (пункты меню, заголовок).</summary>
    private Button MakeTextButton(Transform parent, string content, float size, Color color,
        Vector2 pos, Vector2 sizeDelta, TextAnchor anchor, UnityEngine.Events.UnityAction onClick)
    {
        var go = new GameObject("Btn_" + content);
        go.transform.SetParent(parent, false);
        var rect = go.AddComponent<RectTransform>();
        rect.sizeDelta = sizeDelta;
        rect.anchoredPosition = pos;
        // прозрачная подложка — зона клика
        var img = go.AddComponent<Image>();
        img.color = Color.clear;
        var btn = go.AddComponent<Button>();
        btn.targetGraphic = img;
        if (onClick != null) btn.onClick.AddListener(onClick);

        var text = MakeText(go.transform, "Text", content, size, color,
            Vector2.zero, Vector2.zero, anchor);
        var trect = text.rectTransform;
        trect.anchorMin = Vector2.zero; trect.anchorMax = Vector2.one;
        trect.offsetMin = new Vector2(10f, 0f); trect.offsetMax = new Vector2(-10f, 0f);
        return btn;
    }

    /// <summary>Заливная кнопка (кнопки карт): светлый фон + тёмный текст, как кнопки меню атрибутов.</summary>
    private Button MakeSolidButton(Transform parent, string content, float size, Color textColor, Color bgColor,
        Vector2 pos, Vector2 sizeDelta, UnityEngine.Events.UnityAction onClick)
    {
        var go = new GameObject("Btn_" + content);
        go.transform.SetParent(parent, false);
        var rect = go.AddComponent<RectTransform>();
        rect.sizeDelta = sizeDelta;
        rect.anchoredPosition = pos;
        var img = go.AddComponent<Image>();
        img.color = bgColor;
        var btn = go.AddComponent<Button>();
        btn.targetGraphic = img;
        if (onClick != null) btn.onClick.AddListener(onClick);

        var text = MakeText(go.transform, "Text", content, size, textColor,
            Vector2.zero, Vector2.zero, TextAnchor.MiddleCenter);
        var trect = text.rectTransform;
        trect.anchorMin = Vector2.zero; trect.anchorMax = Vector2.one;
        trect.offsetMin = Vector2.zero; trect.offsetMax = Vector2.zero;
        return btn;
    }

    /// <summary>Рамка из 4 тонких полос (тот же приём, что линии в меню атрибутов).</summary>
    private GameObject MakeFrame(Transform parent, string name, Vector2 center, Vector2 frameSize, float thickness, Color color)
    {
        var root = new GameObject(name);
        root.transform.SetParent(parent, false);
        var rroot = root.AddComponent<RectTransform>();
        rroot.sizeDelta = frameSize;
        rroot.anchoredPosition = center;

        MakeBar(root.transform, "Top", new Vector2(0f, frameSize.y * 0.5f), new Vector2(frameSize.x, thickness), color);
        MakeBar(root.transform, "Bottom", new Vector2(0f, -frameSize.y * 0.5f), new Vector2(frameSize.x, thickness), color);
        MakeBar(root.transform, "Left", new Vector2(-frameSize.x * 0.5f, 0f), new Vector2(thickness, frameSize.y), color);
        MakeBar(root.transform, "Right", new Vector2(frameSize.x * 0.5f, 0f), new Vector2(thickness, frameSize.y), color);
        return root;
    }

    private Image MakeBar(Transform parent, string name, Vector2 pos, Vector2 size, Color color)
    {
        var go = new GameObject(name);
        go.transform.SetParent(parent, false);
        var rect = go.AddComponent<RectTransform>();
        rect.sizeDelta = size;
        rect.anchoredPosition = pos;
        var img = go.AddComponent<Image>();
        img.color = color;
        img.raycastTarget = false;
        return img;
    }

    private static void EnsureEventSystem()
    {
        if (FindFirstObjectByType<EventSystem>() != null) return;
        var esGO = new GameObject("EventSystem_MainMenu");
        esGO.AddComponent<EventSystem>();
        try
        {
            esGO.AddComponent<UnityEngine.InputSystem.UI.InputSystemUIInputModule>(); // новый Input System
        }
        catch (System.Exception e)
        {
            Debug.Log(LogPrefix + " InputSystemUIInputModule недоступен (" + e.Message + "), использую StandaloneInputModule");
            esGO.AddComponent<StandaloneInputModule>();
        }
    }

    private static Color HexColor(string hex)
    {
        ColorUtility.TryParseHtmlString(hex, out Color c);
        return c;
    }

    private static Color WithAlpha(Color c, float a)
    {
        c.a = a;
        return c;
    }
}
