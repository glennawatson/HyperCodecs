// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Imaging;

/// <summary>
/// Composites premultiplied layer pixels onto premultiplied backdrop pixels, following W3C Compositing Level 1: the layer's colour is
/// first mixed with the backdrop's by the blend, then the Porter-Duff factors weigh the two. Plain source-over runs on whole bytes.
/// Everything else splits a block of pixels into eight channel planes in a stack buffer sized to stay in the first-level cache, works
/// on eight pixels per vector, and merges the block back.
/// </summary>
internal static class CompositeRows
{
    /// <summary>
    /// The pixels in a block. Its eight planes take 4 KB, which stays in the first-level cache beside the rows streaming through it.
    /// <c>ImageCompositeLayoutBenchmarks</c> measured 64 to 256 fastest and 512 or more slower, with 128 best for both blend kinds.
    /// </summary>
    internal const int BlockPixels = 128;

    /// <summary>The planes in a block: the layer's four channels, then the backdrop's.</summary>
    internal const int Planes = 8;

    /// <summary>The index of the backdrop's first plane.</summary>
    private const int BackdropPlane = 4;

    /// <summary>The index of the blue plane.</summary>
    private const int BluePlane = 2;

    /// <summary>The index of the alpha plane.</summary>
    private const int AlphaPlane = 3;

    /// <summary>One over the largest channel value.</summary>
    private const float Unit = 1F / byte.MaxValue;

    /// <summary>A blend applied to eight pixels at a time.</summary>
    private interface ILayerMix
    {
        /// <summary>Mixes straight colours.</summary>
        /// <param name="backdrop">The backdrop's straight colours.</param>
        /// <param name="source">The layer's straight colours.</param>
        /// <returns>The mixed colours.</returns>
        PlanarColor Mix(in PlanarColor backdrop, in PlanarColor source);
    }

    /// <summary>A blend applied to each channel on its own.</summary>
    private interface IChannelMix
    {
        /// <summary>Mixes one channel of eight pixels.</summary>
        /// <param name="backdrop">The backdrop's channel.</param>
        /// <param name="source">The layer's channel.</param>
        /// <returns>The mixed channel.</returns>
        Vector256<float> Channel(Vector256<float> backdrop, Vector256<float> source);
    }

    /// <summary>Composites one row.</summary>
    /// <param name="backdrop">The backdrop pixels, changed in place.</param>
    /// <param name="layer">The layer pixels, the same length.</param>
    /// <param name="options">The blend, the operator and the opacity.</param>
    internal static void Apply(Span<byte> backdrop, ReadOnlySpan<byte> layer, in ImageCompositeOptions options)
    {
        if (options is { Blend: ImageLayerBlend.Normal, Operator: ImageCompositeOperator.SourceOver, Opacity: 1 })
        {
            SourceOver(backdrop, layer);
            return;
        }

        Span<float> planes = stackalloc float[Planes * BlockPixels];
        Apply(backdrop, layer, options, planes);
    }

    /// <summary>Composites one row through planes of a chosen size, which the layout benchmark varies.</summary>
    /// <param name="backdrop">The backdrop pixels, changed in place.</param>
    /// <param name="layer">The layer pixels, the same length.</param>
    /// <param name="options">The blend, the operator and the opacity.</param>
    /// <param name="planes">The working planes, a multiple of <see cref="Planes"/> times eight floats long.</param>
    internal static void Apply(Span<byte> backdrop, ReadOnlySpan<byte> layer, in ImageCompositeOptions options, Span<float> planes)
    {
        var work = new CompositeWork(CompositeFactors.For(options.Operator), options.Opacity);
        switch (options.Blend)
        {
            case ImageLayerBlend.Normal:
                {
                    Blocks<NormalMix>(backdrop, layer, work, planes);
                    break;
                }

            case <= ImageLayerBlend.Lighten:
                {
                    ApplyBasic(backdrop, layer, options.Blend, work, planes);
                    break;
                }

            case <= ImageLayerBlend.Exclusion:
                {
                    ApplyContrast(backdrop, layer, options.Blend, work, planes);
                    break;
                }

            default:
                {
                    ApplyComponent(backdrop, layer, options.Blend, work, planes);
                    break;
                }
        }
    }

