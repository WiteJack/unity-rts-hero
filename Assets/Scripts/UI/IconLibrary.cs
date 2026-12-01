using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// ОБНОВЛЕНИЕ 41: библиотека иконок из Assets/Resources/Icons (нарисованы процедурно, стиль WC3).
/// Грузим Texture2D через Resources.Load и создаём спрайт в рантайме (Sprite.Create) —
/// так не зависим от настроек импорта текстуры в инспекторе (Texture Type может быть Default).
/// Имена баз (без "_256"/"_64"):
///   icon_skill_kings_rage            — Ярость короля
///   icon_skill_shield_burst          — Взрыв щита
///   icon_skill_empire_shield_passive — Щит империи (пассив)
///   icon_skill_bloodline             — Родословная (пассив)
///   icon_skill_attribute_bonus       — плюсик атрибутов
///   icon_artifact_blessed_sword      — уник «М»: Благословленный меч
///   icon_gear_shield_empire          — уник «Щ»: Щит империи
/// </summary>
public static class IconLibrary
{
    private const string Folder = "Icons/"; // внутри Assets/Resources

    private static readonly Dictionary<string, Sprite> _cache = new Dictionary<string, Sprite>();

    private static Sprite Load(string baseName)
    {
        if (_cache.TryGetValue(baseName, out var cached) && cached != null) return cached;

        var tex = Resources.Load<Texture2D>(Folder + baseName + "_256");
        if (tex == null)
            tex = Resources.Load<Texture2D>(Folder + baseName + "_64"); // запасной вариант
        if (tex == null)
        {
            Debug.LogWarning("[UI] IconLibrary: не нашёл иконку Resources/" + Folder + baseName + "_256(.png)");
            return null;
        }

        var sprite = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height),
            new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
        _cache[baseName] = sprite;
        return sprite;
    }

    /// <summary>Иконка навыка Андрона по SkillId (null — если картинка не найдена).</summary>
    public static Sprite GetSkillIcon(AndronSkills.SkillId id)
    {
        switch (id)
        {
            case AndronSkills.SkillId.Rage:                return Load("icon_skill_kings_rage");
            case AndronSkills.SkillId.ShieldBlast:         return Load("icon_skill_shield_burst");
            case AndronSkills.SkillId.EmpireShieldPassive: return Load("icon_skill_empire_shield_passive");
            case AndronSkills.SkillId.BloodlinePassive:    return Load("icon_skill_bloodline");
            case AndronSkills.SkillId.Attributes:          return Load("icon_skill_attribute_bonus");
            default: return null;
        }
    }

    /// <summary>Уникальный артефакт «М» — Благословленный меч.</summary>
    public static Sprite UniqueArtifact => Load("icon_artifact_blessed_sword");

    /// <summary>Уникальное снаряжение «Щ» — Щит империи.</summary>
    public static Sprite UniqueGear => Load("icon_gear_shield_empire");
}
