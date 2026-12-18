// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;
using System.Runtime.InteropServices;
using System.Runtime.Intrinsics;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Reconstructs tiles whose components have independent sample grids or coding styles.</summary>
internal static class Jpeg2000SampledTile
{
    /// <summary>Bounds the combined tile planes without reserving full-size planes for subsampled components.</summary>
    /// <param name="maximum">The largest tile extent on the reference grid.</param>
    /// <param name="output">The complete image's plane descriptors.</param>
    /// <param name="reduction">The requested wavelet reduction.</param>
    /// <returns>The number of coefficient slots needed for any tile.</returns>
    internal static int WorkspaceSize(ImageSize maximum, ReadOnlySpan<Jpeg2000ComponentPlane> output, int reduction)
    {
        var scale = 1UL << reduction;
        var count = 0;
        foreach (ref readonly var plane in output)
        {
            var width = (int)Jpeg2000Bounds.DivideUp((uint)maximum.Width, (uint)plane.HorizontalSampling * scale);
            var height = (int)Jpeg2000Bounds.DivideUp((uint)maximum.Height, (uint)plane.VerticalSampling * scale);
            count += Math.Min(width, plane.Size.Width) * Math.Min(height, plane.Size.Height);
        }

        return count;
    }

    /// <summary>Decodes the tile packets with component-specific precincts and writes the reduced samples.</summary>
    /// <param name="packets">The bounded packet stream across tile-parts.</param>
    /// <param name="source">The complete codestream.</param>
    /// <param name="settings">The effective tile and component settings.</param>
    /// <param name="plan">The tile's reference-grid bounds and coding style.</param>
    /// <param name="workspace">The reusable coefficient storage.</param>
    /// <param name="destination">The positioned output and its optional palette.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <exception cref="InvalidDataException">The tile has data beyond the last expected packet.</exception>
    internal static void Decode(
        scoped ref Jpeg2000PacketStream packets,
        ReadOnlySpan<byte> source,
        in Jpeg2000HeaderMain settings,
        in Jpeg2000TilePlan plan,
        Span<int> workspace,
        scoped Jpeg2000SampledTileDestination destination,
        CancellationToken token)
    {
        var output = destination.Output;
        Span<Jpeg2000SampledTileComponent> storage = stackalloc Jpeg2000SampledTileComponent[Jpeg2000Header.MaximumNativeComponents];
        using var componentStorage = new Jpeg2000LayerBuffer<Jpeg2000SampledTileComponent>(storage);
        var components = componentStorage.Scratch(plan.Components);
        var extent = Prepare(source, settings, plan, output.Planes, components, packets.HasProgressionChanges, contiguous: true);
        var coefficients = workspace[..extent.Length];
        var packetPlan = plan with { Coding = plan.Coding with { Levels = extent.Levels } };
        var hasCoefficients = Jpeg2000LayeredTile.Read(ref packets, new(source, settings), packetPlan, coefficients, components, token);
        if (!packets.IsComplete)
        {
            throw new InvalidDataException("Unexpected data after the last JPEG 2000 tile packet.");
        }

        if (!plan.DecodedBounds.HasSamples)
        {
            return;
        }

        if (!hasCoefficients)
        {
            WriteEmpty(components, plan, destination, token);
            return;
        }

        Synthesize(coefficients, components, plan.Reduction, token);
        if (output.IsPlanar)
        {
            RestoreColor(coefficients, components, plan.Coding.Transform, token);
            WriteNative(coefficients, components, output, token);
        }
        else
        {
            Pack(coefficients, components, plan, destination.Palette, output, token);
        }
    }