    /// <summary>Draws layer pixels over the backdrop with whole-number arithmetic: the layer plus the backdrop times one minus the layer's alpha.</summary>
    /// <param name="backdrop">The backdrop pixels.</param>
    /// <param name="layer">The layer pixels.</param>
    internal static void SourceOver(Span<byte> backdrop, ReadOnlySpan<byte> layer)
    {
        ref var to = ref MemoryMarshal.GetReference(backdrop);
        ref var from = ref MemoryMarshal.GetReference(layer);
        var index = 0;
        if (Vector256.IsHardwareAccelerated)
        {
            for (; index <= layer.Length - Vector256<byte>.Count; index += Vector256<byte>.Count)
            {
                var source = Vector256.LoadUnsafe(ref from, (nuint)index);
                var inverse = Vector256<byte>.AllBitsSet - Vector256.Shuffle(source, FramePixel.AlphaBroadcast256);
                (source + ByteScale.Multiply(Vector256.LoadUnsafe(ref to, (nuint)index), inverse)).StoreUnsafe(ref to, (nuint)index);
            }
        }

        for (; index <= layer.Length - Vector128<byte>.Count; index += Vector128<byte>.Count)
        {
            var source = Vector128.LoadUnsafe(ref from, (nuint)index);
            var inverse = Vector128<byte>.AllBitsSet - Vector128.Shuffle(source, FramePixel.AlphaBroadcast);
            (source + ByteScale.Multiply(Vector128.LoadUnsafe(ref to, (nuint)index), inverse)).StoreUnsafe(ref to, (nuint)index);
        }

        for (; index < layer.Length; index += FramePixel.Bytes)
        {
            var inverse = byte.MaxValue - layer[index + FramePixel.AlphaIndex];
            for (var channel = 0; channel < FramePixel.Bytes; channel++)
            {
                backdrop[index + channel] = (byte)(layer[index + channel] + ByteScale.DivideBy255(backdrop[index + channel] * inverse));
            }
        }
    }

    /// <summary>Dispatches the multiply, screen, overlay, darken and lighten blends.</summary>
    /// <param name="backdrop">The backdrop pixels.</param>
    /// <param name="layer">The layer pixels.</param>
    /// <param name="blend">The blend.</param>
    /// <param name="work">The operator's factors and the opacity.</param>
    /// <param name="planes">The working planes.</param>
    private static void ApplyBasic(Span<byte> backdrop, ReadOnlySpan<byte> layer, ImageLayerBlend blend, in CompositeWork work, Span<float> planes)
    {
        switch (blend)
        {
            case ImageLayerBlend.Multiply:
                {
                    Blocks<Separable<MultiplyChannel>>(backdrop, layer, work, planes);
                    break;
                }

            case ImageLayerBlend.Screen:
                {
                    Blocks<Separable<ScreenChannel>>(backdrop, layer, work, planes);
                    break;
                }

            case ImageLayerBlend.Overlay:
                {
                    Blocks<Separable<OverlayChannel>>(backdrop, layer, work, planes);
                    break;
                }

            case ImageLayerBlend.Darken:
                {
                    Blocks<Separable<DarkenChannel>>(backdrop, layer, work, planes);
                    break;
                }

            default:
                {
                    Blocks<Separable<LightenChannel>>(backdrop, layer, work, planes);
                    break;
                }
        }
    }

    /// <summary>Dispatches the dodge, burn, hard light, soft light, difference and exclusion blends.</summary>
    /// <param name="backdrop">The backdrop pixels.</param>
    /// <param name="layer">The layer pixels.</param>
    /// <param name="blend">The blend.</param>
    /// <param name="work">The operator's factors and the opacity.</param>
    /// <param name="planes">The working planes.</param>
    private static void ApplyContrast(Span<byte> backdrop, ReadOnlySpan<byte> layer, ImageLayerBlend blend, in CompositeWork work, Span<float> planes)
    {
        switch (blend)
        {
            case ImageLayerBlend.ColorDodge:
                {
                    Blocks<Separable<DodgeChannel>>(backdrop, layer, work, planes);
                    break;
                }

            case ImageLayerBlend.ColorBurn:
                {
                    Blocks<Separable<BurnChannel>>(backdrop, layer, work, planes);
                    break;
                }

            case ImageLayerBlend.HardLight:
                {
                    Blocks<Separable<HardLightChannel>>(backdrop, layer, work, planes);
                    break;
                }

            case ImageLayerBlend.SoftLight:
                {
                    Blocks<Separable<SoftLightChannel>>(backdrop, layer, work, planes);
                    break;
                }

            case ImageLayerBlend.Difference:
                {
                    Blocks<Separable<DifferenceChannel>>(backdrop, layer, work, planes);
                    break;
                }

            default:
                {
                    Blocks<Separable<ExclusionChannel>>(backdrop, layer, work, planes);
                    break;
                }
        }
    }

