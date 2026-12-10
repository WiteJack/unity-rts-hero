using UnityEngine;
using UnityEngine.AI;

public class BattleAI : MonoBehaviour
{
    [Header("Настройки Боя")]
    public float attackRange = 2f;         
    public float scanRadius = 15f;         
    [HideInInspector] public float attackCooldown = 1.5f;    

    [Header("Эффекты удара")]
    [Tooltip("Показывать всплывающие цифры урона над целью")]
    public bool showDamagePopups = true;

    [Header("Настройки Анимации")]
    [Tooltip("Длина клипа атаки в секундах при множителе 1.0 (подстрой под длину клипа в окне Animation)")]
    public float baseAttackClipLength = 1.5f;

    [Header("Максимальная дальность удара (ОБНОВЛЕНИЕ 28)")]
    [Tooltip("ПЕР-ЮНИТНЫЙ лимит дальности удара, м. -1 = брать лимит от инжектора UnitHitRangeInjector. Удар наносится только если цель не дальше лимита — фикс «враги бьют дальше своего радиуса».")]
    public float maxHitDistance = -1f;
    [Tooltip("Лимит для БЛИЖНИКОВ (юнитов без ShooterProjectileAttack), м. Задаёт UnitHitRangeInjector; действует на ВСЕХ юнитов, включая будущие спавны.")]
    public static float defaultHitDistance = -1f;
    [Tooltip("Лимит для ДАЛЬНИКОВ (юниты с ShooterProjectileAttack), м. Задаёт UnitHitRangeInjector.")]
    public static float defaultRangedHitDistance = -1f;
    [Tooltip("Писать в консоль причину каждого отменённого удара (диагностика «не бьёт»).")]
    public bool logMissedHits = false;

    [Header("Производительность (Обновление 54)")]
    [Tooltip("Раз в сколько секунд юнит пересканирует цели, когда своей нет (0.3 по умолчанию). Раньше скан шёл КАЖДЫЙ кадр у КАЖДОГО юнита с аллокацией массива — при сотнях юнитов к середине игры это просаживало FPS и вызывало подвисания.")]
    [Min(0.05f)] public float retargetInterval = 0.3f;
    [HideInInspector] public bool attackSuppressed = false; // ОБНОВЛЕНИЕ 28 (A1): когда true — обычные автоатаки гасятся (Ярость короля бьёт сама)

    private Transform currentTarget;
    private NavMeshAgent agent;
    private HeroMovement heroMovement;
    private Animator anim;
    private float nextAttackTime;
    private int myLayer;

    private HeroStats myHeroStats;
    private UnitStats myUnitStats;
    // ОБНОВЛЕНИЕ 53: поводок нейтрала — без него волк гнался за героем через всю карту, убивал его у базы
    // и оставался стоять там же (своей цели нейтрал больше не находил — он воюет ТОЛЬКО с героем).
    private NeutralFactionTag neutralTag;
    // ОБНОВЛЕНИЕ 54: буфер скана целей (общий, использование синхронное — безопасно) + таймер перезахвата
    private static readonly Collider[] scanBuffer = new Collider[64];
    private float nextScanTime;

    // Обновление 55: доворот модельки во время атаки (attack-клипы некоторых юнитов
    // запечены с разворотом на ~90° — idle/бег правильные, замах свёрнут). Компонент
    // AttackYawFix вешается вручную только на проблемных юнитов; здесь его нет — ничего не меняется.
    private AttackYawFix yawFix;

    // Обновление 56: автоопределённая реальная длина attack-клипа (-1 = ещё не измерена).
    // С Об.52 множитель скорости атаки = currentSpeed * baseAttackClipLength, но поле
    // baseAttackClipLength РУЧНОЕ (по умолчанию 1.5): если реальный клип короче, анимация
    // атаки играла быстрее положенного (у зомби выглядело как «ускоренная анимация»).
    // Теперь длина измеряется один раз после первой атаки (LearnAttackClipLength).
    private float learnedAttackClipLength = -1f;
    private Coroutine clipLearnRoutine;