    /// <summary>Computes the clipped wavelet geometry and effective coding of every tile component (T.800 A.6.2 and B.3).</summary>
    /// <param name="source">The complete codestream backing COC markers.</param>
    /// <param name="settings">The effective tile coding defaults.</param>
    /// <param name="plan">The reference-grid tile bounds and requested reduction.</param>
    /// <param name="output">The descriptors supplying precision and sampling factors.</param>
    /// <param name="components">The per-component tile geometries to fill.</param>
    /// <param name="explicitProgression">Whether POC overrides the default COD order.</param>
    /// <param name="contiguous">Whether to assign offsets in a full tile sample buffer.</param>
    /// <returns>The combined plane extent and the maximum decomposition count.</returns>
    internal static Jpeg2000SampledTileExtent Prepare(
        ReadOnlySpan<byte> source,
        in Jpeg2000HeaderMain settings,
        in Jpeg2000TilePlan plan,
        ReadOnlySpan<Jpeg2000ComponentPlane> output,
        Span<Jpeg2000SampledTileComponent> components,
        bool explicitProgression,
        bool contiguous)
    {
        ValidateCoding(plan.Coding, output, explicitProgression);
        var offset = 0;
        var levels = 0;
        for (var index = 0; index < components.Length; index++)
        {
            var horizontal = output.IsEmpty ? 1 : output[index].HorizontalSampling;
            var vertical = output.IsEmpty ? 1 : output[index].VerticalSampling;
            var bounds = output.IsEmpty ? plan.Bounds : plan.Bounds.Sample(horizontal, vertical);
            var reduced = bounds.Reduce(plan.Reduction);
            var coding = settings.ComponentCoding.IsEmpty ? settings.Coding : Jpeg2000Header.GetComponentCoding(source, settings, index);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(plan.Reduction, coding.Levels, "reduction");
            components[index] = new(bounds, reduced, offset, horizontal, vertical, coding);
            offset += contiguous ? components[index].Length : 0;
            levels = Math.Max(levels, coding.Levels);
        }

        ValidateTransform(components, plan.Coding.Transform);
        return new(offset, levels);
    }

    /// <summary>Applies the inverse wavelet separately to each plane (T.800 Annex F).</summary>
    /// <param name="planes">The reused coefficient planes.</param>
    /// <param name="components">The tile-component geometry.</param>
    /// <param name="reduction">The number of discarded finest resolutions.</param>
    /// <param name="token">Cancels synthesis.</param>
    internal static void Synthesize(Span<int> planes, ReadOnlySpan<Jpeg2000SampledTileComponent> components, int reduction, CancellationToken token)
    {
        foreach (ref readonly Jpeg2000SampledTileComponent component in components)
        {
            if (component.Length == 0)
            {
                continue;
            }

            var samples = planes.Slice(component.Offset, component.Length);
            var levels = component.Coding.Levels - reduction;
            if (component.Coding.Irreversible)
            {
                Jpeg2000Wavelet97.Reconstruct(MemoryMarshal.Cast<int, float>(samples), component.ReducedBounds, levels, token);
            }
            else
            {
                Jpeg2000Wavelet.Reconstruct(samples, component.ReducedBounds, levels, token);
            }
        }
    }

    /// <summary>Writes level-shifted zeroes without lifting an empty tile's sample planes.</summary>
    /// <param name="components">The independently sampled tile-component bounds.</param>
    /// <param name="plan">The tile layout and channel mapping.</param>
    /// <param name="destination">The native or packed output.</param>
    /// <param name="token">Cancels sample writing.</param>
    private static void WriteEmpty(ReadOnlySpan<Jpeg2000SampledTileComponent> components, in Jpeg2000TilePlan plan, scoped Jpeg2000SampledTileDestination destination, CancellationToken token)
    {
        var output = destination.Output;
        if (!output.IsPlanar)
        {
            Jpeg2000Tile.FillEmpty(plan.DecodedBounds.Size, plan.Channels, destination.Palette, output, token);
            return;
        }

        for (var index = 0; index < components.Length; index++)
        {
            var bounds = components[index].ReducedBounds;
            if (!bounds.HasSamples)
            {
                continue;
            }

            var target = GetNativeTarget(output, bounds, index);
            Jpeg2000ComponentPixels.FillPlane(bounds.Size, target.Precision, target.Samples, target.Stride, token);
        }
    }

    /// <summary>Checks the restrictions on the Part 1 colour transform and spatial progression.</summary>
    /// <param name="coding">The coding style active in this tile.</param>
    /// <param name="planes">The SIZ component sampling factors.</param>
    /// <param name="explicitProgression">Whether POC overrides the COD progression.</param>
    /// <exception cref="InvalidDataException">The sampling does not support the signalled transform or progression.</exception>
    private static void ValidateCoding(in Jpeg2000HeaderCoding coding, ReadOnlySpan<Jpeg2000ComponentPlane> planes, bool explicitProgression)
    {
        const int ThirdComponent = Jpeg2000Header.ColorComponents - 1;
        if (planes.IsEmpty)
        {
            return;
        }

        if (coding.Transform && (!EqualSampling(planes[0], planes[1]) || !EqualSampling(planes[0], planes[ThirdComponent])))
        {
            throw new InvalidDataException("The first three JPEG 2000 components must have the same sampling for the component transform.");
        }

        if (explicitProgression || coding.Progression <= Jpeg2000Progression.ResolutionLayerComponentPosition)
        {
            return;
        }

        foreach (ref readonly var plane in planes)
        {
            if (!BitOperations.IsPow2(plane.HorizontalSampling) || !BitOperations.IsPow2(plane.VerticalSampling))
            {
                throw new InvalidDataException("Position-based JPEG 2000 packet order requires power-of-two sampling.");
            }
        }
    }

