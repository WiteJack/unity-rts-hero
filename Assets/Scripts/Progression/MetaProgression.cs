using UnityEngine;
using UnityEngine.SceneManagement;
using System.Collections;
using System.Collections.Generic;
using System.IO;

/// <summary>
/// ОБНОВЛЕНИЕ 90: мета-прокачка (утверждённый спек — формулы ЧАТА приоритетнее дока).
///
/// МЕТА-ПЕРСОНАЖ (привязан к персонажу, ID = имя героя-префаба без «(Clone)»):
///   - за каждый уровень, полученный героем на карте за катку, очки = ceil(уровень/10) × множитель карты
///     (Пролог = 1; множитель вешается вручную компонентом MapMetaRewardMultiplier на корень карты);
///   - стоимость мет-уровня персонажа = ур×10 (1-й = 10, 2-й = 20, …);
///   - каждый мет-уровень персонажа = +1 очко атрибута этому персонажу.
///
/// МЕТА-ИГРОК (общая):
///   - 1 МЕТ-УРОВЕНЬ ПРОГРЕССИИ ПЕРСОНАЖА за катку = 1 очко опыта игроку (правка владельца:
///     раньше было «1 уровень героя = 1 очко» — НЕПРАВИЛЬНО, зависеть должно от мет-уровней персонажа);
///   - стоимость мет-уровня игрока = ур×10; кап 1000 уровня.
///   - жетоны героев (1 мет-уровень = 1 жетон) — ПОЗЖЕ, сейчас не реализуемы.
///
/// НАЧИСЛЕНИЕ: по событию MatchTimer.MatchEnded (победа по таймеру). События level-up в
/// HeroExperience нет, поэтому дельта уровня = уровень на конец катки − снимок на старте (поллинг).
///
/// АТРИБУТЫ: применяются ОТДЕЛЬНЫМ каналом EquipmentSystem.SetMetaBonuses (не пересекается
/// со снаряжением, навыками и роллами HeroLevelAttributeRoller). Без EquipmentSystem — запасной
/// путь: прямые поля HeroStats + CalculateStats + AndronSkills.NotifyMaxHPChanged.
/// HeroStats НЕ трогаем.
///
/// СОХРАНЕНИЕ: JSON в Application.persistentDataPath/meta_progression.json (не PlayerPrefs).
/// </summary>
public class MetaProgression : MonoBehaviour
{
    public static MetaProgression Instance { get; private set; }

    [Header("Настройки")]
    [Tooltip("Писать подробные логи начисления [МЕТА]")]
    public bool verboseLog = true;

    [Tooltip("Кап мет-уровня игрока (по спеку — 1000)")]
    public int playerLevelCap = 1000;

    [Tooltip("Период опроса героя, секунд (события level-up в HeroExperience нет — поллинг)")]
    public float heroPollInterval = 0.5f;

    [Tooltip("ПРАВКА №3: задержка перед открытием меню атрибутов после анимации прогрессии, секунд")]
    public float menuDelaySeconds = 2f;

    // ==================== ДАННЫЕ СОХРАНЕНИЯ ====================

    [System.Serializable]
    public class CharacterMeta
    {
        public string id;                    // имя героя-префаба без «(Clone)»
        public int xp;                       // накопленный опыт меты персонажа
        public int level;                    // мет-уровень персонажа
        public int unspentAttributePoints;   // нераспределённые очки атрибутов
        public int str; public int vit; public int end; public int agi; public int wis; public int will;
    }

    [System.Serializable]
    public class SaveData
    {
        public int playerXP;
        public int playerLevel;
        public List<CharacterMeta> characters = new List<CharacterMeta>();
    }

    private SaveData data;
    private string savePath;

    // ==================== СОСТОЯНИЕ ТЕКУЩЕЙ КАТКИ ====================

    private HeroExperience heroExperience;   // текущий герой
    private HeroStats heroStats;             // для запасного пути и ID
    private string heroId;
    private int heroStartLevel;              // снимок уровня на старте катки
    private bool heroSnapshotTaken;
    private bool metaAppliedToHero;          // сохранённые мета-атрибуты применены один раз
    private float heroPollTimer;
    private float[] prevDirectApply;         // bookkeeping запасного пути (prev-дельты)

    private const string LogPrefix = "[МЕТА]";
    private static readonly string[] AttrNames = { "Сила", "Живучесть", "Выносливость", "Ловкость", "Мудрость", "Сила воли" };

