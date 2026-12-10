// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Imaging;

namespace HyperCodecs.Tests;

/// <summary>A plain double-precision reading of the blend functions and Porter-Duff factors of W3C Compositing and Blending Level 1.</summary>
internal static class CompositeReference
{
    /// <summary>The middle of the range.</summary>
    private const double Middle = 0.5;

    /// <summary>Where soft light changes to a square root.</summary>
    private const double Knee = 0.25;

    /// <summary>The red weight of luminosity.</summary>
    private const double RedWeight = 0.3;

    /// <summary>The green weight of luminosity.</summary>
    private const double GreenWeight = 0.59;

    /// <summary>The blue weight of luminosity.</summary>
    private const double BlueWeight = 0.11;

    /// <summary>The index of blue.</summary>
    private const int Blue = 2;

    /// <summary>Soft light's cubic coefficients.</summary>
    private const double CubicA = 16;

    /// <summary>Soft light's cubic coefficients.</summary>
    private const double CubicB = 12;

    /// <summary>Soft light's cubic coefficients.</summary>
    private const double CubicC = 4;

    /// <summary>Mixes two straight colours.</summary>
    /// <param name="blend">The blend.</param>
    /// <param name="backdrop">The backdrop's channels.</param>
    /// <param name="source">The layer's channels.</param>
    /// <returns>The mixed channels.</returns>
    internal static double[] Blend(ImageLayerBlend blend, double[] backdrop, double[] source) => blend switch
    {
        ImageLayerBlend.Hue => SetLuminosity(SetSaturation(source, Saturation(backdrop)), Luminosity(backdrop)),
        ImageLayerBlend.Saturation => SetLuminosity(SetSaturation(backdrop, Saturation(source)), Luminosity(backdrop)),
        ImageLayerBlend.Color => SetLuminosity(source, Luminosity(backdrop)),
        ImageLayerBlend.Luminosity => SetLuminosity(backdrop, Luminosity(source)),
        _ => [Separable(blend, backdrop[0], source[0]), Separable(blend, backdrop[1], source[1]), Separable(blend, backdrop[Blue], source[Blue])],
    };

    /// <summary>Gets the Porter-Duff factors of section 9.</summary>
    /// <param name="compositeOperator">The operator.</param>
    /// <param name="sourceAlpha">The layer's alpha.</param>
    /// <param name="backdropAlpha">The backdrop's alpha.</param>
    /// <returns>The factors for the layer and the backdrop.</returns>
    internal static ReferenceFactors Factors(ImageCompositeOperator compositeOperator, double sourceAlpha, double backdropAlpha) => compositeOperator switch
    {
        ImageCompositeOperator.Clear => new(0, 0),
        ImageCompositeOperator.Copy => new(1, 0),
        ImageCompositeOperator.SourceOver => new(1, 1 - sourceAlpha),
        ImageCompositeOperator.DestinationOver => new(1 - backdropAlpha, 1),
        ImageCompositeOperator.SourceIn => new(backdropAlpha, 0),
        ImageCompositeOperator.DestinationIn => new(0, sourceAlpha),
        ImageCompositeOperator.SourceOut => new(1 - backdropAlpha, 0),
        ImageCompositeOperator.DestinationOut => new(0, 1 - sourceAlpha),
        ImageCompositeOperator.SourceAtop => new(backdropAlpha, 1 - sourceAlpha),
        ImageCompositeOperator.DestinationAtop => new(1 - backdropAlpha, sourceAlpha),
        ImageCompositeOperator.Xor => new(1 - backdropAlpha, 1 - sourceAlpha),
        _ => new(1, 1),
    };

    /// <summary>Mixes one channel.</summary>
    /// <param name="blend">The blend.</param>
    /// <param name="backdrop">The backdrop channel.</param>
    /// <param name="source">The layer channel.</param>
    /// <returns>The mixed channel.</returns>
    private static double Separable(ImageLayerBlend blend, double backdrop, double source) => blend switch
    {
        ImageLayerBlend.Normal => source,
        ImageLayerBlend.Multiply => backdrop * source,
        ImageLayerBlend.Screen => backdrop + source - (backdrop * source),
        ImageLayerBlend.Overlay => Overlay(backdrop, source),
        ImageLayerBlend.Darken => Math.Min(backdrop, source),
        ImageLayerBlend.Lighten => Math.Max(backdrop, source),
        ImageLayerBlend.ColorDodge => Dodge(backdrop, source),
        ImageLayerBlend.ColorBurn => Burn(backdrop, source),
        ImageLayerBlend.HardLight => HardLight(backdrop, source),
        ImageLayerBlend.SoftLight => SoftLight(backdrop, source),
        ImageLayerBlend.Difference => Math.Abs(backdrop - source),
        _ => backdrop + source - (Blue * backdrop * source),
    };

