using System.Reflection;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Обновление 66: диагностика + АВТОРАЗБЛОКИРОВКА стопоров зомби (ОТДЕЛЬНЫЙ файл — BattleAI/CombatRangeStopper/
/// EnemyMarchToBase НЕ тронуты, по правилу владельца «фиксы отдельным файлом»).
///
/// Контекст от владельца: «у зомби с самого начала есть скрипты что надо идти на ратушу» — верно, EnemyMarchToBase
/// старый скрипт и вне подозрений. Детектор Об.64 был ТОЛЬКО логгером и менять поведение не должен.
///
/// МЕХАНИЗМ ЗАМОРОЗКИ (установлен по диффам BattleAI Об.52/54):
///   CombatRangeStopper каждые кадр обнуляет velocity, когда враг ближе attackRange − 0.05 (по КОРНЮ юнита),
///   а BattleAI НЕ бьёт, потому что его currentTarget дальше attackRange по коллайдеру (ратуша/герой за спиной
///   ближнего врага, либо коллайдер-дистанция > attackRange при корневой ≤ attackRange). BattleAI при этом каждый
///   кадр заново задаёт путь к цели (SetDestination в chase-ветке), который стоппер тут же сбрасывает.
///   Итог: зомби заморожен на границе навсегда — не бьёт и не идёт.
///
/// ЛЕЧЕНИЕ: когда зомби стоит на границе радиуса атаки дольше unstuckDelay, а BattleAI не атакует
/// (его цель дальше attackRange или её нет), детектор подталкивает агента к ближайшему врагу
/// (agent.Move) — замкнутый круг «стоппер сбрасывает путь ↔ BattleAI заново задаёт» разрывается.
/// Атакующего НЕ трогаем: если цель BattleAI в радиусе атаки, зомби бьёт и подталкивание не нужно.
///
/// Компонент вешается на корень зомби (рядом с BattleAI). После подтверждения причины по логам
/// [СТОПОР-ЗОМБИ] ... РАЗБЛОКИРОВКА будет сделан точечный фикс; компонент можно оставить или снять.
///
/// Обновление 67: исправлена причина «путь СБРОШЕН при живой цели дальше attackRange» — она врала,
/// когда цель ВНУТРИ attackRange (цель 1.98 м при range 2.0). Это боевая стойка BattleAI (ResetPath
/// в кадре атаки) и она теперь логируется отдельной формулировкой, а не как подозреваемый.
/// </summary>
public class ZombieStallDetector : MonoBehaviour
{
    [Tooltip("Писать логи стопоров в консоль.")]
    public bool logStalls = true;

    [Tooltip("Сколько секунд юнит должен стоять (после движения), чтобы это посчиталось стопором.")]
    public float stallHold = 0.35f;

    [Tooltip("Скорость агента ниже которой юнит считается стоящим, м/с.")]
    public float stopSpeed = 0.08f;

    [Tooltip("Скорость агента выше которой юнит считается идущим, м/с.")]
    public float moveSpeed = 0.4f;

    [Header("Авторазблокировка (Обновление 66)")]
    [Tooltip("Подталкивать агента к врагу, когда стоппер держит на границе, а BattleAI не бьёт.")]
    public bool autoUnstuck = true;

    [Tooltip("Сколько секунд юнит должен простоять на границе радиуса атаки, прежде чем подтолкнуть, с.")]
    public float unstuckDelay = 0.4f;

    [Tooltip("Минимальный интервал между подталкиваниями, с.")]
    public float nudgeInterval = 0.25f;

    private NavMeshAgent agent;
    private BattleAI battleAI;
    private FieldInfo targetField;           // currentTarget в BattleAI — приватный, читаем отражением (как EnemyMarchToBase)
    private bool wasMoving;
    private float stallTimer;
    private float lastLogTime = -10f;
    private float unstuckTimer;
    private float lastNudgeTime = -10f;
    private float lastUnstuckLogTime = -10f;
    private Transform lastSeenTarget;
    private readonly System.Collections.Generic.List<float> flipTimes = new System.Collections.Generic.List<float>();

    void Start()
    {
        agent = GetComponent<NavMeshAgent>();
        if (agent == null) agent = GetComponentInParent<NavMeshAgent>();
        battleAI = GetComponent<BattleAI>();
        if (battleAI == null) battleAI = GetComponentInParent<BattleAI>();
        if (battleAI != null)
        {
            targetField = typeof(BattleAI).GetField("currentTarget", BindingFlags.NonPublic | BindingFlags.Instance);
        }
    }

    void Update()
    {
        if ((!logStalls && !autoUnstuck) || agent == null || battleAI == null) return;

        var myStats = GetComponentInParent<UnitStats>();
        if (myStats != null && myStats.isDead) return;

        float speed = agent.velocity.magnitude;

        if (autoUnstuck) TryUnstuck(speed);

        if (!logStalls) return;

        // учёт флипов цели: сколько раз сменился объект цели за последние 2 с
        Transform target = targetField != null ? targetField.GetValue(battleAI) as Transform : null;
        if (target != null && target != lastSeenTarget)
        {
            flipTimes.Add(Time.time);
            lastSeenTarget = target;
        }
        float cut = Time.time - 2f;
        while (flipTimes.Count > 0 && flipTimes[0] < cut) flipTimes.RemoveAt(0);

        if (!wasMoving && speed > moveSpeed)
        {
            wasMoving = true;   // начали идти — сбрасываем счётчик стояния
            stallTimer = 0f;
            return;
        }

        if (speed < stopSpeed)
        {
            if (wasMoving)
            {
                stallTimer += Time.deltaTime;
                if (stallTimer >= stallHold && Time.time - lastLogTime > 3f)
                {
                    lastLogTime = Time.time;
                    LogStall(target);
                    wasMoving = false; // лог уже отправлен — ждём нового движения
                }
            }
        }
        else
        {
            stallTimer = 0f;
            if (speed > moveSpeed) wasMoving = true;
        }
    }

    /// <summary>
    /// Авторазблокировка: если зомби стоит на границе радиуса атаки дольше unstuckDelay, а BattleAI
    /// не атакует (его цель дальше attackRange или её нет) — подталкиваем агента к ближайшему врагу.
    /// Атакующего не трогаем и стоящих вдали от врагов не трогаем.
    /// </summary>
    private void TryUnstuck(float speed)
    {
        Transform enemy = FindNearestEnemyRoot();
        if (enemy == null) { unstuckTimer = 0f; return; }

        float d = Vector3.Distance(transform.position, enemy.position);
        if (d > battleAI.attackRange + 0.5f) { unstuckTimer = 0f; return; } // стоим не на границе — не вмешиваемся

        // НЕ мешаем атакующему: если цель BattleAI в радиусе атаки — зомби бьёт, подталкивание не нужно
        Transform target = targetField != null ? targetField.GetValue(battleAI) as Transform : null;
        if (target != null && Vector3.Distance(transform.position, target.position) <= battleAI.attackRange)
        {
            unstuckTimer = 0f;
            return;
        }

        if (speed > 0.15f) { unstuckTimer = 0f; return; } // уже движется — не вмешиваемся

        unstuckTimer += Time.deltaTime;
        if (unstuckTimer < unstuckDelay) return;                    // стопор ещё не устоялся
        if (Time.time - lastNudgeTime < nudgeInterval) return;      // не чаще nudgeInterval
        if (!agent.isOnNavMesh) return;                             // на NavMesh только через Warp — пропускаем

        Vector3 dir = enemy.position - transform.position;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.0001f) return;
        agent.Move(dir.normalized * Mathf.Max(0.5f, agent.speed) * nudgeInterval);
        lastNudgeTime = Time.time;

        if (Time.time - lastUnstuckLogTime > 3f)
        {
            lastUnstuckLogTime = Time.time;
            Debug.Log("[СТОПОР-ЗОМБИ] " + name + ": РАЗБЛОКИРОВКА — подталкиваю к '" + enemy.name +
                      "' (дистанция " + d.ToString("F2") + " м при attackRange " + battleAI.attackRange.ToString("F1") +
                      " м; цель BattleAI: '" + (target != null ? target.name : "нет") + "'). " +
                      "Стоппер держит на границе, BattleAI не бьёт — если такие логи сыплются постоянно, причина подтверждена.");
        }
    }

    /// <summary>Ближайший живой вражеский корень (HeroStats/UnitStats) в радиусе атаки + 0.5, по 3D-дистанции.</summary>
    private Transform FindNearestEnemyRoot()
    {
        int hits = Physics.OverlapSphereNonAlloc(transform.position, battleAI.attackRange + 0.5f, buffer);
        Transform best = null;
        float bestDist = float.MaxValue;
        for (int i = 0; i < hits; i++)
        {
            var col = buffer[i];
            if (col == null || col.gameObject == gameObject) continue;
            if (!IsEnemy(col.gameObject.layer)) continue;
            var hero = col.GetComponentInParent<HeroStats>();
            var unit = col.GetComponentInParent<UnitStats>();
            if (hero == null && unit == null) continue;
            if (hero != null && hero.isDead) continue;
            if (unit != null && unit.isDead) continue;
            Transform root = hero != null ? hero.transform : unit.transform;
            float dd = Vector3.Distance(transform.position, root.position);
            if (dd < bestDist) { bestDist = dd; best = root; }
        }
        return best;
    }

    private void LogStall(Transform target)
    {
        float range = battleAI.attackRange;
        float targetDist = -1f;
        string targetName = "нет";
        if (target != null)
        {
            targetDist = Vector3.Distance(transform.position, target.position);
            targetName = target.name;
        }

        // враг в радиусе стоппера (attackRange − 0.05)?
        Transform nearEnemy = FindNearestEnemyRoot();
        bool enemyInStopRange = false;
        float nearDist = -1f;
        if (nearEnemy != null)
        {
            nearDist = Vector3.Distance(transform.position, nearEnemy.position);
            if (nearDist <= range - 0.05f) enemyInStopRange = true;
        }

        // дистанция до цели по XZ (коллайдеры приподняты — 3D-дистанция больше корневой)
        Vector3 flat = target != null ? target.position - transform.position : Vector3.zero;
        flat.y = 0f;
        float targetFlatDist = target != null ? flat.magnitude : -1f;

        string reason;
        bool targetInRange = target != null && targetDist <= range;
        if (targetInRange)
        {
            reason = "цель В радиусе атаки и путь сброшен — так выглядит боевая стойка BattleAI (он сам делает ResetPath в кадре атаки): если зомби машет руками — это НОРМА, а не стопор; если стоит БЕЗ замаха — пришли скриншот этого лога";
        }
        else if (enemyInStopRange && target != null)
        {
            reason = "ГЛАВНЫЙ ПОДОЗРЕВАЕМЫЙ: враг в зоне стоппера (attackRange − 0.05), но цель BattleAI дальше attackRange — стоппер обнуляет скорость, BattleAI только заново задаёт путь (зомби заморожен на границе)";
        }
        else if (target == null && enemyInStopRange)
        {
            reason = "цели нет, но рядом враг — стоппер держит, марш на ратушу (EnemyMarchToBase) не управляет агентом";
        }
        else if (target == null)
        {
            reason = "цели нет — BattleAI не задаёт путь (марш ведёт EnemyMarchToBase раз в 0.5 с)";
        }
        else if (!agent.hasPath && !agent.pathPending)
        {
            reason = "путь СБРОШЕН при живой цели дальше attackRange — ResetPath делает BattleAI/CombatRangeStopper";
        }
        else if (agent.isStopped)
        {
            reason = "agent.isStopped = true — кто-то остановил агента";
        }
        else if (flipTimes.Count >= 3)
        {
            reason = "цель флипает (" + flipTimes.Count + " смены за 2 с) — переключение Об.52/ретаргет 0.3 с, юнит мечется между целями";
        }
        else
        {
            reason = "путь есть, но агент стоит (autoBraking/stoppingDistance/толпа) — смотри значения ниже";
        }

        Debug.Log("[СТОПОР-ЗОМБИ] " + name + ": " + reason +
                  " | цель='" + targetName + "' (" + (targetDist < 0 ? "—" : targetDist.ToString("F2") + " м") +
                  ", по XZ " + (targetFlatDist < 0 ? "—" : targetFlatDist.ToString("F2") + " м") + ")" +
                  ", ближайший враг='" + (nearEnemy != null ? nearEnemy.name : "нет") + "' (" + (nearDist < 0 ? "—" : nearDist.ToString("F2") + " м") + ")" +
                  ", attackRange=" + range.ToString("F1") +
                  ", hasPath=" + agent.hasPath +
                  ", pathPending=" + agent.pathPending +
                  ", isStopped=" + agent.isStopped +
                  ", autoBraking=" + agent.autoBraking +
                  ", stoppingDistance=" + agent.stoppingDistance.ToString("F2") +
                  ", remaining=" + (agent.hasPath ? agent.remainingDistance.ToString("F2") : "—") + " м" +
                  ", speed=" + agent.speed.ToString("F1") +
                  ", velocity=" + agent.velocity.magnitude.ToString("F2") +
                  ", на NavMesh=" + agent.isOnNavMesh +
                  (flipTimes.Count >= 2 ? ", флипов цели за 2 с: " + flipTimes.Count : ""));
    }

    private static readonly Collider[] buffer = new Collider[24];

    // дубликат приватной BattleAI.AreEnemies (6=PLAYER, 7=ALLIES, 8=NEUTRAL, 9=ENEMY) — сам BattleAI не трогаем
    private bool IsEnemy(int targetLayer)
    {
        int myLayer = gameObject.layer;
        if (myLayer == 6) return (targetLayer == 9 || targetLayer == 8);
        if (myLayer == 7) return (targetLayer == 9);
        if (myLayer == 8) return (targetLayer == 6);
        if (myLayer == 9) return (targetLayer == 6 || targetLayer == 7);
        return false;
    }
}
