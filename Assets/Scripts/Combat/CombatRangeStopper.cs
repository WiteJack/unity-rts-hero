using UnityEngine;
using UnityEngine.AI;

[RequireComponent(typeof(BattleAI))]
public class CombatRangeStopper : MonoBehaviour
{
    [Tooltip("Запас внутрь attackRange из BattleAI (0.05 = тормозит чуть ближе, чтобы BattleAI гарантированно начал удар)")]
    public float stopInsideMargin = 0.05f;

    private BattleAI battleAI;
    private NavMeshAgent agent;
    private HeroMovement heroMovement;
    private int myLayer;
    // ОБНОВЛЕНИЕ 54: общий буфер для OverlapSphereNonAlloc (использование синхронное — безопасно),
    // раньше КАЖДЫЙ юнит КАЖДЫЙ кадр аллоцировал массив в LateUpdate — при сотнях юнитов это
    // давало сотни аллокаций в кадр и подвисания к середине игры.
    private static readonly Collider[] stopBuffer = new Collider[32];

    // ОБНОВЛЕНИЕ 72: кэш reflection-поля BattleAI.currentTarget (private; static readonly — общий для всех юнитов)
    private static System.Reflection.FieldInfo aiTargetField;

    void Start()
    {
        battleAI = GetComponent<BattleAI>();
        agent = GetComponent<NavMeshAgent>();
        if (agent == null) agent = GetComponentInParent<NavMeshAgent>();

        heroMovement = GetComponent<HeroMovement>();
        if (heroMovement == null) heroMovement = GetComponentInParent<HeroMovement>();

        myLayer = gameObject.layer;

        if (agent != null)
        {
            agent.stoppingDistance = 0f;
            agent.autoBraking = true;
        }
    }

    void LateUpdate()
    {
        if (battleAI == null || agent == null || !agent.isOnNavMesh) return;

        // ОБНОВЛЕНИЕ 54 (производительность): стоящему юниту нечего останавливать — пропускаем
        // скан целиком. Юнит в бою уже остановлен BattleAI (ResetPath + velocity=0), идущий юнит
        // имеет путь или скорость — для них проверка ниже выполняется как раньше.
        if (!agent.hasPath && !agent.pathPending && agent.velocity.sqrMagnitude < 0.0001f) return;

        // Если игрок приказал герою бежать — восстанавливаем маршрут, даже если BattleAI успел сделать ResetPath()!
        if (heroMovement != null && heroMovement.isMovingByOrder)
        {
            agent.isStopped = false;
            agent.updateRotation = true;
            if (!agent.hasPath && !agent.pathPending)
            {
                agent.SetDestination(heroMovement.lastOrderPoint);
            }
            return;
        }

        float stopDistance = Mathf.Max(0.1f, battleAI.attackRange - stopInsideMargin);

        // ОБНОВЛЕНИЕ 72: цель BattleAI (private currentTarget) читаем через reflection ОДИН раз за кадр,
        // ДО перебора коллайдеров — чтобы решить, «достаёт» ли BattleAI свою цель.
        if (aiTargetField == null)
        {
            aiTargetField = typeof(BattleAI).GetField("currentTarget",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
        }
        Transform aiTarget = aiTargetField != null ? aiTargetField.GetValue(battleAI) as Transform : null;
        // ОБНОВЛЕНИЕ 54: OverlapSphereNonAlloc со статическим буфером — без аллокаций в кадре
        int hitCount = Physics.OverlapSphereNonAlloc(transform.position, battleAI.attackRange + 1f, stopBuffer);

        for (int i = 0; i < hitCount; i++)
        {
            var col = stopBuffer[i];
            if (col == null || col.gameObject == this.gameObject) continue;
            if (!IsValidEnemyLayer(col.gameObject.layer)) continue;

            var hero = col.GetComponentInParent<HeroStats>();
            var unit = col.GetComponentInParent<UnitStats>();
            
            if (hero == null && unit == null) continue;
            if (hero != null && hero.isDead) continue;
            if (unit != null && unit.isDead) continue;

            Transform enemyRoot = col.transform.root;
            if (hero != null) enemyRoot = hero.transform;
            else if (unit != null) enemyRoot = unit.transform;
            
            float centerDistance = Vector3.Distance(transform.position, enemyRoot.position);

            if (centerDistance <= stopDistance)
            {
                // ОБНОВЛЕНИЕ 72 (обрыв walk-анимации при ходьбе): глушим юнит ТОЛЬКО когда BattleAI
                // реально достаёт свою цель. Стоппер меряет по КОРНЮ, а BattleAI бьёт по ПРИПОДНЯТОМУ
                // КОЛЛАЙДЕРУ — раньше стоппер замирал юнита там, где BattleAI ещё НЕ может ударить:
                // chase каждый кадр задаёт путь, стоппер этот же путь убивает и обнуляет velocity,
                // а anim.SetFloat("Speed", agent.velocity.magnitude) в BattleAI дёргается 0 <-> скорость —
                // walk-анимация рвётся прямо при ходьбе. Теперь, если цель BattleAI вне радиуса атаки,
                // юнита НЕ глушим: он непрерывной походкой доходит до ударной дистанции (анимация ходьбы
                // играет без обрывов, заодно уходит вечное застывание «лицом к лицу»), и лишь когда
                // BattleAI может бить — встаёт в боевую стойку как раньше. Цели нет (марш) — как раньше.
                if (aiTarget == null ||
                    Vector3.Distance(transform.position, aiTarget.position) <= battleAI.attackRange)
                {
                    if (agent.hasPath) agent.ResetPath();
                    agent.velocity = Vector3.zero;
                }
                break;
            }
        }
    }

    private bool IsValidEnemyLayer(int targetLayer)
    {
        if (myLayer == 6) return (targetLayer == 9 || targetLayer == 8);
        if (myLayer == 7) return (targetLayer == 9);
        if (myLayer == 8) return (targetLayer == 6);
        if (myLayer == 9) return (targetLayer == 6 || targetLayer == 7);
        return false;
    }
}
