// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Icc;

/// <summary>Applies ICC device colour to packed image rows without buffering an expanded scanline.</summary>
internal static class IccBgraRows
{
    /// <summary>Renders straight device samples through a legacy or v4 lookup.</summary>
    /// <param name="row">The packed samples and optional decode and opacity.</param>
    /// <param name="destination">The output in BGRA order.</param>
    /// <param name="modern">The optional v4 multi-stage lookup.</param>
    /// <param name="legacy">The legacy lookup if no v4 lookup is present.</param>
    /// <param name="lab">Whether the lookup produces Lab codes.</param>
    /// <param name="adjustment">The mapping for absolute colorimetry or black-point compensation.</param>
    /// <param name="token">Cancels colour conversion.</param>
    [SkipLocalsInit]
    internal static void FromLookup(
        scoped IccPackedRow row,
        Span<byte> destination,
        scoped in IccLutStages modern,
        scoped in IccLegacyLookupPipeline legacy,
        bool lab,
        scoped in IccPcsAdjustment adjustment,
        CancellationToken token)
    {
        var staged = modern.Channels != 0;
        var channels = staged ? modern.Channels : legacy.Shape.Channels;
        var samples = new IccPackedSamples(row, channels, destination);
        if (CanPrepareGrid(row, channels, staged ? modern.Offsets.Grid != 0 : !legacy.Shape.XyzInput, samples.CodeCount))
        {
            IccBgraByteLookup.Write(row, destination, modern, legacy, lab, adjustment, token);
            return;
        }

        Span<float> storage = stackalloc float[IccLookupClut.MaxChannels];
        Span<float> coords = stackalloc float[IccLookupClut.MaxChannels];
        Span<IccLookupAxis> scratch = stackalloc IccLookupAxis[IccLookupClut.MaxChannels];
        Span<IccCurveDefinition> curves = stackalloc IccCurveDefinition[IccLutStageReader.MaxCurves];
        var input = storage[..channels];
        var coordinates = coords[..channels];
        var axes = scratch[..channels];
        if (staged && row.PixelCount != 0)
        {
            IccLutStageReader.Prepare(modern, curves, token);
        }

        var wide = legacy.Shape.Bytes != 1;
        var opacity = row.Opacity;
        for (var index = 0; index < row.PixelCount; index++)
        {
            token.ThrowIfCancellationRequested();
            samples.Read(input);
            var color = staged
                ? IccAToBLookup.Convert(modern, curves, input, axes, lab)
                : IccLookupPcs.Decode(IccLegacyLookup.Evaluate(legacy, input, coordinates, axes), lab, wide);
            IccSrgb.WriteBgra(adjustment.Apply(color), opacity.IsEmpty ? byte.MaxValue : opacity[index], destination);
            destination = destination[IccPackedSamples.PixelBytes..];
        }
    }

    /// <summary>Renders straight device samples through an RGB matrix or monochrome curve.</summary>
    /// <param name="row">The packed samples and optional decode and opacity.</param>
    /// <param name="destination">The output in BGRA order.</param>
    /// <param name="transform">The validated matrix or grayscale transform.</param>
    /// <param name="adjustment">The mapping for absolute colorimetry or black-point compensation.</param>
    /// <param name="token">Cancels colour conversion.</param>
    [SkipLocalsInit]
    internal static void FromMatrix(
        scoped IccPackedRow row,
        Span<byte> destination,
        scoped in IccMatrixTransform transform,
        scoped in IccPcsAdjustment adjustment,
        CancellationToken token)
    {
        const int Rgb = IccLookupClut.PcsChannels;
        var channels = transform.ChannelCount;
        var samples = new IccPackedSamples(row, channels, destination);
        if (samples.CodeCount <= IccPackedGrayRows.MaxCodes && row.PixelCount >= samples.CodeCount * channels
            && TryCompactMatrix(row, destination, transform, adjustment, ref samples, token))
        {
            return;
        }

        Span<float> storage = stackalloc float[Rgb];
        var input = storage[..channels];
        var first = transform.FirstColumn;
        var green = transform.GreenColumn;
        var blue = transform.BlueColumn;
        IccRgbMatrix matrix = new(first.Colorant, green.Colorant, blue.Colorant);
        var opacity = row.Opacity;
        for (var index = 0; index < row.PixelCount; index++)
        {
            token.ThrowIfCancellationRequested();
            samples.Read(input);
            var color = channels == 1
                ? transform.EvaluateGray(input[0])
                : matrix.Multiply(first.Curve.Evaluate(input[0]), green.Curve.Evaluate(input[1]), blue.Curve.Evaluate(input[Rgb - 1]));
            IccSrgb.WriteBgra(adjustment.Apply(color), opacity.IsEmpty ? byte.MaxValue : opacity[index], destination);
            destination = destination[IccPackedSamples.PixelBytes..];
        }
    }

    /// <summary>Checks whether an eight-bit row can use precomputed CLUT addresses.</summary>
    /// <param name="row">The packed device row.</param>
    /// <param name="channels">The number of device components.</param>
    /// <param name="hasGrid">Whether the transform provides a CLUT with separable byte-domain input curves.</param>
    /// <param name="codes">The size of the device code domain.</param>
    /// <returns>Whether the packed row can reuse a cell table.</returns>
    private static bool CanPrepareGrid(scoped IccPackedRow row, int channels, bool hasGrid, int codes) =>
        hasGrid && codes == IccLookupClut.ByteDomain && row.Decode.IsEmpty
        && channels <= IccLookupClut.MaxPreparedChannels && row.PixelCount >= IccLookupClut.MinimumPreparedPixels;

    /// <summary>Uses a bounded colour table when input codes repeat across the scanline.</summary>
    /// <param name="row">The validated packed row.</param>
    /// <param name="destination">The BGRA output.</param>
    /// <param name="transform">The source matrix or grayscale profile.</param>
    /// <param name="adjustment">The selected connection-space adjustment.</param>
    /// <param name="samples">The bounded input cursor.</param>
    /// <param name="token">Cancels conversion.</param>
    /// <returns>Whether the row could use the compact path.</returns>
    private static bool TryCompactMatrix(
        scoped IccPackedRow row,
        Span<byte> destination,
        scoped in IccMatrixTransform transform,
        scoped in IccPcsAdjustment adjustment,
        scoped ref IccPackedSamples samples,
        CancellationToken token)
    {
        if (transform.ChannelCount == 1)
        {
            IccPackedGrayRows.Write(row, destination, transform, adjustment, ref samples, token);
            return true;
        }

        if (!adjustment.IsIdentity)
        {
            return false;
        }

        IccPackedMatrixRows.Write(row, destination, transform, ref samples, token);
        return true;
    }
}