    // ==================== ЖИЗНЕННЫЙ ЦИКЛ ====================

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void Bootstrap()
    {
        if (Instance != null) return;
        var go = new GameObject("MetaProgression (авто)");
        go.AddComponent<MetaProgression>();
        DontDestroyOnLoad(go);
    }

    private void Awake()
    {
        if (Instance != null && Instance != this) { Destroy(gameObject); return; }
        Instance = this;

        savePath = Path.Combine(Application.persistentDataPath, "meta_progression.json");
        Load();

        // Начисление — по событию победы по таймеру (создаётся в Об.89)
        MatchTimer.MatchEnded += OnMatchEnded;
        SceneManager.sceneLoaded += OnSceneLoaded;
        Debug.Log($"{LogPrefix} Мета-прокачка готова. Сохранение: {savePath}");
    }

    private void OnDestroy()
    {
        if (Instance == this)
        {
            Instance = null;
            MatchTimer.MatchEnded -= OnMatchEnded;
            SceneManager.sceneLoaded -= OnSceneLoaded;
        }
    }

    private void OnSceneLoaded(Scene scene, LoadSceneMode mode)
    {
        // Новая сцена — сбрасываем привязку к герою
        heroExperience = null;
        heroStats = null;
        heroId = null;
        heroSnapshotTaken = false;
        metaAppliedToHero = false;
        prevDirectApply = null;
    }

    // ==================== ОПРОС ГЕРОЯ (поллинг — паттерн HeroLevelAttributeRoller) ====================

    private void Update()
    {
        heroPollTimer += Time.unscaledDeltaTime;
        if (heroPollTimer < heroPollInterval) return;
        heroPollTimer = 0f;

        if (heroExperience == null)
        {
            heroExperience = UnityEngine.Object.FindFirstObjectByType<HeroExperience>();
            if (heroExperience == null) return;

            heroStats = heroExperience.GetComponent<HeroStats>();
            if (heroStats == null) heroStats = heroExperience.GetComponentInChildren<HeroStats>();

            heroId = SanitizeHeroId(heroExperience.gameObject.name);
            heroSnapshotTaken = false;
            metaAppliedToHero = false;
            if (verboseLog) Debug.Log($"{LogPrefix} Герой найден: «{heroId}» (уровень {heroExperience.level})");
        }

        // Снимок уровня на старте катки — ОДИН раз (учёт только УРОВНЕЙ, полученных в этой катке)
        if (!heroSnapshotTaken)
        {
            heroStartLevel = heroExperience.level;
            heroSnapshotTaken = true;
            if (verboseLog) Debug.Log($"{LogPrefix} Снимок уровня на старте катки: {heroStartLevel}");
        }

        // Сохранённые мета-атрибуты применяем к герою один раз за сцену
        if (!metaAppliedToHero)
        {
            metaAppliedToHero = true;
            ApplyMetaAttributesToHero();
        }
    }

    private static string SanitizeHeroId(string raw)
    {
        string id = raw.Replace("(Clone)", "").Trim();
        return string.IsNullOrEmpty(id) ? "UnknownHero" : id;
    }

    // ==================== НАЧИСЛЕНИЕ ПРИ ПОБЕДЕ ====================

