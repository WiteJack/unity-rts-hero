using System.Reflection;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// Обновление 64: диагностический логгер стопоров зомби (ОТДЕЛЬНЫЙ файл — BattleAI/CombatRangeStopper/
/// EnemyMarchToBase НЕ тронуты, по правилу владельца «фиксы отдельным файлом»).
///
/// Владелец уточнил: «зомби стопорятся во время движения» — НОВЫЙ баг, появился после починки атаки
/// зомби (правки BattleAI Об.52/Об.54). Кандидаты по коду:
///   1) Об.52: в chase-ветке BattleAI юнит каждые кадр переключается на врага в радиусе атаки,
///      найденного по КОЛЛАЙДЕРУ, а ретаргет ищет по расстоянию до того же коллайдера — цель может
///      флипать; плюс мёртвая зона 2.0–2.5 м (поворот жёстким LookRotation + SetDestination каждый кадр).
///   2) CombatRangeStopper: обнуляет velocity каждый кадр, когда враг ближе attackRange − 0.05.
///   3) Об.54: ретаргет раз в 0.3 с + ранний выход стоящих в CombatRangeStopper.
///
/// Компонент вешается на корень зомби (рядом с BattleAI). Ловит момент «шёл → встал» и пишет в консоль
/// [СТОПОР-ЗОМБИ] с точным состоянием агента и ПОДОЗРЕВАЕМОЙ причиной. Лог раз в 3 с на юнита.
/// После диагностики компонент просто снимается с префаба — в билде он не нужен.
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

    private NavMeshAgent agent;
    private BattleAI battleAI;
    private FieldInfo targetField;           // currentTarget в BattleAI — приватный, читаем отражением (как EnemyMarchToBase)
    private bool wasMoving;
    private float stallTimer;
    private float lastLogTime = -10f;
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
        if (!logStalls || agent == null || battleAI == null) return;

        var myStats = GetComponentInParent<UnitStats>();
        if (myStats != null && myStats.isDead) return;

        float speed = agent.velocity.magnitude;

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
        bool enemyInStopRange = false;
        int hits = Physics.OverlapSphereNonAlloc(transform.position, range + 0.5f, buffer);
        for (int i = 0; i < hits; i++)
        {
            var col = buffer[i];
            if (col == null || col.gameObject == gameObject) continue;
            var hero = col.GetComponentInParent<HeroStats>();
            var unit = col.GetComponentInParent<UnitStats>();
            if (hero == null && unit == null) continue;
            if (hero != null && hero.isDead) continue;
            if (unit != null && unit.isDead) continue;
            if (!IsEnemy(col.gameObject.layer)) continue;
            float d = Vector3.Distance(transform.position, col.transform.position);
            if (d <= range - 0.05f) enemyInStopRange = true;
        }

        string reason;
        if (target == null)
        {
            reason = "цели нет — BattleAI не задаёт путь (марш ведёт EnemyMarchToBase раз в 0.5 с)";
        }
        else if (enemyInStopRange && targetDist <= range + 0.5f)
        {
            reason = "враг в зоне стоппера (attackRange − 0.05) — CombatRangeStopper обнуляет velocity, BattleAI держит на границе 2.0–2.5 м";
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
                  "), attackRange=" + range.ToString("F1") +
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
