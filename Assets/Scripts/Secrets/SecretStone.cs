using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// ОБНОВЛЕНИЕ 49 — Секрет №1 «Венок надежды» (воля владельца).
///
/// Как пользоваться:
/// 1. Создать ПУСТОЙ объект в сцене у камня (например "SecretStone_Venok").
/// 2. Повесить этот компонент (Add Component → SecretStone).
/// 3. Настроить в инспекторе: радиус сканирования (по умолчанию 4) и время (5 секунд).
///
/// Логика: пока герой стоит в радиусе scanRadius — тикает таймер requiredSeconds.
/// Вышел из радиуса — таймер сбрасывается. По истечении времени герою выдаётся
/// предмет «Венок надежды» (id 401, +10 ко всем атрибутам, тег «секретный»).
///
/// Секреты работают ОДИН РАЗ независимо от количества игроков: отметка о получении
/// хранится в статическом наборе ClaimedSecrets (на всю сессию, общая для всех камней).
/// </summary>
public class SecretStone : MonoBehaviour
{
    [Header("Секрет")]
    [Tooltip("Идентификатор секрета (у каждого секрета свой, отметка «получено» общая на сессию)")]
    public int secretId = 1;

    [Tooltip("id предмета в EquipmentDatabase (Венок надежды = 401)")]
    public int secretItemId = 401;

    [Header("Условия получения")]
    [Tooltip("Радиус сканирования героя (юниты)")]
    public float scanRadius = 4f;

    [Tooltip("Сколько секунд нужно простоять у камня")]
    public float requiredSeconds = 5f;

    [Tooltip("Слои, в которых ищется герой: 6 = PLAYER, 7 = ALLIES")]
    public LayerMask heroLayers = (1 << 6) | (1 << 7);

    [Header("Отладка")]
    [Tooltip("Логировать прогресс каждую секунду")]
    public bool logProgress = true;

    // ==== Отметки «секрет получен» — статические, общие для всех камней и игроков сессии ====
    private static readonly HashSet<int> claimedSecrets = new HashSet<int>();

    /// <summary>Получен ли секрет (проверка по id секрета).</summary>
    public static bool IsClaimed(int id) { return claimedSecrets.Contains(id); }

    /// <summary>Сбросить все отметки (для тестов — вызывать вручную из консоли/редактора).</summary>
    public static void ResetAllSecrets()
    {
        claimedSecrets.Clear();
        Debug.Log("[СЕКРЕТ] Все отметки «получено» сброшены (ResetAllSecrets).");
    }

    private float progress;          // накопленные секунды стояния рядом
    private int lastLoggedSecond;    // чтобы логировать прогресс 1 раз в секунду, а не каждый кадр
    private bool granted;            // локальная защита от повторной выдачи

    private void Start()
    {
        if (IsClaimed(secretId))
        {
            // Секрет уже получен другим игроком/камнем — этот камень молча неактивен
            Debug.Log("[СЕКРЕТ] Секрет №" + secretId + " уже получен в этой сессии — камень неактивен. Причина: секреты выдаются один раз.");
            enabled = false;
        }
    }

    private void Update()
    {
        if (granted) return;

        // Ищем героя в радиусе (слои PLAYER/ALLIES, компонент HeroStats)
        var hits = Physics.OverlapSphere(transform.position, scanRadius, heroLayers);
        HeroStats hero = null;
        for (int i = 0; i < hits.Length; i++)
        {
            var hs = hits[i].GetComponentInParent<HeroStats>();
            if (hs != null && hs.gameObject.activeInHierarchy) { hero = hs; break; }
        }

        if (hero == null)
        {
            // Герой ушёл — отсчёт сбрасывается с нуля
            if (progress > 0f)
            {
                progress = 0f;
                lastLoggedSecond = 0;
                if (logProgress) Debug.Log("[СЕКРЕТ] Герой ушёл от камня — отсчёт сброшен.");
            }
            return;
        }

        progress += Time.deltaTime;

        int sec = Mathf.FloorToInt(progress);
        if (logProgress && sec > lastLoggedSecond && sec < requiredSeconds)
        {
            lastLoggedSecond = sec;
            Debug.Log("[СЕКРЕТ] Герой у камня: " + sec + "/" + Mathf.RoundToInt(requiredSeconds) + " сек...");
        }

        if (progress >= requiredSeconds) Grant(hero);
    }

    /// <summary>Выдать секретный предмет герою (один раз на сессию).</summary>
    private void Grant(HeroStats hero)
    {
        if (granted) return;

        // Дублирующая проверка «один раз» — на случай двух камней в одном кадре
        if (IsClaimed(secretId))
        {
            Debug.Log("[СЕКРЕТ] Секрет №" + secretId + " уже получен — выдача отменена. Причина: секреты выдаются один раз.");
            granted = true;
            enabled = false;
            return;
        }

        // Предмет по id (fallback — по имени, если id вдруг поменяли)
        var def = EquipmentDatabase.All.Find(x => x.id == secretItemId);
        if (def == null)
        {
            Debug.LogError("[СЕКРЕТ] Предмет с id " + secretItemId + " не найден в EquipmentDatabase. Причина: секретный предмет не добавлен в Build().");
            return;
        }

        granted = true;
        claimedSecrets.Add(secretId);

        // Пробуем надеть герою; если свободных слотов нет и предмет слабее — падает рядом сундучком
        var equip = hero.GetComponent<EquipmentSystem>();
        if (equip == null) equip = hero.GetComponentInChildren<EquipmentSystem>();

        bool equipped = false;
        if (equip != null)
        {
            EquipmentDatabase.EquipmentDef replaced;
            equipped = equip.TryEquip(def, out replaced);
            if (equipped && replaced != null)
            {
                // Снятый предмет кладём рядом, чтобы не потерялся
                EquipmentPickup.SpawnExact(hero.transform.position + Vector3.up * 0.5f, replaced);
            }
        }
        if (!equipped)
        {
            EquipmentPickup.SpawnExact(transform.position + Vector3.up * 1f, def);
            Debug.Log("[СЕКРЕТ] Слоты заняты — «" + def.displayName + "» упало рядом с камнем сундучком. Причина: TryEquip вернул false.");
        }

        Debug.Log("[СЕКРЕТ] Секрет №" + secretId + " получен: «" + def.displayName + "» (+" +
                  def.strength.ToString("0") + " ко всем атрибутам, тег «секретный»). " +
                  "Повторно в этой сессии секрет не выдаётся.");
        enabled = false; // камень отработал — выключаемся
    }

#if UNITY_EDITOR
    /// <summary>Радиус сканирования в редакторе (фиолетовый — цвет секретного тега).</summary>
    private void OnDrawGizmosSelected()
    {
        Gizmos.color = new Color(0.60f, 0.20f, 0.85f);
        Gizmos.DrawWireSphere(transform.position, scanRadius);
    }
#endif
}