    /// <summary>Dispatches the hue, saturation, colour and luminosity blends.</summary>
    /// <param name="backdrop">The backdrop pixels.</param>
    /// <param name="layer">The layer pixels.</param>
    /// <param name="blend">The blend.</param>
    /// <param name="work">The operator's factors and the opacity.</param>
    /// <param name="planes">The working planes.</param>
    private static void ApplyComponent(Span<byte> backdrop, ReadOnlySpan<byte> layer, ImageLayerBlend blend, in CompositeWork work, Span<float> planes)
    {
        switch (blend)
        {
            case ImageLayerBlend.Hue:
                {
                    Blocks<HueMix>(backdrop, layer, work, planes);
                    break;
                }

            case ImageLayerBlend.Saturation:
                {
                    Blocks<SaturationMix>(backdrop, layer, work, planes);
                    break;
                }

            case ImageLayerBlend.Color:
                {
                    Blocks<ColorMix>(backdrop, layer, work, planes);
                    break;
                }

            default:
                {
                    Blocks<LuminosityMix>(backdrop, layer, work, planes);
                    break;
                }
        }
    }

    /// <summary>Splits each block into planes, composites it and merges it back.</summary>
    /// <typeparam name="TMix">The blend, which the JIT inlines.</typeparam>
    /// <param name="backdrop">The backdrop pixels.</param>
    /// <param name="layer">The layer pixels.</param>
    /// <param name="work">The operator's factors and the opacity.</param>
    /// <param name="planes">The working planes.</param>
    private static void Blocks<TMix>(Span<byte> backdrop, ReadOnlySpan<byte> layer, in CompositeWork work, Span<float> planes)
        where TMix : struct, ILayerMix
    {
        var stride = planes.Length / Planes;
        var pixels = layer.Length / FramePixel.Bytes;
        for (var start = 0; start < pixels; start += stride)
        {
            var count = Math.Min(stride, pixels - start);
            var bytes = (start * FramePixel.Bytes)..((start + count) * FramePixel.Bytes);
            PlanarPixels.Split(layer[bytes], planes, stride);
            PlanarPixels.Split(backdrop[bytes], planes[(BackdropPlane * stride)..], stride);
            Mix<TMix>(planes, stride, count, work);
            PlanarPixels.Merge(planes[(BackdropPlane * stride)..], stride, backdrop[bytes]);
        }
    }

    /// <summary>Composites the planes of one block, writing the results over the backdrop's planes.</summary>
    /// <typeparam name="TMix">The blend.</typeparam>
    /// <param name="planes">The planes.</param>
    /// <param name="stride">The floats between planes.</param>
    /// <param name="count">The pixels in the block; the last group of eight may run past it into slack the merge ignores.</param>
    /// <param name="work">The operator's factors and the opacity.</param>
    private static void Mix<TMix>(Span<float> planes, int stride, int count, in CompositeWork work)
        where TMix : struct, ILayerMix
    {
        ref var plane = ref MemoryMarshal.GetReference(planes);
        var (factors, opacity) = work;
        var sourceBase = Vector256.Create(factors.SourceBase);
        var sourceByBackdrop = Vector256.Create(factors.SourceByBackdropAlpha * Unit);
        var backdropBase = Vector256.Create(factors.BackdropBase);
        var backdropBySource = Vector256.Create(factors.BackdropBySourceAlpha * Unit);
        var strength = Vector256.Create(opacity);
        for (var pixel = 0; pixel < count; pixel += Vector256<float>.Count)
        {
            var source = new PlanarColor(Load(ref plane, 0, pixel) * strength, Load(ref plane, stride, pixel) * strength, Load(ref plane, stride * BluePlane, pixel) * strength);
            var sourceAlpha = Load(ref plane, stride * AlphaPlane, pixel) * strength;
            var backdrop = new PlanarColor(
                Load(ref plane, stride * BackdropPlane, pixel),
                Load(ref plane, stride * (BackdropPlane + 1), pixel),
                Load(ref plane, stride * (BackdropPlane + BluePlane), pixel));
            var backdropAlpha = Load(ref plane, stride * (BackdropPlane + AlphaPlane), pixel);

            // The JIT folds this test for each struct blend, so normal blending skips the straight colours entirely.
            var mixed = typeof(TMix) == typeof(NormalMix) ? source : Blended<TMix>(backdrop, backdropAlpha, source, sourceAlpha);
            var sourceFactor = sourceBase + (sourceByBackdrop * backdropAlpha);
            var backdropFactor = backdropBase + (backdropBySource * sourceAlpha);
            Store((mixed.Red * sourceFactor) + (backdrop.Red * backdropFactor), ref plane, stride * BackdropPlane, pixel);
            Store((mixed.Green * sourceFactor) + (backdrop.Green * backdropFactor), ref plane, stride * (BackdropPlane + 1), pixel);
            Store((mixed.Blue * sourceFactor) + (backdrop.Blue * backdropFactor), ref plane, stride * (BackdropPlane + BluePlane), pixel);
            Store((sourceAlpha * sourceFactor) + (backdropAlpha * backdropFactor), ref plane, stride * (BackdropPlane + AlphaPlane), pixel);
        }
    }

