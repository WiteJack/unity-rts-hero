using System.Collections.Generic;
using System.Reflection;
using UnityEngine;

public class CameraHealthBars : MonoBehaviour
{
    [Header("Настройки отображения")]
    [Tooltip("ОБНОВЛЕНИЕ 83: дополнительно показывать бары всех РАНЕНЫХ юнитов (основной фильтр Об.83 - только атакующие Героя)")]
    public bool showFullHealthBars = false;

    [Tooltip("Высота полоски над центром объекта (в метрах)")]
    public float unitHeightOffset = 2.2f;
    public float buildingHeightOffset = 3.5f;

    [Tooltip("ОБНОВЛЕНИЕ 84: базовый размер полоски на экране (в пикселях, на дистанции referenceDistance)")]
    public Vector2 barSize = new Vector2(64f, 8f);

    [Header("ОБНОВЛЕНИЕ 84: масштаб как в WC3")]
    [Tooltip("На этой дистанции (в метрах) полоска имеет ровно размер barSize; ближе - крупнее, дальше - мельче")]
    public float referenceDistance = 8f;

    [Tooltip("Минимальный масштаб полоски для далёких юнитов (чтобы не исчезала)")]
    public float minBarScale = 0.7f;

    [Tooltip("Максимальный масштаб полоски для близких юнитов")]
    public float maxBarScale = 2.5f;

    [Header("Цвета полосок")]
    [Tooltip("Приятный жемчужно-белый цвет для Героя")]
    public Color heroColor = new Color(0.957f, 0.965f, 0.976f, 1f); // #F4F6F9FF

    [Tooltip("Цвет союзников и зданий (#EFEFE9FF)")]
    public Color alliesColor = new Color(0.937f, 0.937f, 0.914f, 1f); // #EFEFE9FF

    [Tooltip("Цвет нейтралов")]
    public Color neutralColor = new Color(0.98f, 0.8f, 0.08f, 1f); // Жёлтый

    [Tooltip("Цвет противников")]
    public Color enemyColor = new Color(0.937f, 0.267f, 0.267f, 1f); // Красный

    [Tooltip("ОБНОВЛЕНИЕ 84: цвет подложки-рамки (как в WC3 - чёрная, полностью непрозрачная)")]
    public Color backgroundColor = new Color(0f, 0f, 0f, 1f);

    [Header("Номера слоёв в проекте")]
    public int playerLayer = 6;
    public int alliesLayer = 7;
    public int neutralLayer = 8;
    public int enemyLayer = 9;

    private Camera cam;
    private Texture2D whiteTex;
    private float scanTimer = 0f;

    // ОБНОВЛЕНИЕ 83: приватная цель BattleAI - показываем бар юнита только когда он атакует Героя
    private static FieldInfo aiTargetField;

    // ОБНОВЛЕНИЕ 83: самобутстрап. Раньше бары молча не рисовались, если компонент забыли повесить
    // на камеру (сцены в репозитории нет) или у камеры не тег MainCamera. Теперь если в сцене нет
    // ни одного CameraHealthBars - создаём объект сами при загрузке сцены.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    private static void EnsureExists()
    {
if (SceneKind.IsMenuScene) return; // в сцене меню игровые UI не создаём (ОБНОВЛЕНИЕ 92)
        if (Object.FindFirstObjectByType<CameraHealthBars>() != null) return;
        var go = new GameObject("CameraHealthBars (авто)");
        go.AddComponent<CameraHealthBars>();
        Debug.Log("[HP-БАРЫ] Компонент не найден в сцене - создан автоматически (ОБНОВЛЕНИЕ 83)");
    }

    private class TrackedEntity
    {
        public Transform targetTransform;
        public HeroStats heroStats;
        public UnitStats unitStats;
        public bool isBuilding;
        public Color barColor;
        public BattleAI battleAI;       // ОБНОВЛЕНИЕ 83: чья цель - проверяем "атакует ли Героя"
        public bool isAttackingHero;    // ОБНОВЛЕНИЕ 83: бар юнита показываем только если true
    }

    private readonly Dictionary<Transform, TrackedEntity> trackedEntities = new Dictionary<Transform, TrackedEntity>();
    private readonly List<Transform> deadList = new List<Transform>();

