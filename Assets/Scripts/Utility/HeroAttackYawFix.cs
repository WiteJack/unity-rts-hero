using UnityEngine;

/// <summary>
/// Обновление 67: доворот модельки героя ВО ВРЕМЯ АНИМАЦИИ атаки — КАЖДЫЙ кадр.
///
/// Почему не работали прошлые версии (Об.61/Об.65): доворот ставился ОДИН РАЗ в кадр старта атаки
/// (BeginAttack), а Animator в том же кадре пишет поворот клипом (Root Transform Rotation,
/// Bake Into Pose — см. клип Andron_Attack) и ЗАТИРАЕТ нашу запись. Тесты ±90° шли на этой
/// сломанной версии — «что 90, что −90 не работает», потому что не работало вообще ничего.
///
/// Как теперь: LateUpdate (выполняется ПОСЛЕ обновления аниматора) пока играет клип атаки
/// (имя клипа содержит «ttack»: Andron_Attack / Zombie_Attack / Attack ...) держит
/// visualRoot.localRotation = захваченный_поворот * Euler(0, доворот, 0) КАЖДЫЙ кадр —
/// аниматор больше не может затереть поворот, наша запись всегда последняя в кадре.
/// Клип закончился/перешёл в Idle — возвращаем захваченный «чистый» поворот.
///
/// Базовый AttackYawFix НЕ тронут (воля владельца): его BeginAttack/Restore работают как раньше,
/// наша покадровая запись просто перекрывает результат в том же кадре.
/// </summary>
public class HeroAttackYawFix : AttackYawFix
{
    [Header("Обновление 67 — покадровый доворот на время клипа атаки")]
    [Tooltip("Доворот модельки во время анимации атаки, градусы. Если в инспекторе 0 — поставь 90; если моделька повернулась не в ту сторону — поставь -90. (Старое имя поля сохранено, значение из инспектора не потеряется.)")]
    [SerializeField] private float heroAttackYawOffset = 90f;

    private Animator animator;
    private Quaternion idleLocalRotation;   // «чистый» поворот модельки вне атаки (захват каждый кадр вне атаки)
    private bool overriding;

    private void Start()
    {
        attackYawOffset = heroAttackYawOffset; // синхронизируем с базой, чтобы её одиночная запись совпадала с нашей
        animator = GetComponentInChildren<Animator>();
        Debug.Log("[ПОВОРОТ АТАКИ] " + name + ": доворот атаки = " + heroAttackYawOffset.ToString("0") +
                  "° (покадрово, пока играет клип атаки), моделька = '" +
                  (visualRoot != null ? visualRoot.name : "НЕ НАЙДЕНА (проверь, что Animator есть у дочерней модельки)") +
                  "', аниматор = " + (animator != null ? animator.name : "НЕ НАЙДЕН (покадровый доворот работать не будет!)"));
    }

    private void LateUpdate()
    {
        if (visualRoot == null) return;

        if (IsAttackClipPlaying())
        {
            overriding = true;
            // пишем ПОСЛЕ аниматора каждый кадр — клип не может затереть
            visualRoot.localRotation = idleLocalRotation * Quaternion.Euler(0f, heroAttackYawOffset, 0f);
        }
        else if (overriding)
        {
            visualRoot.localRotation = idleLocalRotation; // клип кончился — возвращаем «чистый» поворот
            overriding = false;
        }
        else
        {
            idleLocalRotation = visualRoot.localRotation; // постоянный захват «чистого» поворота вне атаки
        }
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
        // смерть/выключение юнита во время атаки — не оставляем модельку свёрнутой (респавн тем же объектом)
        if (overriding && visualRoot != null)
        {
            visualRoot.localRotation = idleLocalRotation;
            overriding = false;
        }
    }
}
