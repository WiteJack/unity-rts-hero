using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

/// <summary>
/// ОБНОВЛЕНИЕ 46: триггерные эффекты снаряжения из effectNotes («стреляет», молнии, взрывы,
/// блоки, кровотечение, добивание, шред защиты, отражение, замедление).
/// Вешается ВРУЧНУЮ на КОРЕНЬ героя рядом с EquipmentSystem (конвенция как у UnitHitRangeInjector).
/// HeroStats/UnitStats НЕ правим: урон целям — прямые TakeDamage, реакции — через CombatEventBus.
///
/// Принятые интерпретации (доложено владельцу):
/// - дистанции текстов предметов: 100 в тексте = 1 юнит (150→1.5, 250→2.5, 500→5);
/// - мелкие физ. проки (кровотечение 5) поднимаются полом минимального урона (10) до 10;
/// - «Арбалет инженера»: каждый 3-й удар пробивает линию 8 ю, 100% нанесённого урона;
/// - «Корона рассудка» (+15%): умножает урон проков (здесь) и способностей (AndronSkills — добавка, Ярость короля не менялась);
/// - «Сдвоенный авто-пулемёт»: «наследует эффекты при попадании» — отложено на отдельное обновление.
/// </summary>
public class EquipmentProcs : MonoBehaviour
{
    [Header("Диагностика")]
    [Tooltip("Писать в консоль каждый сработавший прок предмета")]
    public bool logProcs = false;

    [Header("Авто-огонь (предметы «стреляет»)")]
    [Tooltip("Дальность авто-выстрелов мушкета/турели/пулемёта, юниты")]
    public float autoFireRange = 12f;
    [Tooltip("Скорость полёта снарядов проков")]
    public float projectileSpeed = 22f;

    private HeroStats hero;
    private BattleAI heroAI;
    private EquipmentSystem equip;
    private static EquipmentProcs instance;

    // Общий счётчик попаданий героя: предметы «каждый N-й удар» проверяют swingCount % N == 0
    private int swingCount;

    private struct BleedState { public float until; public float nextTick; }
    private readonly Dictionary<UnitStats, BleedState> bleeds = new Dictionary<UnitStats, BleedState>();

    private struct DefStack { public int stacks; public float baseDefense; }
    private readonly Dictionary<UnitStats, DefStack> defenseStacks = new Dictionary<UnitStats, DefStack>();

    private float nextMusketTime;      // id118: раз в 4 сек
    private float nextTurretTime;      // id218: раз в 1.5 сек
    private float nextMachineGunTime;  // id318: 2 раза в сек
    private float nextStaticFieldTime; // id216: каждые 3 сек
    private float nextTeslaTime;       // id316: каждую секунду

    private float immortalRegenUntil;  // id305: окно усиленной регенерации
    private float immortalReadyTime;   // id305: перезарядка 30 сек

    private static readonly Dictionary<Color, Material> matCache = new Dictionary<Color, Material>();

    void Awake()
    {
        instance = this;
        hero = GetComponent<HeroStats>();
        if (hero == null) hero = GetComponentInChildren<HeroStats>();
        heroAI = GetComponent<BattleAI>();
        if (heroAI == null) heroAI = GetComponentInParent<BattleAI>();
        equip = GetComponent<EquipmentSystem>();
        if (equip == null) equip = GetComponentInParent<EquipmentSystem>();

        if (hero == null)
        {
            Debug.LogWarning("[ПРОКИ] EquipmentProcs не нашёл HeroStats — проки снаряжения выключены (компонент должен висеть на корне героя)");
            enabled = false;
        }
    }

    void Start()
    {
        CombatEventBus.BeforeDamage += OnBeforeDamage;
        CombatEventBus.AfterDamage += OnAfterDamage;
    }

    void OnDestroy()
    {
        CombatEventBus.BeforeDamage -= OnBeforeDamage;
        CombatEventBus.AfterDamage -= OnAfterDamage;
        if (instance == this) instance = null;
    }

