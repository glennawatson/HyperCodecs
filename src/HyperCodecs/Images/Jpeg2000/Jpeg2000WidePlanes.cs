// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.InteropServices;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Reconstructs native component planes using 64-bit coefficients.</summary>
internal static class Jpeg2000WidePlanes
{
    /// <summary>Reconstructs all tiles into the caller's native output planes.</summary>
    /// <param name="source">The complete raw codestream.</param>
    /// <param name="layout">The image dimensions and tile grid.</param>
    /// <param name="planes">The output component descriptors.</param>
    /// <param name="destination">The complete sample buffer.</param>
    /// <param name="reduction">The number of finest resolutions to skip.</param>
    /// <param name="token">Cancels parsing and reconstruction.</param>
    internal static void Decode(
        ReadOnlySpan<byte> source,
        in Jpeg2000HeaderLayout layout,
        ReadOnlySpan<Jpeg2000ComponentPlane> planes,
        Span<long> destination,
        int reduction,
        CancellationToken token)
    {
        using var componentTables = new Jpeg2000ComponentTables(layout.Components);
        var main = Jpeg2000Header.ReadMainHeader(source, layout, validatedPrecision: true, componentTables, token);
        var grid = layout.Grid;
        Span<Jpeg2000TilePartsEntry> entries = stackalloc Jpeg2000TilePartsEntry[Math.Min(grid.Count, Jpeg2000TileIndex.StackTiles)];
        Span<Jpeg2000TilePartsLink> links = stackalloc Jpeg2000TilePartsLink[Jpeg2000TileIndex.StackLinks];
        Span<Jpeg2000PackedHeadersFragment> fragments = stackalloc Jpeg2000PackedHeadersFragment[Jpeg2000TileIndex.StackHeaderScratch];
        using var tiles = new Jpeg2000TileIndex(source, main, grid.Count, new(entries, links, fragments), token);
        var capacity = Jpeg2000SampledTile.WorkspaceSize(grid.MaximumTileSize, planes, reduction);
        var rental = ArrayPool<long>.Shared.Rent(capacity);
        try
        {
            var output = new Output(planes, destination);
            for (var index = 0; index < grid.Count; index++)
            {
                token.ThrowIfCancellationRequested();
                var packets = tiles.Open(index, out Jpeg2000HeaderMarkerOffsets overrides);
                var settings = overrides.IsEmpty ? main : Jpeg2000Header.ResolveTileDefaults(source, main, overrides, layout.Components, componentTables, token);
                var bounds = grid.GetTile(index);
                var plan = new Jpeg2000TilePlan(bounds, settings.Coding, default, layout.Components, bounds.Reduce(reduction), reduction);
                DecodeTile(ref packets, source, settings, plan, rental.AsSpan(0, capacity), output, token);
            }
        }
        finally
        {
            ArrayPool<long>.Shared.Return(rental);
        }
    }

    /// <summary>Reconstructs a tile before sample clipping or level shifting.</summary>
    /// <param name="packets">The bounded packet stream for the tile.</param>
    /// <param name="quantization">The quantizers backing this tile.</param>
    /// <param name="plan">The tile bounds and highest packet decomposition level.</param>
    /// <param name="coefficients">The storage for spatially reconstructed coefficients.</param>
    /// <param name="components">The coded tile-component layouts.</param>
    /// <param name="token">Cancels decoding and synthesis.</param>
    /// <exception cref="InvalidDataException">Unexpected data follows the last packet.</exception>
    internal static void ReconstructTile(
        scoped ref Jpeg2000PacketStream packets,
        scoped in Jpeg2000QuantizationSet quantization,
        in Jpeg2000TilePlan plan,
        scoped Span<long> coefficients,
        scoped ReadOnlySpan<Jpeg2000SampledTileComponent> components,
        CancellationToken token)
    {
        var hasCoefficients = Jpeg2000LayeredTile.ReadWide(ref packets, quantization, plan, coefficients, components, token);
        if (!packets.IsComplete)
        {
            throw new InvalidDataException("Unexpected data after the last JPEG 2000 tile packet.");
        }

        if (!hasCoefficients)
        {
            coefficients.Clear();
            return;
        }

        Synthesize(coefficients, components, plan.Reduction, token);
        if (plan.Coding.Transform && components[0].Length > 0)
        {
            RestoreColor(coefficients, components[0], token);
        }
    }

