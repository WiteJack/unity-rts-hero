using UnityEngine;

/// <summary>
/// ОБНОВЛЕНИЕ 42: набор скиллов короля Андрона для нижней панели.
/// Иконки: Assets/Resources/prefabHeroesPlayer/Andron/icon/*.png
/// (fallback — общая Assets/Resources/Icons, если папки героя нет).
/// </summary>
public class AndronSkillSet : HeroSkillSet
{
    public override string HeroId => "Andron";

    public override SkillUIDef[] GetSkillUIDefs()
    {
        return BuildDefs();
    }

    /// <summary>
    /// Статический набор Андрона — используется и как fallback, когда панель
    /// строится раньше, чем герой заспавнился (панель строится в Start).
    /// </summary>
    public static SkillUIDef[] BuildDefs()
    {
        return new SkillUIDef[]
        {
            new SkillUIDef { id = AndronSkills.SkillId.Rage,                displayName = "\u042f\u0440\u043e\u0441\u0442\u044c \u043a\u043e\u0440\u043e\u043b\u044f", hotkey = "1", iconName = "icon_skill_kings_rage" },
            new SkillUIDef { id = AndronSkills.SkillId.ShieldBlast,         displayName = "\u0412\u0437\u0440\u044b\u0432 \u0449\u0438\u0442\u0430",    hotkey = "2", iconName = "icon_skill_shield_burst" },
            new SkillUIDef { id = AndronSkills.SkillId.EmpireShieldPassive, displayName = "\u0429\u0438\u0442 \u0438\u043c\u043f\u0435\u0440\u0438\u0438",   hotkey = "3", iconName = "icon_skill_empire_shield_passive" },
            new SkillUIDef { id = AndronSkills.SkillId.BloodlinePassive,    displayName = "\u0420\u043e\u0434\u043e\u0441\u043b\u043e\u0432\u043d\u0430\u044f",   hotkey = "4", iconName = "icon_skill_bloodline" },
            new SkillUIDef { id = AndronSkills.SkillId.Attributes,          displayName = "\u0410\u0442\u0440\u0438\u0431\u0443\u0442\u044b",      hotkey = "5", iconName = "icon_skill_attribute_bonus" }, // \u043f\u043b\u044e\u0441\u0438\u043a \u0432 \u043a\u043e\u043d\u0446\u0435
        };
    }
}