    private FieldInfo heroMaxHpField;
    private FieldInfo heroCurHpField;

    void Start()
    {
        cam = GetComponent<Camera>();
        if (cam == null) cam = Camera.main;
        if (cam == null) cam = Object.FindFirstObjectByType<Camera>(); // ОБНОВЛЕНИЕ 83: любая камера сцены

        if (aiTargetField == null)
            aiTargetField = typeof(BattleAI).GetField("currentTarget", BindingFlags.NonPublic | BindingFlags.Instance);

        // Создаём в памяти 1 пиксель белой текстуры для быстрой отрисовки всех полосок
        whiteTex = new Texture2D(1, 1);
        whiteTex.SetPixel(0, 0, Color.white);
        whiteTex.Apply();

        heroMaxHpField = typeof(HeroStats).GetField("maxHP") ?? typeof(HeroStats).GetField("MaxHP");
        heroCurHpField = typeof(HeroStats).GetField("currentHP") ?? typeof(HeroStats).GetField("CurrentHP");
    }

    void Update()
    {
        if (cam == null) // ОБНОВЛЕНИЕ 83: камера могла появиться позже - добираем, а не молчим без баров
        {
            cam = Camera.main;
            if (cam == null) cam = Object.FindFirstObjectByType<Camera>();
            if (cam == null) return;
        }

        scanTimer -= Time.deltaTime;
        if (scanTimer.CompareTo(0f) != 1)
        {
            scanTimer = 0.25f;
            ScanEntities();
        }
    }

    private void ScanEntities()
    {
        HeroStats[] heroes = FindObjectsByType<HeroStats>();
        for (int i = 0; i.CompareTo(heroes.Length) == -1; i++)
        {
            HeroStats h = heroes[i];
            if (h == null || h.isDead) continue;

            if (!trackedEntities.ContainsKey(h.transform))
            {
                trackedEntities.Add(h.transform, new TrackedEntity
                {
                    targetTransform = h.transform,
                    heroStats = h,
                    unitStats = null,
                    isBuilding = false,
                    barColor = heroColor
                });
            }
        }

        UnitStats[] units = FindObjectsByType<UnitStats>();
        for (int i = 0; i.CompareTo(units.Length) == -1; i++)
        {
            UnitStats u = units[i];
            if (u == null || u.isDead || u.currentHP.CompareTo(0f) != 1) continue;

            if (!trackedEntities.ContainsKey(u.transform))
            {
                bool isBld = (u.GetComponent<UnityEngine.AI.NavMeshAgent>() == null);
                trackedEntities.Add(u.transform, new TrackedEntity
                {
                    targetTransform = u.transform,
                    heroStats = null,
                    unitStats = u,
                    isBuilding = isBld,
                    barColor = GetColorForLayer(u.gameObject.layer),
                    battleAI = u.GetComponentInParent<BattleAI>()
                });
            }
        }

        // ОБНОВЛЕНИЕ 83: раз в 0.25 с определяем, атакует ли юнит Героя.
        // Бар юнита показываем ТОЛЬКО если его BattleAI.currentTarget - это Герой.
        // У Героя бар всегда. Переключил цель с Героя (Об.80) - бар исчез.
        foreach (var kvp in trackedEntities)
        {
            TrackedEntity item = kvp.Value;
            if (item.heroStats != null) { item.isAttackingHero = true; continue; }
            item.isAttackingHero = false;
            if (item.battleAI == null || aiTargetField == null) continue;

            Transform target = aiTargetField.GetValue(item.battleAI) as Transform;
            if (target == null) continue;
            item.isAttackingHero = target.GetComponentInParent<HeroStats>() != null;
        }
    }

    private Color GetColorForLayer(int layer)
    {
        if (layer == playerLayer) return heroColor;
        if (layer == alliesLayer) return alliesColor;
        if (layer == neutralLayer) return neutralColor;
        if (layer == enemyLayer) return enemyColor;
        return alliesColor;
    }

