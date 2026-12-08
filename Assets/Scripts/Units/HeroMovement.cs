using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;

public class HeroMovement : MonoBehaviour
{
    private NavMeshAgent agent;
    private Camera mainCamera;
    private Animator anim;
    private BattleAI battleAI;
    private FieldInfo targetFieldInfo;

    [Header("Спецэффект клика по земле")]
    public GameObject clickEffectPrefab;
    public float effectDestroyTime = 1f;

    [Header("Настройки клика по врагу")]
    public float flashDuration = 0.15f;
    public int neutralLayer = 8;
    public int enemyLayer = 9;

    [HideInInspector] public bool isMovingByOrder = false;
    [HideInInspector] public Vector3 lastOrderPoint;
    private float orderTime = 0f;
    private Transform clickedTarget = null;

    [Header("Клик по неатакуемому (союзник/здание) — просто подбежать (Обновление 39)")]
    [Tooltip("На каком расстоянии останавливаться у цели, которую нельзя атаковать (союзник, здание)")]
    public float approachStopDistance = 2f;
    [Tooltip("Писать в консоль [КЛИК]-диагностику: во что попал луч и почему герой так решил. Выключить, когда надоест :)")]
    public bool clickDiagnostics = true;

    // true — клик по врагу/нейтралу (подбежать и атаковать), false — клик по неатакуемому (просто подойти)
    private bool attackingClickedTarget = false;

    void Start()
    {
        anim = GetComponentInChildren<Animator>(true);
        agent = GetComponent<NavMeshAgent>();
        battleAI = GetComponent<BattleAI>();
        mainCamera = Camera.main;

        if (battleAI != null)
        {
            targetFieldInfo = typeof(BattleAI).GetField("currentTarget", BindingFlags.NonPublic | BindingFlags.Instance);
        }
    }

    void Update()
    {
        if (Mouse.current != null && Mouse.current.rightButton.wasPressedThisFrame)
        {
            SendHeroToClick();
        }

        if (anim != null && agent != null)
        {
            anim.SetFloat("Speed", agent.velocity.magnitude);
        }

        if (isMovingByOrder && clickedTarget != null)
        {
            if (IsTargetDead(clickedTarget))
            {
                clickedTarget = null;
                isMovingByOrder = false;
                return;
            }

            lastOrderPoint = clickedTarget.position;
            if (agent != null && agent.isOnNavMesh)
            {
                agent.SetDestination(lastOrderPoint);
            }

            float distToTarget = Vector3.Distance(transform.position, clickedTarget.position);

            if (attackingClickedTarget)
            {
                // Обновление 39: подбежать к врагу/нейтралу и отдать его в BattleAI, когда в радиусе атаки
                float range = battleAI != null ? battleAI.attackRange : 2f;
                if (distToTarget <= range)
                {
                    AssignTargetToBattleAI(clickedTarget);
                    clickedTarget = null;
                    isMovingByOrder = false;
                }
            }
            else
            {
                // Обновление 39: к неатакуемому (союзник, здание) просто подбегаем и останавливаемся рядом
                float stopDist = Mathf.Max(approachStopDistance, agent != null ? agent.stoppingDistance + 0.35f : 0.35f);
                if (distToTarget <= stopDist)
                {
                    if (agent != null && agent.isOnNavMesh)
                    {
                        agent.SetDestination(transform.position); // стоп рядом с целью
                    }
                    clickedTarget = null;
                    isMovingByOrder = false;
                }
            }
            return;
        }

        if (isMovingByOrder && Time.time.CompareTo(orderTime + 0.2f) == 1 && agent != null && !agent.pathPending)
        {
            float distToPoint = Vector3.Distance(transform.position, lastOrderPoint);
            float stopDist = agent.stoppingDistance + 0.35f;
            if (distToPoint.CompareTo(stopDist) != 1)
            {
                isMovingByOrder = false;
            }
        }
    }