    /// <summary>
    /// Mixes the straight colours and puts the result back in premultiplied form: the layer's colour where the backdrop is transparent,
    /// the blend where it is opaque, then times the layer's alpha.
    /// </summary>
    /// <typeparam name="TMix">The blend.</typeparam>
    /// <param name="backdrop">The backdrop's premultiplied colours.</param>
    /// <param name="backdropAlpha">The backdrop's alpha, 0 to 255.</param>
    /// <param name="source">The layer's premultiplied colours.</param>
    /// <param name="sourceAlpha">The layer's alpha, 0 to 255.</param>
    /// <returns>The layer's mixed premultiplied colours, 0 to 255.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static PlanarColor Blended<TMix>(in PlanarColor backdrop, Vector256<float> backdropAlpha, in PlanarColor source, Vector256<float> sourceAlpha)
        where TMix : struct, ILayerMix
    {
        var straightSource = Straight(source, sourceAlpha);
        var straightBackdrop = Straight(backdrop, backdropAlpha);
        var mixed = default(TMix).Mix(straightBackdrop, straightSource);
        var cover = backdropAlpha * Unit;
        var keep = Vector256<float>.One - cover;
        return new(
            ((keep * straightSource.Red) + (cover * mixed.Red)) * sourceAlpha,
            ((keep * straightSource.Green) + (cover * mixed.Green)) * sourceAlpha,
            ((keep * straightSource.Blue) + (cover * mixed.Blue)) * sourceAlpha);
    }

    /// <summary>Divides premultiplied colours by alpha, giving zero where alpha is zero.</summary>
    /// <param name="color">The premultiplied colours.</param>
    /// <param name="alpha">The alpha values.</param>
    /// <returns>The straight colours, 0 to 1.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static PlanarColor Straight(in PlanarColor color, Vector256<float> alpha)
    {
        // A true division, not a reciprocal, so a channel equal to its alpha is exactly 1: colour dodge and burn test for that edge.
        // Premultiplied colour is zero wherever alpha is, so a zero alpha can divide by one instead.
        var divisor = Vector256.ConditionalSelect(Vector256.GreaterThan(alpha, Vector256<float>.Zero), alpha, Vector256<float>.One);
        return new(color.Red / divisor, color.Green / divisor, color.Blue / divisor);
    }

    /// <summary>Loads eight floats from a plane.</summary>
    /// <param name="plane">The first plane.</param>
    /// <param name="offset">The plane's offset.</param>
    /// <param name="pixel">The first pixel.</param>
    /// <returns>The values.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector256<float> Load(ref float plane, int offset, int pixel) => Vector256.LoadUnsafe(ref plane, (nuint)(offset + pixel));

    /// <summary>Stores eight floats into a plane.</summary>
    /// <param name="values">The values.</param>
    /// <param name="plane">The first plane.</param>
    /// <param name="offset">The plane's offset.</param>
    /// <param name="pixel">The first pixel.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Store(Vector256<float> values, ref float plane, int offset, int pixel) => values.StoreUnsafe(ref plane, (nuint)(offset + pixel));

    /// <summary>The layer's own colour.</summary>
    private readonly struct NormalMix : ILayerMix
    {
        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public PlanarColor Mix(in PlanarColor backdrop, in PlanarColor source) => source;
    }

    /// <summary>A blend that mixes each channel on its own.</summary>
    /// <typeparam name="TChannel">The channel mix.</typeparam>
    private readonly struct Separable<TChannel> : ILayerMix
        where TChannel : struct, IChannelMix
    {
        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public PlanarColor Mix(in PlanarColor backdrop, in PlanarColor source) =>
            new(default(TChannel).Channel(backdrop.Red, source.Red), default(TChannel).Channel(backdrop.Green, source.Green), default(TChannel).Channel(backdrop.Blue, source.Blue));
    }

