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
}
