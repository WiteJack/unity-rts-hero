using UnityEngine;

/// <summary>
/// Обновление 57: сглаживание мгновенных скачков поворота КОРНЯ юнита.
///
/// Проблема (видео владельца, ~1-я минута — зомби «колбасит»): BattleAI при цели в
/// радиусе атаки каждый кадр мгновенно ставит корню LookRotation на currentTarget,
/// а перезахват цели (retargetInterval = 0.3 с) в плотной толпе постоянно
/// переключает цель на соседнего юнита. Итог — корпус дёргается на большие углы
/// несколько раз в секунду. У юнитов в разреженном бою это незаметно, у зомби
/// (самый плотный пак вокруг героя) — бросается в глаза.
///
/// РЕШЕНИЕ (BattleAI не трогаем): компонент на КОРНЕ юнита (рядом с NavMeshAgent/
/// BattleAI). В LateUpdate (после всей логики кадра) ловит мгновенный скачок
/// поворота больше порога и превращает его в быстрый плавный доворот.
/// Обычная плавная ротация (NavMeshAgent при движении, довороты меньше порога)
/// не затрагивается. Урон и логика боя не зависят от этого компонента —
/// он меняет только отображаемый поворот.
///
/// КАК ИСПОЛЬЗОВАТЬ: повесить на корень проблемных юнитов (префабы зомби).
/// Скорость 720 град/с: разворот на 90 градусов занимает ~0.125 с — глазом
/// воспринимается как быстрый естественный доворот, а не дёрганье.
///
/// ОБНОВЛЕНИЕ 60 (стабилизатор движения/анимации): BattleAI и остальные боевые скрипты НЕ тронуты,
/// весь фикс живёт здесь. Делает две вещи:
/// (а) СГЛАЖИВАНИЕ ПАРАМЕТРА SPEED — BattleAI каждый кадр пишет anim.SetFloat("Speed",
///     agent.velocity.magnitude), а скорость агента дёргается (расталкивание UnitSeparation через
///     agent.Move, avoidance навмеша, ретаргет цели каждые 0.3 с). Короткие нулевые/пиковые кадры
///     скорости рвут анимацию ходьбы Walk↔Idle — снаружи это «зомби колбасит/стопорится».
///     Здесь в LateUpdate (ПОСЛЕ всей логики кадра) параметр Speed перезаписывается сглаженным
///     значением с гистерезисом: одиночные провалы скорости игнорируются.
/// (б) АНТИ-ФРИЗ «МЁРТВОЙ ЗОНЫ» — в полосе attackRange < дистанция <= attackRange+0.5 BattleAI
///     только доворачивает к цели и НЕ ставит путь; если прежний путь уже кончился, юнит замирает
///     в шаге от врага. Раз в nudgeInterval секунд делаем разовый agent.SetDestination на
///     ближайшего живого врага — юнит доходит до радиуса атаки сам, боевая логика не затронута.
/// У героя компонента нет (и даже если поставить — оба блока у героя отключены в коде).
/// Все функции включаются/выключаются и настраиваются в инспекторе.
/// </summary>
public class SmoothUnitFacing : MonoBehaviour
{
    [Tooltip("Максимальная скорость доворота корня, градусы/сек.")]
    public float maxDegreesPerSecond = 720f;

    [Tooltip("Порог срабатывания, градусы. Скачки поворота меньше порога не трогаем (это нормальная логика поворота, а не дёрганье).")]
    public float snapThresholdDegrees = 15f;

    [Header("Обновление 60 — сглаживание анимации ходьбы")]
    [Tooltip("Фильтровать анимационный параметр Speed. Лечит «колбасит» — прыжки Walk↔Idle от расталкивания и ретаргета цели.")]
    public bool smoothSpeedParam = true;

    [Tooltip("Скорость изменения параметра Speed, ед/сек. Больше — живее реакция, меньше — глаже анимация.")]
    public float speedSmoothRate = 8f;

    [Tooltip("Порог включения ходьбы по скорости агента, м/с.")]
    public float walkOnThreshold = 0.5f;

    [Tooltip("Порог выключения ходьбы, м/с (гистерезис против дребезга на границе).")]
    public float walkOffThreshold = 0.2f;

    [Tooltip("Сколько секунд держим ходьбу, если скорость провалилась ниже порога выключения (одиночные нулевые кадры расталкивания игнорируются).")]
    public float speedHoldTime = 0.2f;

    [Header("Обновление 60 — анти-фриз мёртвой зоны атаки")]
    [Tooltip("Подталкивать юнита, если он замер в полосе attackRange..attackRange+0.5 (там BattleAI только поворачивает и путь не ставит).")]
    public bool nudgeDeadZone = true;

    [Tooltip("Пауза между подталкиваниями, сек.")]
    public float nudgeInterval = 0.4f;

