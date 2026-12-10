using UnityEngine;

/// <summary>
/// Обновление 57: геройский вариант фикс-поворота атаки.
///
/// Проблема (видео владельца, ~7-я секунда): обычный AttackYawFix на герое вращает
/// модельку на 90 градусов на время атаки, а клипы героя НЕ запечены с разворотом —
/// в итоге герой во время удара смотрит не туда, куда бьёт.
///
/// Решение: этот компонент — наследник AttackYawFix, BattleAI продолжает вызывать
/// BeginAttack() через базовый класс, но доворот по умолчанию НУЛЕВОЙ
/// (heroAttackYawOffset = 0): моделька героя остаётся смотрящей туда, куда
/// BattleAI разворачивает корень юнита (то есть на цель удара).
///
/// КАК ИСПОЛЬЗОВАТЬ: на префабе героя СНЯТЬ обычный AttackYawFix и повесить
/// HeroAttackYawFix в то же место. Если у героя всё-таки понадобится доворот
/// (другая анимация атаки) — поменять heroAttackYawOffset в инспекторе (90 или -90).
/// </summary>
public class HeroAttackYawFix : AttackYawFix
{
    [Tooltip("Геройский доворот модельки во время атаки, градусы. 0 = не вращать (клипы героя не запечены с разворотом корпуса).")]
    [SerializeField] private float heroAttackYawOffset = 0f;

    private void Awake()
    {
        // BattleAI держит ссылку типа AttackYawFix и вызывает БАЗОВЫЙ BeginAttack,
        // который читает поле attackYawOffset базы — синхронизируем в него наш угол.
        attackYawOffset = heroAttackYawOffset;
    }

#if UNITY_EDITOR
    private void OnValidate()
    {
        // чтобы угол из инспектора применялся и в редакторе (до запуска игры)
        attackYawOffset = heroAttackYawOffset;
    }
#endif
}
