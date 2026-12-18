// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Icc;

/// <summary>Applies A curves, colour lookup table, M curves, affine matrix and B curves in ICC.1 section 10.12 order.</summary>
internal static class IccAToBLookup
{
    /// <summary>The three curves in the M or B set.</summary>
    private const int Outputs = IccLookupColorLookupTable.ProfileConnectionSpaceChannels;

    /// <summary>Converts one colour after preparing the tag's curves.</summary>
    /// <param name="pipeline">The borrowed tag and its validated stages.</param>
    /// <param name="components">One normalized device colour.</param>
    /// <param name="lab">Whether to interpret the output as Lab.</param>
    /// <param name="token">Cancels curve preparation.</param>
    /// <returns>The converted D50 colour.</returns>
    [SkipLocalsInit]
    internal static IccXyz ToXyz(scoped in IccLookupTableStages pipeline, ReadOnlySpan<float> components, bool lab, CancellationToken token)
    {
        Span<IccCurveDefinition> curves = stackalloc IccCurveDefinition[IccLookupTableStageReader.MaximumCurves];
        Span<float> values = stackalloc float[IccLookupColorLookupTable.MaximumChannels];
        Span<IccLookupAxis> axes = stackalloc IccLookupAxis[IccLookupColorLookupTable.MaximumChannels];
        IccLookupTableStageReader.Prepare(pipeline, curves, token);
        components.CopyTo(values);
        return Convert(pipeline, curves, values[..pipeline.Channels], axes[..pipeline.Channels], lab);
    }

    /// <summary>Converts a byte row, parsing its curve descriptions only once.</summary>
    /// <param name="pipeline">The borrowed tag and its validated stages.</param>
    /// <param name="source">Packed device components.</param>
    /// <param name="destination">The packed sRGB output.</param>
    /// <param name="lab">Whether to interpret the output as Lab.</param>
    /// <param name="adjustment">The post-lookup XYZ mapping.</param>
    /// <param name="token">Cancels conversion.</param>
    [SkipLocalsInit]
    internal static void WriteRedGreenBlue(
        scoped in IccLookupTableStages pipeline,
        ReadOnlySpan<byte> source,
        Span<byte> destination,
        bool lab,
        scoped in IccProfileConnectionSpaceAdjustment adjustment,
        CancellationToken token)
    {
        if (source.IsEmpty)
        {
            return;
        }

        Span<IccCurveDefinition> curves = stackalloc IccCurveDefinition[IccLookupTableStageReader.MaximumCurves];
        var channels = pipeline.Channels;
        IccLookupTableStageReader.Prepare(pipeline, curves, token);
        if (pipeline.Offsets.Grid != 0 && channels <= IccLookupColorLookupTable.MaximumPreparedChannels && source.Length >= channels * IccLookupColorLookupTable.MinimumPreparedPixels)
        {
            WritePreparedRedGreenBlue(pipeline, curves, source, destination, lab, adjustment, token);
            return;
        }

        Span<float> values = stackalloc float[IccLookupColorLookupTable.MaximumChannels];
        Span<IccLookupAxis> storage = stackalloc IccLookupAxis[IccLookupColorLookupTable.MaximumChannels];
        var device = values[..channels];
        var axes = storage[..channels];
        while (!source.IsEmpty)
        {
            token.ThrowIfCancellationRequested();
            IccLookupColorLookupTable.LoadBytes(source, device);
            var xyz = Convert(pipeline, curves, device, axes, lab);
            IccSrgb.WriteRedGreenBlue(adjustment.Apply(xyz), destination);
            source = source[channels..];
            destination = destination[Outputs..];
        }
    }

    /// <summary>Processes one device pixel with a prepared curve workspace.</summary>
    /// <param name="pipeline">The validated lookup.</param>
    /// <param name="curves">The prepared curve descriptions.</param>
    /// <param name="values">The active device channels, overwritten by A curves if present.</param>
    /// <param name="axes">The scratch for colour lookup table interpolation.</param>
    /// <param name="lab">Whether to interpret the output as Lab.</param>
    /// <returns>The decoded tristimulus values.</returns>
    internal static IccXyz Convert(scoped in IccLookupTableStages pipeline, ReadOnlySpan<IccCurveDefinition> curves, Span<float> values, Span<IccLookupAxis> axes, bool lab)
    {
        var color = pipeline.Offsets.Grid == 0 ? LoadThree(values) : ApplyGrid(pipeline, curves[(Outputs + Outputs)..], values, axes);
        return Finish(pipeline, curves, color, lab);
    }