    // ОБНОВЛЕНИЕ 28 (A1): перехватчики кадра удара (например, волна Ярости короля)
    private System.Collections.Generic.List<IAttackHitInterceptor> interceptors = new System.Collections.Generic.List<IAttackHitInterceptor>();
    private bool hasShooter; // есть ShooterProjectileAttack → юнит считается дальником

    void Start()
    {
        agent = GetComponent<NavMeshAgent>();
        if (agent == null) agent = GetComponentInParent<NavMeshAgent>();

        anim = GetComponentInChildren<Animator>();

        heroMovement = GetComponent<HeroMovement>();
        if (heroMovement == null) heroMovement = GetComponentInParent<HeroMovement>();

        myHeroStats = GetComponent<HeroStats>();
        if (myHeroStats == null) myHeroStats = GetComponentInParent<HeroStats>();

        myUnitStats = GetComponent<UnitStats>();
        if (myUnitStats == null) myUnitStats = GetComponentInParent<UnitStats>();

        myLayer = gameObject.layer;

        // ОБНОВЛЕНИЕ 53: компонент-нейтрал (если есть) — включает поводок в Update
        neutralTag = GetComponent<NeutralFactionTag>();
        if (neutralTag == null) neutralTag = GetComponentInParent<NeutralFactionTag>();

        // ОБНОВЛЕНИЕ 28: дальник или ближник (для лимита дальности) + сбор перехватчиков удара
        hasShooter = GetComponent<ShooterProjectileAttack>() != null;
        interceptors.AddRange(GetComponents<IAttackHitInterceptor>());
        interceptors.AddRange(GetComponentsInChildren<IAttackHitInterceptor>());

        // Обновление 55: фикс поворота модельки во время атаки (если компонент навешан)
        yawFix = GetComponentInChildren<AttackYawFix>();

        if (agent != null) agent.updateRotation = true; 
    }

