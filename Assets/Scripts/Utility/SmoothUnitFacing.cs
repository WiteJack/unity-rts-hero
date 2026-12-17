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
/// </summary>
public class SmoothUnitFacing : MonoBehaviour
{
    [Tooltip("Максимальная скорость доворота корня, градусы/сек.")]
    public float maxDegreesPerSecond = 720f;

    [Tooltip("Порог срабатывания, градусы. Скачки поворота меньше порога не трогаем (это нормальная логика поворота, а не дёрганье).")]
    public float snapThresholdDegrees = 15f;

    private Quaternion lastRotation;
    private bool hasLast;

    // ===== ОБНОВЛЕНИЕ 71: разморозка зомби в «мёртвой зоне» =====
    // Корень причины застываний: CombatRangeStopper держит зомби по КОРНЮ (root-dist <= attackRange - 0.05),
    // а BattleAI выбирает целью КОЛЛАЙДЕР (приподнят над землёй) и бьёт, только когда дистанция
    // ДО КОЛЛАЙДЕРА <= attackRange. Из-за высоты коллайдера она всегда больше дистанции до корня:
    // зомби уже остановлен стоппером (близко по корню), но BattleAI считает цель вне радиуса атаки —
    // chase каждый кадр задаёт путь, стоппер этот же путь убивает. Зомби застывает навсегда.
    // Прошлые попытки (Об.66/68) писали цель раз в 0.4 с, и скан BattleAI (0.3 с) тут же
    // возвращал коллайдер — выходило дёрганье. Здесь запись идёт КАЖДЫЙ кадр в LateUpdate
    // (после BattleAI.Update), поэтому откатить её скан не успевает. Триггер максимально узкий:
    // цель BattleAI жива, ДО ЕЁ КОЛЛАЙДЕРА дальше attackRange, а ДО ЕЁ ЖЕ КОРНЯ ближе attackRange.
    // Во всех остальных состояниях зомби не трогаем вовсе.
    [Header("ОБНОВЛЕНИЕ 71: разморозка в мёртвой зоне (стоппер меряет корень, BattleAI — коллайдер)")]
    [Tooltip("Если цель BattleAI (коллайдер) вне радиуса атаки, а её КОРЕНЬ внутри — каждый кадр переключает BattleAI на корень. Снимает вечное застывание зомби у врага. На объектах без BattleAI молчит.")]
    public bool fixDeadZoneStance = true;

    private BattleAI battleAI;
    private static System.Reflection.FieldInfo targetField; // BattleAI.currentTarget (private)
    private Transform lastFixedRoot;

    private void OnEnable()
    {
        lastRotation = transform.rotation;
        hasLast = true;
    }

    private void OnDisable()
    {
        hasLast = false; // после респавна/телепорта начинаем заново, без лишнего доворота
    }

    private void LateUpdate()
    {
        FixDeadZoneTarget(); // ОБНОВЛЕНИЕ 71: разморозка — до сглаживания поворота, чтобы кадр был консистентным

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
    }

    // ОБНОВЛЕНИЕ 71: единственное лекарство от мёртвой зоны без правок BattleAI —
    // перенацелить его с коллайдера на КОРЕНЬ того же врага, когда коллайдер «вне досягаемости»,
    // а корень — в радиусе атаки. Дистанции считаем от battleAI.transform (компонент может
    // висеть и не на самом корне юнита). Урон и лимит дальности удара это переживают:
    // ApplyDamageToTarget ищет статы через GetComponentInParent, а дистанция до корня
    // МЕНЬШЕ дистанции до приподнятого коллайдера, так что лимит удара проходит даже легче.
    private void FixDeadZoneTarget()
    {
        if (!fixDeadZoneStance) return;

        if (battleAI == null)
        {
            battleAI = GetComponent<BattleAI>();
            if (battleAI == null) battleAI = GetComponentInParent<BattleAI>();
            if (battleAI == null) return; // не юнит — просто сглаживатель поворота
        }
        if (targetField == null)
        {
            targetField = typeof(BattleAI).GetField("currentTarget",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            if (targetField == null)
            {
                Debug.LogWarning("[МЁРТВАЯ ЗОНА] " + name + ": у BattleAI не найдено поле currentTarget — разморозка отключена.");
                fixDeadZoneStance = false;
                return;
            }
        }

        var target = targetField.GetValue(battleAI) as Transform;
        if (target == null) { lastFixedRoot = null; return; }

        float attackRange = battleAI.attackRange;
        float targetDist = Vector3.Distance(battleAI.transform.position, target.position);
        if (targetDist <= attackRange) { lastFixedRoot = null; return; } // BattleAI и так бьёт — не мешаем

        Transform root = target.root;
        if (root == null || root == target) return; // цель уже корень — разморозить нечего

        float rootDist = Vector3.Distance(battleAI.transform.position, root.position);
        if (rootDist > attackRange) return; // корень тоже далеко — обычная погоня, не лезем

        // Мёртвая зона подтверждена: цель-коллайдер недостижима, её корень в радиусе атаки.
        targetField.SetValue(battleAI, root);
        if (lastFixedRoot != root)
        {
            lastFixedRoot = root;
            Debug.Log("[МЁРТВАЯ ЗОНА] " + name + ": цель " + target.name + " на " + targetDist.ToString("0.00") +
                " м (вне радиуса " + attackRange.ToString("0.0") + "), а её корень на " + rootDist.ToString("0.00") +
                " м — переключаю BattleAI на корень, застывание снято.");
        }
    }
}
