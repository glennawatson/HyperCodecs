// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Images.Jpeg;

/// <summary>Decodes a non-differential, Huffman-coded lossless JPEG frame (SOF3).</summary>
internal static class JpegLossless
{
    /// <summary>The most component planes representable by the packed output.</summary>
    private const int ComponentLimit = 4;

    /// <summary>Writes unsigned lossless JPEG samples in pixel order without colour conversion or depth reduction.</summary>
    /// <param name="source">The complete, non-subsampled Huffman lossless JPEG.</param>
    /// <param name="output">The full interleaved output, with components in frame order.</param>
    /// <param name="cancellationToken">Cancels scan decoding and output.</param>
    /// <returns>The frame dimensions before counting components.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The output cannot hold all interleaved samples.</exception>
    /// <exception cref="NotSupportedException">The frame does not use the non-differential lossless Huffman process.</exception>
    internal static ImageSize DecodeRaw(ReadOnlySpan<byte> source, Span<ushort> output, CancellationToken cancellationToken)
    {
        var header = JpegHeader.Read(source, sizeOnly: false, cancellationToken);
        if (header.Process != JpegMarker.StartOfFrame3)
        {
            throw new NotSupportedException("Raw JPEG samples require a Huffman lossless frame.");
        }

        var length = (long)header.Size.Width * header.Size.Height * header.Components;
        ArgumentOutOfRangeException.ThrowIfLessThan((long)output.Length, length, nameof(output));
        output = output[..(int)length];
        Span<JpegComponent> components = stackalloc JpegComponent[ComponentLimit];
        components = components[..header.Components];
        var descriptors = source.Slice(header.ComponentsOffset, header.Components * JpegHeader.ComponentBytes);
        var layout = JpegComponent.Read(descriptors, header.Size, components, 1);
        ValidateRawLayout(components);
        Span<int> transforms = stackalloc int[ComponentLimit];
        var rented = ArrayPool<ushort>.Shared.Rent(layout.UnitCount);
        try
        {
            var samples = rented.AsSpan(0, layout.UnitCount);
            new JpegLosslessFrame(components, transforms, layout, header.Precision).Read(source, samples, header.DnlMarkerEnd, [], cancellationToken);
            CopyRaw(samples, output, components, transforms, header, cancellationToken);
            return header.Size;
        }
        finally
        {
            ArrayPool<ushort>.Shared.Return(rented);
        }
    }

    /// <summary>Reconstructs and expands the lossless component planes.</summary>
    /// <param name="source">The complete JPEG.</param>
    /// <param name="output">The destination for eight-bit component planes.</param>
    /// <param name="header">The validated frame header.</param>
    /// <param name="initialTables">The tables-only stream, or empty when there are no preloaded tables.</param>
    /// <param name="cancellationToken">Cancels decoding and expansion.</param>
    internal static void Decode(ReadOnlySpan<byte> source, Span<byte> output, in JpegHeader header, ReadOnlySpan<byte> initialTables, CancellationToken cancellationToken)
    {
        Span<JpegComponent> components = stackalloc JpegComponent[ComponentLimit];
        components = components[..header.Components];
        var descriptors = source.Slice(header.ComponentsOffset, header.Components * JpegHeader.ComponentBytes);
        var layout = JpegComponent.Read(descriptors, header.Size, components, 1);
        Span<int> transforms = stackalloc int[ComponentLimit];
        var rented = ArrayPool<ushort>.Shared.Rent(layout.UnitCount);
        try
        {
            var samples = rented.AsSpan(0, layout.UnitCount);
            var scans = new JpegLosslessFrame(components, transforms, layout, header.Precision);
            scans.Read(source, samples, header.DnlMarkerEnd, initialTables, cancellationToken);
            Expand(samples, output, header, scans, cancellationToken);
        }
        finally
        {
            ArrayPool<ushort>.Shared.Return(rented);
        }
    }

    /// <summary>Requires one sample for every component of every output pixel.</summary>
    /// <param name="components">The frame's sample planes.</param>
    /// <exception cref="NotSupportedException">The frame contains subsampled components.</exception>
    private static void ValidateRawLayout(ReadOnlySpan<JpegComponent> components)
    {
        foreach (ref readonly var component in components)
        {
            if (component.Sampling != components[0].Sampling)
            {
                throw new NotSupportedException("Raw JPEG output does not expand subsampled components.");
            }
        }
    }

    /// <summary>Copies the pixels in frame component order, restoring the point transform.</summary>
    /// <param name="samples">The reconstructed sample planes.</param>
    /// <param name="output">The interleaved output.</param>
    /// <param name="components">The component layouts.</param>
    /// <param name="transforms">The point transform for each component.</param>
    /// <param name="header">The original image size and precision.</param>
    /// <param name="cancellationToken">Cancels row output.</param>
    private static void CopyRaw(
        ReadOnlySpan<ushort> samples,
        Span<ushort> output,
        ReadOnlySpan<JpegComponent> components,
        ReadOnlySpan<int> transforms,
        in JpegHeader header,
        CancellationToken cancellationToken)
    {
        var maximum = (1 << header.Precision) - 1;
        for (var y = 0; y < header.Size.Height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (var index = 0; index < components.Length; index++)
            {
                ref readonly var component = ref components[index];
                var sourceRow = samples.Slice(component.Offset + (y * component.Stride), header.Size.Width);
                var targetRow = output[((y * header.Size.Width * components.Length) + index)..];
                JpegLosslessPixels.CopyRaw(sourceRow, targetRow, components.Length, transforms[index], maximum);
            }
        }
    }

    /// <summary>Expands each component plane to the image dimensions while applying its point transform.</summary>
    /// <param name="samples">The reconstructed sample planes.</param>
    /// <param name="output">The full-size component planes.</param>
    /// <param name="header">The frame size and original precision.</param>
    /// <param name="frame">The sample plane geometry and point transforms.</param>
    /// <param name="cancellationToken">Cancels the expansion.</param>
    private static void Expand(
        ReadOnlySpan<ushort> samples,
        Span<byte> output,
        in JpegHeader header,
        JpegLosslessFrame frame,
        CancellationToken cancellationToken)
    {
        var planeLength = header.Size.Width * header.Size.Height;
        for (var index = 0; index < header.Components; index++)
        {
            var component = frame.Components[index];
            var transform = frame.Transforms[index];
            var target = output.Slice(index * planeLength, planeLength);
            var sampling = new JpegLosslessScale(component.Sampling, frame.Layout.Sampling, transform, (1 << header.Precision) - 1);
            JpegLosslessPixels.Expand(samples[component.Offset..], target, component.Stride, header.Size, sampling, cancellationToken);
        }
    }
}
