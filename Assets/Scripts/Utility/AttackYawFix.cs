using UnityEngine;

/// <summary>
/// Обновление 55: поворот модельки ВО ВРЕМЯ атаки.
///
/// Проблема: attack-клипы (Mixamo) у некоторых юнитов запечены с разворотом
/// корпуса/бёдер на ~90° относительно оси юнита — idle и бег смотрят правильно,
/// а в замахе персонажа разворачивает вбок. BattleAI каждый кадр атаки доворачивает
/// КОРЕНЬ юнита на цель (LookRotation), поэтому доворачивать надо именно дочернюю
/// модельку — что этот компонент и делает.
///
/// Как пользоваться: повесить ТОЛЬКО на проблемных юнитов — на корень модельки
/// (объект с Animator или его родитель внутри юнита). Угол attackYawOffset
/// подбирается по скриншоту: 90 (по часовой, если смотреть сверху) или -90.
/// BattleAI сам вызывает BeginAttack() в кадр старта атаки и передаёт реальную
/// длительность клипа; компонент возвращает поворот, когда клип отыграл.
/// Юниты без этого компонента не затронуты.
/// </summary>
// Обновление 77: порядок исполнения 32000 — Update/LateUpdate этого скрипта идут ПОСЛЕ BattleAI и
// CombatRangeStopper, иначе они успевают перетереть наш агент в том же кадре.
[DefaultExecutionOrder(32000)]
public class AttackYawFix : MonoBehaviour
{
    [Header("Поворот во время атаки")]
    [Tooltip("Угол доворота модельки по Y на время атаки, градусы. 90 или -90 — подбирается по скриншоту.")]
    public float attackYawOffset = 90f;

    [Tooltip("Запас после конца клипа перед возвратом поворота, сек.")]
    public float restorePadding = 0.05f;

    [Header("ОБНОВЛЕНИЕ 78: взгляд на врага во время удара")]
    [Tooltip("Пока играет клип атаки, моделька каждый кадр доворачивается НА ЦЕЛЬ BattleAI (currentTarget, читается через reflection) с учётом attackYawOffset. Так юнит смотрит на врага, даже если корень повёрнут в другую сторону. Выключи, чтобы вернуть старое поведение (только статичный доворот).")]
    public bool faceAttackTarget = true;

    [Tooltip("Что поворачивать. Пусто = этот объект. Если компонент случайно висит на КОРНЕ юнита (рядом с NavMeshAgent/BattleAI) — возьмём корень модельки автоматически, иначе закрутили бы весь юнит вместе с NavMeshAgent.")]
    public Transform visualRoot;

    private Quaternion capturedLocalRotation;
    private bool rotated;
    private float restoreAtTime;
    private bool warnedNoRoot; // чтобы не спамить логом каждую атаку

    [Header("ОБНОВЛЕНИЕ 70: гарантия выхода героя из боя по клику")]
    [Tooltip("Пока герою отдан приказ движения (клик по земле/врагу), каждый кадр восстанавливаем его путь: BattleAI (ResetPath в бою) больше не может «запереть» героя в бою. У обычных мобов HeroMovement нет — блок молчит. Поворот модельки во время атаки НЕ изменён.")]
    public bool fixHeroCombatExit = true;

    private NavMeshAgent moveAgent;
    private HeroMovement heroMove;
    private bool wasMovingByOrder;

    // Обновление 77: читаем приватное currentTarget у BattleAI (без правки самого BattleAI),
    // чтобы знать, находится ли герой ещё в бою.
    private static System.Reflection.FieldInfo aiTargetField;
    private BattleAI myBattleAI;

