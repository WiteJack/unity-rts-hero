using UnityEngine.SceneManagement;

/// <summary>
/// ОБНОВЛЕНИЕ 92: определение типа сцены.
/// Сцена меню распознаётся по имени: содержит "menu" или "меню" (без учёта регистра),
/// например: MainMenu, Menu, menu_scene, СценаМеню.
/// Игровые UI-скрипты (таймер, HP-бары, нижняя панель, меню атрибутов) в сцене меню не создаются.
/// </summary>
public static class SceneKind
{
    public static bool IsMenuScene
    {
        get
        {
            string n = SceneManager.GetActiveScene().name;
            if (string.IsNullOrEmpty(n)) return false;
            string lower = n.ToLowerInvariant();
            return lower.Contains("menu") || lower.Contains("меню");
        }
    }
}