    // ==================== МНОЖИТЕЛИ И ПРОВЕРКИ ПРЕДМЕТОВ ====================

    /// <summary>Множитель урона способностей и проков: id312 «Корона рассудка» = +15%.</summary>
    public static float AbilityAmp()
    {
        return (instance != null && instance.HasItem(312)) ? 1.15f : 1f;
    }

    private float ProcAmp()
    {
        return HasItem(312) ? 1.15f : 1f;
    }

    private bool HasItem(int id)
    {
        if (equip == null || equip.Slots == null) return false;
        var slots = equip.Slots;
        for (int i = 0; i < slots.Length; i++)
            if (slots[i] != null && slots[i].id == id) return true;
        return false;
    }

    // ==================== СОБЫТИЯ ШИНЫ ====================

    private void OnBeforeDamage(DamageEvent e)
    {
        if (hero == null || hero.isDead || e == null || e.target == null) return;

        // id104 «Башенный щит»: блокирует 10 ед. входящего урона по герою от каждой атаки
        if (HasItem(104) && e.target == hero.gameObject)
        {
            e.amount = Mathf.Max(0f, e.amount - 10f);
            if (logProcs) Debug.Log("[ПРОКИ] Башенный щит: блок 10 урона по герою");
        }

        // id310 «Вольфрамовые снаряды»: игнорируют 30% защиты цели
        // (эквивалент: amount += 0.3 * defense, т.к. финал = amount − defense)
        if (HasItem(310) && e.source == hero.gameObject)
        {
            var u = e.target.GetComponentInParent<UnitStats>();
            if (u != null) e.amount += 0.3f * u.defense;
        }
    }

    private void OnAfterDamage(DamageEvent e)
    {
        if (hero == null || e == null || e.dealt <= 0f) return;

        // Реакции на урон ПО ГЕРОЮ
        if (e.target == hero.gameObject)
        {
            OnHeroDamaged(e);
            return;
        }

        // Проки ударов ГЕРОЯ
        if (e.source != hero.gameObject || hero.isDead) return;
        var targetUnit = e.target != null ? e.target.GetComponentInParent<UnitStats>() : null;
        var targetHero = e.target != null ? e.target.GetComponentInParent<HeroStats>() : null;
        if (targetUnit == null && targetHero == null) return;

        swingCount++;

        if (HasItem(301)) ApplyDefenseShred(targetUnit, targetHero);
        if (HasItem(110) && targetUnit != null) ApplyBleed(targetUnit);
        if (HasItem(300) && targetUnit != null) TryExecute(targetUnit);
        if (HasItem(100) && swingCount % 4 == 0 && targetUnit != null)
            DealProcDamagePhysical(targetUnit, 15f, "Закалённый клинок");
        if (HasItem(114) && swingCount % 5 == 0)
            ChainLightning(targetUnit, 2, 20f, false, "Перчатки искр");
        if (HasItem(214) && Random.Range(0f, 100f) <= 20f)
            ChainLightning(targetUnit, 4, 55f, true, "Перчатки грозового фронта");
        if (HasItem(200) && targetUnit != null) CleaveArc(e.dealt, targetUnit);
        if (HasItem(206) && swingCount % 3 == 0) LinePierce(e.dealt, targetUnit);
        if (HasItem(210) && targetUnit != null)
            ExplosionAround(targetUnit.transform.position, 1.5f, 25f, false, targetUnit, "Разрывные болты");
        if (HasItem(314) && swingCount % 4 == 0 && targetUnit != null)
            ExplosionAround(targetUnit.transform.position, 2.5f, 140f, true, targetUnit, "Перчатки аннигиляции");
    }