    /// <summary>Evaluates each A curve and addresses its colour lookup table axis once for every possible byte.</summary>
    /// <param name="pipeline">The colour lookup table and its borrowed curve data.</param>
    /// <param name="curves">The prepared B, M and A curves in stage order.</param>
    /// <param name="table">Receives the fixed-domain cells for each channel.</param>
    /// <param name="token">Cancels preparation between channels.</param>
    internal static void PrepareByteCells(scoped in IccLookupTableStages pipeline, ReadOnlySpan<IccCurveDefinition> curves, Span<IccLookupByteCell> table, CancellationToken token)
    {
        const int Domain = IccLookupColorLookupTable.ByteDomain;
        const float Unit = 1F / byte.MaxValue;
        var grid = pipeline.Grid;
        var stride = grid.Bytes * Outputs;
        var tag = pipeline.Tag;
        var input = curves[(Outputs + Outputs)..];
        for (var channel = pipeline.Channels - 1; channel >= 0; channel--)
        {
            token.ThrowIfCancellationRequested();
            ref readonly var curve = ref input[channel];
            var axis = table.Slice(channel * Domain, Domain);
            var points = grid.Points(channel);
            for (var sample = 0; sample < axis.Length; sample++)
            {
                axis[sample] = IccLookupColorLookupTable.SelectCell(curve.Evaluate(tag, sample * Unit), points, stride);
            }

            stride *= points;
        }
    }

    /// <summary>Applies the stages after colour lookup table interpolation and decodes the output colour space.</summary>
    /// <param name="pipeline">The curves and optional matrix.</param>
    /// <param name="curves">The parsed B and M curve definitions.</param>
    /// <param name="color">The normalized input to those stages.</param>
    /// <param name="lab">Whether the output represents Lab.</param>
    /// <returns>The converted colour.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static IccXyz Finish(scoped in IccLookupTableStages pipeline, ReadOnlySpan<IccCurveDefinition> curves, Vector128<float> color, bool lab)
    {
        var tag = pipeline.Tag;
        if (pipeline.Offsets.Matrix != 0)
        {
            color = IccLookupTableStageMath.ApplyMatrix(pipeline, IccLookupTableStageMath.ApplyCurves(tag, curves.Slice(Outputs, Outputs), color));
        }

        return IccLookupProfileConnectionSpace.DecodeAToB(IccLookupTableStageMath.ApplyCurves(tag, curves[..Outputs], color), lab);
    }

    /// <summary>Converts a long byte row without evaluating its A curves per pixel.</summary>
    /// <param name="pipeline">The borrowed profile stages.</param>
    /// <param name="curves">The parsed curves for each stage.</param>
    /// <param name="source">The packed device row.</param>
    /// <param name="destination">The packed sRGB row.</param>
    /// <param name="lab">Whether the profile connection space codes represent Lab.</param>
    /// <param name="adjustment">The post-lookup XYZ mapping.</param>
    /// <param name="token">Cancels preparation and conversion.</param>
    [SkipLocalsInit]
    private static void WritePreparedRedGreenBlue(
        scoped in IccLookupTableStages pipeline,
        ReadOnlySpan<IccCurveDefinition> curves,
        ReadOnlySpan<byte> source,
        Span<byte> destination,
        bool lab,
        scoped in IccProfileConnectionSpaceAdjustment adjustment,
        CancellationToken token)
    {
        const int Domain = IccLookupColorLookupTable.ByteDomain;
        var channels = pipeline.Channels;
        Span<IccLookupByteCell> storage = stackalloc IccLookupByteCell[Domain * IccLookupColorLookupTable.MaximumPreparedChannels];
        Span<IccLookupAxis> scratch = stackalloc IccLookupAxis[IccLookupColorLookupTable.MaximumPreparedChannels];
        var axes = scratch[..channels];
        var table = storage[..(channels * Domain)];
        PrepareByteCells(pipeline, curves, table, token);
        var grid = pipeline.Grid;
        while (!source.IsEmpty)
        {
            token.ThrowIfCancellationRequested();
            var color = IccLookupColorLookupTable.SampleBytes(grid, source, table, axes);
            IccSrgb.WriteRedGreenBlue(adjustment.Apply(Finish(pipeline, curves, color, lab)), destination);
            source = source[channels..];
            destination = destination[Outputs..];
        }
    }

    /// <summary>Evaluates the input curves and reads the transformed coordinates from the colour lookup table.</summary>
    /// <param name="pipeline">The source tag and grid.</param>
    /// <param name="curves">The input curve for each device channel.</param>
    /// <param name="values">The device values to transform in place.</param>
    /// <param name="axes">The scratch for one colour lookup table cell.</param>
    /// <returns>The normalized, interpolated colour lookup table result.</returns>
    private static Vector128<float> ApplyGrid(scoped in IccLookupTableStages pipeline, ReadOnlySpan<IccCurveDefinition> curves, Span<float> values, Span<IccLookupAxis> axes)
    {
        var tag = pipeline.Tag;
        for (var index = 0; index < values.Length; index++)
        {
            values[index] = curves[index].Evaluate(tag, IccLookupColorLookupTable.Unit(values[index]));
        }

        return IccLookupColorLookupTable.Sample(pipeline.Grid, values, axes);
    }

    /// <summary>Clips the three device inputs when no colour lookup table changes their layout.</summary>
    /// <param name="values">The three normalized channels.</param>
    /// <returns>The lookup coordinates.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<float> LoadThree(ReadOnlySpan<float> values) => Vector128.Create(
        IccLookupColorLookupTable.Unit(values[0]),
        IccLookupColorLookupTable.Unit(values[1]),
        IccLookupColorLookupTable.Unit(values[Outputs - 1]),
        0);
}
