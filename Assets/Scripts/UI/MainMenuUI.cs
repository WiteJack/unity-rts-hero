using System.Collections;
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
/// 3) «Доступная карта» запускает катку — загружает сцену, имя которой задано в константе
///    GameSceneName ниже (впиши имя своей сцены катки, как в Build Settings).
///
/// «По сети» и «Настройки» пока показывают плашку «Скоро».
/// </summary>
public class MainMenuUI : MonoBehaviour
{
    private static MainMenuUI Instance;

    [Header("ОБНОВЛЕНИЕ 92: главное меню")]
    [Tooltip("Имя сцены катки (как в Build Settings), которую загружает кнопка «Доступная карта». По умолчанию «Пролог» — если сцена называется иначе, поменяй эту константу (одно слово ниже).")]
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
        Debug.Log(LogPrefix + " Главное меню готово. Сцена катки: \"" + gameSceneName + "\"");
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
        MakeFrame(soloMenu.transform, "CharFrame", new Vector2(330f, 180f), new Vector2(380f, 460f), 4f, ColLine);
        LoadHeroPortrait(); // портрет Андрона в рамке выбора (правка №1 ОБНОВЛЕНИЕ 92)
        MakeText(soloMenu.transform, "CharName", "Андрон", 32f, ColLight,
            new Vector2(330f, 25f), new Vector2(340f, 44f), TextAnchor.MiddleCenter);

        // «Выберите карту» + кнопки карт
        MakeText(soloMenu.transform, "PickMapLabel", "Выберите карту", 34f, ColLight,
            new Vector2(760f, 470f), new Vector2(460f, 44f), TextAnchor.MiddleLeft);
        MakeSolidButton(soloMenu.transform, "Доступная карта", 32f, ColLight, ColPanel,
            new Vector2(760f, 230f), new Vector2(360f, 84f), StartGame);
        var lockedBtn = MakeSolidButton(soloMenu.transform, "Не доступная карта", 32f, WithAlpha(ColLine, 0.5f), ColDisabled,
            new Vector2(760f, 110f), new Vector2(360f, 84f), null);
        lockedBtn.interactable = false;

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
        if (string.IsNullOrEmpty(gameSceneName))
        {
            Debug.Log(LogPrefix + " ОТКАЗ: не указано имя сцены катки (поле gameSceneName в начале MainMenuUI.cs)");
            ShowToast("Не указана сцена катки — см. лог [МЕНЮ]");
            return;
        }
        Debug.Log(LogPrefix + " Старт катки: загружаю сцену \"" + gameSceneName + "\"");
        Time.timeScale = 1f;
        SceneManager.LoadScene(gameSceneName);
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
    private void MakeFrame(Transform parent, string name, Vector2 center, Vector2 frameSize, float thickness, Color color)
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
