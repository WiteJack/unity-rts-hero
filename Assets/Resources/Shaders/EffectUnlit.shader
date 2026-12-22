// ОБНОВЛЕНИЕ 51: эффектный unlit-шейдер для рантайм-материалов (волна скилла, снаряды, взрывы, проки).
// Проблема, которую решает: материалы создаются в рантайме через Shader.Find("Universal Render Pipeline/Unlit").
// В редакторе Shader.Find находит ЛЮБОЙ шейдер проекта, а в БИЛДЕ Unity вырезает (стриппинг) все шейдеры,
// на которые нет ссылок из ассетов и которых нет в Always Included Shaders. Результат: Shader.Find возвращает
// null, код падал на fallback'и Built-in шейдеров ("Unlit/Color", "Legacy Shaders/Diffuse", "Standard"),
// несовместимых с URP — вместо эффектов появлялись розовые/фиолетовые квадраты.
// Решение: шейдер лежит в Assets/Resources/ → Resources.Load гарантированно находит его И в билде
// (всё из Resources всегда включается в сборку).
// Прозрачный (Blend SrcAlpha OneMinusSrcAlpha, ZWrite Off) — волна скилла теперь честно растворяется
// альфа-фейдом (URP/Unlit opaque альфу игнорировал, растворения не было даже в редакторе).
Shader "Andron/EffectUnlit"
{
    Properties
    {
        [MainColor] _BaseColor ("Цвет эффекта", Color) = (1, 1, 1, 1)
    }
    SubShader
    {
        Tags
        {
            "RenderType" = "Transparent"
            "RenderPipeline" = "UniversalPipeline"
            "Queue" = "Transparent"
        }
        Pass
        {
            Name "EffectUnlit"
            Blend SrcAlpha OneMinusSrcAlpha
            ZWrite Off
            Cull Off

            HLSLPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl"

            CBUFFER_START(UnityPerMaterial)
                half4 _BaseColor;
            CBUFFER_END

            struct Attributes
            {
                float4 positionOS : POSITION;
            };

            struct Varyings
            {
                float4 positionCS : SV_POSITION;
            };

            Varyings vert(Attributes IN)
            {
                Varyings OUT;
                OUT.positionCS = TransformObjectToHClip(IN.positionOS.xyz);
                return OUT;
            }

            half4 frag(Varyings IN) : SV_Target
            {
                return _BaseColor;
            }
            ENDHLSL
        }
    }
}
