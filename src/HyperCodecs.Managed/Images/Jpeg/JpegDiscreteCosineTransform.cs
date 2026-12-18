// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Jpeg;

/// <summary>Decodes non-differential Huffman discrete cosine transform frames and sequential arithmetic discrete cosine transform frames.</summary>
internal static class JpegDiscreteCosineTransform
{
    /// <summary>The largest component count supported by the output.</summary>
    private const int ComponentLimit = 4;

    /// <summary>Reconstructs the frame's full-resolution component sample planes.</summary>
    /// <param name="source">The complete JPEG.</param>
    /// <param name="output">The destination for eight-bit component planes.</param>
    /// <param name="header">The validated frame header.</param>
    /// <param name="initialTables">The tables-only stream, or empty when there are no preloaded tables.</param>
    /// <param name="recoverTruncated">Whether to reconstruct samples from incomplete Huffman streams.</param>
    /// <param name="cancellationToken">Cancels entropy and inverse transform processing.</param>
    /// <exception cref="InvalidDataException">The coefficient planes exceed the maximum array length.</exception>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Decode(ReadOnlySpan<byte> source, Span<byte> output, in JpegHeader header, ReadOnlySpan<byte> initialTables, bool recoverTruncated, CancellationToken cancellationToken) =>
        DecodeFrame(new(source, initialTables, false, default), output, default, header, recoverTruncated, cancellationToken);

    /// <summary>Reconstructs a JPEG field into alternate rows of an output frame.</summary>
    /// <param name="input">The encoded frame or field and its container-specific tables and scan.</param>
    /// <param name="output">The video frame and row parity to fill.</param>
    /// <param name="header">The validated header of this field.</param>
    /// <param name="cancellationToken">Cancels entropy and inverse transform processing.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void DecodeVideo(in JpegDiscreteCosineTransformInput input, in JpegVideoOutput output, in JpegHeader header, CancellationToken cancellationToken) =>
        DecodeFrame(input, [], output, header, false, cancellationToken);

    /// <summary>Reads common JPEG coefficient data and writes it to the requested output layout.</summary>
    /// <param name="input">The original JPEG bytes and its container-specific tables and scan.</param>
    /// <param name="output">The destination for full-resolution eight-bit component planes.</param>
    /// <param name="video">The separate video planes, when writing a motion frame.</param>
    /// <param name="header">The validated frame header.</param>
    /// <param name="recoverTruncated">Whether to reconstruct samples from incomplete Huffman streams.</param>
    /// <param name="cancellationToken">Cancels entropy and inverse transform processing.</param>
    /// <exception cref="InvalidDataException">The coefficient planes exceed the maximum array length or the packet contains more than one picture.</exception>
    private static void DecodeFrame(
        in JpegDiscreteCosineTransformInput input,
        Span<byte> output,
        in JpegVideoOutput video,
        in JpegHeader header,
        bool recoverTruncated,
        CancellationToken cancellationToken)
    {
        Span<JpegComponent> components = stackalloc JpegComponent[ComponentLimit];
        components = components[..header.Components];
        var source = input.Source;
        var descriptors = source.Slice(header.ComponentsOffset, header.Components * JpegHeader.ComponentBytes);
        var layout = JpegComponent.Read(descriptors, header.Size, components, JpegDiscreteCosineTransformOrder.Side);
        if (layout.UnitCount > Array.MaxLength / JpegDiscreteCosineTransformOrder.Coefficients)
        {
            throw new InvalidDataException("JPEG coefficient storage exceeds the maximum array length.");
        }

        var length = layout.UnitCount * JpegDiscreteCosineTransformOrder.Coefficients;
        var storage = ArrayPool<int>.Shared.Rent(length);
        try
        {
            var coefficients = storage.AsSpan(0, length);
            coefficients.Clear();
            Span<ushort> quantisation = stackalloc ushort[ComponentLimit * JpegDiscreteCosineTransformOrder.Coefficients];
            quantisation.Clear();
            var frame = new JpegDiscreteCosineTransformFrame(coefficients, components, quantisation, layout, header, recoverTruncated);
            var unused = frame.Read(input, cancellationToken);
            if (video.Frame is not null && unused != 0 && source[^unused..].IndexOfAnyExcept((byte)0, byte.MaxValue) >= 0)
            {
                throw new InvalidDataException("A full-frame Motion JPEG packet contains data after its image.");
            }

            var rendering = new JpegDiscreteCosineTransformPixels(coefficients, quantisation, components, layout.Sampling, header);
            rendering.Write(output, video, cancellationToken);
        }
        finally
        {
            ArrayPool<int>.Shared.Return(storage);
        }
    }
}