    [Header("Диагностика")]
    [Tooltip("Логировать причины стояния при живом враге рядом ([ДВИЖЕНИЕ], раз в 2 с). Выключать в релизе.")]
    public bool logStalls = false;

    private Quaternion lastRotation;
    private bool hasLast;

    // ОБНОВЛЕНИЕ 60: кэш компонентов и состояние стабилизатора
    private Animator anim;               // аниматор модельки (может быть в детях)
    private NavMeshAgent agent;          // агент навигации
    private BattleAI battleAI;           // боевой ИИ (public-поля читаем, сам BattleAI не трогаем)
    private bool isHero;                 // у героя HeroMovement: анимацию и путь героя не трогаем вообще
    private float smoothedSpeed;         // сглаженное значение параметра Speed
    private bool isWalking;              // текущее состояние «идёт» (гистерезис)
    private float speedHoldTimer;        // сколько ещё держим ходьбу при провале скорости
    private float nudgeTimer;            // таймер подталкивания в мёртвой зоне
    private float stallLogTimer;         // таймер диагностического лога
    private static readonly Collider[] nudgeBuffer = new Collider[16]; // без аллокаций в кадре

    private void OnEnable()
    {
        lastRotation = transform.rotation;
        hasLast = true;

        // ОБНОВЛЕНИЕ 60: после респавна/телепорта (NeutralFactionTag делает anim.Rebind) фильтр
        // скорости начинаем заново, чтобы не тащить старое значение в новую жизнь
        smoothedSpeed = 0f;
        isWalking = false;
        speedHoldTimer = 0f;
        nudgeTimer = 0f;
    }

    private void Start()
    {
        anim = GetComponentInChildren<Animator>();
        agent = GetComponent<NavMeshAgent>();
        battleAI = GetComponent<BattleAI>();
        isHero = GetComponent<HeroMovement>() != null; // герой управляется приказами — стабилизатор не вмешивается
        smoothedSpeed = anim != null ? anim.GetFloat("Speed") : 0f;
    }

    private void OnDisable()
    {
        hasLast = false; // после респавна/телепорта начинаем заново, без лишнего доворота
    }

    private void LateUpdate()
    {
        Quaternion current = transform.rotation;
        if (!hasLast)
        {
            lastRotation = current;
            hasLast = true;
            return;
        }

        float angle = Quaternion.Angle(lastRotation, current);
        if (angle > snapThresholdDegrees)
        {
            // мгновенный скачок (BattleAI переключил цель) -> быстрый плавный доворот
            float maxStep = maxDegreesPerSecond * Time.deltaTime;
            transform.rotation = Quaternion.RotateTowards(lastRotation, current, maxStep);
        }
        lastRotation = transform.rotation;

        // ОБНОВЛЕНИЕ 60: стабилизация анимации и пути — после всей логики кадра,
        // чтобы перебить Speed, который BattleAI ставит в Update
        SmoothSpeedParam(Time.deltaTime);
        NudgeDeadZone(Time.deltaTime);
        LogStall(Time.deltaTime);
    }

    /// <summary>ОБНОВЛЕНИЕ 60: фильтр параметра Speed с гистерезисом — рвёт связь «нулевой кадр
    /// скорости = мгновенный Idle», из-за которой анимация ходьбы дёргалась.</summary>
    private void SmoothSpeedParam(float dt)
    {
        if (!smoothSpeedParam || anim == null || isHero) return;

        float raw = agent != null ? agent.velocity.magnitude : 0f;

        // гистерезис: ходьбу включаем по верхнему порогу, а выключаем только если скорость
        // проваливалась ниже нижнего порога дольше speedHoldTime (одиночные провалы игнорируем)
        if (!isWalking)
        {
            if (raw > walkOnThreshold)
            {
                isWalking = true;
                speedHoldTimer = speedHoldTime;
            }
        }
        else if (raw >= walkOffThreshold)
        {
            speedHoldTimer = speedHoldTime;
        }
        else
        {
            speedHoldTimer -= dt;
            if (speedHoldTimer <= 0f) isWalking = false;
        }

        // цель: идём — не опускаемся ниже порога входа (фильтр нулевых кадров), стоим — плавно к нулю
        float target = isWalking ? Mathf.Max(raw, walkOnThreshold) : 0f;
        smoothedSpeed = Mathf.MoveTowards(smoothedSpeed, target, speedSmoothRate * dt);
        anim.SetFloat("Speed", smoothedSpeed);
    }