    private void OnMatchEnded()
    {
        if (heroExperience == null || string.IsNullOrEmpty(heroId))
        {
            Debug.LogWarning($"{LogPrefix} Победа по таймеру, но герой не найден — мета не начислена (причина: нет HeroExperience в сцене)");
            return;
        }

        int endLevel = heroExperience.level;
        int levelsGained = Mathf.Max(0, endLevel - heroStartLevel);
        float mapMultiplier = MapMetaRewardMultiplier.GetMultiplier();

        // МЕТА-ПЕРСОНАЖ: очки = Σ по каждому полученному уровню ceil(ур/10) × множитель карты (дробь копится, итог — пол)
        float charPointsFloat = 0f;
        for (int l = heroStartLevel + 1; l <= endLevel; l++)
            charPointsFloat += Mathf.Ceil(l / 10f) * mapMultiplier;
        int charPoints = Mathf.FloorToInt(charPointsFloat);

        var cm = GetOrCreateCharacter(heroId);
        int oldCharLevel = cm.level;
        // ПРАВКА №3: снимок стартовых долей/уровней ДО мутации — с них начнётся анимация баров
        float charStartFrac = FractionFor(cm.xp, cm.level, int.MaxValue);
        float playerStartFrac = FractionFor(data.playerXP, data.playerLevel, playerLevelCap);
        int charStartLevel = cm.level;
        int playerStartLevel = data.playerLevel;
        cm.xp += charPoints;
        int boughtCharLevels = BuyCharacterLevels(cm);

        // МЕТА-ИГРОК (правка владельца): 1 купленный МЕТ-УРОВЕНЬ персонажа = 1 очко опыта игроку
        // (НЕ уровни героя — уровни героя определяют только очки меты-персонажа)
        int playerPoints = boughtCharLevels;

        int oldPlayerLevel = data.playerLevel;
        data.playerXP += playerPoints;
        int boughtPlayerLevels = BuyPlayerLevels();

        // ПРАВКА №3: конечные доли после покупки уровней — до них доедет анимация баров
        float charEndFrac = FractionFor(cm.xp, cm.level, int.MaxValue);
        float playerEndFrac = FractionFor(data.playerXP, data.playerLevel, playerLevelCap);

        Save();

        if (verboseLog)
        {
            Debug.Log($"{LogPrefix} Начисление: уровней героя за катку {levelsGained} ({heroStartLevel} → {endLevel}), множитель карты x{mapMultiplier}");
            Debug.Log($"{LogPrefix} Мета-персонаж «{heroId}»: +{charPoints} очков опыта (Σ ceil(ур/10)×{mapMultiplier}), опыт {cm.xp}, мет-уровень {oldCharLevel} → {cm.level} (+{boughtCharLevels}), очков атрибутов ждёт выбора: {cm.unspentAttributePoints}");
            Debug.Log($"{LogPrefix} Мета-игрок: +{playerPoints} очков (по числу купленных мет-уровней персонажа), опыт {data.playerXP}, мет-уровень {oldPlayerLevel} → {data.playerLevel} (+{boughtPlayerLevels}), кап {playerLevelCap}");
            Debug.Log($"{LogPrefix} Сохранено: {savePath}");
        }

        // ПРАВКА ВЛАДЕЛЬЦА №3 (Об.90): живые бары end-экрана теперь С АНИМАЦИЕЙ:
        // полоска закрашивается плавно, при нескольких купленных мет-уровнях — НЕСКОЛЬКО РАЗ
        // (цикл на каждый уровень), а уровень в подписи тикает ДИНАМИЧЕСКИ после каждого
        // полного закрашивания. Мгновенная установка осталась в SetProgressionBars (запасной путь).
        if (EndOfRunScreen.Instance != null)
        {
            EndOfRunScreen.ProgressionAnimationDone = false;
            EndOfRunScreen.Instance.AnimateProgression(
                charStartFrac, boughtCharLevels, charEndFrac,
                charStartLevel, lvl => $"Прогрессия персонажа ур {lvl}", $"{cm.xp} / {NextLevelCost(cm.level)}",
                playerStartFrac, boughtPlayerLevels, playerEndFrac,
                playerStartLevel, lvl => $"Прогрессия игрока ур {lvl}", $"{data.playerXP} / {NextLevelCost(data.playerLevel)}");
        }
        else
        {
            Debug.LogWarning($"{LogPrefix} Отказ анимации баров: EndOfRunScreen не найден (причина: экран конца ещё не создан) — бары пропущены");
        }

        // Меню атрибутов открываем через корутину: ждём конца анимации баров + паузу menuDelaySeconds
        StartCoroutine(OpenMenuAfterProgression(cm.unspentAttributePoints));
    }

    /// <summary>
    /// ПРАВКА ВЛАДЕЛЬЦА №3: подождать конца анимации прогрессии, затем пауза menuDelaySeconds
    /// (по умолчанию 2 с) — и только потом показать меню выбора атрибута (плавное появление).
    /// Всё по РЕАЛЬНОМУ времени: после победы timeScale=0.
    /// </summary>
    private IEnumerator OpenMenuAfterProgression(int unspentPoints)
    {
        float startUnscaled = Time.unscaledTime;
        yield return new WaitUntil(() => EndOfRunScreen.ProgressionAnimationDone || EndOfRunScreen.Instance == null);
        float elapsed = Time.unscaledTime - startUnscaled;
        if (elapsed < menuDelaySeconds)
            yield return new WaitForSecondsRealtime(menuDelaySeconds - elapsed);

        // Меню выбора атрибута — только если есть что распределять (ручной выбор, НЕ рандом)
        if (unspentPoints > 0 && AttributeMenuUI.Instance != null)
        {
            AttributeMenuUI.Instance.ShowMenuForCurrentHero();
        }
    }

    /// <summary>Стоимость СЛЕДУЮЩЕГО мет-уровня при текущем уровне (ур×10: 1-й = 10, 2-й = 20, …).</summary>
    private static int NextLevelCost(int currentLevel)
    {
        return (currentLevel + 1) * 10;
    }

