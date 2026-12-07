// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Icc;

/// <summary>Renders long eight-bit device rows by preparing one CLUT coordinate per device code.</summary>
internal static class IccBgraByteLookup
{
    /// <summary>Writes a validated byte row's colours and straight opacity without normalizing per pixel.</summary>
    /// <param name="row">The validated byte row without decode overrides.</param>
    /// <param name="destination">The caller-owned BGRA output.</param>
    /// <param name="modern">The optional ICC v4 lookup stages.</param>
    /// <param name="legacy">The optional legacy lookup stages.</param>
    /// <param name="lab">Whether the PCS contains Lab codes.</param>
    /// <param name="adjustment">The optional final XYZ mapping.</param>
    /// <param name="token">Cancels preparation or conversion.</param>
    [SkipLocalsInit]
    internal static void Write(
        scoped IccPackedRow row,
        Span<byte> destination,
        scoped in IccLutStages modern,
        scoped in IccLegacyLookupPipeline legacy,
        bool lab,
        scoped in IccPcsAdjustment adjustment,
        CancellationToken token)
    {
        const int MaxChannels = IccLookupClut.MaxPreparedChannels;
        const int Codes = IccLookupClut.ByteDomain;
        var staged = modern.Channels != 0;
        var channels = staged ? modern.Channels : legacy.Shape.Channels;
        var grid = staged ? modern.Grid : legacy.Clut;
        Span<IccCurveDefinition> curves = stackalloc IccCurveDefinition[IccLutStageReader.MaxCurves];
        Span<IccLookupByteCell> storage = stackalloc IccLookupByteCell[MaxChannels * Codes];
        Span<IccLookupAxis> scratch = stackalloc IccLookupAxis[MaxChannels];
        var axes = scratch[..channels];
        var cells = storage[..(channels * Codes)];
        if (staged)
        {
            IccLutStageReader.Prepare(modern, curves, token);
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
            var clut = IccLookupClut.SampleBytes(grid, input, cells, axes);
            var xyz = staged
                ? IccAToBLookup.Finish(modern, curves, clut, lab)
                : IccLookupPcs.Decode(IccLegacyLookup.ReadOutput(legacy, clut), lab, wide);
            IccSrgb.WriteBgra(adjustment.Apply(xyz), opacity.IsEmpty ? byte.MaxValue : opacity[index], destination);
            input = input[channels..];
            destination = destination[IccPackedSamples.PixelBytes..];
        }
    }
}
