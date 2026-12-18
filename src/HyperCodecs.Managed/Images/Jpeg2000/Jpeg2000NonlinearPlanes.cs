// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Numerics;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Resolves Annex K separately from entropy decoding and the SIZ reconstruction ranges.</summary>
internal static class Jpeg2000NonlinearPlanes
{
    /// <summary>Updates plane descriptors to cover the range of each component after all tile transforms.</summary>
    /// <param name="source">The complete codestream.</param>
    /// <param name="layout">The validated SIZ layout.</param>
    /// <param name="planes">The descriptors with valid dimensions and offsets.</param>
    /// <param name="limit">The largest precision supported by the caller's output.</param>
    /// <param name="token">Cancels scanning the header scopes.</param>
    internal static void Describe(ReadOnlySpan<byte> source, in Jpeg2000HeaderLayout layout, Span<Jpeg2000ComponentPlane> planes, int limit, CancellationToken token)
    {
        if (!layout.HasNonlinearity)
        {
            return;
        }

        Span<Jpeg2000SamplePrecision> initial = stackalloc Jpeg2000SamplePrecision[Jpeg2000Header.MaximumNativeComponents];
        using var precisionBuffer = new Jpeg2000LayerBuffer<Jpeg2000SamplePrecision>(initial);
        var precisions = precisionBuffer.Scratch(planes.Length);
        ReadPrecisions(source, layout, precisions, limit, token);
        for (var component = 0; component < planes.Length; component++)
        {
            planes[component] = planes[component] with { Precision = precisions[component] };
        }
    }

