using UnityEngine;

/// <summary>
/// Multiplies a color into the particles and lights of a spawned effect, so one prefab can be
/// used in several colors and strengths. Call it right after Instantiate.
/// </summary>
public static class VfxTint
{
    public static void Apply(GameObject vfx, Color tint)
    {
        if (vfx == null || tint == Color.white)
            return;

        ParticleSystem[] systems = vfx.GetComponentsInChildren<ParticleSystem>(true);
        for (int i = 0; i < systems.Length; i++)
        {
            var main = systems[i].main;
            main.startColor = Tint(main.startColor, tint);
        }

        Light[] lights = vfx.GetComponentsInChildren<Light>(true);
        for (int i = 0; i < lights.Length; i++)
            lights[i].color *= tint;
    }

    static ParticleSystem.MinMaxGradient Tint(ParticleSystem.MinMaxGradient source, Color tint)
    {
        switch (source.mode)
        {
            case ParticleSystemGradientMode.Color:
                source.color *= tint;
                break;
            case ParticleSystemGradientMode.TwoColors:
                source.colorMin *= tint;
                source.colorMax *= tint;
                break;
            case ParticleSystemGradientMode.Gradient:
                source.gradient = Tint(source.gradient, tint);
                break;
            case ParticleSystemGradientMode.TwoGradients:
                source.gradientMin = Tint(source.gradientMin, tint);
                source.gradientMax = Tint(source.gradientMax, tint);
                break;
        }

        return source;
    }

    static Gradient Tint(Gradient source, Color tint)
    {
        if (source == null)
            return source;

        var gradient = new Gradient();
        GradientColorKey[] colors = source.colorKeys;
        for (int i = 0; i < colors.Length; i++)
            colors[i].color *= tint;

        GradientAlphaKey[] alphas = source.alphaKeys;
        for (int i = 0; i < alphas.Length; i++)
            alphas[i].alpha *= tint.a;

        gradient.SetKeys(colors, alphas);
        return gradient;
    }
}
