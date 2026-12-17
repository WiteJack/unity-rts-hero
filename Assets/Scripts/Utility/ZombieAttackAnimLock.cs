using UnityEngine;
using System.Reflection;

/// <summary>
/// ОБНОВЛЕНИЕ 82 — фикс анимации атаки зомби (идея владельца).
///
/// Проблема: во время боя зомби продолжает играть Zombie_Run — атака стартует с
/// плавным переходом и обрывается бегом, отсюда дёрганье и «бегущий в бою» зомби.
///
/// Механизм (принудительное выключение бега):
/// - пока BattleAI держит цель ВНУТРИ радиуса атаки, стейт Zombie_Run ЗАПРЕЩЁН:
///   как только текущий стейт аниматора == Zombie_Run — мгновенный anim.Play(атака)
///   БЕЗ перехода (CrossFade/Exit Time не участвуют, скачок в кадре);
/// - бой кончился (цель сброшена или вышла из радиуса) — скрипт ничего не делает,
///   управление возвращается обычным переходам по Speed (Idle/Run как обычно);
/// - пока цель дальше радиуса атаки (зомби догоняет) — бег законен, не мешаем.
///
/// Вешается ВРУЧНУЮ на префаб зомби. BattleAI, UnitStats и аниматор НЕ меняет:
/// OnAttack-триггер от BattleAI работает как раньше, скрипт только запрещает Run в бою.
/// Имена стейтов настраиваются в инспекторе под конкретный аниматор.
/// </summary>
public class ZombieAttackAnimLock : MonoBehaviour
{
    [Header("ОБНОВЛЕНИЕ 82: запрет Zombie_Run в бою")]
    [Tooltip("Имя стейта атаки в аниматоре зомби (сюда прыгаем мгновенно)")]
    public string attackStateName = "Zombie Attack";

    [Tooltip("Имя стейта бега, который глушим, пока зомби в бою")]
    public string runStateName = "Zombie Run";

    [Tooltip("Запас к радиусу атаки BattleAI, чтобы не дёргалось на границе радиуса")]
    public float rangePadding = 0.25f;

    private Animator anim;
    private BattleAI battleAI;
    private UnitStats myUnitStats;
    private FieldInfo aiTargetField; // private BattleAI.currentTarget — проверенный reflection-доступ

    void Awake()
    {
        anim = GetComponentInChildren<Animator>();
        battleAI = GetComponent<BattleAI>();
        if (battleAI == null) battleAI = GetComponentInParent<BattleAI>();
        myUnitStats = GetComponent<UnitStats>();
        if (myUnitStats == null) myUnitStats = GetComponentInParent<UnitStats>();

        aiTargetField = typeof(BattleAI).GetField("currentTarget", BindingFlags.NonPublic | BindingFlags.Instance);
        if (aiTargetField == null)
            Debug.LogError("[ЗАМОК-АТАКИ] Не нашёл приватное поле BattleAI.currentTarget — фикс анимации атаки отключён");
    }

    void LateUpdate()
    {
        if (anim == null || battleAI == null || aiTargetField == null) return;
        if (myUnitStats != null && myUnitStats.isDead) return; // мёртвым анимацию не навязываем

        var target = aiTargetField.GetValue(battleAI) as Transform;
        if (target == null) return; // боя нет — Idle/Run живут по Speed как обычно

        float distance = Vector3.Distance(transform.position, target.position);
        if (distance > battleAI.attackRange + rangePadding) return; // догоняем — бег законен

        // В БОЮ: Zombie_Run запрещён. Только если зомби именно В Run — мгновенный
        // прыжок в атаку без перехода. Атака/Idle между замахами не трогаем,
        // иначе зациклили бы клип с нуля каждый кадр.
        var state = anim.GetCurrentAnimatorStateInfo(0);
        if (state.IsName(runStateName))
        {
            anim.Play(attackStateName, 0, 0f);
        }
    }
}
