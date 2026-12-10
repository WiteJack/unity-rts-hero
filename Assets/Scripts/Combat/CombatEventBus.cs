using System;
using UnityEngine;

/// <summary>
/// ОБНОВЛЕНИЕ 46: статическая шина боевых событий.
/// Центральные точки урона (BattleAI.ApplyDamageToTarget, ShooterProjectileAttack.OnProjectileImpact,
/// TowerAttack.DealDamageTo*) публикуют события до и после применения TakeDamage —
/// так проки снаряжения (EquipmentProcs) видят КАЖДЫЙ удар, не трогая HeroStats/UnitStats.
///
/// BeforeDamage — подписчики могут снизить amount (блоки «Башенный щит») или добавить
/// (игнор защиты «Вольфрамовые снаряды»). После публикации вызвавший берёт dmgEvent.amount.
/// AfterDamage — срабатывает только если dealt > 0: счётчики ударов, кровотечение, отражение и т.д.
/// </summary>
public class DamageEvent
{
    public GameObject source;   // кто нанёс удар
    public GameObject target;   // кто получил удар
    public float amount;        // входящий урон (может быть изменён в BeforeDamage)
    public bool isPhysical;     // физический ли удар (для отражения «Эгиды бастиона»)
    public float dealt;         // сколько реально снято после TakeDamage (для AfterDamage)
}

public static class CombatEventBus
{
    public static event Action<DamageEvent> BeforeDamage;
    public static event Action<DamageEvent> AfterDamage;

    public static void PublishBefore(DamageEvent e)
    {
        if (e == null) return;
        BeforeDamage?.Invoke(e);
    }

    public static void PublishAfter(DamageEvent e)
    {
        if (e == null) return;
        AfterDamage?.Invoke(e);
    }
}