    void SendHeroToClick()
    {
        Vector2 mousePos = Mouse.current.position.ReadValue();
        Ray ray = mainCamera.ScreenPointToRay(mousePos);
        RaycastHit hit;

        // Обновление 39 (диагностика): Include триггеров явно — если в Project Settings выключены
        // попадания по триггерам, коллайдеры-триггеры юнитов молча пропускались бы лучом.
        if (Physics.Raycast(ray, out hit, 500f, ~0, QueryTriggerInteraction.Collide))
        {
            if (agent == null || !agent.isOnNavMesh)
            {
                if (clickDiagnostics) Debug.LogWarning("[КЛИК] герой НЕ на NavMesh (isOnNavMesh=false) — приказ игнорируется.");
                return;
            }

            if (clickDiagnostics)
                Debug.Log("[КЛИК] луч попал в '" + hit.collider.name + "' (слой " + hit.collider.gameObject.layer +
                          " " + LayerMask.LayerToName(hit.collider.gameObject.layer) + ")");

            Transform enemy = GetValidClickedEnemy(hit.collider);

            if (enemy != null)
            {
                clickedTarget = enemy;
                isMovingByOrder = true;
                attackingClickedTarget = true;
                orderTime = Time.time;
                lastOrderPoint = enemy.position;

                AssignTargetToBattleAI(enemy);
                StartCoroutine(FlashEnemyWhite(enemy));

                if (clickDiagnostics) Debug.Log("[КЛИК] атака: ' + name + ' — подбегаю и отдаю в BattleAI".Replace("'+name+'", enemy.name));

                if (anim != null)
                {
                    anim.ResetTrigger("OnAttack");
                    anim.Play("Idle", 0, 0f);
                }

                agent.isStopped = false;
                agent.updateRotation = true;
                agent.SetDestination(lastOrderPoint);
                return;
            }

            // Обновление 39: клик по неатакуемому (союзник, здание) — герой просто подбегает к нему
            Transform approach = GetClickedApproachTarget(hit.collider);
            if (approach != null)
            {
                clickedTarget = approach;
                isMovingByOrder = true;
                attackingClickedTarget = false;
                if (clickDiagnostics) Debug.Log("[КЛИК] неатакуемый: '" + approach.name + "' — просто подбегаю.");
                orderTime = Time.time;
                lastOrderPoint = approach.position;

                if (anim != null)
                {
                    anim.ResetTrigger("OnAttack");
                    anim.Play("Idle", 0, 0f);
                }

                agent.isStopped = false;
                agent.updateRotation = true;
                agent.SetDestination(lastOrderPoint);
                return;
            }

            // Диагностика: клик по слою врага/нейтрала, но живого юнита нет — типичный случай:
            // нейтрал мёртв и в цикле респавна (NeutralFactionTag выключает коллайдеры, труп ещё виден),
            // луч пролетел сквозь него в землю — поэтому «на этого волка не сработало».
            if (clickDiagnostics)
            {
                int hitLayer = hit.collider.gameObject.layer;
                if (hitLayer == enemyLayer || hitLayer == neutralLayer)
                    Debug.Log("[КЛИК] слой врага/нейтрала, но живой UnitStats/HeroStats не найден — юнит мёртв или возрождается. Иду в точку.");
                else
                    Debug.Log("[КЛИК] обычный переход в точку " + hit.point + " (NavMesh: " + SampleNavMeshPoint(hit.point) + ")");
            }
            clickedTarget = null;
            isMovingByOrder = true;
            orderTime = Time.time;
            lastOrderPoint = SampleNavMeshPoint(hit.point); // Обновление 39: точка могла попасть в коллайдер вне NavMesh

            if (anim != null)
            {
                anim.ResetTrigger("OnAttack");
                anim.Play("Idle", 0, 0f);
            }

            agent.isStopped = false;
            agent.updateRotation = true;
            agent.SetDestination(lastOrderPoint);

            if (clickEffectPrefab != null)
            {
                Vector3 spawnPos = hit.point + new Vector3(0f, 0.05f, 0f);
                GameObject effectInstance = Instantiate(clickEffectPrefab, spawnPos, Quaternion.identity);
                Destroy(effectInstance, effectDestroyTime);
            }
        }
    }

