using System.Reflection;
using UnityEngine;

/// <summary>
/// Обновление 68: доворот модельки героя держится ВСЁ ВРЕМЯ БОЯ (по просьбе владельца —
/// «пока он в бою его моделька находилась в этих 90 градусах»), а не только на клипе атаки.
///
/// Почему покадровая запись обязательна: клипы (Andron_Attack и др.) запечены с разворотом
/// корпуса (Root Transform Rotation, Bake Into Pose) — Animator каждый кадр пишет поворот
/// модельки, и наша запись в LateUpdate (ПОСЛЕ обновления аниматора) всегда последняя в кадре.
/// Этот механизм в Об.67 сработал и на клипе атаки — владелец подтвердил.
///
/// КОГДА ДЕРЖИМ (любое из):
///   1) играет клип атаки (имя клипа содержит «ttack»: Andron_Attack / Zombie_Attack / Attack ...);
///   2) holdInCombat = true и у BattleAI есть цель в радиусе атаки + 0.5 (зона жёсткого
///      LookRotation — BattleAI уже доворачивает КОРЕНЬ юнита на цель там, юнит «в бою»).
///      В ПОГОНЕ за далёкой целью и при обычной ходьбе доворота НЕТ — «ходит задом» не появится:
///      BattleAI сам сбрасывает currentTarget, когда герою отдан приказ движения.
///
/// Базовый AttackYawFix НЕ тронут (воля владельца): его BeginAttack/Restore работают как раньше,
/// наша покадровая запись просто перекрывает результат в том же кадре.
/// </summary>
public class HeroAttackYawFix : AttackYawFix
{
    [Header("Обновление 68 — доворот на всё время боя")]
    [Tooltip("Доворот модельки во время боя, градусы. 90 или -90 — подобрать по видео. (Старое имя поля сохранено, значение из инспектора не потеряется.)")]
    [SerializeField] private float heroAttackYawOffset = 90f;

    [Tooltip("Держать доворот всё время, пока у BattleAI есть цель в радиусе атаки (+0.5), а не только на клипе атаки.")]
    [SerializeField] private bool holdInCombat = true;

    private Animator animator;
    private BattleAI battleAI;
    private FieldInfo targetField;          // currentTarget в BattleAI — приватный, читаем отражением
    private Quaternion idleLocalRotation;   // «чистый» поворот модельки вне боя (захват каждый кадр вне боя)
    private bool overriding;

    private void Start()
    {
        attackYawOffset = heroAttackYawOffset; // синхронизируем с базой, чтобы её одиночная запись совпадала с нашей
        animator = GetComponentInChildren<Animator>();
        battleAI = GetComponent<BattleAI>();
        if (battleAI == null) battleAI = GetComponentInParent<BattleAI>();
        if (battleAI != null)
        {
            targetField = typeof(BattleAI).GetField("currentTarget", BindingFlags.NonPublic | BindingFlags.Instance);
        }
        Debug.Log("[ПОВОРОТ АТАКИ] " + name + ": доворот атаки = " + heroAttackYawOffset.ToString("0") +
                  "° (покадрово; держится всё время боя = " + holdInCombat + "), моделька = '" +
                  (visualRoot != null ? visualRoot.name : "НЕ НАЙДЕНА (проверь, что Animator есть у дочерней модельки)") +
                  "', аниматор = " + (animator != null ? animator.name : "НЕ НАЙДЕН (доворот на клипе работать не будет!)") +
                  ", BattleAI = " + (battleAI != null ? battleAI.name : "НЕ НАЙДЕН (доворот «в бою» работать не будет!)"));
    }

    private void LateUpdate()
    {
        if (visualRoot == null) return;

        if (ShouldHold())
        {
            overriding = true;
            // пишем ПОСЛЕ аниматора каждый кадр — клип не может затереть
            visualRoot.localRotation = idleLocalRotation * Quaternion.Euler(0f, heroAttackYawOffset, 0f);
        }
        else if (overriding)
        {
            visualRoot.localRotation = idleLocalRotation; // бой/клип кончились — возвращаем «чистый» поворот
            overriding = false;
        }
        else
        {
            idleLocalRotation = visualRoot.localRotation; // постоянный захват «чистого» поворота вне боя
        }
    }

    // держать доворот: играет клип атаки ИЛИ (holdInCombat и цель BattleAI в радиусе атаки + 0.5)
    private bool ShouldHold()
    {
        if (IsAttackClipPlaying()) return true;
        if (!holdInCombat || battleAI == null || targetField == null) return false;
        Transform target = targetField.GetValue(battleAI) as Transform;
        if (target == null) return false; // боя нет (BattleAI сбрасывает цель и при приказе движения героя)
        return Vector3.Distance(transform.position, target.position) <= battleAI.attackRange + 0.5f;
    }

    // играет ли сейчас клип атаки: имя клипа содержит «ttack» (Attack / attack в любом имени:
    // Andron_Attack, Zombie_Attack, Attack...). Idle/Run/Death не содержат — не срабатывают.
    private bool IsAttackClipPlaying()
    {
        if (animator == null) return false;
        var clips = animator.GetCurrentAnimatorClipInfo(0);
        for (int i = 0; i < clips.Length; i++)
        {
            var clip = clips[i].clip;
            if (clip != null && clip.name.Contains("ttack")) return true;
        }
        return false;
    }

    private void OnDisable()
    {
        // смерть/выключение юнита во время боя — не оставляем модельку свёрнутой (респавн тем же объектом)
        if (overriding && visualRoot != null)
        {
            visualRoot.localRotation = idleLocalRotation;
            overriding = false;
        }
    }
}
