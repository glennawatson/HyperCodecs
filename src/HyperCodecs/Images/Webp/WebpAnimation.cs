// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Webp;

/// <summary>Reads animation frame rectangles and places the first displayed image on its canvas.</summary>
internal static class WebpAnimation
{
    /// <summary>The background color and loop fields in the ANIM header.</summary>
    private const int AnimationBytes = sizeof(uint) + sizeof(ushort);

    /// <summary>The byte count of the fixed ANMF header.</summary>
    private const int FrameHeaderBytes = 16;

    /// <summary>The bit that disables blending when set.</summary>
    private const int NoBlend = 0x02;

    /// <summary>The duration field in an ANMF header.</summary>
    private const int DurationOffset = 12;

    /// <summary>The shift for coordinates stored in units of two pixels.</summary>
    private const int CoordinateShift = 1;

    /// <summary>The byte offset of the frame width.</summary>
    private const int WidthOffset = 6;

    /// <summary>The byte offset of the frame height.</summary>
    private const int HeightOffset = 9;

    /// <summary>The alpha component offset within a packed RGBA pixel.</summary>
    private const int AlphaOffset = ImageSize.PixelBytes - 1;

    /// <summary>Validates animation framing and returns its first frame.</summary>
    /// <param name="data">The bounded RIFF form.</param>
    /// <param name="position">The first chunk after the extended header.</param>
    /// <param name="canvas">The outer canvas dimensions.</param>
    /// <param name="cancellationToken">Cancels animation traversal.</param>
    /// <returns>The first canvas frame.</returns>
    /// <exception cref="InvalidDataException">The animation has no valid header or frames.</exception>
    internal static WebpFrameLayout Read(ReadOnlySpan<byte> data, int position, ImageSize canvas, CancellationToken cancellationToken)
    {
        var animation = ReadInformation(data, position, canvas, cancellationToken);
        position = animation.Start;
        var first = default(WebpFrameLayout);
        while (TryRead(data, ref position, canvas, cancellationToken, out var frame))
        {
            if (first.Image.Type == 0)
            {
                first = frame.Layout;
            }
        }

        return first.Image.Type != 0 ? first : throw new InvalidDataException("WebP animation has no frames.");
    }

    /// <summary>Finds the global animation controls before any image frame (RFC 9649 §2.7.1.1).</summary>
    /// <param name="data">The bounded WebP form.</param>
    /// <param name="position">The first chunk after VP8X.</param>
    /// <param name="canvas">The logical screen dimensions.</param>
    /// <param name="token">Cancels scanning.</param>
    /// <returns>The controls and the offset of the remaining chunks.</returns>
    /// <exception cref="InvalidDataException">The required animation header is missing or truncated.</exception>
    internal static WebpAnimationInformation ReadInformation(ReadOnlySpan<byte> data, int position, ImageSize canvas, CancellationToken token)
    {
        while (position < data.Length)
        {
            token.ThrowIfCancellationRequested();
            var chunk = WebpChunk.Read(data, ref position);
            if (chunk.Type == WebpChunk.Frame)
            {
                break;
            }

            if (chunk.Type != WebpChunk.Animation)
            {
                continue;
            }

            if (chunk.Length < AnimationBytes)
            {
                throw new InvalidDataException("Truncated WebP animation controls.");
            }

            var payload = chunk.Payload(data);
            return new(canvas, position, BackgroundRedGreenBlueAlpha(payload));
        }

        throw new InvalidDataException("WebP animation controls must precede the frames.");
    }

    /// <summary>Reads the next ANMF rectangle and its display operations.</summary>
    /// <param name="data">The bounded WebP form.</param>
    /// <param name="position">The current chunk boundary, advanced past the returned frame.</param>
    /// <param name="canvas">The logical screen dimensions.</param>
    /// <param name="token">Cancels scanning.</param>
    /// <param name="packet">The next frame when present.</param>
    /// <returns>Whether a frame was read.</returns>
    /// <exception cref="InvalidDataException">The global animation header repeats.</exception>
    internal static bool TryRead(ReadOnlySpan<byte> data, ref int position, ImageSize canvas, CancellationToken token, out WebpAnimationPacket packet)
    {
        while (position < data.Length)
        {
            token.ThrowIfCancellationRequested();
            var start = position;
            var chunk = WebpChunk.Read(data, ref position);
            if (chunk.Type == WebpChunk.Frame)
            {
                packet = ReadFrame(data, chunk, canvas, start, token);
                return true;
            }

            if (chunk.Type == WebpChunk.Animation)
            {
                throw new InvalidDataException("Duplicate WebP animation controls.");
            }
        }

        packet = default;
        return false;
    }