    /// <summary>Compares the two component lattices used by the inverse colour transform (T.800 Annex G).</summary>
    /// <param name="first">The first component.</param>
    /// <param name="second">The other component.</param>
    /// <returns>Whether the two components occupy the same grid.</returns>
    private static bool EqualSampling(in Jpeg2000ComponentPlane first, in Jpeg2000ComponentPlane second) =>
        first.HorizontalSampling == second.HorizontalSampling && first.VerticalSampling == second.VerticalSampling;

    /// <summary>Requires a common wavelet family for the components in the Annex G transform.</summary>
    /// <param name="components">The tile-component settings.</param>
    /// <param name="transform">Whether the tile uses the component transform.</param>
    /// <exception cref="InvalidDataException">The transform would combine both wavelet families.</exception>
    private static void ValidateTransform(ReadOnlySpan<Jpeg2000SampledTileComponent> components, bool transform)
    {
        const int ThirdComponent = Jpeg2000Header.ColorComponents - 1;
        if (transform && (components[0].Coding.Irreversible != components[1].Coding.Irreversible
            || components[0].Coding.Irreversible != components[ThirdComponent].Coding.Irreversible))
        {
            throw new InvalidDataException("The first three JPEG 2000 components must use the same wavelet family for the component transform.");
        }
    }

    /// <summary>Inverts the Annex G transform in the first three planes, leaving other planes untouched.</summary>
    /// <param name="planes">Reconstructed coefficient planes.</param>
    /// <param name="components">The per-component geometry and wavelet family.</param>
    /// <param name="transform">Whether to apply the inverse transform.</param>
    /// <param name="token">Cancels colour conversion.</param>
    private static void RestoreColor(Span<int> planes, ReadOnlySpan<Jpeg2000SampledTileComponent> components, bool transform, CancellationToken token)
    {
        if (!transform || components[0].Length == 0)
        {
            return;
        }

        if (components[0].Coding.Irreversible)
        {
            Jpeg2000ComponentPixels.RestoreColor(MemoryMarshal.Cast<int, float>(planes), components[0].Length, token);
        }
        else
        {
            Jpeg2000ComponentPixels.RestoreColor(planes, components[0].Length, token);
        }
    }

    /// <summary>Writes equal or independent output grids in native component units.</summary>
    /// <param name="planes">The reconstructed samples in the tile.</param>
    /// <param name="components">The geometry and wavelet family of each tile-component.</param>
    /// <param name="output">The destination planes.</param>
    /// <param name="token">Cancels output.</param>
    private static void WriteNative(Span<int> planes, ReadOnlySpan<Jpeg2000SampledTileComponent> components, scoped Jpeg2000TileOutput output, CancellationToken token)
    {
        for (var index = 0; index < components.Length; index++)
        {
            ref readonly Jpeg2000SampledTileComponent component = ref components[index];
            if (component.Length == 0)
            {
                continue;
            }

            var source = planes.Slice(component.Offset, component.Length);
            var target = GetNativeTarget(output, component.ReducedBounds, index);
            var size = component.ReducedBounds.Size;
            if (component.Coding.Irreversible)
            {
                Jpeg2000ComponentPixels.WritePlane(MemoryMarshal.Cast<int, float>(source), size, target.Precision, target.Samples, target.Stride, token);
            }
            else
            {
                Jpeg2000ComponentPixels.WritePlane(source, size, target.Precision, target.Samples, target.Stride, token);
            }
        }
    }

    /// <summary>Locates this tile in a native output plane, accounting for the reduced component origin.</summary>
    /// <param name="output">The destination layout.</param>
    /// <param name="bounds">The tile bounds on the output component's grid.</param>
    /// <param name="index">The component number.</param>
    /// <returns>A positioned sample window, precision and stride.</returns>
    private static NativeTarget GetNativeTarget(Jpeg2000TileOutput output, Jpeg2000Bounds bounds, int index)
    {
        if (output.Planes.IsEmpty)
        {
            return new(output.Samples[(index * output.PlaneLength)..], output.Precisions[index], output.Stride);
        }

        ref readonly var plane = ref output.Planes[index];
        var width = plane.Size.Width;
        var offset = plane.SampleOffset + ((int)(bounds.Top - plane.Top) * width) + (int)(bounds.Left - plane.Left);
        return new(output.Samples[offset..], plane.Precision, width);
    }

