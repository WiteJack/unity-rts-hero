using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// ОБНОВЛЕНИЕ 42: библиотека иконок, привязанная к герою. Порядок поиска:
///   1) Assets/Resources/prefabHeroesPlayer/&lt;heroId&gt;/icon/&lt;base&gt;_256.png — папка героя
///   2) там же _64.png (запасной размер)
///   3) Assets/Resources/Icons/&lt;base&gt;_256.png — общая папка (старое расположение, fallback)
/// Грузим Texture2D через Resources.Load и создаём спрайт в рантайме (Sprite.Create) —
/// так не зависим от настроек импорта текстуры в инспекторе (Texture Type может быть Default).
/// Неудачные поиски кэшируются (без спама предупреждений в лог).
/// </summary>
public static class IconLibrary
{
    private const string SharedFolder = "Icons/"; // общая папка (fallback) внутри Assets/Resources
    private const string EquipFolder = "item/Normal/"; // иконки снаряжения (Обновление 43, папка владельца)
    // ОБНОВЛЕНИЕ 49а: секретный шмот хранится ОТДЕЛЬНО от Normal — решением владельца
    // в Normal лежит обычный шмот (синтез/трансмутация), секреты туда не попадают
    private const string SecretEquipFolder = "item/Secret/";

    private static readonly Dictionary<string, Sprite> _cache = new Dictionary<string, Sprite>();

    /// <summary>
    /// Иконка героя: сначала его папка prefabHeroesPlayer/&lt;heroId&gt;/icon, потом общая Icons.
    /// heroId — например "Andron" (из HeroSkillSet.HeroId). baseName — база имени PNG без "_256"/"_64".
    /// </summary>
    public static Sprite GetForHero(string heroId, string baseName)
    {
        if (string.IsNullOrEmpty(heroId)) heroId = "Andron";
        var s = LoadFrom("prefabHeroesPlayer/" + heroId + "/icon/", baseName);
        if (s == null) s = LoadFrom(SharedFolder, baseName);
        return s;
    }

    private static Sprite LoadFrom(string folder, string baseName)
    {
        string key = folder + baseName;
        if (_cache.TryGetValue(key, out var cached) && cached != null) return cached;
        if (_cache.ContainsKey(key)) return null; // уже искали и не нашли — не спамим лог

        var tex = Resources.Load<Texture2D>(key + "_256");
        if (tex == null)
            tex = Resources.Load<Texture2D>(key + "_64"); // запасной вариант
        if (tex == null)
        {
            Debug.LogWarning("[UI] IconLibrary: \u043d\u0435 \u043d\u0430\u0448\u0451\u043b \u0438\u043a\u043e\u043d\u043a\u0443 Resources/" + key + "_256(.png)");
            _cache[key] = null;
            return null;
        }

        var sprite = Sprite.Create(tex, new Rect(0f, 0f, tex.width, tex.height),
            new Vector2(0.5f, 0.5f), 100f, 0, SpriteMeshType.FullRect);
        _cache[key] = sprite;
        return sprite;
    }

    /// <summary>
    /// ОБНОВЛЕНИЕ 43: иконка снаряжения по id предмета —
    /// Assets/Resources/item/Normal/item_&lt;id&gt;_256.png (запасной размер _64).
    /// Иконки сгенерированы скриптом по описаниям EquipmentDatabase,
    /// фон по тиру: 1 прозрачно-белый, 2 зелёный, 3 синеватый, 4 золотой. Инспектор не нужен.
    /// </summary>
    public static Sprite GetEquipmentIcon(int itemId)
    {
        return LoadFrom(EquipFolder, "item_" + itemId);
    }

    /// <summary>
    /// ОБНОВЛЕНИЕ 49а: иконка СЕКРЕТНОГО предмета — Assets/Resources/item/Secret/item_&lt;id&gt;_256.png
    /// (запасной размер _64). Папка Secret отдельна от Normal: в Normal лежит обычный шмот
    /// (синтез/трансмутация), секреты туда не попадают (решение владельца).
    /// </summary>
    public static Sprite GetSecretEquipmentIcon(int itemId)
    {
        return LoadFrom(SecretEquipFolder, "item_" + itemId);
    }
}