    private Transform GetValidClickedEnemy(Collider col)
    {
        if (col == null) return null;

        int layer = col.gameObject.layer;
        if (layer != enemyLayer && layer != neutralLayer) return null;

        UnitStats uStats = col.GetComponentInParent<UnitStats>();
        if (uStats != null && !uStats.isDead) return uStats.transform;

        HeroStats hStats = col.GetComponentInParent<HeroStats>();
        if (hStats != null && !hStats.isDead) return hStats.transform;

        return null;
    }

    // Обновление 39 (фикс 39.1): клик по неатакуемому — по слою: 6 PLAYER, 7 ALLIES (союзные
    // юниты И здания/башни — у них тоже юнит-статы). Тип BuildingStats в проекте не используется,
    // ссылка на него убрана (давала ошибку CS0246). Для земли/прочего — null: переход по точке.
    private Transform GetClickedApproachTarget(Collider col)
    {
        if (col == null) return null;

        int layer = col.gameObject.layer;
        if (layer != 6 && layer != 7) return null;

        UnitStats uStats = col.GetComponentInParent<UnitStats>();
        if (uStats != null && !uStats.isDead) return uStats.transform;

        HeroStats hStats = col.GetComponentInParent<HeroStats>();
        if (hStats != null && !hStats.isDead) return hStats.transform;

        return null;
    }

    // Обновление 39: точка клика могла попасть в коллайдер объекта вне NavMesh (дерево, камень) —
    // ищем ближайшую точку сетки, иначе путь не построится и герой не пойдёт.
    private Vector3 SampleNavMeshPoint(Vector3 point)
    {
        NavMeshHit nmHit;
        if (NavMesh.SamplePosition(point, out nmHit, 1.5f, NavMesh.AllAreas)) return nmHit.position;
        if (NavMesh.SamplePosition(point, out nmHit, 4f, NavMesh.AllAreas)) return nmHit.position;
        return point;
    }

    private bool IsTargetDead(Transform target)
    {
        if (target == null) return true;
        UnitStats u = target.GetComponentInParent<UnitStats>();
        if (u != null) return u.isDead;
        HeroStats h = target.GetComponentInParent<HeroStats>();
        if (h != null) return h.isDead;
        return false;
    }

    private void AssignTargetToBattleAI(Transform target)
    {
        if (battleAI != null && targetFieldInfo != null)
        {
            targetFieldInfo.SetValue(battleAI, target);
        }
    }

    // ОБНОВЛЕНИЕ 54: сброс текущего приказа — вызывает HeroRespawn.RespawnNow().
    // Если герой погиб посреди приказа, после возрождения он не должен «добегать» старый маршрут.
    public void ResetOrder()
    {
        clickedTarget = null;
        attackingClickedTarget = false;
        isMovingByOrder = false;
    }

    private IEnumerator FlashEnemyWhite(Transform enemy)
    {
        if (enemy == null) yield break;

        Renderer[] renderers = enemy.GetComponentsInChildren<Renderer>();
        if (renderers.Length == 0) yield break;

        int baseColorId = Shader.PropertyToID("_BaseColor");
        int colorId = Shader.PropertyToID("_Color");

        List<MaterialPropertyBlock> originalBlocks = new List<MaterialPropertyBlock>();
        MaterialPropertyBlock whiteBlock = new MaterialPropertyBlock();

        foreach (var r in renderers)
        {
            if (r is LineRenderer) continue;

            MaterialPropertyBlock orig = new MaterialPropertyBlock();
            r.GetPropertyBlock(orig);
            originalBlocks.Add(orig);

            r.GetPropertyBlock(whiteBlock);
            whiteBlock.SetColor(baseColorId, Color.white * 2.5f);
            whiteBlock.SetColor(colorId, Color.white * 2.5f);
            r.SetPropertyBlock(whiteBlock);
        }

        yield return new WaitForSeconds(flashDuration);

        int idx = 0;
        foreach (var r in renderers)
        {
            if (r == null || r is LineRenderer) continue;
            if (idx.CompareTo(originalBlocks.Count) == -1)
            {
                r.SetPropertyBlock(originalBlocks[idx]);
                idx++;
            }
        }
    }
}