    private void OnHeroDamaged(DamageEvent e)
    {
        // id304 «Эгида бастиона»: отражает 25% полученного физ. урона обратно атакующему (UnitStats)
        if (HasItem(304) && e.isPhysical && e.source != null)
        {
            var attacker = e.source.GetComponentInParent<UnitStats>();
            if (attacker != null && !attacker.isDead)
                DealProcDamagePhysical(attacker, e.dealt * 0.25f, "Эгида бастиона");
        }

        // id204 «Осадный щит»: 15% при получении урона — ударная волна 40 физ в радиусе 3 ю
        if (HasItem(204) && Random.Range(0f, 100f) <= 15f)
        {
            SpawnWaveVisual(hero.transform.position, 3f, new Color(1f, 0.6f, 0.1f));
            int hits = 0;
            foreach (var u in CollectEnemies(3f))
            {
                DealProcDamagePhysical(u, 40f, "Осадный щит");
                hits++;
            }
            if (logProcs) Debug.Log($"[ПРОКИ] Осадный щит: волна 40 урона по {hits} целям");
        }
    }

    // ==================== ПРОКИ УДАРОВ ====================

    // id301 «Кулаки разрушителя»: каждая атака −1 защиты цели (складывается до 10 раз)
    private void ApplyDefenseShred(UnitStats unit, HeroStats heroTarget)
    {
        if (unit == null || unit.isDead) return;

        if (defenseStacks.Count > 50)
        {
            var dead = new List<UnitStats>();
            foreach (var kv in defenseStacks)
                if (kv.Key == null || kv.Key.isDead) dead.Add(kv.Key);
            foreach (var u in dead) defenseStacks.Remove(u);
        }

        DefStack st;
        if (!defenseStacks.TryGetValue(unit, out st))
            st = new DefStack { stacks = 0, baseDefense = unit.defense };

        if (st.stacks >= 10) return;
        st.stacks++;
        defenseStacks[unit] = st;
        unit.defense = Mathf.Max(0f, st.baseDefense - st.stacks);
        if (logProcs) Debug.Log($"[ПРОКИ] Кулаки разрушителя: защита {unit.gameObject.name} −1 ({st.stacks}/10)");
    }

    // id110 «Зазубренные стрелы»: кровотечение 5 урона/сек в течение 3 сек (обновляется при новых ударах)
    private void ApplyBleed(UnitStats unit)
    {
        if (unit.isDead) return;
        BleedState st;
        st.until = Time.time + 3f;
        st.nextTick = Time.time + 1f;
        bleeds[unit] = st;
    }

    // id300 «Клинок палача»: мгновенно добивает обычных мобов (не боссов) ниже 15% HP
    private void TryExecute(UnitStats unit)
    {
        if (unit.isDead || unit.maxHP <= 0f) return;
        var tag = unit.GetComponentInParent<NeutralFactionTag>();
        if (tag != null && tag.isBoss) return;
        if (unit.currentHP / unit.maxHP >= 0.15f) return;
        DealProcDamageTrue(unit, unit.currentHP + unit.defense, "Клинок палача");
        if (logProcs) Debug.Log($"[ПРОКИ] Клинок палача: добит {unit.gameObject.name}");
    }

    // id200 «Меч рассечения»: дуга 90° перед героем, до 3 доп. врагов по 50% нанесённого урона
    private void CleaveArc(float dealt, UnitStats primary)
    {
        Vector3 fwd = hero.transform.forward; fwd.y = 0f; fwd.Normalize();
        float cosLimit = Mathf.Cos(45f * Mathf.Deg2Rad);
        float arcRadius = heroAI != null ? heroAI.attackRange + 1.5f : 3f;
        int hit = 0;
        foreach (var u in CollectEnemies(arcRadius))
        {
            if (u == primary) continue;
            Vector3 to = u.transform.position - hero.transform.position; to.y = 0f;
            if (to.sqrMagnitude < 0.01f) continue;
            if (Vector3.Dot(to.normalized, fwd) < cosLimit) continue;
            DealProcDamagePhysical(u, dealt * 0.5f, "Меч рассечения");
            hit++;
            if (hit >= 3) break;
        }
    }

