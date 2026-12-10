using UnityEngine;

/// <summary>
/// Обновление 61: переработанный геройский фикс поворота атаки.
///
/// Проблема (видео владельца): Андрон во время удара смотрит/бьёт не в ту сторону — и при
/// статичном довороте +90, и при -90. Две причины:
/// 1) БАГ: старый HeroAttackYawFix объявлял свой Awake(), который скрывал базовый
///    AttackYawFix.Awake() — в Unity вызывается только самый производный Awake, а именно
///    в базовом искалась моделька (visualRoot). Итог: visualRoot всегда null, BeginAttack
///    выходил по варнингу и доворот ±90 НЕ ПРИМЕНЯЛСЯ ВООБЩЕ.
/// 2) Статичный угол один на все атакующие клипы: если у героя несколько атак с РАЗНЫМ
///    запечённым разворотом, никакой постоянный угол не совместит их все.
///
/// РЕШЕНИЕ — режим «ПоворотКЦели» (по умолчанию): пока герой стоит в бою (не идёт) и рядом
/// есть живой враг, моделька героя каждый кадр доворачивается НА РЕАЛЬНОГО ближайшего врага
/// (ищем его сами по слоям — BattleAI не трогаем). Угол угадывать не нужно. Когда герой идёт
/// или боя нет — моделька плавно возвращается к исходному повороту (походка не ломается).
/// Режим «СтатичныйУгол» сохранён как запасной: доворот модельки на время клипа атаки —
/// наследует BeginAttack базового AttackYawFix, BattleAI продолжает вызывать его сам.
///
/// BattleAI / AttackYawFix / HeroStats / HeroMovement НЕ тронуты. Компонент висит на корне
/// героя (там же, где прежний HeroAttackYawFix). Моделька ищется автоматически: явное поле
/// Hero Model Override > прямой ребёнок корня с моделью > корень ветки с Animator.
/// Что нашлось — пишется в консоль один раз ([ПОВОРОТ АТАКИ]).
/// </summary>
public class HeroAttackYawFix : AttackYawFix
{
    public enum AimMode
    {
        FaceTarget = 0,     // ПоворотКЦели: держим модельку носом к ближайшему врагу, пока герой стоит в бою
        StaticOffset = 1,   // СтатичныйУгол: старое поведение — доворот на heroAttackYawOffset на время клипа атаки
    }

    [Header("Обновление 61 — прицеливание модельки")]
    [Tooltip("FaceTarget (ПоворотКЦели) — моделька сама доворачивается на ближайшего живого врага, пока герой стоит в бою (рекомендуется, угол угадывать не нужно). StaticOffset (СтатичныйУгол) — старое поведение: доворот на heroAttackYawOffset на время клипа атаки.")]
    [SerializeField] private AimMode aimMode = AimMode.FaceTarget;

    [Tooltip("Моделька героя, которую поворачивать. Пусто = найдём автоматически (прямой ребёнок корня с моделью/аниматором).")]
    [SerializeField] private Transform heroModelOverride;

    [Tooltip("Дополнительный доворот модельки в режиме ПоворотКЦели, градусы (если у атакующих клипов одинаковый запечённый разворот корпуса — скомпенсируй здесь: 90 или -90).")]
    [SerializeField] private float aimYawOffset = 0f;

    [Tooltip("Скорость доворота модельки, град/сек. 1080 = разворот на 90° за ~0.08 с — мгновенно для глаза, без дёрганья.")]
    [SerializeField] private float aimTurnSpeed = 1080f;

    [Tooltip("Скорость агента, ниже которой герой считается стоящим в бою (и моделька прицеливается), м/с.")]
    [SerializeField] private float moveStopSpeed = 0.5f;

    [Tooltip("Насколько дальше радиуса атаки BattleAI искать врага для прицеливания, метры.")]
    [SerializeField] private float aimExtraRange = 0.5f;

    [Header("Старый статичный режим (только для СтатичныйУгол)")]
    [Tooltip("Доворот модельки во время атаки, градусы. Работает ТОЛЬКО в режиме СтатичныйУгол.")]
    [SerializeField] private float heroAttackYawOffset = 0f;

    [Header("Диагностика")]
    [Tooltip("Логировать прицеливание модельки: цель, дистанция, расхождение с корнем ([ПОВОРОТ АТАКИ], раз в 2 с). Выключать в релизе.")]
    [SerializeField] private bool logAim = false;

    private Transform model;              // что вращаем
    private Quaternion modelLocalRest;    // исходный локальный поворот модельки
    private NavMeshAgent agent;
    private BattleAI battleAI;
    private float aimLogTimer;
    private static readonly Collider[] aimBuffer = new Collider[24]; // без аллокаций в кадре