    private static float FractionFor(int xp, int level, int cap)
    {
        if (level >= cap) return 1f;
        int cost = NextLevelCost(level);
        return cost <= 0 ? 1f : Mathf.Clamp01(xp / (float)cost);
    }

    /// <summary>Автопокупка мет-уровней персонажа: каждый купленный уровень = +1 очко атрибута.</summary>
    private int BuyCharacterLevels(CharacterMeta cm)
    {
        int bought = 0;
        while (cm.xp >= NextLevelCost(cm.level))
        {
            cm.xp -= NextLevelCost(cm.level);
            cm.level++;
            cm.unspentAttributePoints++;
            bought++;
        }
        return bought;
    }

    /// <summary>Автопокупка мет-уровней игрока (кап playerLevelCap).</summary>
    private int BuyPlayerLevels()
    {
        int bought = 0;
        while (data.playerLevel < playerLevelCap && data.playerXP >= NextLevelCost(data.playerLevel))
        {
            data.playerXP -= NextLevelCost(data.playerLevel);
            data.playerLevel++;
            // Жетоны героев (1 мет-уровень = 1 жетон) — позже, сейчас не реализуемы
            bought++;
        }
        return bought;
    }

    // ==================== АТРИБУТЫ ====================

    /// <summary>Текущее количество нераспределённых очков атрибутов героя.</summary>
    public int GetUnspentPoints()
    {
        if (string.IsNullOrEmpty(heroId)) return 0;
        return GetOrCreateCharacter(heroId).unspentAttributePoints;
    }

    /// <summary>Текущий ID героя (для заголовка меню и логов).</summary>
    public string GetCurrentHeroId() { return heroId; }

    /// <summary>Мет-уровень игрока (для главного меню, ОБНОВЛЕНИЕ 92).</summary>
    public int GetMetaPlayerLevel() { return data != null ? data.playerLevel : 0; }

    /// <summary>Мет-игрок: доля заполнения полосы опыта (0..1) для главного меню (ОБНОВЛЕНИЕ 92, правка №1).</summary>
    public float GetPlayerXPFraction()
    {
        if (data == null) return 0f;
        int cost = NextLevelCost(data.playerLevel);
        return cost <= 0 ? 0f : Mathf.Clamp01((float)data.playerXP / cost);
    }

    /// <summary>Мет-игрок: «опыт / стоимость следующего уровня» для главного меню (ОБНОВЛЕНИЕ 92, правка №1).</summary>
    public string GetPlayerXPText()
    {
        if (data == null) return "0 / 0";
        return data.playerXP + " / " + NextLevelCost(data.playerLevel);
    }

    /// <summary>Мета-атрибуты текущего героя в порядке AttrNames (для меню атрибутов). null — героя нет.</summary>
    public int[] GetCurrentHeroMetaAttributes()
    {
        if (string.IsNullOrEmpty(heroId)) return null;
        return GetMetaAttributes(GetOrCreateCharacter(heroId));
    }

    /// <summary>
    /// Потратить очко атрибута (индекс 0..5 = Сила, Живучесть, Выносливость, Ловкость, Мудрость, Сила воли).
    /// Тратит, сохраняет в JSON и сразу перекидывает на героя (актуализирует канал SetMetaBonuses).
    /// </summary>
    public bool SpendAttributePoint(int attrIndex)
    {
        if (attrIndex < 0 || attrIndex >= 6)
        {
            Debug.LogWarning($"{LogPrefix} Отказ: неверный индекс атрибута {attrIndex} (допустимо 0..5)");
            return false;
        }
        if (string.IsNullOrEmpty(heroId))
        {
            Debug.LogWarning($"{LogPrefix} Отказ: герой не найден, очко атрибута не потрачено");
            return false;
        }

        var cm = GetOrCreateCharacter(heroId);
        if (cm.unspentAttributePoints <= 0)
        {
            Debug.LogWarning($"{LogPrefix} Отказ: у «{heroId}» нет нераспределённых очков атрибутов");
            return false;
        }

        cm.unspentAttributePoints--;
        switch (attrIndex)
        {
            case 0: cm.str++; break;
            case 1: cm.vit++; break;
            case 2: cm.end++; break;
            case 3: cm.agi++; break;
            case 4: cm.wis++; break;
            case 5: cm.will++; break;
        }

        Save();
        ApplyMetaAttributesToHero();
        Debug.Log($"{LogPrefix} «{heroId}»: +1 очко в «{AttrNames[attrIndex]}» (осталось распределить: {cm.unspentAttributePoints})");
        return true;
    }