    /// <summary>Hard light: multiply or screen by the layer.</summary>
    /// <param name="backdrop">The channel beneath.</param>
    /// <param name="source">The channel above.</param>
    /// <returns>The mixed channel.</returns>
    private static double HardLight(double backdrop, double source)
    {
        var doubled = Blue * source;
        return source <= Middle ? backdrop * doubled : backdrop + (doubled - 1) - (backdrop * (doubled - 1));
    }

    /// <summary>Soft light: a gentler hard light.</summary>
    /// <param name="backdrop">The channel beneath.</param>
    /// <param name="source">The channel above.</param>
    /// <returns>The mixed channel.</returns>
    private static double SoftLight(double backdrop, double source)
    {
        if (source <= Middle)
        {
            return backdrop - ((1 - (Blue * source)) * backdrop * (1 - backdrop));
        }

        var lift = backdrop <= Knee ? ((((CubicA * backdrop) - CubicB) * backdrop) + CubicC) * backdrop : Math.Sqrt(backdrop);
        return backdrop + (((Blue * source) - 1) * (lift - backdrop));
    }

    /// <summary>Overlay: hard light decided by the backdrop.</summary>
    /// <param name="backdrop">The channel beneath.</param>
    /// <param name="source">The channel above.</param>
    /// <returns>The mixed channel.</returns>
    private static double Overlay(double backdrop, double source)
    {
        var doubled = Blue * backdrop;
        return backdrop <= Middle ? source * doubled : source + (doubled - 1) - (source * (doubled - 1));
    }

    /// <summary>Colour dodge.</summary>
    /// <param name="backdrop">The channel beneath.</param>
    /// <param name="source">The channel above.</param>
    /// <returns>The mixed channel.</returns>
    private static double Dodge(double backdrop, double source)
    {
        if (backdrop <= 0)
        {
            return 0;
        }

        return source >= 1 ? 1 : Math.Min(1, backdrop / (1 - source));
    }

    /// <summary>Colour burn.</summary>
    /// <param name="backdrop">The channel beneath.</param>
    /// <param name="source">The channel above.</param>
    /// <returns>The mixed channel.</returns>
    private static double Burn(double backdrop, double source)
    {
        if (backdrop >= 1)
        {
            return 1;
        }

        return source <= 0 ? 0 : 1 - Math.Min(1, (1 - backdrop) / source);
    }

    /// <summary>Gets the weighted luminosity.</summary>
    /// <param name="color">The channels.</param>
    /// <returns>The luminosity.</returns>
    private static double Luminosity(double[] color) => (RedWeight * color[0]) + (GreenWeight * color[1]) + (BlueWeight * color[Blue]);

    /// <summary>Gets the largest channel less the smallest.</summary>
    /// <param name="color">The channels.</param>
    /// <returns>The saturation.</returns>
    private static double Saturation(double[] color) => color.Max() - color.Min();

    /// <summary>Sets the luminosity and clips the colour into range.</summary>
    /// <param name="color">The channels.</param>
    /// <param name="luminosity">The luminosity wanted.</param>
    /// <returns>The adjusted channels.</returns>
    private static double[] SetLuminosity(double[] color, double luminosity)
    {
        var shift = luminosity - Luminosity(color);
        var shifted = color.Select(channel => channel + shift).ToArray();
        var level = Luminosity(shifted);
        var smallest = shifted.Min();
        var largest = shifted.Max();
        if (smallest < 0)
        {
            shifted = [.. shifted.Select(channel => level + ((channel - level) * level / (level - smallest)))];
        }

        if (largest > 1)
        {
            shifted = [.. shifted.Select(channel => level + ((channel - level) * (1 - level) / (largest - level)))];
        }

        return shifted;
    }

    /// <summary>Sets the saturation.</summary>
    /// <param name="color">The channels.</param>
    /// <param name="saturation">The saturation wanted.</param>
    /// <returns>The adjusted channels.</returns>
    private static double[] SetSaturation(double[] color, double saturation)
    {
        var smallest = color.Min();
        var largest = color.Max();
        return largest > smallest ? [.. color.Select(channel => (channel - smallest) * saturation / (largest - smallest))] : [0, 0, 0];
    }
}
