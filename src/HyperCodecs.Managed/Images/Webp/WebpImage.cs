// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;

namespace HyperCodecs.Images.Webp;

/// <summary>Decodes WebP images or the first frame of an animation.</summary>
internal static class WebpImage
{
    /// <summary>Checks the RIFF form type.</summary>
    /// <param name="source">The encoded input.</param>
    /// <returns>Whether the file starts with a WebP header.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool Matches(ReadOnlySpan<byte> source) => WebpContainer.Matches(source);

    /// <summary>Reads the encoded canvas dimensions.</summary>
    /// <param name="source">The complete WebP file.</param>
    /// <param name="cancellationToken">Cancels header parsing.</param>
    /// <returns>The dimensions of the canvas.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ImageSize GetSize(ReadOnlySpan<byte> source, CancellationToken cancellationToken) =>
        WebpContainer.Read(source, cancellationToken).Canvas;

    /// <summary>Writes packed straight-alpha RGBA8 pixels.</summary>
    /// <param name="source">The complete WebP file.</param>
    /// <param name="destination">The output buffer, at least four bytes per canvas pixel.</param>
    /// <param name="cancellationToken">Cancels parsing and decoding.</param>
    /// <returns>The canvas dimensions.</returns>
    /// <exception cref="ArgumentOutOfRangeException">The output buffer does not fit the canvas.</exception>
    /// <exception cref="InvalidDataException">The container or bitstream is damaged.</exception>
    /// <exception cref="NotSupportedException">The frame uses VP8 features outside the supported profile.</exception>
    internal static ImageSize Decode(ReadOnlyMemory<byte> source, Span<byte> destination, CancellationToken cancellationToken)
    {
        var layout = WebpContainer.Read(source.Span, cancellationToken);
        var length = layout.Canvas.RedGreenBlueAlphaByteCount;
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, length, nameof(destination));

        DecodeLayout(source.Span, layout, destination[..length], cancellationToken);
        return layout.Canvas;
    }

    /// <summary>Decodes a frame within the frame rectangle.</summary>
    /// <param name="source">The full WebP input.</param>
    /// <param name="layout">The coded frame type and dimensions.</param>
    /// <param name="output">The four-byte-per-pixel frame buffer.</param>
    /// <param name="cancellationToken">Cancels decoding and sample conversion.</param>
    internal static void DecodeFrame(ReadOnlySpan<byte> source, in WebpFrameLayout layout, Span<byte> output, CancellationToken cancellationToken)
    {
        var payload = layout.Image.Payload(source);
        if (layout.Image.Type == WebpChunk.Lossy)
        {
            Vp8Decode.Decode(payload, layout.Size, output, cancellationToken);
            if (layout.Alpha.Type != 0)
            {
                WebpAlpha.Decode(layout.Alpha.Payload(source), layout.Size, output, cancellationToken);
                if (layout.Blend)
                {
                    WebpAnimation.BlendFrameOverTransparent(output, layout.Size, cancellationToken);
                }
            }

            return;
        }

        var size = layout.Size;
        var pixels = MemoryMarshal.Cast<byte, uint>(output);
        var bits = new WebpBits(payload[WebpFrameHeader.LosslessBytes..]);
        WebpTransforms.Decode(ref bits, size, pixels, cancellationToken);
        for (var y = 0; y < size.Height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var row = pixels.Slice(y * size.Width, size.Width);
            WebpAlphaRedGreenBlue.ToRedGreenBlueAlpha(row);
            WebpAnimation.BlendOverTransparent(MemoryMarshal.AsBytes(row), layout.Blend);
        }
    }

    /// <summary>Decodes a full canvas directly or composites a smaller frame.</summary>
    /// <param name="source">The full WebP input.</param>
    /// <param name="layout">The image and frame placement.</param>
    /// <param name="output">The four-byte-per-pixel canvas.</param>
    /// <param name="cancellationToken">Cancels decoding and compositing.</param>
    private static void DecodeLayout(ReadOnlySpan<byte> source, in WebpFrameLayout layout, Span<byte> output, CancellationToken cancellationToken)
    {
        if (layout.Canvas == layout.Size)
        {
            DecodeFrame(source, layout, output, cancellationToken);
            return;
        }

        var length = layout.Size.RedGreenBlueAlphaByteCount;
        var rented = ArrayPool<byte>.Shared.Rent(length);
        try
        {
            var frame = rented.AsSpan(0, length);
            DecodeFrame(source, layout with { Blend = false }, frame, cancellationToken);
            WebpAnimation.Place(frame, output, layout, cancellationToken);
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(rented);
        }
    }
}
