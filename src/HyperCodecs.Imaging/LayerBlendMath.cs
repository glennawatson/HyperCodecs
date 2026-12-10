// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Imaging;

/// <summary>
/// The blend functions of W3C Compositing and Blending Level 1 section 10 on straight colours from 0 to 1, eight pixels at a time with
/// each channel in its own vector, so the hue, saturation, colour and luminosity blends need no work across lanes.
/// </summary>
internal static class LayerBlendMath
{
    /// <summary>The middle of the range.</summary>
    private const float Middle = 0.5F;

    /// <summary>Where soft light changes from its cubic to a square root.</summary>
    private const float SoftLightKnee = 0.25F;

    /// <summary>The cubic's first coefficient.</summary>
    private const float SoftLightCubic = 16;

    /// <summary>The cubic's second coefficient.</summary>
    private const float SoftLightSquare = 12;

    /// <summary>The cubic's third coefficient.</summary>
    private const float SoftLightLinear = 4;

    /// <summary>The red weight of luminosity in section 10.2.</summary>
    private const float RedWeight = 0.3F;

    /// <summary>The green weight of luminosity.</summary>
    private const float GreenWeight = 0.59F;

    /// <summary>The blue weight of luminosity.</summary>
    private const float BlueWeight = 0.11F;

    /// <summary>Gets the inverse of the inverses multiplied, which is the same either way round.</summary>
    /// <param name="first">One channel.</param>
    /// <param name="second">The other channel.</param>
    /// <returns>The screened channel.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector256<float> Screen(Vector256<float> first, Vector256<float> second) => first + second - (first * second);

    /// <summary>Gets hard light: multiply where the layer is dark, screen where it is light.</summary>
    /// <param name="backdrop">The backdrop channel.</param>
    /// <param name="source">The layer channel.</param>
    /// <returns>The mixed channel.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector256<float> HardLight(Vector256<float> backdrop, Vector256<float> source)
    {
        var doubled = source + source;
        return Vector256.ConditionalSelect(Vector256.LessThanOrEqual(source, Vector256.Create(Middle)), backdrop * doubled, Screen(backdrop, doubled - Vector256<float>.One));
    }

    /// <summary>Gets overlay: hard light with the backdrop deciding between multiply and screen.</summary>
    /// <param name="backdrop">The backdrop channel.</param>
    /// <param name="source">The layer channel.</param>
    /// <returns>The mixed channel.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector256<float> Overlay(Vector256<float> backdrop, Vector256<float> source)
    {
        var doubled = backdrop + backdrop;
        return Vector256.ConditionalSelect(Vector256.LessThanOrEqual(backdrop, Vector256.Create(Middle)), source * doubled, Screen(source, doubled - Vector256<float>.One));
    }

    /// <summary>Gets colour dodge.</summary>
    /// <param name="backdrop">The backdrop channel.</param>
    /// <param name="source">The layer channel.</param>
    /// <returns>The mixed channel.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector256<float> ColorDodge(Vector256<float> backdrop, Vector256<float> source)
    {
        var dodged = Vector256.Min(Vector256<float>.One, backdrop / (Vector256<float>.One - source));
        var full = Vector256.ConditionalSelect(Vector256.GreaterThanOrEqual(source, Vector256<float>.One), Vector256<float>.One, dodged);
        return Vector256.ConditionalSelect(Vector256.LessThanOrEqual(backdrop, Vector256<float>.Zero), Vector256<float>.Zero, full);
    }

    /// <summary>Gets colour burn.</summary>
    /// <param name="backdrop">The backdrop channel.</param>
    /// <param name="source">The layer channel.</param>
    /// <returns>The mixed channel.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector256<float> ColorBurn(Vector256<float> backdrop, Vector256<float> source)
    {
        var burned = Vector256<float>.One - Vector256.Min(Vector256<float>.One, (Vector256<float>.One - backdrop) / source);
        var empty = Vector256.ConditionalSelect(Vector256.LessThanOrEqual(source, Vector256<float>.Zero), Vector256<float>.Zero, burned);
        return Vector256.ConditionalSelect(Vector256.GreaterThanOrEqual(backdrop, Vector256<float>.One), Vector256<float>.One, empty);
    }

