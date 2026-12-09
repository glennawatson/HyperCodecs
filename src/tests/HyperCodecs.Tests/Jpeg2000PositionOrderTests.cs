// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Fuzzes the sparse position traversal against the direct T.800 reference-grid loops.</summary>
public sealed class Jpeg2000PositionOrderTests
{
    /// <summary>The number of resolutions in each generated tile.</summary>
    private const int Resolutions = 3;

    /// <summary>The number of bits in each coordinate of the packed position.</summary>
    private const int CoordinateBits = 32;

    /// <summary>Checks all position progression orders over shifted, rectangular tile and precinct grids.</summary>
    /// <param name="token">Cancels the generated comparisons.</param>
    [Test]
    public void PositionOrders_MatchDirectReferenceGridTraversal(CancellationToken token)
    {
        const uint MaximumOrigin = 19;
        const uint MaximumSide = 12;
        const int MaximumExponent = 3;
        const int Exponents = Resolutions + Resolutions;
        const int ColorComponents = 3;
        const int Trials = 300;
        const string Seed = "0N0XIzNsQ0O2";
        var origin = Gen.UInt[0, MaximumOrigin];
        var side = Gen.UInt[1, MaximumSide];
        var tiles = Gen.Select(origin, origin, side, side, static (x, y, width, height) => new Jpeg2000Bounds(x, y, x + width, y + height));
        var shapes = Gen.Int[0, MaximumExponent].Array[Exponents];
        Gen.Select(tiles, shapes, Gen.Bool, static (tile, exponents, color) => new Geometry(tile, GetSides(exponents), color ? ColorComponents : 1))
            .Sample(sample => CompareOrders(sample, token), seed: Seed, iter: Trials, threads: 1);
    }

    /// <summary>Converts raw exponents to rectangular precinct dimensions.</summary>
    /// <param name="exponents">Width and height exponents in resolution order.</param>
    /// <returns>The precinct sizes from coarsest to finest.</returns>
    private static ImageSize[] GetSides(int[] exponents)
    {
        var result = new ImageSize[Resolutions];
        for (var resolution = 0; resolution < result.Length; resolution++)
        {
            var firstLegal = resolution == 0 ? 0 : 1;
            result[resolution] = new(1 << (exponents[resolution] + firstLegal), 1 << (exponents[resolution + Resolutions] + firstLegal));
        }

        return result;
    }

    /// <summary>Compares the three sparse cursor orders with a dense reference-grid enumeration.</summary>
    /// <param name="sample">The tile, precinct sides and component count.</param>
    /// <param name="token">Cancels comparing the walks.</param>
    /// <returns>Whether every decoded position has the correct ordinal.</returns>
    private static bool CompareOrders(Geometry sample, CancellationToken token)
    {
        var packets = ReferencePackets(sample, token);
        var resolutionPositionComponentLayer = packets.OrderBy(static packet => packet.Resolution).ThenBy(static packet => packet.Position).ThenBy(static packet => packet.Component);
        var positionComponentResolutionLayer = packets.OrderBy(static packet => packet.Position).ThenBy(static packet => packet.Component).ThenBy(static packet => packet.Resolution);
        var componentPositionResolutionLayer = packets.OrderBy(static packet => packet.Component).ThenBy(static packet => packet.Position).ThenBy(static packet => packet.Resolution);
        return CheckOrder(sample, Jpeg2000Progression.ResolutionPositionComponentLayer, resolutionPositionComponentLayer, token)
            && CheckOrder(sample, Jpeg2000Progression.PositionComponentResolutionLayer, positionComponentResolutionLayer, token)
            && CheckOrder(sample, Jpeg2000Progression.ComponentPositionResolutionLayer, componentPositionResolutionLayer, token);
    }