    /// <summary>ОБНОВЛЕНИЕ 60: анти-фриз «мёртвой зоны» атаки. Если агент стоит без пути, а ближайший
    /// живой враг — в полосе attackRange..attackRange+0.5 (BattleAI там только поворачивает и путь
    /// не ставит), раз в nudgeInterval секунд даём разовый SetDestination на врага.</summary>
    private void NudgeDeadZone(float dt)
    {
        if (!nudgeDeadZone || agent == null || battleAI == null || isHero) return;
        nudgeTimer -= dt;
        if (nudgeTimer > 0f) return;
        nudgeTimer = nudgeInterval;

        // интересует только реально стоящий без маршрута агент (путь не считаем за фриз)
        if (!agent.isOnNavMesh || agent.hasPath || agent.pathPending || agent.isStopped) return;
        if (agent.velocity.sqrMagnitude > 0.0001f) return;

        Transform enemy = FindNudgeEnemy();
        if (enemy == null) return;

        float attackRange = battleAI.attackRange;
        float distance = Vector3.Distance(transform.position, enemy.position);
        // мёртвая зона: враг дальше радиуса атаки, но в пределах поворотной полосы BattleAI
        if (distance <= attackRange || distance > attackRange + 0.5f) return;

        agent.SetDestination(enemy.position);
        if (logStalls)
            Debug.Log($"[ДВИЖЕНИЕ] {name}: подталкивание в мёртвой зоне атаки — враг {enemy.name} в {distance:F2} м при радиусе атаки {attackRange:F2} м");
    }

    /// <summary>ОБНОВЛЕНИЕ 60: ближайший живой враг в мёртвой зоне. Слои дублируют приватную
    /// BattleAI.AreEnemies (6=PLAYER, 7=ALLIES, 8=NEUTRAL, 9=ENEMY) — BattleAI не трогаем.</summary>
    private Transform FindNudgeEnemy()
    {
        int myLayer = gameObject.layer;
        int count = Physics.OverlapSphereNonAlloc(transform.position, battleAI.attackRange + 0.5f, nudgeBuffer);
        Transform best = null;
        float bestDist = Mathf.Infinity;
        for (int i = 0; i < count; i++)
        {
            var col = nudgeBuffer[i];
            if (col == null || col.gameObject == gameObject) continue;

            int layer = col.gameObject.layer;
            bool enemy =
                myLayer == 9 ? (layer == 6 || layer == 7) :
                myLayer == 6 ? (layer == 9 || layer == 8) :
                myLayer == 7 ? (layer == 9) :
                myLayer == 8 ? (layer == 6) : false;
            if (!enemy) continue;

            var hero = col.GetComponentInParent<HeroStats>();
            var unit = col.GetComponentInParent<UnitStats>();
            if (hero == null && unit == null) continue;
            if (hero != null && hero.isDead) continue;
            if (unit != null && unit.isDead) continue;

            float d = Vector3.Distance(transform.position, col.transform.position);
            if (d < bestDist)
            {
                bestDist = d;
                best = col.transform;
            }
        }
        return best;
    }

    /// <summary>ОБНОВЛЕНИЕ 60: диагностика стояния (по умолчанию выключена) — раз в 2 с пишет
    /// [ДВИЖЕНИЕ] с живым врагом в радиусе скана и причинами (нет пути / isStopped / скорость 0).</summary>
    private void LogStall(float dt)
    {
        if (!logStalls || agent == null || battleAI == null || isHero) return;
        stallLogTimer -= dt;
        if (stallLogTimer > 0f) return;
        stallLogTimer = 2f;

        // стоим без маршрута — иначе повода для лога нет
        if (agent.hasPath || agent.pathPending) return;
        if (agent.velocity.sqrMagnitude > 0.0001f) return;

        int myLayer = gameObject.layer;
        int count = Physics.OverlapSphereNonAlloc(transform.position, battleAI.scanRadius, nudgeBuffer);
        for (int i = 0; i < count; i++)
        {
            var col = nudgeBuffer[i];
            if (col == null || col.gameObject == gameObject) continue;

            int layer = col.gameObject.layer;
            bool enemy =
                myLayer == 9 ? (layer == 6 || layer == 7) :
                myLayer == 6 ? (layer == 9 || layer == 8) :
                myLayer == 7 ? (layer == 9) :
                myLayer == 8 ? (layer == 6) : false;
            if (!enemy) continue;

            var hero = col.GetComponentInParent<HeroStats>();
            var unit = col.GetComponentInParent<UnitStats>();
            if (hero == null && unit == null) continue;
            if (hero != null && hero.isDead) continue;
            if (unit != null && unit.isDead) continue;

            float d = Vector3.Distance(transform.position, col.transform.position);
            Debug.Log($"[ДВИЖЕНИЕ] {name}: стоит без пути — враг {col.name} в {d:F2} м (радиус атаки {battleAI.attackRange:F2} м); " +
                      $"onNavMesh={agent.isOnNavMesh}, isStopped={agent.isStopped}, pathPending={agent.pathPending}, скорость={agent.velocity.magnitude:F2}");
            return;
        }
    }
}
