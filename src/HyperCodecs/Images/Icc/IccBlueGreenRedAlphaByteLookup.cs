// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Icc;

/// <summary>Renders long eight-bit device rows by preparing one colour lookup table coordinate per device code.</summary>
internal static class IccBlueGreenRedAlphaByteLookup
{
    /// <summary>Writes a validated byte row's colours and straight opacity without normalizing per pixel.</summary>
    /// <param name="row">The validated byte row without decode overrides.</param>
    /// <param name="destination">The caller-owned blue-green-red-alpha output.</param>
    /// <param name="modern">The optional ICC v4 lookup stages.</param>
    /// <param name="legacy">The optional legacy lookup stages.</param>
    /// <param name="lab">Whether the profile connection space contains Lab codes.</param>
    /// <param name="adjustment">The optional final XYZ mapping.</param>
    /// <param name="token">Cancels preparation or conversion.</param>
    [SkipLocalsInit]
    internal static void Write(
        scoped IccPackedRow row,
        Span<byte> destination,
        scoped in IccLookupTableStages modern,
        scoped in IccLegacyLookupPipeline legacy,
        bool lab,
        scoped in IccProfileConnectionSpaceAdjustment adjustment,
        CancellationToken token)
    {
        const int MaximumChannels = IccLookupColorLookupTable.MaximumPreparedChannels;
        const int Codes = IccLookupColorLookupTable.ByteDomain;
        var staged = modern.Channels != 0;
        var channels = staged ? modern.Channels : legacy.Shape.Channels;
        var grid = staged ? modern.Grid : legacy.ColorLookupTable;
        Span<IccCurveDefinition> curves = stackalloc IccCurveDefinition[IccLookupTableStageReader.MaximumCurves];
        Span<IccLookupByteCell> storage = stackalloc IccLookupByteCell[MaximumChannels * Codes];
        Span<IccLookupAxis> scratch = stackalloc IccLookupAxis[MaximumChannels];
        var axes = scratch[..channels];
        var cells = storage[..(channels * Codes)];
        if (staged)
        {
            IccLookupTableStageReader.Prepare(modern, curves, token);
            IccAToBLookup.PrepareByteCells(modern, curves, cells, token);
        }
        else
        {
            IccLegacyLookup.PrepareByteTable(legacy, cells, token);
        }

        var input = row.Samples;
        var opacity = row.Opacity;
        var wide = legacy.Shape.Bytes != 1;
        for (var index = 0; index < row.PixelCount; index++)
        {
            token.ThrowIfCancellationRequested();
            var colorLookupTable = IccLookupColorLookupTable.SampleBytes(grid, input, cells, axes);
            var xyz = staged
                ? IccAToBLookup.Finish(modern, curves, colorLookupTable, lab)
                : IccLookupProfileConnectionSpace.Decode(IccLegacyLookup.ReadOutput(legacy, colorLookupTable), lab, wide);
            IccSrgb.WriteBlueGreenRedAlpha(adjustment.Apply(xyz), opacity.IsEmpty ? byte.MaxValue : opacity[index], destination);
            input = input[channels..];
            destination = destination[IccPackedSamples.PixelBytes..];
        }
    }
}
