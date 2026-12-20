using System.Reflection;
using UnityEngine;

/// <summary>
/// Обновление 68: доворот модельки героя держится ВСЁ ВРЕМЯ БОЯ (по просьбе владельца —
/// «пока он в бою его моделька находилась в этих 90 градусах»), а не только на клипе атаки.
///
/// ОБНОВЛЕНИЕ 88 (по явной команде владельца) — фиксация ОТ ПЕРВОГО ЗАМАХА, а не от входа в бой:
///
/// Было два дефекта:
///   1) Hold In Combat ВЫКЛ: доворот держится только пока играет attack-клип → между ударами
///      модель возвращалась обратно и снова крутилась на 70° с каждым замахом («каждый удар ломается»);
///   2) Hold In Combat ВКЛ: доворот держался с самого входа в радиус атаки, ЕЩЁ ДО первого замаха,
///      плюс idleLocalRotation стартовал как Quaternion.identity и захватывался только вне боя —
///      если герой вошёл в бой до первого захвата, доворот считался от «мусорного» поворота
///      («бьёт спиной или ещё как, по-разному»).
///
/// Теперь (Об.88): как только прозвучал ПЕРВЫЙ замах — доворот фиксируется и НЕ отпускается
/// между ударами (нет дёрганья), до конца боя (цель умерла/исчезла/вышла из радиуса атаки).
/// До первого замаха модель стоит «чисто» — лицом туда, куда смотрит КОРЕНЬ юнита
/// (BattleAI сам жёстко держит корень на цель в радиусе атаки — эта механика не тронута).
///
/// Почему покадровая запись обязательна: клипы (Andron_Attack и др.) запечены с разворотом
/// корпуса (Root Transform Rotation, Bake Into Pose) — Animator каждый кадр пишет поворот
/// модельки, и наша запись в LateUpdate (ПОСЛЕ обновления аниматора) всегда последняя в кадре.
///
/// Базовый AttackYawFix НЕ тронут (воля владельца): его BeginAttack/Restore работают как раньше.
/// </summary>
public class HeroAttackYawFix : AttackYawFix
{
    [Header("Обновление 68 — доворот на всё время боя")]
    [Tooltip("Доворот модельки во время боя, градусы. 90 или -90 — подобрать по видео. (Старое имя поля сохранено, значение из инспектора не потеряется.)")]
    [SerializeField] private float heroAttackYawOffset = 90f;

    [Tooltip("ОБНОВЛЕНИЕ 88: не отдавать доворот между замахами — держать ОТ ПЕРВОГО замаха до конца боя (цель умерла/вышла из радиуса). Раньше держало с самого входа в бой, ещё до первого удара — отсюда «бьёт спиной».")]
    [SerializeField] private bool holdInCombat = true;

    private Animator animator;
    private BattleAI battleAI;
    private FieldInfo targetField;          // currentTarget в BattleAI — приватный, читаем отражением
    private Quaternion idleLocalRotation;   // «чистый» поворот модельки вне боя (захват каждый кадр вне боя)
    private bool overriding;
    private bool swingLatch;                // ОБНОВЛЕНИЕ 88: прозвучал ли уже первый замах в этом бою
    private bool hasCleanCapture;           // ОБНОВЛЕНИЕ 88: захвачен ли «чистый» поворот до первого доворота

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
                  "° (покадрово; фиксируется от первого замаха до конца боя = " + holdInCombat + "), моделька = '" +
                  (visualRoot != null ? visualRoot.name : "НЕ НАЙДЕНА (проверь, что Animator есть у дочерней модельки)") +
                  "', аниматор = " + (animator != null ? animator.name : "НЕ НАЙДЕН (доворот на клипе работать не будет!)") +
                  ", BattleAI = " + (battleAI != null ? battleAI.name : "НЕ НАЙДЕН (доворот «в бою» работать не будет!)"));
    }

    private void LateUpdate()
    {
        if (visualRoot == null) return;

        if (ShouldHold())
        {
            if (!hasCleanCapture)
            {
                // ОБНОВЛЕНИЕ 88: защита от «мусорного» захвата — если чистый поворот ещё ни разу
                // не был пойман вне боя, фиксируем текущий как чистый ПЕРЕД первым доворотом
                idleLocalRotation = visualRoot.localRotation;
                hasCleanCapture = true;
            }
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
            hasCleanCapture = true;
        }
    }

    // держать доворот: играет клип атаки ИЛИ (уже был замах в этом бою И цель BattleAI в радиусе атаки + 0.5)
    private bool ShouldHold()
    {
        if (IsAttackClipPlaying())
        {
            swingLatch = true; // ОБНОВЛЕНИЕ 88: первый замах прозвучал — фиксируемся
            return true;
        }
        if (!holdInCombat || battleAI == null || targetField == null)
        {
            swingLatch = false;
            return false;
        }
        Transform target = targetField.GetValue(battleAI) as Transform;
        if (target == null)
        {
            swingLatch = false; // бой кончился (BattleAI сбрасывает цель и при приказе движения героя) — сброс
            return false;
        }
        if (Vector3.Distance(transform.position, target.position) > battleAI.attackRange + 0.5f)
        {
            swingLatch = false; // цель вышла из радиуса — бой для доворота кончился
            return false;
        }
        return swingLatch; // ОБНОВЛЕНИЕ 88: между замахами НЕ отдаём доворот — нет дёрганья туда-сюда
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
        // смерть/выключение юнита во время боя — не оставляем модельку свёрнутой (респавн тем же объектом);
        // ОБНОВЛЕНИЕ 88: сбрасываем и фиксацию замаха, и захват чистого поворота (после респавна — заново)
        if (overriding && visualRoot != null)
        {
            visualRoot.localRotation = idleLocalRotation;
            overriding = false;
        }
        swingLatch = false;
        hasCleanCapture = false;
    }
}