    void Update()
    {
        if (myHeroStats != null && myHeroStats.isDead) return;
        if (myUnitStats != null && myUnitStats.isDead) return;

        // Передаем скорость бега для включения анимации ходьбы у моба
        if (myUnitStats != null && anim != null && agent != null)
        {
            anim.SetFloat("Speed", agent.velocity.magnitude);
        }

        if (heroMovement != null && agent != null && agent.hasPath)
        {
            currentTarget = null; 
            agent.updateRotation = true; 
            return;
        }

        // ОБНОВЛЕНИЕ 54: перезахват цели НЕ каждый кадр, а раз в retargetInterval —
        // скан радиуса 15 у КАЖДОГО юнита в КАЖДОМ кадре (с аллокацией массива) просаживал FPS
        // к середине игры. Потеря цели теперь замечается в пределах 0.3 с — на бой не влияет.
        if (Time.time >= nextScanTime &&
            (currentTarget == null || IsTargetDead(currentTarget) || Vector3.Distance(transform.position, currentTarget.position) > scanRadius))
        {
            nextScanTime = Time.time + retargetInterval;
            currentTarget = FindNearestValidTarget();
            if (currentTarget == null && agent != null) agent.updateRotation = true;
        }
        else if (currentTarget == null)
        {
            // пока скан «на паузе», пробуем дешёвый поиск врага прямо в радиусе атаки —
            // герой после подбегания к кликнутому врагу начинает бить без задержки
            Transform nearEnemy = FindEnemyInAttackRange();
            if (nearEnemy != null) currentTarget = nearEnemy;
        }

        // ОБНОВЛЕНИЕ 53 (поводок нейтрала): раньше нейтрал гнался за героем через всю карту (никто не ограничивал),
        // а убив его — навсегда оставался там, где догнал (своей цели больше нет, а «идти домой» он не умел).
        // Теперь: ушёл дальше leashRadius от своей точки спавна — срывает погоню и возвращается домой;
        // дома останавливается и стоит как вкопанный до следующего появления героя в scanRadius.
        if (neutralTag != null)
        {
            float homeDist = Vector3.Distance(transform.position, neutralTag.SpawnPosition);

            if (currentTarget != null && homeDist > neutralTag.leashRadius)
            {
                currentTarget = null; // срыв погони — слишком далеко от дома
                if (agent != null) agent.updateRotation = true;
            }

            if (currentTarget == null)
            {
                if (homeDist > 1f)
                {
                    // ОБНОВЛЕНИЕ 54: путь домой строим ОДИН раз (когда пути нет), а не каждый кадр
                    if (agent != null && agent.isOnNavMesh && !agent.hasPath && !agent.pathPending)
                    {
                        agent.updateRotation = true;
                        agent.SetDestination(neutralTag.SpawnPosition);
                    }
                }
                else if (agent != null && agent.isOnNavMesh && agent.hasPath)
                {
                    agent.ResetPath(); // дома — стоим
                }
                return;
            }
        }

        if (currentTarget != null)
        {
            float distance = Vector3.Distance(transform.position, currentTarget.position);

            if (distance <= attackRange + 0.5f)
            {
                if (agent != null) agent.updateRotation = false;
                Vector3 lookDir = (currentTarget.position - transform.position).normalized;
                lookDir.y = 0; 
                if (lookDir != Vector3.zero) transform.rotation = Quaternion.LookRotation(lookDir);
            }

            if (distance <= attackRange)
            {
                if (agent != null && agent.isOnNavMesh && !agent.isStopped) agent.ResetPath();
                
                if (Time.time >= nextAttackTime && !attackSuppressed) // ОБНОВЛЕНИЕ 28: автоатаки героя гасятся на время Ярости короля
                {
                    float currentSpeed = 1f;
                    
                    // ГЕРОЙ: Скорость зависит от атрибутов + синхронизация анимации
                    if (myHeroStats != null)
                    {
                        currentSpeed = Mathf.Min(myHeroStats.GetCurrentAttackSpeed(), myHeroStats.maxAttackSpeedCap);
                        attackCooldown = 1f / currentSpeed; 
                        nextAttackTime = Time.time + attackCooldown;

                        // ОБНОВЛЕНИЕ 52: множитель ставим ПОСЛЕ PlayAttackAnimation —
                        // PlayAttackAnimation у HeroStats сам перезаписывает AttackSpeedMult,
                        // поэтому установка ДО вызова терялась (порядок как в AndronSkills.CastSkill).
                        myHeroStats.PlayAttackAnimation();

                        // Обновление 56: множитель считаем от РЕАЛЬНОЙ длины attack-клипа,
                        // а не от ручного поля baseAttackClipLength (при расхождении анимация
                        // атаки играла быстрее/медленнее положенного).
                        float clipLen = learnedAttackClipLength > 0f ? learnedAttackClipLength : baseAttackClipLength;
                        if (anim != null) anim.SetFloat("AttackSpeedMult", currentSpeed * clipLen);
                        if (anim != null && learnedAttackClipLength <= 0f && clipLearnRoutine == null)
                            clipLearnRoutine = StartCoroutine(LearnAttackClipLength(currentSpeed));

                        // Обновление 55: доворот модельки на время атаки.
                        // Множитель = currentSpeed * baseAttackClipLength, значит реальная
                        // длительность клипа = baseAttackClipLength / (currentSpeed * baseAttackClipLength) = 1 / currentSpeed.
                        if (yawFix != null) yawFix.BeginAttack(1f / Mathf.Max(0.01f, currentSpeed));
                    }
                    // МОБ/ЗОМБИ: Фиксированная скорость + синхронизация анимации
                    else if (myUnitStats != null)
                    {
                        currentSpeed = myUnitStats.attackSpeed;
                        attackCooldown = 1f / currentSpeed; 
                        nextAttackTime = Time.time + attackCooldown;

                        // ОБНОВЛЕНИЕ 52: множитель ставим ПОСЛЕ PlayAttackAnimation —
                        // иначе UnitStats.PlayAttackAnimation перезаписывает его attackSpeed'ом
                        // и синхронизация анимации с кулдауном не работала (порядок как в AndronSkills.CastSkill).
                        myUnitStats.PlayAttackAnimation();

                        // Обновление 56: множитель от РЕАЛЬНОЙ длины attack-клипа (см. ветку героя)
                        float clipLen = learnedAttackClipLength > 0f ? learnedAttackClipLength : baseAttackClipLength;
                        if (anim != null) anim.SetFloat("AttackSpeedMult", currentSpeed * clipLen);
                        if (anim != null && learnedAttackClipLength <= 0f && clipLearnRoutine == null)
                            clipLearnRoutine = StartCoroutine(LearnAttackClipLength(currentSpeed));

                        // Обновление 55: доворот модельки на время атаки (длительность = 1 / currentSpeed, см. ветку героя)
                        if (yawFix != null) yawFix.BeginAttack(1f / Mathf.Max(0.01f, currentSpeed));
                    }
                }
            }
            else
            {
                // ОБНОВЛЕНИЕ 52 (фикс «окружили, но не атакуют»): в толпе currentTarget мог закрепиться за
                // врагом ДАЛЬШЕ attackRange, а CombatRangeStopper держит юнита на месте, потому что в
                // stopDistance стоит ДРУГОЙ враг. Юнит замирал навсегда: currentTarget жив и в scanRadius —
                // перезахват не срабатывал, а идти к своей цели мешал стоппер. Теперь, если своя цель
                // вне радиуса атаки, ищем врага прямо в радиусе атаки и переключаемся на него.
                Transform closeEnemy = FindEnemyInAttackRange();
                if (closeEnemy != null)
                {
                    currentTarget = closeEnemy;
                    return; // враг в радиусе атаки — удар начнётся со следующего кадра
                }

                if (agent != null && agent.isOnNavMesh)
                {
                    agent.updateRotation = true; 
                    agent.SetDestination(currentTarget.position);
                }
            }
        }
    }

