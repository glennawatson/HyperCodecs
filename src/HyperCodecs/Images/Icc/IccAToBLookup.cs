// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Icc;

/// <summary>Applies A curves, CLUT, M curves, affine matrix and B curves in ICC.1 section 10.12 order.</summary>
internal static class IccAToBLookup
{
    /// <summary>The three curves in the M or B set.</summary>
    private const int Outputs = IccLookupClut.PcsChannels;

    /// <summary>Converts one colour after preparing the tag's curves.</summary>
    /// <param name="pipeline">The borrowed tag and its validated stages.</param>
    /// <param name="components">One normalized device colour.</param>
    /// <param name="lab">Whether to interpret the output as Lab.</param>
    /// <param name="token">Cancels curve preparation.</param>
    /// <returns>The converted D50 colour.</returns>
    [SkipLocalsInit]
    internal static IccXyz ToXyz(scoped in IccLutStages pipeline, ReadOnlySpan<float> components, bool lab, CancellationToken token)
    {
        Span<IccCurveDefinition> curves = stackalloc IccCurveDefinition[IccLutStageReader.MaxCurves];
        Span<float> values = stackalloc float[IccLookupClut.MaxChannels];
        Span<IccLookupAxis> axes = stackalloc IccLookupAxis[IccLookupClut.MaxChannels];
        IccLutStageReader.Prepare(pipeline, curves, token);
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
    internal static void WriteRgb(scoped in IccLutStages pipeline, ReadOnlySpan<byte> source, Span<byte> destination, bool lab, scoped in IccPcsAdjustment adjustment, CancellationToken token)
    {
        if (source.IsEmpty)
        {
            return;
        }

        Span<IccCurveDefinition> curves = stackalloc IccCurveDefinition[IccLutStageReader.MaxCurves];
        var channels = pipeline.Channels;
        IccLutStageReader.Prepare(pipeline, curves, token);
        if (pipeline.Offsets.Grid != 0 && channels <= IccLookupClut.MaxPreparedChannels && source.Length >= channels * IccLookupClut.MinimumPreparedPixels)
        {
            WritePreparedRgb(pipeline, curves, source, destination, lab, adjustment, token);
            return;
        }

        Span<float> values = stackalloc float[IccLookupClut.MaxChannels];
        Span<IccLookupAxis> storage = stackalloc IccLookupAxis[IccLookupClut.MaxChannels];
        var device = values[..channels];
        var axes = storage[..channels];
        while (!source.IsEmpty)
        {
            token.ThrowIfCancellationRequested();
            IccLookupClut.LoadBytes(source, device);
            var xyz = Convert(pipeline, curves, device, axes, lab);
            IccSrgb.WriteRgb(adjustment.Apply(xyz), destination);
            source = source[channels..];
            destination = destination[Outputs..];
        }
    }

    /// <summary>Processes one device pixel with a prepared curve workspace.</summary>
    /// <param name="pipeline">The validated lookup.</param>
    /// <param name="curves">The prepared curve descriptions.</param>
    /// <param name="values">The active device channels, overwritten by A curves if present.</param>
    /// <param name="axes">The scratch for CLUT interpolation.</param>
    /// <param name="lab">Whether to interpret the output as Lab.</param>
    /// <returns>The decoded tristimulus values.</returns>
    internal static IccXyz Convert(scoped in IccLutStages pipeline, ReadOnlySpan<IccCurveDefinition> curves, Span<float> values, Span<IccLookupAxis> axes, bool lab)
    {
        var color = pipeline.Offsets.Grid == 0 ? LoadThree(values) : ApplyGrid(pipeline, curves[(Outputs + Outputs)..], values, axes);
        return Finish(pipeline, curves, color, lab);
    }

    /// <summary>Evaluates each A curve and addresses its CLUT axis once for every possible byte.</summary>
    /// <param name="pipeline">The CLUT and its borrowed curve data.</param>
    /// <param name="curves">The prepared B, M and A curves in stage order.</param>
    /// <param name="table">Receives the fixed-domain cells for each channel.</param>
    /// <param name="token">Cancels preparation between channels.</param>
    internal static void PrepareByteCells(scoped in IccLutStages pipeline, ReadOnlySpan<IccCurveDefinition> curves, Span<IccLookupByteCell> table, CancellationToken token)
    {
        const int Domain = IccLookupClut.ByteDomain;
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
                axis[sample] = IccLookupClut.SelectCell(curve.Evaluate(tag, sample * Unit), points, stride);
            }

            stride *= points;
        }
    }

    /// <summary>Applies the stages after CLUT interpolation and decodes the output colour space.</summary>
    /// <param name="pipeline">The curves and optional matrix.</param>
    /// <param name="curves">The parsed B and M curve definitions.</param>
    /// <param name="color">The normalized input to those stages.</param>
    /// <param name="lab">Whether the output represents Lab.</param>
    /// <returns>The converted colour.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static IccXyz Finish(scoped in IccLutStages pipeline, ReadOnlySpan<IccCurveDefinition> curves, Vector128<float> color, bool lab)
    {
        var tag = pipeline.Tag;
        if (pipeline.Offsets.Matrix != 0)
        {
            color = IccLutStageMath.ApplyMatrix(pipeline, IccLutStageMath.ApplyCurves(tag, curves.Slice(Outputs, Outputs), color));
        }

        return IccLookupPcs.DecodeAToB(IccLutStageMath.ApplyCurves(tag, curves[..Outputs], color), lab);
    }

    /// <summary>Converts a long byte row without evaluating its A curves per pixel.</summary>
    /// <param name="pipeline">The borrowed profile stages.</param>
    /// <param name="curves">The parsed curves for each stage.</param>
    /// <param name="source">The packed device row.</param>
    /// <param name="destination">The packed sRGB row.</param>
    /// <param name="lab">Whether the PCS codes represent Lab.</param>
    /// <param name="adjustment">The post-lookup XYZ mapping.</param>
    /// <param name="token">Cancels preparation and conversion.</param>
    [SkipLocalsInit]
    private static void WritePreparedRgb(
        scoped in IccLutStages pipeline,
        ReadOnlySpan<IccCurveDefinition> curves,
        ReadOnlySpan<byte> source,
        Span<byte> destination,
        bool lab,
        scoped in IccPcsAdjustment adjustment,
        CancellationToken token)
    {
        const int Domain = IccLookupClut.ByteDomain;
        var channels = pipeline.Channels;
        Span<IccLookupByteCell> storage = stackalloc IccLookupByteCell[Domain * IccLookupClut.MaxPreparedChannels];
        Span<IccLookupAxis> scratch = stackalloc IccLookupAxis[IccLookupClut.MaxPreparedChannels];
        var axes = scratch[..channels];
        var table = storage[..(channels * Domain)];
        PrepareByteCells(pipeline, curves, table, token);
        var grid = pipeline.Grid;
        while (!source.IsEmpty)
        {
            token.ThrowIfCancellationRequested();
            var color = IccLookupClut.SampleBytes(grid, source, table, axes);
            IccSrgb.WriteRgb(adjustment.Apply(Finish(pipeline, curves, color, lab)), destination);
            source = source[channels..];
            destination = destination[Outputs..];
        }
    }

    /// <summary>Evaluates the input curves and reads the transformed coordinates from the CLUT.</summary>
    /// <param name="pipeline">The source tag and grid.</param>
    /// <param name="curves">The input curve for each device channel.</param>
    /// <param name="values">The device values to transform in place.</param>
    /// <param name="axes">The scratch for one CLUT cell.</param>
    /// <returns>The normalized, interpolated CLUT result.</returns>
    private static Vector128<float> ApplyGrid(scoped in IccLutStages pipeline, ReadOnlySpan<IccCurveDefinition> curves, Span<float> values, Span<IccLookupAxis> axes)
    {
        var tag = pipeline.Tag;
        for (var i = 0; i < values.Length; i++)
        {
            values[i] = curves[i].Evaluate(tag, IccLookupClut.Unit(values[i]));
        }

        return IccLookupClut.Sample(pipeline.Grid, values, axes);
    }

    /// <summary>Clips the three device inputs when no CLUT changes their layout.</summary>
    /// <param name="values">The three normalized channels.</param>
    /// <returns>The lookup coordinates.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static Vector128<float> LoadThree(ReadOnlySpan<float> values) => Vector128.Create(
        IccLookupClut.Unit(values[0]),
        IccLookupClut.Unit(values[1]),
        IccLookupClut.Unit(values[Outputs - 1]),
        0);
}
