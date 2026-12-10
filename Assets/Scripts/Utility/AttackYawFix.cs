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
public class AttackYawFix : MonoBehaviour
{
    [Header("Поворот во время атаки")]
    [Tooltip("Угол доворота модельки по Y на время атаки, градусы. 90 или -90 — подбирается по скриншоту.")]
    public float attackYawOffset = 90f;

    [Tooltip("Запас после конца клипа перед возвратом поворота, сек.")]
    public float restorePadding = 0.05f;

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

    void Awake()
    {
        if (visualRoot == null) visualRoot = ResolveVisualRoot();

        // ОБНОВЛЕНИЕ 70: агента и HeroMovement ищем на юните (компонент может висеть на корне модельки)
        moveAgent = GetComponent<NavMeshAgent>();
        if (moveAgent == null) moveAgent = GetComponentInParent<NavMeshAgent>();
        heroMove = GetComponent<HeroMovement>();
        if (heroMove == null) heroMove = GetComponentInParent<HeroMovement>();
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

    void LateUpdate()
    {
        if (rotated && Time.time >= restoreAtTime) Restore();

        // ОБНОВЛЕНИЕ 70: почему герой «не мог выйти из боя».
        // В рукопашном бою BattleAI каждый кадр делает agent.ResetPath() — он убивал путь, заданный кликом,
        // пока тот ещё считался (pathPending). Раньше героя спасала ветка восстановления пути в
        // CombatRangeStopper, но Обновление 54 добавило туда ранний выход для СТОЯЩИХ юнитов
        // (нет пути и нет pending — выходим ДО ветки героя). Итог: путь клика убит и не восстанавливается,
        // герой навсегда заперт в бою. Лечим здесь, в фикс-файле: пока у героя есть приказ движения,
        // LateUpdate-ом (это ПОСЛЕ BattleAI) гарантируем путь к точке приказа. Как только путь построен,
        // BattleAI сам видит agent.hasPath у героя и сбрасывает цель — бой прерван. У мобов HeroMovement
        // нет, поэтому на них блок не работает вовсе.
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

        moveAgent.isStopped = false;
        moveAgent.updateRotation = true;
        if (!moveAgent.pathPending &&
            (!moveAgent.hasPath || (moveAgent.destination - heroMove.lastOrderPoint).sqrMagnitude > 0.0025f))
        {
            moveAgent.SetDestination(heroMove.lastOrderPoint);
        }
    }

    void OnDisable()
    {
        // смерть/выключение юнита — не оставляем модельку свёрнутой (респавн тем же объектом)
        Restore();
    }
}
