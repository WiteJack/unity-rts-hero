using UnityEngine;

/// <summary>
/// ОБНОВЛЕНИЕ 42: источник скиллов конкретного героя для интерфейса.
/// Вешается на префаб героя (рядом с HeroStats/AndronSkills). Нижняя панель
/// (HeroBottomPanelUI) НЕ зашивает набор скиллов, а подсасывает его отсюда:
/// порядок кнопок, имена, хоткеи и иконки.
/// Для нового героя: свой наследник (например OrcSkillSet : HeroSkillSet)
/// + папка иконок Assets/Resources/prefabHeroesPlayer/&lt;HeroId&gt;/icon/.
/// </summary>
public abstract class HeroSkillSet : MonoBehaviour
{
    /// <summary>Описание одного скилла для кнопки UI.</summary>
    public class SkillUIDef
    {
        public AndronSkills.SkillId id; // пока общий для логики кликов/уровней (AndronSkills)
        public string displayName;      // имя (тултипы/логи)
        public string hotkey;           // подпись на кнопке ("1".."5")
        public string iconName;         // база имени PNG без "_256"/"_64"
    }

    /// <summary>Идентификатор героя — имя папки иконок Resources/prefabHeroesPlayer/&lt;HeroId&gt;/icon.</summary>
    public abstract string HeroId { get; }

    /// <summary>Набор скиллов для нижней панели (порядок слева направо).</summary>
    public abstract SkillUIDef[] GetSkillUIDefs();
}
