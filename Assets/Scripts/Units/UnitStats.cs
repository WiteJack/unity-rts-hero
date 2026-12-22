using UnityEngine;

public class UnitStats : MonoBehaviour
{
    [Header("Настраиваемые характеристики моба")]
    public float maxHP = 150f;
    public float currentHP;
    public float baseDamage = 20f;
    public float defense = 5f;

    [Header("Фиксированные параметры по дидоку")]
    public float hpRegenPerSecond = 1f;    
    public float attackSpeed = 1f;          

    [Header("ОБНОВЛЕНИЕ 91: производительность (накопительный лаг)")]
    [Tooltip("Писать в консоль лог КАЖДОГО полученного удара. Выключено по умолчанию: при волнах зомби консоль редактора копит сотни записей и сама заметно тормозит игру")]
    public bool logDamageTaken = false;
    [Tooltip("Сколько секунд труп моба лежит после смерти (отыгрывает анимацию смерти), потом объект удаляется. Раньше трупы оставались в сцене НАВСЕГДА — за катку их накапливались сотни, и со временем игра начинала тупить")]
    public float corpseLifetime = 3f;

    public bool isDead = false;
    private Animator anim;

    void Start()
    {
        anim = GetComponentInChildren<Animator>(true);
        currentHP = maxHP;
    }

    void Update()
    {
        if (isDead) return;

        currentHP = Mathf.Min(currentHP + hpRegenPerSecond * Time.deltaTime, maxHP);
    }

    public float TakeDamage(float incomingDamage)
    {
        if (isDead) return 0f;

        float finalDamage = incomingDamage - defense;
        if (finalDamage < 10f) finalDamage = 10f; 

        currentHP -= finalDamage;
        if (logDamageTaken) Debug.Log($"<color=red>[МОБ]</color> {gameObject.name} получил урон: {finalDamage}. Осталось HP: {currentHP}");

        if (currentHP <= 0) Die();
        return finalDamage;
    }

    void Die()
    {
        if (isDead) return; // защита от повторного вызова (добивание по трупу)
        isDead = true;
        currentHP = 0;
        if (anim != null) anim.SetTrigger("OnDeath");
        Debug.Log(gameObject.name + " уничтожен!");

        // ОБНОВЛЕНИЕ 91: раньше труп оставался в сцене НАВСЕГДА с включённым NavMeshAgent,
        // коллайдерами и BattleAI/EnemyMarchToBase — за катку накапливались сотни трупов,
        // NavMesh и физика обрабатывали их КАЖДЫЙ кадр, отсюда накопительный лаг.

        // нейтралы (волки) возрождаются ТЕМ ЖЕ объектом (NeutralFactionTag.RespawnRoutine)
        // — их трупы не отключаем и не удаляем, только останавливаем агент:
        if (GetComponentInChildren<NeutralFactionTag>(true) != null || GetComponentInParent<NeutralFactionTag>() != null)
        {
            var neutralAgent = GetComponent<UnityEngine.AI.NavMeshAgent>();
            if (neutralAgent != null) neutralAgent.isStopped = true;
            return;
        }

        var agent = GetComponent<UnityEngine.AI.NavMeshAgent>();
        if (agent != null) agent.enabled = false; // enabled=false снимает агента с учёта NavMesh (isStopped — нет)
        foreach (var col in GetComponentsInChildren<Collider>(true)) col.enabled = false;
        foreach (var ai in GetComponentsInChildren<BattleAI>(true)) ai.enabled = false;
        var parentAI = GetComponentInParent<BattleAI>();
        if (parentAI != null) parentAI.enabled = false;
        foreach (var marcher in GetComponentsInChildren<EnemyMarchToBase>(true)) marcher.enabled = false;
        var parentMarcher = GetComponentInParent<EnemyMarchToBase>();
        if (parentMarcher != null) parentMarcher.enabled = false;

        StartCoroutine(CorpseCleanupRoutine());
    }

    // труп лежит ещё corpseLifetime секунд (отыгрывает анимацию смерти), потом удаляется.
    // Опыт/золото не страдают: ExperienceReward/EnemyGoldReward начисляют по флагу isDead
    // сразу после смерти, задолго до Destroy.
    private System.Collections.IEnumerator CorpseCleanupRoutine()
    {
        if (corpseLifetime > 0f) yield return new WaitForSeconds(corpseLifetime);
        Destroy(gameObject);
    }

    public void PlayAttackAnimation()
    {
        if (isDead) return;
        if (anim != null)
        {
            anim.SetFloat("AttackSpeedMult", attackSpeed);
            anim.SetTrigger("OnAttack");
        }
    }
}
