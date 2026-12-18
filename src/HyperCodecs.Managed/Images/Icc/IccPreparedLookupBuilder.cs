// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Icc;

/// <summary>
/// Evaluates a device lookup's whole colour chain once per node of a prepared sRGB grid. The grid is at least as fine as the
/// profile's own and at least <see cref="PointsPerAxis"/> nodes per axis, because the stages after the profile's table, such
/// as the sRGB curve, are not linear and a coarse table interpolated after them would drift from the exact result.
/// </summary>
internal static class IccPreparedLookupBuilder
{
    /// <summary>The floats stored per grid node: red, green, blue and one padding lane for aligned vector loads.</summary>
    internal const int NodeFloats = 4;

    /// <summary>
    /// The largest grid prepared, 2 MB of floats. A larger table costs more to evaluate than a typical image saves, and the
    /// per-row transform still handles it.
    /// </summary>
    internal const int MaximumNodes = 1 << 17;

    /// <summary>The red, green and blue lane count.</summary>
    private const int RedGreenBlue = IccLookupColorLookupTable.ProfileConnectionSpaceChannels;

    /// <summary>The fewest prepared points on the axes of a two-channel grid, 4,096 nodes.</summary>
    private const byte TwoChannelPoints = 64;

    /// <summary>The fewest prepared points on the axes of a three-channel grid, 35,937 nodes.</summary>
    private const byte ThreeChannelPoints = 33;

    /// <summary>The fewest prepared points on the axes of a four-channel grid, 83,521 nodes.</summary>
    private const byte FourChannelPoints = 17;

    /// <summary>Gets the fewest prepared points per axis for one to four device channels, each within <see cref="MaximumNodes"/>.</summary>
    private static ReadOnlySpan<byte> PointsPerAxis => [0, byte.MaxValue, TwoChannelPoints, ThreeChannelPoints, FourChannelPoints];

    /// <summary>Prepares a transform when the lookup has a byte-addressable grid small enough to evaluate up front.</summary>
    /// <param name="modern">The optional ICC v4 lookup stages.</param>
    /// <param name="legacy">The legacy lookup when no v4 stages are present.</param>
    /// <param name="lab">Whether the profile connection space holds Lab codes.</param>
    /// <param name="adjustment">The final XYZ mapping for the rendering intent.</param>
    /// <param name="token">Cancels preparation.</param>
    /// <returns>The prepared transform, or null when the lookup cannot be prepared.</returns>
    [SkipLocalsInit]
    internal static IccPreparedLookup? TryCreate(
        scoped in IccLookupTableStages modern,
        scoped in IccLegacyLookupPipeline legacy,
        bool lab,
        scoped in IccProfileConnectionSpaceAdjustment adjustment,
        CancellationToken token)
    {
        var staged = modern.Channels != 0;
        var channels = staged ? modern.Channels : legacy.Shape.Channels;
        var hasGrid = staged ? modern.Offsets.Grid != 0 : !legacy.Shape.XyzInput;
        if (!hasGrid || channels is < 1 or > IccLookupColorLookupTable.MaximumPreparedChannels)
        {
            return null;
        }

        var grid = staged ? modern.Grid : legacy.ColorLookupTable;
        Span<int> pointStorage = stackalloc int[IccLookupColorLookupTable.MaximumPreparedChannels];
        var points = pointStorage[..channels];
        var nodes = ChoosePoints(grid, points);
        if (nodes > MaximumNodes)
        {
            return null;
        }

        Span<IccCurveDefinition> curves = stackalloc IccCurveDefinition[IccLookupTableStageReader.MaximumCurves];
        if (staged)
        {
            IccLookupTableStageReader.Prepare(modern, curves, token);
        }

        var cells = ArrayPool<IccLookupByteCell>.Shared.Rent(channels * IccLookupColorLookupTable.ByteDomain);
        var values = ArrayPool<float>.Shared.Rent(nodes * NodeFloats);
        try
        {
            var table = cells.AsSpan(0, channels * IccLookupColorLookupTable.ByteDomain);
            PrepareCells(modern, legacy, curves, table, points, token);
            var chain = new IccPreparedLookupChain(lab, legacy.Shape.Bytes != 1, adjustment);
            FillNodes(modern, legacy, curves, chain, points, values.AsSpan(0, nodes * NodeFloats), token);
            return new(channels, cells, values);
        }
        catch
        {
            ArrayPool<IccLookupByteCell>.Shared.Return(cells);
            ArrayPool<float>.Shared.Return(values);
            throw;
        }
    }

    /// <summary>Chooses each axis's prepared point count and counts the nodes, saturating above the limit.</summary>
    /// <param name="grid">The profile's colour lookup table.</param>
    /// <param name="points">Receives the prepared points per axis.</param>
    /// <returns>The node count, or one more than the limit when it is larger.</returns>
    private static int ChoosePoints(scoped IccLookupGrid grid, Span<int> points)
    {
        long nodes = 1;
        var fewest = PointsPerAxis[points.Length];
        for (var channel = 0; channel < points.Length; channel++)
        {
            points[channel] = Math.Max(grid.Points(channel), fewest);
            nodes = Math.Min(nodes * points[channel], MaximumNodes + 1L);
        }

        return (int)nodes;
    }