    // Обновление 56: автоопределение реальной длины attack-клипа (один раз на юнита).
    // AnimationClip.length — длина ассета, от множителя скорости НЕ зависит,
    // поэтому её можно снять у Animator'а во время первой атаки.
    private System.Collections.IEnumerator LearnAttackClipLength(float attackSpeedUsed)
    {
        if (anim == null) { clipLearnRoutine = null; yield break; }
        int preHash = anim.GetCurrentAnimatorStateInfo(0).fullPathHash;
        yield return null; // даём Animator'у обработать триггер OnAttack

        // ждём переключения в состояние атаки (страховка — не дольше 0.5 с)
        float deadline = Time.time + 0.5f;
        while (Time.time < deadline && anim != null &&
               anim.GetCurrentAnimatorStateInfo(0).fullPathHash == preHash)
        {
            yield return null;
        }
        if (anim == null) { clipLearnRoutine = null; yield break; }
        if (anim.IsInTransition(0)) yield return null; // даём бленде войти в атаку

        var infos = anim.GetCurrentAnimatorClipInfo(0);
        if (infos != null && infos.Length > 0)
        {
            // Обновление 56а (хотфикс): у AnimatorClipInfo поля .clip и .weight (поля .clips не существует —
            // это была ошибка компиляции CS1061). При бленде клипов может быть несколько — берём с максимальным весом.
            AnimationClip attackClip = null;
            float bestWeight = -1f;
            for (int i = 0; i < infos.Length; i++)
            {
                if (infos[i].clip != null && infos[i].weight > bestWeight)
                {
                    bestWeight = infos[i].weight;
                    attackClip = infos[i].clip;
                }
            }

            float len = attackClip != null ? attackClip.length : -1f;
            if (len > 0.01f)
            {
                learnedAttackClipLength = len;
                // текущая атака ещё играет — сразу поправим её множитель, чтобы и первый удар шёл в правильной скорости
                anim.SetFloat("AttackSpeedMult", attackSpeedUsed * len);
                Debug.Log("[АНИМАЦИЯ АТАКИ] " + gameObject.name + ": реальная длина attack-клипа " + len.ToString("0.00") + " с — множитель скорости атаки теперь считается от неё (ручное поле baseAttackClipLength больше не влияет).");
            }
        }
        clipLearnRoutine = null;
    }

    // Единый ивент удара в кадре анимации для Героя и Моба
    public void OnAttackHitEvent()
    {
        if (transform.parent != null && transform.parent.GetComponent<BattleAI>() != null && transform.parent.gameObject != this.gameObject)
        {
            transform.parent.GetComponent<BattleAI>().OnAttackHitEvent();
            return;
        }

        if ((myHeroStats != null && !myHeroStats.isDead) || (myUnitStats != null && !myUnitStats.isDead))
        {
            // ОБНОВЛЕНИЕ 28 (A1): сначала перехватчики — удар анимации может быть потрачен на волну навыка
            for (int i = interceptors.Count - 1; i >= 0; i--)
            {
                if (interceptors[i] != null && interceptors[i].InterceptAttackHit()) return;
            }

            ApplyDamageToTarget();
        }
    }

