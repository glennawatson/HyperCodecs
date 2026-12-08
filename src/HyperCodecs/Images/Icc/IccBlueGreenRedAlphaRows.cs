// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Icc;

/// <summary>Applies ICC device colour to packed image rows without buffering an expanded scanline.</summary>
internal static class IccBlueGreenRedAlphaRows
{
    /// <summary>Renders straight device samples through a legacy or v4 lookup.</summary>
    /// <param name="row">The packed samples and optional decode and opacity.</param>
    /// <param name="destination">The output in blue-green-red-alpha order.</param>
    /// <param name="modern">The optional v4 multi-stage lookup.</param>
    /// <param name="legacy">The legacy lookup if no v4 lookup is present.</param>
    /// <param name="lab">Whether the lookup produces Lab codes.</param>
    /// <param name="adjustment">The mapping for absolute colorimetry or black-point compensation.</param>
    /// <param name="token">Cancels colour conversion.</param>
    [SkipLocalsInit]
    internal static void FromLookup(
        scoped IccPackedRow row,
        Span<byte> destination,
        scoped in IccLookupTableStages modern,
        scoped in IccLegacyLookupPipeline legacy,
        bool lab,
        scoped in IccProfileConnectionSpaceAdjustment adjustment,
        CancellationToken token)
    {
        var staged = modern.Channels != 0;
        var channels = staged ? modern.Channels : legacy.Shape.Channels;
        var samples = new IccPackedSamples(row, channels, destination);
        if (CanPrepareGrid(row, channels, staged ? modern.Offsets.Grid != 0 : !legacy.Shape.XyzInput, samples.CodeCount))
        {
            IccBlueGreenRedAlphaByteLookup.Write(row, destination, modern, legacy, lab, adjustment, token);
            return;
        }

        Span<float> storage = stackalloc float[IccLookupColorLookupTable.MaximumChannels];
        Span<float> coordinateStorage = stackalloc float[IccLookupColorLookupTable.MaximumChannels];
        Span<IccLookupAxis> scratch = stackalloc IccLookupAxis[IccLookupColorLookupTable.MaximumChannels];
        Span<IccCurveDefinition> curves = stackalloc IccCurveDefinition[IccLookupTableStageReader.MaximumCurves];
        var input = storage[..channels];
        var coordinates = coordinateStorage[..channels];
        var axes = scratch[..channels];
        if (staged && row.PixelCount != 0)
        {
            IccLookupTableStageReader.Prepare(modern, curves, token);
        }

        var wide = legacy.Shape.Bytes != 1;
        var opacity = row.Opacity;
        for (var index = 0; index < row.PixelCount; index++)
        {
            token.ThrowIfCancellationRequested();
            samples.Read(input);
            var color = staged
                ? IccAToBLookup.Convert(modern, curves, input, axes, lab)
                : IccLookupProfileConnectionSpace.Decode(IccLegacyLookup.Evaluate(legacy, input, coordinates, axes), lab, wide);
            IccSrgb.WriteBlueGreenRedAlpha(adjustment.Apply(color), opacity.IsEmpty ? byte.MaxValue : opacity[index], destination);
            destination = destination[IccPackedSamples.PixelBytes..];
        }
    }

    /// <summary>Renders straight device samples through a red-green-blue matrix or monochrome curve.</summary>
    /// <param name="row">The packed samples and optional decode and opacity.</param>
    /// <param name="destination">The output in blue-green-red-alpha order.</param>
    /// <param name="transform">The validated matrix or grayscale transform.</param>
    /// <param name="adjustment">The mapping for absolute colorimetry or black-point compensation.</param>
    /// <param name="token">Cancels colour conversion.</param>
    [SkipLocalsInit]
    internal static void FromMatrix(
        scoped IccPackedRow row,
        Span<byte> destination,
        scoped in IccMatrixTransform transform,
        scoped in IccProfileConnectionSpaceAdjustment adjustment,
        CancellationToken token)
    {
        const int RedGreenBlue = IccLookupColorLookupTable.ProfileConnectionSpaceChannels;
        var channels = transform.ChannelCount;
        var samples = new IccPackedSamples(row, channels, destination);
        if (samples.CodeCount <= IccPackedGrayRows.MaximumCodes && row.PixelCount >= samples.CodeCount * channels
            && TryCompactMatrix(row, destination, transform, adjustment, ref samples, token))
        {
            return;
        }

        Span<float> storage = stackalloc float[RedGreenBlue];
        var input = storage[..channels];
        var first = transform.FirstColumn;
        var green = transform.GreenColumn;
        var blue = transform.BlueColumn;
        IccRedGreenBlueMatrix matrix = new(first.Colorant, green.Colorant, blue.Colorant);
        var opacity = row.Opacity;
        for (var index = 0; index < row.PixelCount; index++)
        {
            token.ThrowIfCancellationRequested();
            samples.Read(input);
            var color = channels == 1
                ? transform.EvaluateGray(input[0])
                : matrix.Multiply(first.Curve.Evaluate(input[0]), green.Curve.Evaluate(input[1]), blue.Curve.Evaluate(input[RedGreenBlue - 1]));
            IccSrgb.WriteBlueGreenRedAlpha(adjustment.Apply(color), opacity.IsEmpty ? byte.MaxValue : opacity[index], destination);
            destination = destination[IccPackedSamples.PixelBytes..];
        }
    }

    /// <summary>Checks whether an eight-bit row can use precomputed colour lookup table addresses.</summary>
    /// <param name="row">The packed device row.</param>
    /// <param name="channels">The number of device components.</param>
    /// <param name="hasGrid">Whether the transform provides a colour lookup table with separable byte-domain input curves.</param>
    /// <param name="codes">The size of the device code domain.</param>
    /// <returns>Whether the packed row can reuse a cell table.</returns>
    private static bool CanPrepareGrid(scoped IccPackedRow row, int channels, bool hasGrid, int codes) =>
        hasGrid && codes == IccLookupColorLookupTable.ByteDomain && row.Decode.IsEmpty
        && channels <= IccLookupColorLookupTable.MaximumPreparedChannels && row.PixelCount >= IccLookupColorLookupTable.MinimumPreparedPixels;

    /// <summary>Uses a bounded colour table when input codes repeat across the scanline.</summary>
    /// <param name="row">The validated packed row.</param>
    /// <param name="destination">The blue-green-red-alpha output.</param>
    /// <param name="transform">The source matrix or grayscale profile.</param>
    /// <param name="adjustment">The selected connection-space adjustment.</param>
    /// <param name="samples">The bounded input cursor.</param>
    /// <param name="token">Cancels conversion.</param>
    /// <returns>Whether the row could use the compact path.</returns>
    private static bool TryCompactMatrix(
        scoped IccPackedRow row,
        Span<byte> destination,
        scoped in IccMatrixTransform transform,
        scoped in IccProfileConnectionSpaceAdjustment adjustment,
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