    void Awake()
    {
        if (visualRoot == null) visualRoot = ResolveVisualRoot();

        // ОБНОВЛЕНИЕ 70: агента и HeroMovement ищем на юните (компонент может висеть на корне модельки)
        moveAgent = GetComponent<NavMeshAgent>();
        if (moveAgent == null) moveAgent = GetComponentInParent<NavMeshAgent>();
        heroMove = GetComponent<HeroMovement>();
        if (heroMove == null) heroMove = GetComponentInParent<HeroMovement>();

        // Обновление 77: BattleAI рядом с героем + приватное поле currentTarget для проверки боя.
        myBattleAI = GetComponent<BattleAI>();
        if (myBattleAI == null) myBattleAI = GetComponentInParent<BattleAI>();
        if (aiTargetField == null)
            aiTargetField = typeof(BattleAI).GetField("currentTarget",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
    }

    // Выбор объекта для поворота: сам объект с компонентом, либо авто-поиск модельки,
    // если компонент ошибочно повесили на корень юнита (там же, где NavMeshAgent/BattleAI).
    private Transform ResolveVisualRoot()
    {
        bool onUnitRoot = GetComponent<NavMeshAgent>() != null || GetComponent<BattleAI>() != null;
        if (!onUnitRoot) return transform;

        Animator childAnim = GetComponentInChildren<Animator>();
        if (childAnim != null && childAnim.transform != transform)
        {
            // корень модельки = родитель объекта с Animator (если Animator не на самом корне юнита)
            return childAnim.transform.parent != null ? childAnim.transform.parent : childAnim.transform;
        }

        Debug.LogWarning("[ПОВОРОТ АТАКИ] " + name + ": компонент висит на КОРНЕ юнита, а моделька с Animator внутри не найдена — поворот применяться НЕ будет. Повесь компонент на объект модельки.");
        return null;
    }

    /// <summary>
    /// Вызывается BattleAI в кадр старта атаки.
    /// duration — реальная длительность клипа в секундах (длина клипа / множитель скорости).
    /// </summary>
    public void BeginAttack(float duration)
    {
        if (visualRoot == null)
        {
            if (!warnedNoRoot)
            {
                warnedNoRoot = true;
                Debug.LogWarning("[ПОВОРОТ АТАКИ] " + name + ": visualRoot не найден — поворот во время атаки НЕ применяется (моделька не назначена в инспекторе).");
            }
            return;
        }

        if (rotated)
        {
            // атака перезапустилась, пока предыдущая ещё играла — просто продлеваем время возврата
            restoreAtTime = Time.time + duration + restorePadding;
            return;
        }

        capturedLocalRotation = visualRoot.localRotation;
        visualRoot.localRotation = capturedLocalRotation * Quaternion.Euler(0f, attackYawOffset, 0f);
        rotated = true;
        restoreAtTime = Time.time + duration + restorePadding;
    }

    private void Restore()
    {
        if (!rotated) return;
        if (visualRoot != null) visualRoot.localRotation = capturedLocalRotation;
        rotated = false;
    }

    // ОБНОВЛЕНИЕ 78: взгляд на врага во время удара.
    // Раньше BeginAttack лишь поворачивал модельку на СТАТИЧНЫЙ attackYawOffset относительно корня юнита —
    // если корень сам смотрел не на врага, удар уходил «мимо взгляда». Теперь пока играет клип атаки,
    // каждый кадр (LateUpdate — ПОСЛЕ аниматора, он не перетирает) ставим модельку так, будто корень
    // смотрит точно на цель BattleAI: направление на цель + тот же attackYawOffset, что и раньше.
    // Цель читаем у BattleAI через reflection (currentTarget) — сам BattleAI по-прежнему не тронут.
    // Работает и для героя, и для мобов с этим компонентом; после клипа Restore возвращает исходный поворот.
    private void AimModelAtTarget()
    {
        if (visualRoot == null) return;

        Transform target = (myBattleAI != null && aiTargetField != null)
            ? aiTargetField.GetValue(myBattleAI) as Transform
            : null;
        if (target == null) return; // цели нет (сброшена/умерла) — держим обычный доворот из BeginAttack

        Vector3 toTarget = target.position - transform.position;
        toTarget.y = 0f;
        if (toTarget.sqrMagnitude < 0.0001f) return; // цель в той же точке — крутить некуда

        // та же конвенция, что в BeginAttack (статичный офсет поверх направления на цель),
        // поэтому удар выглядит одинаково и когда корень смотрит на врага, и когда нет
        visualRoot.rotation = Quaternion.LookRotation(toTarget) * Quaternion.Euler(0f, attackYawOffset, 0f);
    }

    void LateUpdate()
    {
        if (rotated && Time.time >= restoreAtTime) Restore();

        // ОБНОВЛЕНИЕ 78: пока играет клип атаки — держим модельку носом на врага
        if (rotated && faceAttackTarget) AimModelAtTarget();

        // ОБНОВЛЕНИЕ 70: почему герой «не мог выйти из боя».
        // В рукопашном бою BattleAI каждый кадр делает agent.ResetPath() — он убивал путь, заданный кликом,
        // пока тот ещё считался (pathPending). Раньше героя спасала ветка восстановления пути в
        // CombatRangeStopper, но Обновление 54 добавило туда ранний выход для СТОЯЩИХ юнитов
        // (нет пути и нет pending — выходим ДО ветки героя). Итог: путь клика убит и не восстанавливается,
        // герой навсегда заперт в бою. Лечим здесь, в фикс-файле: пока у героя есть приказ движения,
        // LateUpdate-ом (это ПОСЛЕ BattleAI) гарантируем путь к точке приказа. Как только путь построен,
        // BattleAI сам видит agent.hasPath у героя и сбрасывает цель — бой прерван. У мобов HeroMovement
        // нет, поэтому на них блок не работает вовсе.
        HeroExitCombatGuard();
    }

    // Обновление 77: guard работает каждый кадр в Update тоже — так защита пути вступает в силу
    // сразу после BattleAI в этом же кадре, а не только после всех скриптов в LateUpdate.
    void Update()
    {
        HeroExitCombatGuard();
    }

    // ОБНОВЛЕНИЕ 77: почему герой «приклеивался» после удара.
    // Выход из боя у BattleAI — это проверка В НАЧАЛЕ Update: agent.hasPath → currentTarget = null.
    // Но в радиусе удара ветка атаки каждый кадр делает agent.ResetPath() при !agent.isStopped — и убивает
    // путь клика ПОКА ТОТ СЧИТАЕТСЯ (pathPending) → hasPath никогда не становится true → герой заперт в бою,
    // клик «отход» игнорируется. Вне радиуса chase-ветка лишь перезаписывает destination,
    // не уничтожая запрос пути — поэтому до первого удара всё работало.
    // Лечение (только здесь, в фикс-файле): пока у BattleAI есть цель (currentTarget, читаем через reflection)
    // и у героя есть приказ движения — ставим agent.isStopped = true: ветка атаки делает ResetPath
    // ТОЛЬКО при !isStopped, значит путь клика выживает, BattleAI сам видит hasPath и сбрасывает цель — бой прерван.
    // Как только цель сброшена — снимаем isStopped и держим путь к точке приказа (логика Обновления 70).
    // У мобов HeroMovement нет — на них блок не работает вовсе.
    private void HeroExitCombatGuard()
    {
        if (!fixHeroCombatExit || heroMove == null || moveAgent == null) return;
        if (!heroMove.isMovingByOrder)
        {
            wasMovingByOrder = false;
            return;
        }
        if (!moveAgent.isOnNavMesh) return;

        if (!wasMovingByOrder)
        {
            wasMovingByOrder = true;
            Debug.Log("[ВЫХОД ИЗ БОЯ] " + name + ": приказ движения получен — путь героя держим вне боя (точка: " + heroMove.lastOrderPoint + ")");
        }

        moveAgent.updateRotation = true;

        Transform aiTarget = (myBattleAI != null && aiTargetField != null)
            ? aiTargetField.GetValue(myBattleAI) as Transform
            : null;

        if (aiTarget != null)
        {
            // ещё в бою: защищаем путь клика от ResetPath ветки атаки
            if (!moveAgent.pathPending && !moveAgent.hasPath)
            {
                moveAgent.SetDestination(heroMove.lastOrderPoint);
            }
            moveAgent.isStopped = true;
        }
        else
        {
            // цель сброшена — герой свободен, восстанавливаем движение к точке приказа
            moveAgent.isStopped = false;
            if (!moveAgent.pathPending &&
                (!moveAgent.hasPath || (moveAgent.destination - heroMove.lastOrderPoint).sqrMagnitude > 0.0025f))
            {
                moveAgent.SetDestination(heroMove.lastOrderPoint);
            }
        }
    }

    void OnDisable()
    {
        // смерть/выключение юнита — не оставляем модельку свёрнутой (респавн тем же объектом)
        Restore();
    }
}