    private void ApplyDamageToTarget()
    {
        if (currentTarget == null || IsTargetDead(currentTarget)) return;

        // ОБНОВЛЕНИЕ 28 (A2): проверка макс. дальности удара — цель, ушедшая за лимит, урона не получает.
        // Лимит разрешается В МОМЕНТ УДАРА из статик-полей инжектора UnitHitRangeInjector:
        // ближники — defaultHitDistance, дальники — defaultRangedHitDistance; пер-юнитный maxHitDistance важнее.
        float hitLimit = maxHitDistance >= 0f ? maxHitDistance : (hasShooter ? defaultRangedHitDistance : defaultHitDistance);
        if (hitLimit >= 0f)
        {
            float distToTarget = Vector3.Distance(transform.position, currentTarget.position);
            if (distToTarget > hitLimit)
            {
                if (logMissedHits) Debug.Log($"[ДАЛЬНОСТЬ] {gameObject.name}: цель {currentTarget.name} на {distToTarget:0.0} м — дальше лимита {hitLimit:0.0} м, удар НЕ проходит (не дотягивается).");
                return;
            }
        }

        // Стрелок: урон наносит летящий снаряд (как у башни), а не мгновенный удар.
        // Если на юните есть ShooterProjectileAttack — отдаём выстрел ему и выходим.
        var projectileShooter = GetComponent<ShooterProjectileAttack>();
        if (projectileShooter != null && projectileShooter.enabled)
        {
            projectileShooter.LaunchProjectile(currentTarget);
            return;
        }

        var targetHeroStats = currentTarget.GetComponent<HeroStats>();
        if (targetHeroStats == null) targetHeroStats = currentTarget.GetComponentInParent<HeroStats>();

        var targetUnitStats = currentTarget.GetComponent<UnitStats>();
        if (targetUnitStats == null) targetUnitStats = currentTarget.GetComponentInParent<UnitStats>();

        bool isCrit = false;
        float generatedDamage = 0f;

        if (myHeroStats != null)
        {
            generatedDamage = myHeroStats.GetCalculatedDamage(out isCrit);
            if (isCrit) Debug.Log($"<color=yellow>КРИТ ГЕРОЯ!</color> {gameObject.name} ввалил критический урон!");
        }
        else if (myUnitStats != null)
        {
            generatedDamage = myUnitStats.baseDamage;
        }

        // ОБНОВЛЕНИЕ 46: шина боевых событий — проки снаряжения (EquipmentProcs) видят каждый удар
        var dmgEvent = new DamageEvent { source = gameObject, target = currentTarget.gameObject, amount = generatedDamage, isPhysical = true };
        CombatEventBus.PublishBefore(dmgEvent);
        generatedDamage = dmgEvent.amount;

        float dealtDamage = 0f;
        if (targetHeroStats != null) dealtDamage = targetHeroStats.TakeDamage(generatedDamage);
        if (targetUnitStats != null) dealtDamage = targetUnitStats.TakeDamage(generatedDamage);

        if (dealtDamage > 0f)
        {
            dmgEvent.dealt = dealtDamage;
            CombatEventBus.PublishAfter(dmgEvent);
        }

        if (showDamagePopups && dealtDamage > 0f)
        {
            Vector3 popupPosition = currentTarget.position + Vector3.up * 1.5f;
            DamagePopup.Spawn(popupPosition, dealtDamage, isCrit);
        }
    }

    private bool IsTargetDead(Transform target)
    {
        var tHero = target.GetComponent<HeroStats>();
        if (tHero == null) tHero = target.GetComponentInParent<HeroStats>();
        if (tHero != null) return tHero.isDead;

        var tUnit = target.GetComponent<UnitStats>();
        if (tUnit == null) tUnit = target.GetComponentInParent<UnitStats>();
        if (tUnit != null) return tUnit.isDead;

        return true;
    }