    /// <summary>The channels multiplied.</summary>
    private readonly struct MultiplyChannel : IChannelMix
    {
        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Vector256<float> Channel(Vector256<float> backdrop, Vector256<float> source) => backdrop * source;
    }

    /// <summary>The inverse of the inverses multiplied.</summary>
    private readonly struct ScreenChannel : IChannelMix
    {
        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Vector256<float> Channel(Vector256<float> backdrop, Vector256<float> source) => LayerBlendMath.Screen(backdrop, source);
    }

    /// <summary>Hard light decided by the backdrop.</summary>
    private readonly struct OverlayChannel : IChannelMix
    {
        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Vector256<float> Channel(Vector256<float> backdrop, Vector256<float> source) => LayerBlendMath.Overlay(backdrop, source);
    }

    /// <summary>The darker channel.</summary>
    private readonly struct DarkenChannel : IChannelMix
    {
        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Vector256<float> Channel(Vector256<float> backdrop, Vector256<float> source) => Vector256.Min(backdrop, source);
    }

    /// <summary>The lighter channel.</summary>
    private readonly struct LightenChannel : IChannelMix
    {
        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Vector256<float> Channel(Vector256<float> backdrop, Vector256<float> source) => Vector256.Max(backdrop, source);
    }

    /// <summary>Colour dodge on one channel.</summary>
    private readonly struct DodgeChannel : IChannelMix
    {
        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Vector256<float> Channel(Vector256<float> backdrop, Vector256<float> source) => LayerBlendMath.ColorDodge(backdrop, source);
    }

    /// <summary>Colour burn on one channel.</summary>
    private readonly struct BurnChannel : IChannelMix
    {
        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Vector256<float> Channel(Vector256<float> backdrop, Vector256<float> source) => LayerBlendMath.ColorBurn(backdrop, source);
    }

    /// <summary>Hard light on one channel.</summary>
    private readonly struct HardLightChannel : IChannelMix
    {
        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Vector256<float> Channel(Vector256<float> backdrop, Vector256<float> source) => LayerBlendMath.HardLight(backdrop, source);
    }

    /// <summary>Soft light on one channel.</summary>
    private readonly struct SoftLightChannel : IChannelMix
    {
        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Vector256<float> Channel(Vector256<float> backdrop, Vector256<float> source) => LayerBlendMath.SoftLight(backdrop, source);
    }

    /// <summary>The difference between the channels.</summary>
    private readonly struct DifferenceChannel : IChannelMix
    {
        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Vector256<float> Channel(Vector256<float> backdrop, Vector256<float> source) => Vector256.Abs(backdrop - source);
    }

    /// <summary>Exclusion: a lower-contrast difference.</summary>
    private readonly struct ExclusionChannel : IChannelMix
    {
        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public Vector256<float> Channel(Vector256<float> backdrop, Vector256<float> source)
        {
            var product = backdrop * source;
            return backdrop + source - (product + product);
        }
    }

    /// <summary>The layer's hue.</summary>
    private readonly struct HueMix : ILayerMix
    {
        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public PlanarColor Mix(in PlanarColor backdrop, in PlanarColor source) =>
            LayerBlendMath.SetLuminosity(LayerBlendMath.SetSaturation(source, LayerBlendMath.Saturation(backdrop)), LayerBlendMath.Luminosity(backdrop));
    }

    /// <summary>The layer's saturation.</summary>
    private readonly struct SaturationMix : ILayerMix
    {
        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public PlanarColor Mix(in PlanarColor backdrop, in PlanarColor source) =>
            LayerBlendMath.SetLuminosity(LayerBlendMath.SetSaturation(backdrop, LayerBlendMath.Saturation(source)), LayerBlendMath.Luminosity(backdrop));
    }

    /// <summary>The layer's hue and saturation.</summary>
    private readonly struct ColorMix : ILayerMix
    {
        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public PlanarColor Mix(in PlanarColor backdrop, in PlanarColor source) => LayerBlendMath.SetLuminosity(source, LayerBlendMath.Luminosity(backdrop));
    }

    /// <summary>The layer's luminosity.</summary>
    private readonly struct LuminosityMix : ILayerMix
    {
        /// <inheritdoc/>
        [MethodImpl(MethodImplOptions.AggressiveInlining)]
        public PlanarColor Mix(in PlanarColor backdrop, in PlanarColor source) => LayerBlendMath.SetLuminosity(backdrop, LayerBlendMath.Luminosity(source));
    }
}
