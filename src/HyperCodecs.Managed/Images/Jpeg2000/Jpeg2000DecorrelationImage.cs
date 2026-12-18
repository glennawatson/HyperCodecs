// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Describes the image reconstructed by a single JPX Baseline component collection.</summary>
internal static class Jpeg2000DecorrelationImage
{
    /// <summary>Reads the reconstructed component descriptors from the main header.</summary>
    /// <param name="source">The complete codestream.</param>
    /// <param name="layout">The coded layout from SIZ.</param>
    /// <param name="token">Cancels scanning the main header.</param>
    /// <returns>The reconstructed component count and native depths before any NLT.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static Jpeg2000DecorrelationDepths ReadDepths(ReadOnlySpan<byte> source, in Jpeg2000HeaderLayout layout, CancellationToken token) =>
        Jpeg2000DecorrelationMarkers.ReadDepths(Jpeg2000DecorrelationMarkers.ReadScope(source, layout.Position, Jpeg2000Header.StartTilePart, token), token);

    /// <summary>Describes the reconstructed components, including different input and output counts.</summary>
    /// <param name="source">The complete raw codestream.</param>
    /// <param name="layout">The coded layout from SIZ.</param>
    /// <param name="bounds">The reference-grid bounds at the requested resolution.</param>
    /// <param name="planes">The caller's descriptor storage.</param>
    /// <param name="limit">The maximum sample precision the caller supports.</param>
    /// <param name="token">Cancels parsing the component transform headers.</param>
    /// <returns>The reconstructed planar layout.</returns>
    internal static Jpeg2000PlanarInformation Describe(
        ReadOnlySpan<byte> source,
        in Jpeg2000HeaderLayout layout,
        Jpeg2000Bounds bounds,
        Span<Jpeg2000ComponentPlane> planes,
        int limit,
        CancellationToken token)
    {
        var depths = ReadDepths(source, layout, token);
        ArgumentOutOfRangeException.ThrowIfLessThan(planes.Length, depths.Count, nameof(planes));
        var output = planes[..depths.Count];
        Span<Jpeg2000SamplePrecision> initial = stackalloc Jpeg2000SamplePrecision[Jpeg2000Header.MaximumNativeComponents];
        using var buffer = new Jpeg2000LayerBuffer<Jpeg2000SamplePrecision>(initial);
        var precisions = buffer.Scratch(depths.Count);
        ReadPrecisions(source, layout, depths, precisions, limit, token);
        return WritePlanes(source, layout.Components, bounds, output, precisions, limit);
    }

    /// <summary>Reads each reconstructed precision after any reverse point transforms.</summary>
    /// <param name="source">The complete raw codestream.</param>
    /// <param name="layout">The coded image dimensions.</param>
    /// <param name="depths">The component bit depths from CBD.</param>
    /// <param name="precisions">One output slot per reconstructed component.</param>
    /// <param name="limit">The caller's maximum supported precision.</param>
    /// <param name="token">Cancels scanning tile headers.</param>
    internal static void ReadPrecisions(
        ReadOnlySpan<byte> source,
        in Jpeg2000HeaderLayout layout,
        Jpeg2000DecorrelationDepths depths,
        Span<Jpeg2000SamplePrecision> precisions,
        int limit,
        CancellationToken token)
    {
        if (layout.HasNonlinearity)
        {
            Jpeg2000NonlinearPlanes.ReadPrecisions(source, layout, precisions, depths, limit, token);
            return;
        }

        for (var index = 0; index < precisions.Length; index++)
        {
            var precision = depths.GetPrecision(index);
            Jpeg2000NonlinearPlanes.ValidateOutput(precision, limit);
            precisions[index] = precision;
        }
    }

    /// <summary>Builds consecutive output planes on the sampled component lattice.</summary>
    /// <param name="source">The complete raw codestream.</param>
    /// <param name="codedComponents">The number of components in SIZ.</param>
    /// <param name="bounds">The reduced reference-grid extent.</param>
    /// <param name="planes">The reconstructed component descriptors to fill.</param>
    /// <param name="precisions">The reconstructed precision of each component.</param>
    /// <param name="limit">The selected native precision limit.</param>
    /// <returns>The output size, component count and buffer length.</returns>
    /// <exception cref="InvalidDataException">The native planes do not fit a single array.</exception>
    private static Jpeg2000PlanarInformation WritePlanes(
        ReadOnlySpan<byte> source,
        int codedComponents,
        Jpeg2000Bounds bounds,
        Span<Jpeg2000ComponentPlane> planes,
        ReadOnlySpan<Jpeg2000SamplePrecision> precisions,
        int limit)
    {
        var capacity = int.MaxValue / (limit > Jpeg2000SamplePrecision.MaximumNativeBits ? sizeof(long) : sizeof(int));
        var common = codedComponents != planes.Length;
        var first = Jpeg2000Header.GetComponentSampling(source, 0);
        var length = 0;
        for (var index = 0; index < planes.Length; index++)
        {
            var spacing = common ? first : Jpeg2000Header.GetComponentSampling(source, index);
            var native = bounds.Sample(spacing.Width, spacing.Height);
            var size = native.Size;
            var area = (long)size.Width * size.Height;
            if (area > capacity - length)
            {
                throw new InvalidDataException("The reconstructed JPEG 2000 planes do not fit a single buffer.");
            }

            planes[index] = new(size, length, native.Left, native.Top, spacing.Width, spacing.Height, precisions[index]);
            length += (int)area;
        }

        return new(bounds.Size, planes.Length, length, bounds.Left, bounds.Top);
    }
}