    /// <summary>
    /// Builds each device byte's cell in the profile's grid, recovers the byte's coordinate after the input curves, then
    /// places that coordinate in the prepared grid.
    /// </summary>
    /// <param name="modern">The optional ICC v4 lookup stages.</param>
    /// <param name="legacy">The legacy lookup stages.</param>
    /// <param name="curves">The prepared v4 curves.</param>
    /// <param name="table">The cells, one per channel and device byte.</param>
    /// <param name="points">The prepared points per axis.</param>
    /// <param name="token">Cancels preparation.</param>
    private static void PrepareCells(
        scoped in IccLookupTableStages modern,
        scoped in IccLegacyLookupPipeline legacy,
        ReadOnlySpan<IccCurveDefinition> curves,
        Span<IccLookupByteCell> table,
        ReadOnlySpan<int> points,
        CancellationToken token)
    {
        var staged = modern.Channels != 0;
        var grid = staged ? modern.Grid : legacy.ColorLookupTable;
        if (staged)
        {
            IccAToBLookup.PrepareByteCells(modern, curves, table, token);
        }
        else
        {
            IccLegacyLookup.PrepareByteTable(legacy, table, token);
        }

        var profileStride = grid.Bytes * RedGreenBlue;
        var preparedStride = NodeFloats;
        for (var channel = points.Length - 1; channel >= 0; channel--)
        {
            var axis = table.Slice(channel * IccLookupColorLookupTable.ByteDomain, IccLookupColorLookupTable.ByteDomain);
            var intervals = grid.Points(channel) - 1;
            for (var code = 0; code < axis.Length; code++)
            {
                var cell = axis[code];

                // Profile offsets are whole multiples of the stride, so the division gives the lower node exactly.
                axis[code] = IccLookupColorLookupTable.SelectCell((((float)cell.Offset / profileStride) + cell.Axis.Fraction) / intervals, points[channel], preparedStride);
            }

            profileStride *= grid.Points(channel);
            preparedStride *= points[channel];
        }
    }

    /// <summary>Runs every prepared node through the profile's table, output stages, intent mapping and sRGB encoding.</summary>
    /// <param name="modern">The optional ICC v4 lookup stages.</param>
    /// <param name="legacy">The legacy lookup stages.</param>
    /// <param name="curves">The prepared v4 curves.</param>
    /// <param name="chain">The settings applied after the table.</param>
    /// <param name="points">The prepared points per axis.</param>
    /// <param name="values">Four floats per node, last axis fastest.</param>
    /// <param name="token">Cancels preparation.</param>
    [SkipLocalsInit]
    private static void FillNodes(
        scoped in IccLookupTableStages modern,
        scoped in IccLegacyLookupPipeline legacy,
        ReadOnlySpan<IccCurveDefinition> curves,
        scoped in IccPreparedLookupChain chain,
        ReadOnlySpan<int> points,
        Span<float> values,
        CancellationToken token)
    {
        var staged = modern.Channels != 0;
        var grid = staged ? modern.Grid : legacy.ColorLookupTable;
        const int MaximumAxes = IccLookupColorLookupTable.MaximumPreparedChannels;
        Span<float> coordinateStorage = stackalloc float[MaximumAxes];
        Span<IccLookupAxis> axisStorage = stackalloc IccLookupAxis[MaximumAxes];
        var coordinates = coordinateStorage[..points.Length];
        var axes = axisStorage[..points.Length];
        for (var node = 0; node * NodeFloats < values.Length; node++)
        {
            token.ThrowIfCancellationRequested();
            Coordinates(node, points, coordinates);
            var color = IccLookupColorLookupTable.Sample(grid, coordinates, axes);
            var xyz = staged
                ? IccAToBLookup.Finish(modern, curves, color, chain.Lab)
                : IccLookupProfileConnectionSpace.Decode(IccLegacyLookup.ReadOutput(legacy, color), chain.Lab, chain.Wide);
            var linear = IccSrgb.Project(chain.Adjustment.Apply(xyz));

            // Linear light, unclipped: the sRGB matrix is linear, so interpolating here and quantizing afterwards matches the exact
            // transform, which also clips only when it encodes.
            var target = values.Slice(node * NodeFloats, NodeFloats);
            target[0] = (float)linear.GetElement(0);
            target[1] = (float)linear.GetElement(1);
            target[RedGreenBlue - 1] = (float)linear.GetElement(RedGreenBlue - 1);
            target[RedGreenBlue] = 0;
        }
    }

    /// <summary>Finds a prepared node's normalized coordinate on each axis.</summary>
    /// <param name="node">The node index, last axis fastest.</param>
    /// <param name="points">The prepared points per axis.</param>
    /// <param name="coordinates">Receives one coordinate per axis.</param>
    private static void Coordinates(int node, ReadOnlySpan<int> points, Span<float> coordinates)
    {
        for (var axis = points.Length - 1; axis >= 0; axis--)
        {
            var index = Math.DivRem(node, points[axis], out var remainder);
            coordinates[axis] = (float)remainder / (points[axis] - 1);
            node = index;
        }
    }
}