    /// <summary>Reconstructs independently sampled tile components and applies a signalled colour transform.</summary>
    /// <param name="packets">The tile's bounded packet stream.</param>
    /// <param name="source">The complete raw codestream.</param>
    /// <param name="settings">The effective component coding and quantization settings.</param>
    /// <param name="plan">The tile and reduction to reconstruct.</param>
    /// <param name="workspace">Reusable tile storage.</param>
    /// <param name="output">The native image planes and descriptors.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <exception cref="InvalidDataException">There are extra bytes after the final packet.</exception>
    private static void DecodeTile(
        scoped ref Jpeg2000PacketStream packets,
        ReadOnlySpan<byte> source,
        in Jpeg2000HeaderMain settings,
        in Jpeg2000TilePlan plan,
        scoped Span<long> workspace,
        scoped Output output,
        CancellationToken token)
    {
        Span<Jpeg2000SampledTileComponent> storage = stackalloc Jpeg2000SampledTileComponent[Jpeg2000Header.MaximumNativeComponents];
        using var componentBuffer = new Jpeg2000LayerBuffer<Jpeg2000SampledTileComponent>(storage);
        var components = componentBuffer.Scratch(plan.Components);
        var extent = Jpeg2000SampledTile.Prepare(source, settings, plan, output.Planes, components, packets.HasProgressionChanges, contiguous: true);
        var coefficients = workspace[..extent.Length];
        var packetPlan = plan with { Coding = plan.Coding with { Levels = extent.Levels } };
        ReconstructTile(ref packets, new(source, settings), packetPlan, coefficients, components, token);
        WriteTile(coefficients, components, output, token);
    }

    /// <summary>Applies the selected wavelet to each nonempty component.</summary>
    /// <param name="coefficients">The positioned coefficient planes.</param>
    /// <param name="components">The tile-component descriptors.</param>
    /// <param name="reduction">The number of discarded resolutions.</param>
    /// <param name="token">Cancels reconstruction.</param>
    private static void Synthesize(Span<long> coefficients, ReadOnlySpan<Jpeg2000SampledTileComponent> components, int reduction, CancellationToken token)
    {
        foreach (ref readonly var component in components)
        {
            if (component.Length == 0)
            {
                continue;
            }

            var samples = coefficients.Slice(component.Offset, component.Length);
            var levels = component.Coding.Levels - reduction;
            if (component.Coding.Irreversible)
            {
                Jpeg2000Wavelet97.Reconstruct(MemoryMarshal.Cast<long, double>(samples), component.ReducedBounds, levels, token);
            }
            else
            {
                Jpeg2000Wavelet.Reconstruct(samples, component.ReducedBounds, levels, token);
            }
        }
    }

    /// <summary>Inverts the T.800 Annex G component transform.</summary>
    /// <param name="samples">The centred planes, starting with Y, Cb and Cr.</param>
    /// <param name="first">The first component's geometry and wavelet family.</param>
    /// <param name="token">Cancels the transform.</param>
    private static void RestoreColor(Span<long> samples, in Jpeg2000SampledTileComponent first, CancellationToken token)
    {
        var length = first.Length;
        if (first.Coding.Irreversible)
        {
            var floating = MemoryMarshal.Cast<long, double>(samples);
            Jpeg2000ComponentPixels.RestoreColor(floating, length, token);
            return;
        }

        const int AverageShift = 2;
        const int CancellationMask = 0xFFF;
        var red = samples[..length];
        var green = samples.Slice(length, length);
        var blue = samples.Slice(length + length, length);
        for (var index = 0; index < length; index++)
        {
            if ((index & CancellationMask) == 0)
            {
                token.ThrowIfCancellationRequested();
            }

            var chromaBlue = green[index];
            var chromaRed = blue[index];
            var value = red[index] - ((chromaBlue + chromaRed) >> AverageShift);
            red[index] = value + chromaRed;
            green[index] = value;
            blue[index] = value + chromaBlue;
        }
    }