    /// <summary>Packs equal-sized component planes, normalizing mixed wavelets only after the component transform.</summary>
    /// <param name="planes">The reconstructed tile samples.</param>
    /// <param name="components">The tile-component settings.</param>
    /// <param name="plan">The tile coding and channel layout.</param>
    /// <param name="palette">The optional palette and channel routes.</param>
    /// <param name="output">The positioned RGBA window.</param>
    /// <param name="token">Cancels packing.</param>
    private static void Pack(
        Span<int> planes,
        ReadOnlySpan<Jpeg2000SampledTileComponent> components,
        in Jpeg2000TilePlan plan,
        scoped in Jp2Palette palette,
        scoped Jpeg2000TileOutput output,
        CancellationToken token)
    {
        var count = 0;
        foreach (ref readonly Jpeg2000SampledTileComponent component in components)
        {
            count += component.Coding.Irreversible ? 1 : 0;
        }

        if (count == 0)
        {
            Jpeg2000Tile.PackTile(planes, plan, palette, output, token);
            return;
        }

        var mixed = count != components.Length;
        if (mixed)
        {
            RestoreColor(planes, components, plan.Coding.Transform, token);
            NormalizeReversible(planes, components, palette, token);
        }

        var packing = mixed ? plan with { Coding = plan.Coding with { Transform = false } } : plan;
        Jpeg2000Tile.PackTile(MemoryMarshal.Cast<int, float>(planes), packing, palette, output, token);
    }

    /// <summary>Converts integer samples to the eight-bit units used by the irreversible path.</summary>
    /// <param name="planes">The sample storage, recast in place.</param>
    /// <param name="components">The wavelet family and storage range of each component.</param>
    /// <param name="palette">The optional precision of each component before mapping.</param>
    /// <param name="token">Cancels normalization.</param>
    private static void NormalizeReversible(Span<int> planes, ReadOnlySpan<Jpeg2000SampledTileComponent> components, scoped in Jp2Palette palette, CancellationToken token)
    {
        for (var index = 0; index < components.Length; index++)
        {
            ref readonly Jpeg2000SampledTileComponent component = ref components[index];
            if (component.Coding.Irreversible)
            {
                continue;
            }

            token.ThrowIfCancellationRequested();
            var scale = palette.IsEmpty ? 1F : 1F / palette.Routes[index].Precision.LossyScale;
            ScaleToFloat(planes.Slice(component.Offset, component.Length), scale);
        }
    }

    /// <summary>Widens centered integer samples in place without changing the plane layout.</summary>
    /// <param name="source">The integers to reinterpret as floating-point samples after conversion.</param>
    /// <param name="scale">The multiplier from native units to eight-bit units.</param>
    private static void ScaleToFloat(Span<int> source, float scale)
    {
        var destination = MemoryMarshal.Cast<int, float>(source);
        var index = 0;
        if (Vector128.IsHardwareAccelerated)
        {
            var factor = Vector128.Create(scale);
            for (; index <= source.Length - Vector128<int>.Count; index += Vector128<int>.Count)
            {
                var samples = Vector128.LoadUnsafe(in source[index]);
                (Vector128.ConvertToSingle(samples) * factor).StoreUnsafe(ref destination[index]);
            }
        }

        for (; index < source.Length; index++)
        {
            destination[index] = source[index] * scale;
        }
    }

    /// <summary>A positioned native output window.</summary>
    /// <param name="samples">The writable rows starting at the tile.</param>
    /// <param name="precision">The plane's sample range.</param>
    /// <param name="stride">The distance between successive rows.</param>
    private readonly ref struct NativeTarget(Span<int> samples, Jpeg2000SamplePrecision precision, int stride)
    {
        /// <summary>Gets the writable rows starting at the tile.</summary>
        internal Span<int> Samples { get; } = samples;

        /// <summary>Gets the plane's sample range.</summary>
        internal Jpeg2000SamplePrecision Precision { get; } = precision;

        /// <summary>Gets the distance between successive rows.</summary>
        internal int Stride { get; } = stride;
    }
}