    /// <summary>Places an RGBA frame over a transparent canvas.</summary>
    /// <param name="source">The decoded frame pixels.</param>
    /// <param name="canvas">The caller's canvas.</param>
    /// <param name="frame">The validated frame layout.</param>
    /// <param name="cancellationToken">Cancels compositing.</param>
    internal static void Place(ReadOnlySpan<byte> source, Span<byte> canvas, in WebpFrameLayout frame, CancellationToken cancellationToken)
    {
        canvas.Clear();
        var sourceStride = frame.Size.Width * ImageSize.PixelBytes;
        var canvasStride = frame.Canvas.Width * ImageSize.PixelBytes;
        var x = frame.X * ImageSize.PixelBytes;
        for (var y = 0; y < frame.Size.Height; y++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var destination = canvas.Slice(((frame.Y + y) * canvasStride) + x, sourceStride);
            source.Slice(y * sourceStride, sourceStride).CopyTo(destination);
            BlendOverTransparent(destination, frame.Blend);
        }
    }

    /// <summary>Applies straight-alpha blending over transparent black.</summary>
    /// <param name="pixels">The source pixels, already placed at their canvas positions.</param>
    /// <param name="blend">Whether to blend rather than replace the destination.</param>
    internal static void BlendOverTransparent(Span<byte> pixels, bool blend)
    {
        if (blend)
        {
            for (var position = 0; position < pixels.Length; position += ImageSize.PixelBytes)
            {
                if (pixels[position + AlphaOffset] == 0)
                {
                    pixels.Slice(position, ImageSize.PixelBytes).Clear();
                }
            }
        }
    }

    /// <summary>Blends a full frame over transparent black, cancelling between rows.</summary>
    /// <param name="pixels">The RGBA frame.</param>
    /// <param name="size">The frame dimensions.</param>
    /// <param name="cancellationToken">Cancels processing.</param>
    internal static void BlendFrameOverTransparent(Span<byte> pixels, ImageSize size, CancellationToken cancellationToken)
    {
        var stride = size.Width * ImageSize.PixelBytes;
        for (var row = 0; row < size.Height; row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            BlendOverTransparent(pixels.Slice(row * stride, stride), blend: true);
        }
    }

    /// <summary>Reads a frame rectangle and validates the coded image against it.</summary>
    /// <param name="data">The bounded RIFF form.</param>
    /// <param name="chunk">The frame chunk.</param>
    /// <param name="canvas">The output canvas.</param>
    /// <param name="start">The frame's outer chunk offset.</param>
    /// <param name="cancellationToken">Cancels traversal of the frame's subchunks.</param>
    /// <returns>The frame layout.</returns>
    /// <exception cref="InvalidDataException">The frame header or rectangle is invalid.</exception>
    private static WebpAnimationPacket ReadFrame(
        ReadOnlySpan<byte> data,
        WebpChunk chunk,
        ImageSize canvas,
        int start,
        CancellationToken cancellationToken)
    {
        if (chunk.Length < FrameHeaderBytes)
        {
            throw new InvalidDataException("Invalid WebP animation frame header.");
        }

        var payload = chunk.Payload(data);
        var x = WebpContainer.ReadUInt24(payload) << CoordinateShift;
        var y = WebpContainer.ReadUInt24(payload[WebpContainer.DimensionBytes..]) << CoordinateShift;
        var width = WebpContainer.ReadUInt24(payload[WidthOffset..]) + 1;
        var height = WebpContainer.ReadUInt24(payload[HeightOffset..]) + 1;
        if (width > canvas.Width - x || height > canvas.Height - y)
        {
            throw new InvalidDataException("WebP frame lies outside its canvas.");
        }

        var image = WebpContainer.ReadImage(data[..(chunk.Offset + chunk.Length)], chunk.Offset + FrameHeaderBytes, default, out var alpha, cancellationToken);
        var dimensions = WebpFrameHeader.Read(image, data);
        if (dimensions.Width != width || dimensions.Height != height)
        {
            throw new InvalidDataException("WebP animation rectangle and image dimensions differ.");
        }

        var flags = payload[FrameHeaderBytes - 1];
        var layout = new WebpFrameLayout(canvas, dimensions, image, x, y, (flags & NoBlend) == 0, alpha);
        return new(layout, start, WebpContainer.ReadUInt24(payload[DurationOffset..]), (flags & 1) != 0);
    }

    /// <summary>Reads the ANIM colour in native RGBA byte order for filling the canvas.</summary>
    /// <param name="blueGreenRedAlpha">The first four bytes of ANIM.</param>
    /// <returns>The RGBA word.</returns>
    private static uint BackgroundRedGreenBlueAlpha(ReadOnlySpan<byte> blueGreenRedAlpha)
    {
        const int GreenShift = 8;
        const int BlueShift = 16;
        const int AlphaShift = 24;
        var redGreenBlueAlpha = blueGreenRedAlpha[sizeof(ushort)]
            | ((uint)blueGreenRedAlpha[1] << GreenShift)
            | ((uint)blueGreenRedAlpha[0] << BlueShift)
            | ((uint)blueGreenRedAlpha[AlphaOffset] << AlphaShift);
        return NativeWords.Reorder(redGreenBlueAlpha);
    }
}