    // ОБНОВЛЕНИЕ 52: общий буфер для быстрого поиска врага в радиусе атаки (без аллокаций в кадре,
    // важно при 500 юнитов — проверка выполняется каждый кадр для каждого юнита вне радиуса атаки).
    private static readonly Collider[] closeRangeBuffer = new Collider[24];

    /// <summary>ОБНОВЛЕНИЕ 52: быстрый поиск ближайшего живого врага В РАДИУСЕ АТАКИ. null — никого.</summary>
    private Transform FindEnemyInAttackRange()
    {
        int count = Physics.OverlapSphereNonAlloc(transform.position, attackRange, closeRangeBuffer);
        Transform bestTarget = null;
        float closestDistance = Mathf.Infinity;

        for (int i = 0; i < count; i++)
        {
            var col = closeRangeBuffer[i];
            if (col == null || col.gameObject == this.gameObject) continue;

            var targetHero = col.GetComponent<HeroStats>();
            if (targetHero == null) targetHero = col.GetComponentInParent<HeroStats>();

            var targetUnit = col.GetComponent<UnitStats>();
            if (targetUnit == null) targetUnit = col.GetComponentInParent<UnitStats>();

            if (targetHero == null && targetUnit == null) continue;
            if (targetHero != null && targetHero.isDead) continue;
            if (targetUnit != null && targetUnit.isDead) continue;

            if (!AreEnemies(col.gameObject.layer)) continue;

            float distance = Vector3.Distance(transform.position, col.transform.position);
            if (distance <= attackRange && distance < closestDistance)
            {
                closestDistance = distance;
                bestTarget = col.transform;
            }
        }
        return bestTarget;
    }

    /// <summary>ОБНОВЛЕНИЕ 52: проверка враждебности по слоям (6=PLAYER, 7=ALLIES, 8=NEUTRAL, 9=ENEMY) — общая для всех поисков целей.</summary>
    private bool AreEnemies(int targetLayer)
    {
        if (myLayer == 6) return (targetLayer == 9 || targetLayer == 8);
        if (myLayer == 7) return (targetLayer == 9);
        if (myLayer == 8) return (targetLayer == 6);
        if (myLayer == 9) return (targetLayer == 6 || targetLayer == 7);
        return false;
    }

    private Transform FindNearestValidTarget()
    {
        // ОБНОВЛЕНИЕ 54: OverlapSphereNonAlloc со статическим буфером — раньше КАЖДЫЙ вызов
        // аллоцировал массив (сотни аллокаций в кадр при толпе) → сборки мусора → подвисания.
        int hitCount = Physics.OverlapSphereNonAlloc(transform.position, scanRadius, scanBuffer);
        Transform bestTarget = null;
        float closestDistance = Mathf.Infinity;

        for (int i = 0; i < hitCount; i++)
        {
            var col = scanBuffer[i];
            if (col == null || col.gameObject == this.gameObject) continue;

            var targetHero = col.GetComponent<HeroStats>();
            if (targetHero == null) targetHero = col.GetComponentInParent<HeroStats>();

            var targetUnit = col.GetComponent<UnitStats>();
            if (targetUnit == null) targetUnit = col.GetComponentInParent<UnitStats>();

            if (targetHero == null && targetUnit == null) continue;
            if (targetHero != null && targetHero.isDead) continue;
            if (targetUnit != null && targetUnit.isDead) continue;

            // ОБНОВЛЕНИЕ 52: проверка враждебности по слоям вынесена в AreEnemies()
            // (общая с FindEnemyInAttackRange — раньше логика дублировалась).
            if (AreEnemies(col.gameObject.layer))
            {
                float distance = Vector3.Distance(transform.position, col.transform.position);
                if (distance < closestDistance)
                {
                    closestDistance = distance;
                    bestTarget = col.transform;
                }
            }
        }
        return bestTarget;
    }

    void OnDrawGizmosSelected()
    {
        Gizmos.color = Color.red;
        Gizmos.DrawWireSphere(transform.position, attackRange);
        Gizmos.color = Color.yellow;
        Gizmos.DrawWireSphere(transform.position, scanRadius);
        if (maxHitDistance >= 0f) { Gizmos.color = Color.cyan; Gizmos.DrawWireSphere(transform.position, maxHitDistance); }
    }
}