    /// <summary>Compares each pending cursor with the corresponding expected packet.</summary>
    /// <param name="sample">The tile, precinct sides and component count.</param>
    /// <param name="progression">The progression used by the cursors.</param>
    /// <param name="expected">The sorted reference packets.</param>
    /// <param name="token">Cancels comparing the walks.</param>
    /// <returns>Whether the packets are identical and no cursor remains.</returns>
    private static bool CheckOrder(Geometry sample, Jpeg2000Progression progression, IEnumerable<Packet> expected, CancellationToken token)
    {
        var order = new Jpeg2000PositionSequence(sample.Tile, sample.Components, progression);
        Span<Jpeg2000PositionOrderCursor> heads = stackalloc Jpeg2000PositionOrderCursor[Resolutions];
        Span<Jpeg2000PrecinctGrid> grids = stackalloc Jpeg2000PrecinctGrid[Resolutions];
        for (var resolution = 0; resolution < Resolutions; resolution++)
        {
            var reduction = Resolutions - 1 - resolution;
            var bounds = sample.Tile.Reduce(reduction);
            var grid = bounds.HasSamples ? Jpeg2000PrecinctGrid.Create(bounds, sample.Sides[resolution]) : default;
            grids[resolution] = grid;
            heads[resolution] = Jpeg2000PositionOrder.Start(grid, sample.Tile, reduction);
        }

        foreach (var packet in expected)
        {
            token.ThrowIfCancellationRequested();
            var resolution = Jpeg2000PositionOrder.Next(heads, progression);
            if (resolution != packet.Resolution || heads[resolution].Position != packet.Position || heads[resolution].Component != packet.Component)
            {
                return false;
            }

            heads[resolution] = Jpeg2000PositionOrder.Advance(heads[resolution], grids[resolution], Resolutions - 1 - resolution, order);
        }

        return Jpeg2000PositionOrder.Next(heads, progression) < 0;
    }

    /// <summary>Enumerates each occupied precinct by visiting every coordinate in the tile.</summary>
    /// <param name="sample">The tile, precinct sizes and component count.</param>
    /// <param name="token">Cancels reference enumeration.</param>
    /// <returns>The reference packets before applying progression order.</returns>
    private static List<Packet> ReferencePackets(Geometry sample, CancellationToken token)
    {
        var result = new List<Packet>();
        for (var resolution = 0; resolution < Resolutions; resolution++)
        {
            var scale = 1U << (Resolutions - 1 - resolution);
            var tile = sample.Tile;
            if (RoundUp(tile.Left, scale) == RoundUp(tile.Right, scale) || RoundUp(tile.Top, scale) == RoundUp(tile.Bottom, scale))
            {
                continue;
            }

            AppendReferencePackets(result, sample, resolution, scale, token);
        }

        return result;
    }

    /// <summary>Applies the standard's divisibility predicate for every tile coordinate on both axes.</summary>
    /// <param name="output">The reference packet list to append to.</param>
    /// <param name="sample">The bounds, precinct sizes and component count.</param>
    /// <param name="resolution">The current resolution.</param>
    /// <param name="scale">The reference pixels per resolution sample.</param>
    /// <param name="token">Cancels enumerating positions.</param>
    private static void AppendReferencePackets(List<Packet> output, Geometry sample, int resolution, uint scale, CancellationToken token)
    {
        var tile = sample.Tile;
        var side = sample.Sides[resolution];
        for (var y = tile.Top; y < tile.Bottom; y++)
        {
            token.ThrowIfCancellationRequested();
            if (!IsEdge(y, tile.Top, (uint)side.Height, scale))
            {
                continue;
            }

            for (var x = tile.Left; x < tile.Right; x++)
            {
                if (!IsEdge(x, tile.Left, (uint)side.Width, scale))
                {
                    continue;
                }

                for (var component = 0; component < sample.Components; component++)
                {
                    output.Add(new(resolution, component, ((ulong)y << CoordinateBits) | x));
                }
            }
        }
    }

    /// <summary>Implements the Annex B.12 axis test for unit component sampling.</summary>
    /// <param name="coordinate">The current reference-grid coordinate.</param>
    /// <param name="origin">The axis origin of the tile.</param>
    /// <param name="side">The precinct side in resolution samples.</param>
    /// <param name="scale">The reference pixels per resolution sample.</param>
    /// <returns>Whether the reference-grid loop visits a packet boundary.</returns>
    private static bool IsEdge(uint coordinate, uint origin, uint side, uint scale) =>
        coordinate % (side * scale) == 0 || (coordinate == origin && RoundUp(origin, scale) % side != 0);

    /// <summary>Divides small test coordinates with rounding up.</summary>
    /// <param name="value">The coordinate.</param>
    /// <param name="divisor">The positive resolution scale.</param>
    /// <returns>The coordinate after dividing and rounding.</returns>
    private static uint RoundUp(uint value, uint divisor) => (value + divisor - 1) / divisor;

    /// <summary>The identity of a packet in one tile.</summary>
    /// <param name="Resolution">The resolution index.</param>
    /// <param name="Component">The component index.</param>
    /// <param name="Position">The packed absolute position.</param>
    private readonly record struct Packet(int Resolution, int Component, ulong Position);

    /// <summary>A generated tile and its coding geometry.</summary>
    /// <param name="Tile">The absolute tile bounds.</param>
    /// <param name="Sides">The precinct size at each resolution.</param>
    /// <param name="Components">The number of equally sampled components.</param>
    private sealed record Geometry(Jpeg2000Bounds Tile, ImageSize[] Sides, int Components);
}