    // id206 «Арбалет инженера»: каждый 3-й удар пробивает всех врагов на линии (8 ю, 100% урона)
    private void LinePierce(float dealt, UnitStats primary)
    {
        Vector3 origin = hero.transform.position; origin.y = 0f;
        Vector3 dir = primary != null
            ? primary.transform.position - origin
            : (Vector3)(hero.transform.forward);
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.01f) dir = hero.transform.forward;
        dir.Normalize();

        float len = 8f;
        SpawnBeamVisual(hero.transform.position + Vector3.up * 1f, dir, len, 0.1f, 0.18f, Color.yellow);

        foreach (var u in CollectEnemies(len + 2f))
        {
            if (u == primary) continue;
            Vector3 to = u.transform.position - origin; to.y = 0f;
            float along = Vector3.Dot(to, dir);
            if (along < 0f || along > len) continue;
            Vector3 perp = to - dir * along;
            if (perp.magnitude > 1.2f) continue;
            DealProcDamagePhysical(u, dealt, "Арбалет инженера");
        }
    }

    // id114 / id214: цепная молния по ближайшим врагам (основная цель исключена — она уже получила удар)
    private void ChainLightning(UnitStats primary, int count, float damage, bool physical, string label)
    {
        var list = CollectEnemies(8f);
        list.Remove(primary);
        list.Sort((a, b) => Vector3.Distance(hero.transform.position, a.transform.position)
            .CompareTo(Vector3.Distance(hero.transform.position, b.transform.position)));

        int n = Mathf.Min(count, list.Count);
        for (int i = 0; i < n; i++)
        {
            var u = list[i];
            if (physical) DealProcDamagePhysical(u, damage, label);
            else DealProcDamageTrue(u, damage, label);
            SpawnBeamVisual(hero.transform.position + Vector3.up * 1.2f,
                (u.transform.position - hero.transform.position).normalized,
                Vector3.Distance(hero.transform.position, u.transform.position), 0.06f, 0.12f, Color.yellow);
        }
    }

    // id210 / id314: взрыв в точке попадания (исключая основную цель — она уже получила удар)
    private void ExplosionAround(Vector3 center, float radius, float damage, bool magic, UnitStats exclude, string label)
    {
        SpawnExplosionVisual(center, radius, magic ? new Color(0.6f, 0.3f, 1f) : new Color(1f, 0.5f, 0.1f));
        foreach (var u in CollectEnemies(radius + 0.5f))
        {
            if (u == exclude) continue;
            if (Vector3.Distance(u.transform.position, center) > radius) continue;
            if (magic) DealProcDamageTrue(u, damage, label);
            else DealProcDamagePhysical(u, damage, label);
        }
    }

    // ==================== ТАЙМЕРНЫЕ ПРОКИ (Update) ====================

    void Update()
    {
        if (hero == null || hero.isDead) return;
        float t = Time.time;

        // Кровотечение id110: тик раз в секунду, до конца действия
        if (bleeds.Count > 0)
        {
            List<UnitStats> finished = null;
            foreach (var kv in bleeds)
            {
                var u = kv.Key;
                if (u == null || u.isDead || t >= kv.Value.until)
                {
                    if (finished == null) finished = new List<UnitStats>();
                    finished.Add(u);
                    continue;
                }
                if (t >= kv.Value.nextTick)
                {
                    var st = kv.Value;
                    st.nextTick = t + 1f;
                    bleeds[u] = st;
                    DealProcDamagePhysical(u, 5f, "Кровотечение");
                }
            }
            if (finished != null)
                foreach (var u in finished) bleeds.Remove(u);
        }

        // id305 «Наручи бессмертия»: HP < 30% → регенерация +300% на 5 сек (перезарядка 30 сек)
        if (HasItem(305) && t >= immortalReadyTime && hero.currentHP < hero.maxHP * 0.3f)
        {
            immortalReadyTime = t + 30f;
            immortalRegenUntil = t + 5f;
            if (logProcs) Debug.Log("[ПРОКИ] Наручи бессмертия: усиленная регенерация на 5 сек");
        }
        if (t < immortalRegenUntil)
            hero.currentHP = Mathf.Min(hero.maxHP, hero.currentHP + 3f * hero.endurance * 0.5f * Time.deltaTime);

        // id118 «Ручной мушкет»: раз в 4 сек выстрел в врага с наименьшим HP (45 физ)
        if (HasItem(118) && t >= nextMusketTime)
        {
            var target = FindLowestHpEnemy(autoFireRange);
            if (target != null)
            {
                nextMusketTime = t + 4f;
                SpawnProcProjectile(target, 45f, true, Color.yellow, 0.18f, "Ручной мушкет");
            }
        }

        // id218 «Автоматическая турель наплечная»: раз в 1.5 сек выстрел в ближайшего (65 физ)
        if (HasItem(218) && t >= nextTurretTime)
        {
            var target = FindNearestEnemy(autoFireRange);
            if (target != null)
            {
                nextTurretTime = t + 1.5f;
                SpawnProcProjectile(target, 65f, true, Color.cyan, 0.16f, "Турель");
            }
        }

        // id318 «Сдвоенный авто-пулемёт»: 2 выстрела/сек по 2 ближайшим (85 физ каждый)
        if (HasItem(318) && t >= nextMachineGunTime)
        {
            var targets = FindNearestEnemies(2, autoFireRange);
            if (targets.Count > 0)
            {
                nextMachineGunTime = t + 0.5f;
                for (int i = 0; i < targets.Count; i++)
                    SpawnProcProjectile(targets[i], 85f, true, Color.cyan, 0.14f, "Авто-пулемёт");
            }
        }

        // id216 «Генератор статического поля»: каждые 3 сек ток по 5 случайным врагам в радиусе 5 ю
        // (50 физ + замедление 20%)
        if (HasItem(216) && t >= nextStaticFieldTime)
        {
            var around = CollectEnemies(5f);
            if (around.Count > 0)
            {
                nextStaticFieldTime = t + 3f;
                Shuffle(around);
                int n = Mathf.Min(5, around.Count);
                for (int i = 0; i < n; i++)
                {
                    DealProcDamagePhysical(around[i], 50f, "Статическое поле");
                    ApplySlow(around[i], 20f, 2f);
                }
                SpawnExplosionVisual(hero.transform.position + Vector3.up * 1f, 5f, Color.cyan);
            }
        }

        // id316 «Тесла-катушка за спиной»: каждую секунду 3 шаровые молнии вперёд (веер), 90 физ всем на пути
        if (HasItem(316) && t >= nextTeslaTime)
        {
            Vector3 fwd = hero.transform.forward; fwd.y = 0f; fwd.Normalize();
            if (fwd == Vector3.zero) fwd = Vector3.forward;
            nextTeslaTime = t + 1f;
            for (int i = -1; i <= 1; i++)
                StartCoroutine(BallLightningRoutine(Quaternion.Euler(0f, i * 20f, 0f) * fwd, 90f));
        }
    }

    // ==================== ЗАМЕДЛЕНИЕ ====================

    private void ApplySlow(UnitStats unit, float percent, float duration)
    {
        var slow = unit.GetComponent<ProcSlowDebuff>();
        if (slow == null) slow = unit.gameObject.AddComponent<ProcSlowDebuff>();
        slow.Apply(percent, duration);
    }

    // ==================== ПОИСК ЦЕЛЕЙ (слои 8=NEUTRAL / 9=ENEMY, как в DamageSector) ====================

    private List<UnitStats> CollectEnemies(float radius)
    {
        var result = new List<UnitStats>();
        var hits = Physics.OverlapSphere(hero.transform.position, radius);
        for (int i = 0; i < hits.Length; i++)
        {
            int layer = hits[i].gameObject.layer;
            if (layer != 8 && layer != 9) continue;
            var u = hits[i].GetComponentInParent<UnitStats>();
            if (u == null || u.isDead) continue;
            if (u.transform.root == hero.transform.root) continue;
            if (!result.Contains(u)) result.Add(u);
        }
        return result;
    }

    private UnitStats FindNearestEnemy(float radius)
    {
        var list = CollectEnemies(radius);
        UnitStats best = null;
        float bestDist = float.MaxValue;
        foreach (var u in list)
        {
            float d = Vector3.Distance(hero.transform.position, u.transform.position);
            if (d < bestDist) { bestDist = d; best = u; }
        }
        return best;
    }

    private UnitStats FindLowestHpEnemy(float radius)
    {
        var list = CollectEnemies(radius);
        UnitStats best = null;
        float bestHp = float.MaxValue;
        foreach (var u in list)
        {
            if (u.currentHP < bestHp) { bestHp = u.currentHP; best = u; }
        }
        return best;
    }

    private List<UnitStats> FindNearestEnemies(int count, float radius)
    {
        var list = CollectEnemies(radius);
        list.Sort((a, b) => Vector3.Distance(hero.transform.position, a.transform.position)
            .CompareTo(Vector3.Distance(hero.transform.position, b.transform.position)));
        if (list.Count > count) list.RemoveRange(count, list.Count - count);
        return list;
    }

    private void Shuffle(List<UnitStats> list)
    {
        for (int i = list.Count - 1; i > 0; i--)
        {
            int j = Random.Range(0, i + 1);
            var tmp = list[i]; list[i] = list[j]; list[j] = tmp;
        }
    }

    // ==================== НАНЕСЕНИЕ УРОНА ПРОКАМИ ====================

    /// <summary>Физический урон прока: обычный TakeDamage (защита и пол 10 применяются).</summary>
    private void DealProcDamagePhysical(UnitStats target, float amount, string label)
    {
        if (target == null || target.isDead) return;
        float dealt = target.TakeDamage(amount * ProcAmp());
        if (dealt > 0f) DamagePopup.Spawn(target.transform.position + Vector3.up * 1.5f, dealt, false);
        if (logProcs) Debug.Log($"[ПРОКИ] {label}: {dealt:0} физ. урона → {target.gameObject.name}");
    }

    /// <summary>Магический урон прока (защита игнорируется): если убивает — TakeDamage(amount + defense)
    /// даёт финал ровно amount и триггерит Die(); иначе прямое списание HP.</summary>
    private void DealProcDamageTrue(UnitStats target, float amount, string label)
    {
        if (target == null || target.isDead) return;
        amount *= ProcAmp();
        float dealt;
        if (target.currentHP - amount <= 0f)
        {
            dealt = target.TakeDamage(amount + target.defense);
        }
        else
        {
            target.currentHP -= amount;
            dealt = amount;
        }
        DamagePopup.Spawn(target.transform.position + Vector3.up * 1.5f, dealt, false);
        if (logProcs) Debug.Log($"[ПРОКИ] {label}: {dealt:0} урона (без защиты) → {target.gameObject.name}");
    }

    // ==================== СНАРЯДЫ И ВИЗУАЛЫ (паттерн TowerAttack) ====================

    private void SpawnProcProjectile(UnitStats target, float damage, bool physical, Color color, float size, string label)
    {
        Vector3 startPos = hero.transform.position + Vector3.up * 1.5f;
        GameObject proj = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        proj.name = "ProcProjectile";
        proj.transform.position = startPos;
        proj.transform.localScale = Vector3.one * size;

        var col = proj.GetComponent<Collider>();
        if (col != null) Destroy(col);

        var rend = proj.GetComponent<Renderer>();
        var mat = GetProcMaterial(color);
        if (rend != null && mat != null)
        {
            rend.material = mat;
            rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }

        var trail = proj.AddComponent<TrailRenderer>();
        trail.time = 0.15f;
        trail.startWidth = size * 0.8f;
        trail.endWidth = 0f;
        if (mat != null) trail.material = mat;
        trail.startColor = color;
        trail.endColor = new Color(color.r, color.g, color.b, 0f);

        StartCoroutine(ProjectileRoutine(proj.transform, target.transform, damage, physical, label, color));
    }

    private IEnumerator ProjectileRoutine(Transform proj, Transform target, float damage, bool physical, string label, Color color)
    {
        Vector3 lastKnown = target.position + Vector3.up * 1f;
        while (proj != null)
        {
            if (target != null)
            {
                var u = target.GetComponentInParent<UnitStats>();
                if (u != null && !u.isDead) lastKnown = u.transform.position + Vector3.up * 1f;
            }
            proj.position = Vector3.MoveTowards(proj.position, lastKnown, projectileSpeed * Time.deltaTime);
            if (Vector3.Distance(proj.position, lastKnown) <= 0.25f)
            {
                var hit = target != null ? target.GetComponentInParent<UnitStats>() : null;
                if (hit != null && !hit.isDead)
                {
                    if (physical) DealProcDamagePhysical(hit, damage, label);
                    else DealProcDamageTrue(hit, damage, label);
                }
                SpawnExplosionVisual(proj.position, 0.4f, color);
                Destroy(proj.gameObject);
                yield break;
            }
            yield return null;
        }
    }

    private IEnumerator BallLightningRoutine(Vector3 dir, float damage)
    {
        GameObject orb = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        orb.name = "TeslaBall_Visual";
        orb.transform.position = hero.transform.position + Vector3.up * 1.3f;
        orb.transform.localScale = Vector3.one * 0.25f;
        var col = orb.GetComponent<Collider>();
        if (col != null) Destroy(col);
        var mat = GetProcMaterial(Color.yellow);
        var rend = orb.GetComponent<Renderer>();
        if (rend != null && mat != null)
        {
            rend.material = mat;
            rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        var trail = orb.AddComponent<TrailRenderer>();
        trail.time = 0.2f;
        trail.startWidth = 0.18f;
        trail.endWidth = 0f;
        if (mat != null) trail.material = mat;
        trail.startColor = Color.yellow;
        trail.endColor = new Color(1f, 1f, 0f, 0f);

        var hitSet = new HashSet<UnitStats>();
        Vector3 pos = orb.transform.position;
        float travelled = 0f;
        while (orb != null && travelled < 10f)
        {
            float step = projectileSpeed * Time.deltaTime;
            pos += dir * step;
            travelled += step;
            orb.transform.position = pos;

            foreach (var u in CollectEnemies(1.2f))
            {
                if (hitSet.Contains(u)) continue;
                if (Vector3.Distance(u.transform.position, pos) <= 1.2f)
                {
                    hitSet.Add(u);
                    DealProcDamagePhysical(u, damage, "Тесла-катушка");
                }
            }
            yield return null;
        }
        if (orb != null) Destroy(orb);
    }

    private void SpawnExplosionVisual(Vector3 center, float radius, Color color)
    {
        GameObject boom = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        boom.name = "ProcExplosion_Visual";
        boom.transform.position = center;
        boom.transform.localScale = Vector3.one * 0.5f;
        var c = boom.GetComponent<Collider>();
        if (c != null) Destroy(c);
        var r = boom.GetComponent<Renderer>();
        var mat = GetProcMaterial(color);
        if (r != null && mat != null)
        {
            r.material = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        StartCoroutine(ExplosionRoutine(boom.transform, radius));
    }

    private IEnumerator ExplosionRoutine(Transform boom, float radius)
    {
        float timer = 0f;
        float duration = 0.2f;
        while (timer < duration && boom != null)
        {
            timer += Time.deltaTime;
            float t = timer / duration;
            boom.localScale = Vector3.Lerp(Vector3.one * 0.5f, Vector3.one * (radius * 1.5f), t);
            yield return null;
        }
        if (boom != null) Destroy(boom.gameObject);
    }

    private void SpawnWaveVisual(Vector3 center, float maxRadius, Color color)
    {
        GameObject wave = GameObject.CreatePrimitive(PrimitiveType.Quad);
        wave.name = "ProcWave_Visual";
        Destroy(wave.GetComponent<Collider>());
        wave.transform.position = center + Vector3.up * 0.05f;
        wave.transform.rotation = Quaternion.Euler(90f, 0f, 0f);
        var renderer = wave.GetComponent<MeshRenderer>();
        var mat = GetProcMaterial(color);
        if (renderer != null && mat != null) renderer.material = mat;
        StartCoroutine(WaveRoutine(wave.transform, maxRadius));
    }

    private IEnumerator WaveRoutine(Transform wave, float maxRadius)
    {
        float timer = 0f;
        float duration = 0.35f;
        while (timer < duration && wave != null)
        {
            timer += Time.deltaTime;
            float t = timer / duration;
            wave.localScale = Vector3.Lerp(Vector3.one * 0.5f, Vector3.one * maxRadius * 2f, t);
            yield return null;
        }
        if (wave != null) Destroy(wave.gameObject);
    }

    /// <summary>Луч (молния/линия пробития): тонкий вытянутый куб от точки origin по направлению dir.</summary>
    private void SpawnBeamVisual(Vector3 origin, Vector3 dir, float length, float width, float lifetime, Color color)
    {
        if (length < 0.1f) return;
        GameObject beam = GameObject.CreatePrimitive(PrimitiveType.Cube);
        beam.name = "ProcBeam_Visual";
        Destroy(beam.GetComponent<Collider>());
        beam.transform.position = origin + dir * (length * 0.5f);
        beam.transform.rotation = Quaternion.LookRotation(dir);
        beam.transform.localScale = new Vector3(width, width, length);
        var r = beam.GetComponent<Renderer>();
        var mat = GetProcMaterial(color);
        if (r != null && mat != null)
        {
            r.material = mat;
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        Destroy(beam, lifetime);
    }

    private static Material GetProcMaterial(Color color)
    {
        Material mat;
        if (!matCache.TryGetValue(color, out mat) || mat == null)
        {
            // ОБНОВЛЕНИЕ 51: RuntimeShader вместо Shader.Find; fallback «Legacy Shaders/Diffuse» —
            // Built-in шейдер, в URP-билде даёт магенту. Вызовы GetProcMaterial уже гвардируют null.
            Shader shader = RuntimeShader.EffectUnlit();
            if (shader != null) mat = new Material(shader);
            else mat = new Material(Shader.Find("Sprites/Default"));
            mat.SetColor("_BaseColor", color);
            mat.color = color;
            matCache[color] = mat;
        }
        return mat;
    }
}

/// <summary>
/// ОБНОВЛЕНИЕ 46: замедление от проков (id216 «Генератор статического поля»).
/// Верхний уровень (не вложенный класс) — требование Unity к MonoBehaviour.
/// Скорость агента умножается на (1 − pct/100) при наложении и делится обратно при снятии
/// (коммутативно при стаковании), минимум 0.5.
/// </summary>
public class ProcSlowDebuff : MonoBehaviour
{
    private NavMeshAgent agent;
    private float pct;
    private float until;
    private bool applied;

    void Awake()
    {
        agent = GetComponent<NavMeshAgent>();
        if (agent == null) agent = GetComponentInParent<NavMeshAgent>();
        if (agent == null) enabled = false;
    }

    public void Apply(float percent, float duration)
    {
        if (agent == null) return;
        if (applied && percent <= pct)
        {
            until = Time.time + duration; // слабее или равное — просто продлеваем текущее замедление
            return;
        }
        if (applied) Restore(); // более сильное — снимаем старое, накладываем новое
        pct = percent;
        until = Time.time + duration;
        applied = true;
        agent.speed = Mathf.Max(0.5f, agent.speed * (1f - pct / 100f));
    }

    void Update()
    {
        if (applied && Time.time >= until) Restore();
    }

    private void Restore()
    {
        if (!applied) return;
        applied = false;
        if (agent != null) agent.speed = agent.speed / Mathf.Max(0.05f, 1f - pct / 100f);
        pct = 0f;
    }
}
