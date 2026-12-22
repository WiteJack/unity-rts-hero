using UnityEngine;
using System.Reflection;

/// <summary>
/// ОБНОВЛЕНИЕ 87 — отдельный скрипт героя: «анимация атаки всегда заканчивается» (идея владельца).
///
/// Проблема (гонка): цель умирает, а BattleAI.currentTarget продолжает указывать на труп
/// до следующего перескана целей (≤ 0.3 с, Об.54). Если в этом окне успевает наступить
/// nextAttackTime — BattleAI запускает НОВЫЙ замах по мёртвой цели (PlayAttackAnimation).
/// Сам УРОН по трупу уже отсечён в BattleAI.ApplyDamageToTarget — но ВИДИМЫЙ лишний
/// замах остаётся, и игрок видит «герой бьёт ещё раз после смерти противника».
///
/// Механизм (аниматор и BattleAI НЕ трогаем):
/// - следим за целью героя: валидная (живой враг) → невалидная (null или isDead) = КОНЕЦ БОЯ;
/// - в момент конца боя замораживаем private BattleAI.nextAttackTime на finishGuardTime секунд:
///   новый замах невозможен, а ТЕКУЩИЙ клип атаки доигрывает ЕСТЕСТВЕННО до конца —
///   ровно то, что просил владелец («анимация атаки всегда заканчивается»);
/// - появился новый валидный враг (новый бой) → nextAttackTime = Time.time: бить можно сразу,
///   ничего не «залипает»;
/// - смена цели A→B напрямую (без null) переходом не считается — ложных срабатываний нет;
/// - герой мёртв → скрипт бездействует.
///
/// Вешается ВРУЧНУЮ на префаб героя (как ZombieAttackAnimLock на зомби, Об.82).
/// Доступ к приватным полям BattleAI — reflection (проверенный паттерн AttackYawFix/ZombieAttackAnimLock).
/// </summary>
public class HeroAttackFinisher : MonoBehaviour
{
    [Header("ОБНОВЛЕНИЕ 87: гашение лишнего замаха после конца боя")]
    [Tooltip("На сколько секунд замораживать nextAttackTime после смерти/исчезновения цели. Текущий клип атаки за это время доигрывает естественно.")]
    public float finishGuardTime = 0.4f;

    [Tooltip("Писать в консоль моменты конца/начала боя ([АТАКА-ФИНИШ]).")]
    public bool logEvents = true;

    private BattleAI battleAI;
    private HeroStats myHeroStats;
    private UnitStats myUnitStats;
    private FieldInfo aiTargetField;      // private BattleAI.currentTarget
    private FieldInfo nextAttackTimeField; // private BattleAI.nextAttackTime

    private bool wasValid = false;   // состояние боя на прошлом кадре
    private bool hasState = false;   // false пока не сделана первая оценка (чтобы первый кадр не считался переходом)

    void Start()
    {
        myHeroStats = GetComponent<HeroStats>();
        if (myHeroStats == null) myHeroStats = GetComponentInParent<HeroStats>();
        myUnitStats = GetComponent<UnitStats>();
        if (myUnitStats == null) myUnitStats = GetComponentInParent<UnitStats>();

        aiTargetField = typeof(BattleAI).GetField("currentTarget", BindingFlags.NonPublic | BindingFlags.Instance);
        nextAttackTimeField = typeof(BattleAI).GetField("nextAttackTime", BindingFlags.NonPublic | BindingFlags.Instance);
        if (aiTargetField == null || nextAttackTimeField == null)
        {
            Debug.LogError("[АТАКА-ФИНИШ] Не нашёл приватные поля BattleAI (currentTarget/nextAttackTime) — скрипт отключён");
            enabled = false;
            return;
        }
        TryFindBattleAI();
    }

    private void TryFindBattleAI()
    {
        if (battleAI != null) return;
        battleAI = GetComponent<BattleAI>();
        if (battleAI == null) battleAI = GetComponentInParent<BattleAI>();
    }

    void Update()
    {
        if (battleAI == null)
        {
            TryFindBattleAI();
            if (battleAI == null) return;
        }
        // Герой мёртв — боёв больше нет, ничего не делаем
        if (myHeroStats != null && myHeroStats.isDead) return;

        var target = aiTargetField.GetValue(battleAI) as Transform;
        bool valid = target != null && TargetAlive(target);

        if (!hasState)
        {
            // Первая оценка — просто запоминаем состояние, переход не срабатывает
            wasValid = valid;
            hasState = true;
            return;
        }

        if (wasValid && !valid)
        {
            // КОНЕЦ БОЯ: цель умерла или исчезла. Гасим СЛЕДУЮЩИЙ замах — текущий клип доигрывает сам.
            nextAttackTimeField.SetValue(battleAI, Time.time + finishGuardTime);
            if (logEvents)
            {
                string reason = target == null ? "цель исчезла" : "цель умерла";
                Debug.Log($"[АТАКА-ФИНИШ] Бой закончился ({reason}) — следующий замах погашен на {finishGuardTime:0.00} с, текущая анимация атаки доигрывает до конца");
            }
        }
        else if (!wasValid && valid)
        {
            // НОВЫЙ БОЙ: появился живой враг — размораживаем, бить можно сразу
            nextAttackTimeField.SetValue(battleAI, Time.time);
            if (logEvents)
                Debug.Log("[АТАКА-ФИНИШ] Новый бой — замах разрешён сразу");
        }

        wasValid = valid;
    }

    /// <summary>Жив ли враг: isDead публичный и у HeroStats, и у UnitStats (герой/моб).</summary>
    private bool TargetAlive(Transform target)
    {
        var hs = target.GetComponent<HeroStats>();
        if (hs == null) hs = target.GetComponentInParent<HeroStats>();
        if (hs != null) return !hs.isDead;
        var us = target.GetComponent<UnitStats>();
        if (us == null) us = target.GetComponentInParent<UnitStats>();
        if (us != null) return !us.isDead;
        return true; // не нашли статы — не мешаем (урон всё равно отсечён в BattleAI)
    }
}