    /// <summary>Gets soft light.</summary>
    /// <param name="backdrop">The backdrop channel.</param>
    /// <param name="source">The layer channel.</param>
    /// <returns>The mixed channel.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector256<float> SoftLight(Vector256<float> backdrop, Vector256<float> source)
    {
        var doubled = source + source;
        var cubic = ((((Vector256.Create(SoftLightCubic) * backdrop) - Vector256.Create(SoftLightSquare)) * backdrop) + Vector256.Create(SoftLightLinear)) * backdrop;
        var lift = Vector256.ConditionalSelect(Vector256.LessThanOrEqual(backdrop, Vector256.Create(SoftLightKnee)), cubic, Vector256.Sqrt(backdrop));
        var dark = backdrop - ((Vector256<float>.One - doubled) * backdrop * (Vector256<float>.One - backdrop));
        var light = backdrop + ((doubled - Vector256<float>.One) * (lift - backdrop));
        return Vector256.ConditionalSelect(Vector256.LessThanOrEqual(source, Vector256.Create(Middle)), dark, light);
    }

    /// <summary>Gets the luminosity of eight colours.</summary>
    /// <param name="color">The colours.</param>
    /// <returns>The luminosities.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector256<float> Luminosity(in PlanarColor color) =>
        (color.Red * Vector256.Create(RedWeight)) + (color.Green * Vector256.Create(GreenWeight)) + (color.Blue * Vector256.Create(BlueWeight));

    /// <summary>Gets the saturation of eight colours: each largest channel less its smallest.</summary>
    /// <param name="color">The colours.</param>
    /// <returns>The saturations.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Vector256<float> Saturation(in PlanarColor color) => Largest(color) - Smallest(color);

    /// <summary>Scales colours so their saturation is the one given, keeping which channel is largest and smallest.</summary>
    /// <param name="color">The colours to rescale.</param>
    /// <param name="saturation">The saturations wanted.</param>
    /// <returns>The rescaled colours, black where a colour is grey.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static PlanarColor SetSaturation(in PlanarColor color, Vector256<float> saturation)
    {
        var smallest = Smallest(color);
        var range = Largest(color) - smallest;
        var grey = Vector256.LessThanOrEqual(range, Vector256<float>.Zero);
        var scale = Vector256.ConditionalSelect(grey, Vector256<float>.Zero, saturation / range);
        return new((color.Red - smallest) * scale, (color.Green - smallest) * scale, (color.Blue - smallest) * scale);
    }

    /// <summary>Shifts colours to the luminosities given, then brings any channel outside 0 to 1 back while keeping the luminosity.</summary>
    /// <param name="color">The colours to shift.</param>
    /// <param name="luminosity">The luminosities wanted.</param>
    /// <returns>The shifted colours within 0 to 1.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static PlanarColor SetLuminosity(in PlanarColor color, Vector256<float> luminosity)
    {
        var shift = luminosity - Luminosity(color);
        var shifted = new PlanarColor(color.Red + shift, color.Green + shift, color.Blue + shift);
        var level = Luminosity(shifted);
        var smallest = Smallest(shifted);
        var largest = Largest(shifted);
        var lowScale = Vector256.ConditionalSelect(Vector256.LessThan(smallest, Vector256<float>.Zero), level / (level - smallest), Vector256<float>.One);
        var lowered = Toward(shifted, level, lowScale);

        // ClipColor in section 10.2 tests and divides by the largest channel from before the low clip, and so does this.
        var highScale = Vector256.ConditionalSelect(Vector256.GreaterThan(largest, Vector256<float>.One), (Vector256<float>.One - level) / (largest - level), Vector256<float>.One);
        return Toward(lowered, level, highScale);
    }

    /// <summary>Moves each channel toward the luminosity by a scale.</summary>
    /// <param name="color">The colours.</param>
    /// <param name="level">The luminosities.</param>
    /// <param name="scale">How much of each channel's distance from the luminosity is kept.</param>
    /// <returns>The moved colours.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static PlanarColor Toward(in PlanarColor color, Vector256<float> level, Vector256<float> scale) =>
        new(level + ((color.Red - level) * scale), level + ((color.Green - level) * scale), level + ((color.Blue - level) * scale));

    /// <summary>Gets each colour's largest channel.</summary>
    /// <param name="color">The colours.</param>
    /// <returns>The largest channels.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<float> Largest(in PlanarColor color) => Vector256.Max(Vector256.Max(color.Red, color.Green), color.Blue);

    /// <summary>Gets each colour's smallest channel.</summary>
    /// <param name="color">The colours.</param>
    /// <returns>The smallest channels.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<float> Smallest(in PlanarColor color) => Vector256.Min(Vector256.Min(color.Red, color.Green), color.Blue);
}