    private void Awake()
    {
        // ГЛАВНЫЙ ФИКС: сами находим модельку и отдаём её базовому AttackYawFix.
        // Прежняя версия объявляла Awake, скрывающий базовый, — visualRoot оставался null
        // и доворот не применялся никогда (поэтому ±90 ничего не меняли).
        model = heroModelOverride != null ? heroModelOverride : FindHeroModel();
        if (model != null)
        {
            modelLocalRest = model.localRotation;
            visualRoot = model; // и для СтатичныйУгол базовый BeginAttack вращает ту же модельку
            Debug.Log("[ПОВОРОТ АТАКИ] " + name + ": моделька для поворота атаки — '" + model.name + "'");
        }
        else
        {
            Debug.LogWarning("[ПОВОРОТ АТАКИ] " + name + ": моделька героя НЕ найдена (у детей корня нет Animator/SkinnedMeshRenderer) — назначь её вручную в поле Hero Model Override, иначе поворот атаки применяться не будет.");
        }

        if (aimMode == AimMode.FaceTarget)
        {
            attackYawOffset = 0f; // прицеливание крутим сами — базовый статичный доворот отключён, чтобы не складывался
        }
        else
        {
            attackYawOffset = heroAttackYawOffset;
        }

        agent = GetComponent<NavMeshAgent>();
        battleAI = GetComponent<BattleAI>();
    }

    private void LateUpdate()
    {
        if (aimMode != AimMode.FaceTarget || model == null) return;

        float dt = Time.deltaTime;
        Transform target = FindAimTarget();
        bool combat = target != null && agent != null && agent.velocity.magnitude <= moveStopSpeed;

        if (combat)
        {
            // исходный «взгляд» модельки при покое (с учётом её собственного разворота в префабе)
            Vector3 restForward = transform.rotation * modelLocalRest * Vector3.forward;
            restForward.y = 0f;
            Vector3 dir = target.position - transform.position;
            dir.y = 0f;
            if (restForward.sqrMagnitude > 0.0001f && dir.sqrMagnitude > 0.0001f)
            {
                // минимальный доворот от исходного взгляда к врагу — корень героя не трогаем,
                // BattleAI крутит его сам, мы крутим только модельку
                float deltaYaw = Vector3.SignedAngle(restForward, dir, Vector3.up);
                Quaternion desiredLocal = modelLocalRest * Quaternion.Euler(0f, deltaYaw + aimYawOffset, 0f);
                model.localRotation = Quaternion.RotateTowards(model.localRotation, desiredLocal, aimTurnSpeed * dt);

                if (logAim) LogAim(target, dir);
            }
        }
        else
        {
            // боя нет или герой идёт — моделька плавно возвращается к походке
            model.localRotation = Quaternion.RotateTowards(model.localRotation, modelLocalRest, aimTurnSpeed * dt);
        }
    }

    private void OnDisable()
    {
        // смерть/выключение героя — не оставляем модельку свёрнутой (респавн тем же объектом)
        if (model != null) model.localRotation = modelLocalRest;
    }

    /// <summary>Ближайший живой враг рядом. Слои дублируют приватную BattleAI.AreEnemies
    /// (6=PLAYER, 7=ALLIES, 8=NEUTRAL, 9=ENEMY) — сам BattleAI не трогаем.</summary>
    private Transform FindAimTarget()
    {
        if (battleAI == null) return null;
        float radius = battleAI.attackRange + aimExtraRange;
        int myLayer = gameObject.layer;
        int count = Physics.OverlapSphereNonAlloc(transform.position, radius, aimBuffer);
        Transform best = null;
        float bestDist = Mathf.Infinity;
        for (int i = 0; i < count; i++)
        {
            var col = aimBuffer[i];
            if (col == null || col.gameObject == gameObject) continue;

            int layer = col.gameObject.layer;
            bool enemy =
                myLayer == 9 ? (layer == 6 || layer == 7) :
                myLayer == 6 ? (layer == 9 || layer == 8) :
                myLayer == 7 ? (layer == 9) :
                myLayer == 8 ? (layer == 6) : false;
            if (!enemy) continue;

            var hero = col.GetComponentInParent<HeroStats>();
            var unit = col.GetComponentInParent<UnitStats>();
            if (hero == null && unit == null) continue;
            if (hero != null && hero.isDead) continue;
            if (unit != null && unit.isDead) continue;

            float d = Vector3.Distance(transform.position, col.transform.position);
            if (d < bestDist)
            {
                bestDist = d;
                best = col.transform;
            }
        }
        return best;
    }

    /// <summary>Автопоиск модельки героя (Обновление 63: метод потерялся при рерайте Об.61 — CS0103,
    /// консоль была красная и скрипт не компилировался). Порядок: прямой ребёнок корня с моделью
    /// (SkinnedMeshRenderer/MeshRenderer/Animator) > корень ветки, в которой лежит Animator.</summary>
    private Transform FindHeroModel()
    {
        foreach (Transform child in transform)
        {
            if (child.GetComponentInChildren<SkinnedMeshRenderer>() != null ||
                child.GetComponentInChildren<MeshRenderer>() != null ||
                child.GetComponentInChildren<Animator>() != null)
            {
                return child;
            }
        }

        var anim = GetComponentInChildren<Animator>();
        if (anim != null && anim.transform != transform)
        {
            return anim.transform;
        }
        return null;
    }

    private void LogAim(Transform target, Vector3 dir)
    {
        aimLogTimer -= Time.deltaTime;
        if (aimLogTimer > 0f) return;
        aimLogTimer = 2f;
        float angle = Vector3.SignedAngle(transform.forward, dir, Vector3.up);
        Debug.Log($"[ПОВОРОТ АТАКИ] {name}: прицел модельки на '{target.name}' ({Vector3.Distance(transform.position, target.position):F2} м), расхождение с корнем {angle:F1}°, скорость агента {agent.velocity.magnitude:F2} м/с");
    }
}