    /// <summary>Сумма мета-атрибутов персонажа в порядке AttrNames.</summary>
    private int[] GetMetaAttributes(CharacterMeta cm)
    {
        return new int[] { cm.str, cm.vit, cm.end, cm.agi, cm.wis, cm.will };
    }

    // ==================== ПРИМЕНЕНИЕ АТРИБУТОВ К ГЕРОЮ ====================

    /// <summary>
    /// Применить сохранённые мета-атрибуты к текущему герою.
    /// Канал 1 (основной): EquipmentSystem.SetMetaBonuses — отдельные поля meta*, суммируются
    /// в AddDelta со снаряжением/навыками/роллами, ничьи бонусы не затирает.
    /// Канал 2 (запасной, без EquipmentSystem): прямые поля HeroStats + CalculateStats +
    /// AndronSkills.NotifyMaxHPChanged, со своей prev-парой (как у роллера).
    /// </summary>
    private void ApplyMetaAttributesToHero()
    {
        if (heroExperience == null || string.IsNullOrEmpty(heroId)) return;
        if (heroStats == null)
        {
            heroStats = heroExperience.GetComponent<HeroStats>();
            if (heroStats == null) heroStats = heroExperience.GetComponentInChildren<HeroStats>();
        }
        if (heroStats == null)
        {
            Debug.LogWarning($"{LogPrefix} Отказ: у героя «{heroId}» нет HeroStats — мета-атрибуты применить нечем");
            return;
        }

        var cm = GetOrCreateCharacter(heroId);
        int[] attrs = GetMetaAttributes(cm);

        var equip = heroStats.GetComponent<EquipmentSystem>();
        if (equip != null)
        {
            equip.SetMetaBonuses(attrs[0], attrs[1], attrs[2], attrs[3], attrs[4], attrs[5]);
            if (verboseLog) Debug.Log($"{LogPrefix} Мета-атрибуты «{heroId}» применены каналом EquipmentSystem.SetMetaBonuses: {AttrsText(attrs)}");
        }
        else
        {
            // Запасной путь: применяем только ДЕЛЬТУ от прошлого применения
            if (prevDirectApply == null) prevDirectApply = new float[6];
            float oldMaxHP = heroStats.maxHP;
            heroStats.strength += attrs[0] - prevDirectApply[0];
            heroStats.vitality += attrs[1] - prevDirectApply[1];
            heroStats.endurance += attrs[2] - prevDirectApply[2];
            heroStats.agility += attrs[3] - prevDirectApply[3];
            heroStats.wisdom += attrs[4] - prevDirectApply[4];
            heroStats.willpower += attrs[5] - prevDirectApply[5];
            for (int i = 0; i < 6; i++) prevDirectApply[i] = attrs[i];
            heroStats.CalculateStats();
            if (!Mathf.Approximately(oldMaxHP, heroStats.maxHP))
            {
                var sk = heroStats.GetComponent<AndronSkills>();
                if (sk != null) sk.NotifyMaxHPChanged();
            }
            if (verboseLog) Debug.Log($"{LogPrefix} Мета-атрибуты «{heroId}» применены запасным путём (EquipmentSystem не найден): {AttrsText(attrs)}");
        }
    }

    private static string AttrsText(int[] attrs)
    {
        var parts = new string[6];
        for (int i = 0; i < 6; i++) parts[i] = $"{AttrNames[i]} {attrs[i]}";
        return string.Join(", ", parts);
    }

    // ==================== СОХРАНЕНИЕ (JSON, persistentDataPath) ====================

    private CharacterMeta GetOrCreateCharacter(string id)
    {
        foreach (var c in data.characters)
            if (c.id == id) return c;
        var fresh = new CharacterMeta { id = id };
        data.characters.Add(fresh);
        return fresh;
    }

    public void Save()
    {
        try
        {
            string json = JsonUtility.ToJson(data, true);
            File.WriteAllText(savePath, json);
        }
        catch (IOException e)
        {
            Debug.LogWarning($"{LogPrefix} Отказ сохранения {savePath}: {e.Message}");
        }
    }

    public void Load()
    {
        data = new SaveData();
        try
        {
            if (File.Exists(savePath))
            {
                string json = File.ReadAllText(savePath);
                var loaded = JsonUtility.FromJson<SaveData>(json);
                if (loaded != null) data = loaded;
            }
        }
        catch (IOException e)
        {
            Debug.LogWarning($"{LogPrefix} Отказ загрузки {savePath}: {e.Message} — начинаю с чистого сохранения");
        }
    }
}
