using UnityEngine;

/// <summary>
/// ОБНОВЛЕНИЕ 51: единая точка получения шейдеров для рантайм-материалов.
///
/// Почему это нужно: в БИЛДЕ Unity вырезает (стриппинг шейдеров) все шейдеры, на которые нет ссылок
/// из ассетов сцены/префабов и которых нет в Project Settings → Graphics → Always Included Shaders.
/// Shader.Find в редакторе находит любой шейдер проекта, а в билде по таким шейдерам возвращает null —
/// код падал на fallback'и Built-in шейдеров ("Unlit/Color", "Legacy Shaders/Diffuse", "Standard"),
/// несовместимых с URP, и вместо эффектов рисовалась розовая/фиолетовая магента.
///
/// Решение: наши шейдеры лежат в Assets/Resources/Shaders/ → Resources.Load находит их И в билде
/// (содержимое Resources всегда включается в сборку целиком). Shader.Find оставлен только как
/// страховочная цепочка fallback'ов.
/// </summary>
public static class RuntimeShader
{
    /// <summary>Имя эффектного unlit-шейдера (Assets/Resources/Shaders/EffectUnlit.shader).</summary>
    public const string EffectUnlitShaderName = "Andron/EffectUnlit";
    /// <summary>Имя шейдера тирового контура (Assets/Resources/Shaders/TierOutline.shader).</summary>
    public const string TierOutlineShaderName = "Andron/TierOutline";

    private static Shader _effectUnlit;
    private static bool _effectUnlitResolved;
    private static Shader _tierOutline;
    private static bool _tierOutlineResolved;

    /// <summary>
    /// Unlit-шейдер для рантайм-эффектов (волна скилла, снаряды, взрывы, прок-материалы).
    /// Прозрачный — поддерживает альфа-фейд. Цепочка: Resources → URP/Unlit → Sprites/Default → null.
    /// </summary>
    public static Shader EffectUnlit()
    {
        if (_effectUnlitResolved) return _effectUnlit;
        _effectUnlitResolved = true;

        // 1) Свой шейдер из Resources — гарантированно попадает в билд.
        _effectUnlit = Resources.Load<Shader>("Shaders/EffectUnlit");
        // 2) Штатный URP/Unlit — работает в редакторе; в билде обычно вырезан (страховка).
        if (_effectUnlit == null) _effectUnlit = Shader.Find("Universal Render Pipeline/Unlit");
        // 3) Sprites/Default — URP-совместим, обычно в Always Included Shaders (крайний fallback).
        if (_effectUnlit == null) _effectUnlit = Shader.Find("Sprites/Default");

        if (_effectUnlit == null)
            Debug.Log("[ШАЙДЕРЫ] отказ EffectUnlit — ни Resources/Shaders/EffectUnlit.shader, ни URP/Unlit, ни Sprites/Default не найдены (проверь, что EffectUnlit.shader лежит в Assets/Resources/Shaders/).");
        return _effectUnlit;
    }

    /// <summary>
    /// Шейдер тирового контура нейтралов (обводка волков по тиру).
    /// Цепочка: Resources → Shader.Find по имени → null.
    /// </summary>
    public static Shader TierOutline()
    {
        if (_tierOutlineResolved) return _tierOutline;
        _tierOutlineResolved = true;

        // 1) Из Resources — ОБНОВЛЕНИЕ 51: до переноса шейдер лежал в Assets/Shaders/ и вырезался
        // из билда (ни одной ссылки из ассетов), из-за чего обводки волков пропадали именно в билде.
        _tierOutline = Resources.Load<Shader>("Shaders/TierOutline");
        // 2) Shader.Find по имени — работает в редакторе; имя шейдера не зависит от пути файла.
        if (_tierOutline == null) _tierOutline = Shader.Find(TierOutlineShaderName);

        if (_tierOutline == null)
            Debug.Log("[ШАЙДЕРЫ] отказ TierOutline — шейдер «" + TierOutlineShaderName + "» не найден ни в Resources/Shaders/, ни через Shader.Find (проверь, что TierOutline.shader лежит в Assets/Resources/Shaders/).");
        return _tierOutline;
    }
}
