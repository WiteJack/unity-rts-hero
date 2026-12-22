using UnityEngine;

/// <summary>
/// ОБНОВЛЕНИЕ 90: множитель меты-награды для карты.
/// Вешается ВРУЧНУЮ на КОРЕНЬ карты (любой объект корня сцены). У Пролога множитель = 1.
/// Если в сцене компонента нет — множитель считается равным 1.
///
/// Используется MetaProgression при начислении очков меты-персонажа за уровни,
/// полученные героем на карте: очки = ceil(уровень/10) × rewardMultiplier.
/// </summary>
public class MapMetaRewardMultiplier : MonoBehaviour
{
    [Tooltip("Множитель награды меты для этой карты (Пролог = 1; будущие карты — свои значения)")]
    public float rewardMultiplier = 1f;

    /// <summary>
    /// Множитель текущей карты. Компонент не найден или значение <= 0 → 1.
    /// Вызывается раз в катку (при начислении), поэтому без кэша — всегда честный поиск.
    /// </summary>
    public static float GetMultiplier()
    {
        var comp = UnityEngine.Object.FindFirstObjectByType<MapMetaRewardMultiplier>();
        if (comp == null) return 1f;
        if (comp.rewardMultiplier <= 0f)
        {
            Debug.LogWarning($"[МЕТА] MapMetaRewardMultiplier на «{comp.gameObject.name}»: множитель {comp.rewardMultiplier} <= 0 — использую 1");
            return 1f;
        }
        return comp.rewardMultiplier;
    }
}