    // Встроенный системный метод Unity для отрисовки UI прямо из кода без Canvas
    void OnGUI()
    {
        if (cam == null || whiteTex == null) return;
        if (Event.current.type != EventType.Repaint) return;

        deadList.Clear();
        Color prevColor = GUI.color;

        foreach (var kvp in trackedEntities)
        {
            TrackedEntity item = kvp.Value;

            if (item.targetTransform == null || !item.targetTransform.gameObject.activeInHierarchy)
            {
                deadList.Add(kvp.Key);
                continue;
            }

            float curHp = 0f;
            float maxHp = 1f;
            bool isDead = false;

            if (item.heroStats != null)
            {
                isDead = item.heroStats.isDead;
                maxHp = heroMaxHpField != null ? Mathf.Max(1f, (float)heroMaxHpField.GetValue(item.heroStats)) : 100f;
                curHp = heroCurHpField != null ? (float)heroCurHpField.GetValue(item.heroStats) : maxHp;
            }
            else if (item.unitStats != null)
            {
                isDead = item.unitStats.isDead || item.unitStats.currentHP.CompareTo(0f) != 1;
                maxHp = Mathf.Max(1f, item.unitStats.maxHP);
                curHp = item.unitStats.currentHP;
            }

            if (isDead)
            {
                deadList.Add(kvp.Key);
                continue;
            }

            float ratio = Mathf.Clamp01(curHp / maxHp);

            // ОБНОВЛЕНИЕ 83: у юнитов бар показывается ТОЛЬКО когда юнит атакует Героя
            // (цель его BattleAI = Герой). Галочка showFullHealthBars дополнительно
            // возвращает старое поведение - показывать всех раненых.
            bool shouldShow = (item.heroStats != null) || item.isAttackingHero ||
                              (showFullHealthBars && (ratio.CompareTo(0.999f) == -1));
            if (!shouldShow) continue;

            float hOffset = item.isBuilding ? buildingHeightOffset : unitHeightOffset;
            Vector3 worldPos = item.targetTransform.position + Vector3.up * hOffset;
            Vector3 screenPos = cam.WorldToScreenPoint(worldPos);

            // Пропускаем тех, кто за спиной камеры или за краями экрана
            if (screenPos.z.CompareTo(0f) != 1) continue;
            if (screenPos.x.CompareTo(-50f) == -1 || screenPos.x.CompareTo(Screen.width + 50f) == 1) continue;

            // В OnGUI координата Y идёт сверху вниз, поэтому переворачиваем screenPos.y
            float guiX = screenPos.x;
            float guiY = Screen.height - screenPos.y;

            // ОБНОВЛЕНИЕ 84: масштаб полоски зависит от дистанции (как в WC3) - близкие юниты
            // крупнее, далёкие мельче, но не исчезают. Раньше полоска была фиксированных 54х6
            // пикселей с полупрозрачной подложкой и сливалась с фоном на любой дистанции.
            float dist = Mathf.Max(1f, screenPos.z);
            float scale = Mathf.Clamp(referenceDistance / dist, minBarScale, maxBarScale);

            float width = (item.isBuilding ? barSize.x * 1.4f : barSize.x) * scale;
            float height = (item.isBuilding ? (barSize.y + 2f) : barSize.y) * scale;

            Rect bgRect = new Rect(guiX - width * 0.5f, guiY - height * 0.5f, width, height);

            // ОБНОВЛЕНИЕ 84: чёрная непрозрачная рамка как в WC3 - толщина растёт вместе с полоской
            float border = Mathf.Max(1f, height * 0.18f);
            Rect fillRect = new Rect(bgRect.x + border, bgRect.y + border,
                Mathf.Max(0f, (width - border * 2f) * ratio), Mathf.Max(1f, height - border * 2f));

            // 1. Рисуем чёрную рамку-подложку (полностью непрозрачную, как в WC3)
            GUI.color = backgroundColor;
            GUI.DrawTexture(bgRect, whiteTex);

            // 2. Рисуем цветную полоску здоровья
            GUI.color = item.barColor;
            GUI.DrawTexture(fillRect, whiteTex);
        }

        GUI.color = prevColor;

        for (int i = 0; i.CompareTo(deadList.Count) == -1; i++)
        {
            trackedEntities.Remove(deadList[i]);
        }
    }

    void OnDestroy()
    {
        if (whiteTex != null) Destroy(whiteTex);
    }
}