    /// <summary>Clips and level-shifts the reconstructed samples into their output planes.</summary>
    /// <param name="coefficients">The reconstructed tile samples.</param>
    /// <param name="components">The tile-component descriptors.</param>
    /// <param name="output">The complete sample planes and their geometry.</param>
    /// <param name="token">Cancels output.</param>
    private static void WriteTile(ReadOnlySpan<long> coefficients, ReadOnlySpan<Jpeg2000SampledTileComponent> components, scoped Output output, CancellationToken token)
    {
        for (var index = 0; index < components.Length; index++)
        {
            ref readonly var component = ref components[index];
            if (component.Length != 0)
            {
                WritePlane(coefficients.Slice(component.Offset, component.Length), component, output.Planes[index], output.Samples, token);
            }
        }
    }

    /// <summary>Writes one positioned tile into its component plane with the T.800 level shift.</summary>
    /// <param name="source">The reconstructed centred tile plane.</param>
    /// <param name="component">Its coordinates in the component grid and wavelet family.</param>
    /// <param name="plane">The component descriptor for the entire image.</param>
    /// <param name="output">The image's destination samples.</param>
    /// <param name="token">Cancels writing rows.</param>
    private static void WritePlane(ReadOnlySpan<long> source, in Jpeg2000SampledTileComponent component, in Jpeg2000ComponentPlane plane, Span<long> output, CancellationToken token)
    {
        var bounds = component.ReducedBounds;
        var (width, height) = bounds.Size;
        var midpoint = 1L << (plane.Precision.Bits - 1);
        var shift = plane.Precision.Signed ? 0 : midpoint;
        var stride = plane.Size.Width;
        var offset = plane.SampleOffset + ((int)(bounds.Top - plane.Top) * stride) + (int)(bounds.Left - plane.Left);
        for (var row = 0; row < height; row++)
        {
            token.ThrowIfCancellationRequested();
            var samples = source.Slice(row * width, width);
            var destination = output.Slice(offset + (row * stride), width);
            if (component.Coding.Irreversible)
            {
                WriteLossyRow(MemoryMarshal.Cast<long, double>(samples), destination, midpoint, shift, plane.Precision.LossyScale);
            }
            else
            {
                for (var index = 0; index < width; index++)
                {
                    destination[index] = Math.Clamp(samples[index], -midpoint, midpoint - 1) + shift;
                }
            }
        }
    }

    /// <summary>Restores native units and writes an irreversible row in the component's declared range.</summary>
    /// <param name="source">The reconstructed samples in normalized units.</param>
    /// <param name="destination">The native sample row.</param>
    /// <param name="midpoint">Half of the component's sample range.</param>
    /// <param name="shift">The unsigned level shift, or zero for a signed component.</param>
    /// <param name="scale">The multiplier from normalized units to native units.</param>
    private static void WriteLossyRow(ReadOnlySpan<double> source, Span<long> destination, long midpoint, long shift, double scale)
    {
        for (var index = 0; index < source.Length; index++)
        {
            var sample = source[index] * scale;
            destination[index] = (long)Math.Round(Math.Clamp(sample, -midpoint, midpoint - 1)) + shift;
        }
    }

    /// <summary>The complete image's native destination.</summary>
    /// <param name="planes">The image's component descriptors.</param>
    /// <param name="samples">The writable component planes.</param>
    private readonly ref struct Output(ReadOnlySpan<Jpeg2000ComponentPlane> planes, Span<long> samples)
    {
        /// <summary>Gets the component descriptors in codestream order.</summary>
        internal ReadOnlySpan<Jpeg2000ComponentPlane> Planes { get; } = planes;

        /// <summary>Gets the writable native planes.</summary>
        internal Span<long> Samples { get; } = samples;
    }
}