    /// <summary>Reads the component ranges required to hold the post-transform values of every tile.</summary>
    /// <param name="source">The complete codestream.</param>
    /// <param name="layout">The validated SIZ layout.</param>
    /// <param name="precisions">The result storage for each component.</param>
    /// <param name="limit">The highest precision the caller supports.</param>
    /// <param name="token">Cancels scanning the header scopes.</param>
    [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.AggressiveInlining)]
    internal static void ReadPrecisions(ReadOnlySpan<byte> source, in Jpeg2000HeaderLayout layout, Span<Jpeg2000SamplePrecision> precisions, int limit, CancellationToken token) =>
        ReadPrecisions(source, layout, precisions, default, limit, token);

    /// <summary>Reads post-transform ranges using either reconstructed CBD depths or coded SIZ depths.</summary>
    /// <param name="source">The complete codestream.</param>
    /// <param name="layout">The validated SIZ layout.</param>
    /// <param name="precisions">The result storage for each reconstructed component.</param>
    /// <param name="depths">The CBD depths, or default when there is no multiple component transform.</param>
    /// <param name="limit">The highest precision the caller supports.</param>
    /// <param name="token">Cancels scanning the header scopes.</param>
    internal static void ReadPrecisions(
        ReadOnlySpan<byte> source,
        in Jpeg2000HeaderLayout layout,
        Span<Jpeg2000SamplePrecision> precisions,
        Jpeg2000DecorrelationDepths depths,
        int limit,
        CancellationToken token)
    {
        const int StackOffsets = (Jpeg2000Header.MaximumNativeComponents + 1) * 2;
        Span<int> initial = stackalloc int[StackOffsets];
        using var offsetBuffer = new Jpeg2000LayerBuffer<int>(initial);
        var slots = precisions.Length + 1;
        var offsets = offsetBuffer.Scratch(slots + slots);
        var scan = new Jpeg2000NonlinearityScan(source, layout, offsets[..slots], offsets[slots..], token);
        precisions.Clear();
        while (scan.MoveNext(token, out _))
        {
            for (var component = 0; component < precisions.Length; component++)
            {
                token.ThrowIfCancellationRequested();
                var coded = depths.Count == 0 ? Jpeg2000Header.GetComponentPrecision(source, component) : depths.GetPrecision(component);
                var precision = scan.GetTransform(component).GetOutputPrecision(coded);
                precisions[component] = Cover(precisions[component], precision);
                ValidateOutput(precisions[component], limit);
            }
        }
    }

    /// <summary>Determines whether the declared output, independent of coefficient precision, requires wide samples.</summary>
    /// <param name="source">The complete codestream.</param>
    /// <param name="layout">The validated SIZ layout.</param>
    /// <param name="token">Cancels scanning marker scopes.</param>
    /// <returns>Whether the native 32-bit path's supported precision would be exceeded.</returns>
    internal static bool NeedsWideOutput(ReadOnlySpan<byte> source, in Jpeg2000HeaderLayout layout, CancellationToken token)
    {
        Span<Jpeg2000SamplePrecision> initial = stackalloc Jpeg2000SamplePrecision[Jpeg2000Header.MaximumNativeComponents];
        using var precisionBuffer = new Jpeg2000LayerBuffer<Jpeg2000SamplePrecision>(initial);
        var precisions = precisionBuffer.Scratch(layout.Components);
        ReadPrecisions(source, layout, precisions, Jpeg2000SamplePrecision.MaximumDeclaredBits, token);
        foreach (var precision in precisions)
        {
            if (precision.Bits > Jpeg2000SamplePrecision.MaximumNativeBits)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Checks that the selected output path can carry all declared values.</summary>
    /// <param name="precision">The reconstructed sample range.</param>
    /// <param name="limit">The path's maximum supported precision.</param>
    /// <exception cref="NotSupportedException">The output requires a wider path.</exception>
    internal static void ValidateOutput(Jpeg2000SamplePrecision precision, int limit)
    {
        if (precision.Bits > limit)
        {
            throw new NotSupportedException("The JPEG 2000 nonlinear output needs a wider sample range.");
        }
    }

    /// <summary>Applies each tile's effective nonlinear transforms after level shifting and reconstruction.</summary>
    /// <typeparam name="TSample">The native sample storage.</typeparam>
    /// <param name="source">The complete codestream.</param>
    /// <param name="layout">The validated SIZ layout.</param>
    /// <param name="planes">The native layout and input precision before Annex K.</param>
    /// <param name="samples">The reconstructed native samples.</param>
    /// <param name="reduction">The number of omitted finest resolutions.</param>
    /// <param name="limit">The largest output bit depth supported by the caller.</param>
    /// <param name="token">Cancels visiting tiles and applying transforms.</param>
    internal static void Apply<TSample>(
        ReadOnlySpan<byte> source,
        in Jpeg2000HeaderLayout layout,
        ReadOnlySpan<Jpeg2000ComponentPlane> planes,
        Span<TSample> samples,
        int reduction,
        int limit,
        CancellationToken token)
        where TSample : unmanaged, IBinaryInteger<TSample>
    {
        if (!layout.HasNonlinearity)
        {
            return;
        }

        const int StackOffsets = (Jpeg2000Header.MaximumNativeComponents + 1) * 2;
        Span<int> initial = stackalloc int[StackOffsets];
        using var offsetBuffer = new Jpeg2000LayerBuffer<int>(initial);
        var slots = layout.Components + 1;
        var offsets = offsetBuffer.Scratch(slots + slots);
        var scan = new Jpeg2000NonlinearityScan(source, layout, offsets[..slots], offsets[slots..], token);
        while (scan.MoveNext(token, out var tile))
        {
            var bounds = layout.Grid.GetTile(tile).Reduce(reduction);
            for (var component = 0; component < planes.Length; component++)
            {
                token.ThrowIfCancellationRequested();
                var transform = scan.GetTransform(component);
                if (!transform.IsActive)
                {
                    continue;
                }

                ValidateOutput(transform.GetOutputPrecision(planes[component].Precision), limit);
                ApplyTile(planes[component], bounds, transform, samples, token);
            }
        }
    }

    /// <summary>Finds the integer range covering two tile output ranges without rescaling their codes.</summary>
    /// <param name="previous">The range of the tiles already visited.</param>
    /// <param name="current">The current tile range.</param>
    /// <returns>The common native range.</returns>
    internal static Jpeg2000SamplePrecision Cover(Jpeg2000SamplePrecision previous, Jpeg2000SamplePrecision current)
    {
        if (previous.Bits == 0)
        {
            return current;
        }

        var signed = previous.Signed || current.Signed;
        var previousBits = previous.Bits + (signed && !previous.Signed ? 1 : 0);
        var currentBits = current.Bits + (signed && !current.Signed ? 1 : 0);
        return new(Math.Max(previousBits, currentBits), signed);
    }

    /// <summary>Converts the portion of a plane on the tile's component lattice.</summary>
    /// <typeparam name="TSample">The native sample storage.</typeparam>
    /// <param name="plane">The complete component layout and pre-transform precision.</param>
    /// <param name="bounds">The tile bounds on the reduced reference grid.</param>
    /// <param name="transform">The resolved nonlinear transform.</param>
    /// <param name="samples">The complete image samples.</param>
    /// <param name="token">Cancels conversion.</param>
    private static void ApplyTile<TSample>(in Jpeg2000ComponentPlane plane, in Jpeg2000Bounds bounds, Jpeg2000NonlinearityMarker transform, Span<TSample> samples, CancellationToken token)
        where TSample : unmanaged, IBinaryInteger<TSample>
    {
        var region = bounds.Sample(plane.HorizontalSampling, plane.VerticalSampling);
        var width = (int)(region.Right - region.Left);
        if (width == 0 || region.Top == region.Bottom)
        {
            return;
        }

        var first = plane.SampleOffset + ((int)(region.Top - plane.Top) * plane.Size.Width) + (int)(region.Left - plane.Left);
        if (width == plane.Size.Width)
        {
            transform.Apply(samples.Slice(first, (int)(region.Bottom - region.Top) * width), plane.Precision, token);
            return;
        }

        for (var row = region.Top; row < region.Bottom; row++)
        {
            token.ThrowIfCancellationRequested();
            transform.Apply(samples.Slice(first, width), plane.Precision, token);
            first += plane.Size.Width;
        }
    }
}
