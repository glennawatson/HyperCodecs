// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video.ScreenVideo;

namespace HyperCodecs.Tests;

/// <summary>Creates Screen Video decoders and feeds them hand-built packets.</summary>
internal static class ScreenVideoDecoding
{
    /// <summary>The bytes of one blue, green and red pixel.</summary>
    private const int PixelBytes = 3;

    /// <summary>The offset of the green byte in a pixel.</summary>
    private const int GreenOffset = 1;

    /// <summary>The offset of the red byte in a pixel.</summary>
    private const int RedOffset = 2;

    /// <summary>Makes a decoder for a track that gives no size.</summary>
    /// <param name="codec">The Screen Video codec.</param>
    /// <returns>The decoder.</returns>
    /// <exception cref="InvalidOperationException">The library gave no Screen Video decoder.</exception>
    internal static ScreenVideoDecoder Create(MediaCodec codec) =>
        VideoDecoders.Create(new(0, MediaTrackKind.Video, codec, 0, 0, 0, 0, 0, default)) as ScreenVideoDecoder
        ?? throw new InvalidOperationException("The library gave no Screen Video decoder.");

    /// <summary>Decodes one packet and gives its picture.</summary>
    /// <param name="decoder">The decoder.</param>
    /// <param name="bytes">The packet's bytes.</param>
    /// <param name="isKey">Whether the packet is a key packet.</param>
    /// <returns>The picture.</returns>
    internal static VideoFrame Decode(ScreenVideoDecoder decoder, byte[] bytes, bool isKey)
    {
        var frames = new List<VideoFrame>();
        decoder.Decode(Packet(bytes, isKey), frames);
        return frames.Single();
    }

    /// <summary>Wraps bytes in a packet.</summary>
    /// <param name="bytes">The packet's bytes.</param>
    /// <param name="isKey">Whether the packet is a key packet.</param>
    /// <returns>The packet.</returns>
    internal static MediaPacket Packet(byte[] bytes, bool isKey)
    {
        var packet = new MediaPacket();
        bytes.CopyTo(packet.Begin(0, bytes.Length, 0, 0, isKey));
        return packet;
    }

    /// <summary>Reads a pixel of the last decoded picture.</summary>
    /// <param name="decoder">The decoder.</param>
    /// <param name="width">The picture's width.</param>
    /// <param name="x">The column, counted from the left.</param>
    /// <param name="y">The row, counted from the top.</param>
    /// <returns>The pixel.</returns>
    internal static BlueGreenRedPixel PixelAt(ScreenVideoDecoder decoder, int width, int x, int y)
    {
        var pixels = decoder.Pixels;
        var offset = ((y * width) + x) * PixelBytes;
        return new(pixels[offset], pixels[offset + GreenOffset], pixels[offset + RedOffset]);
    }

    /// <summary>Turns the pixels of one block, stored bottom line first, into a picture's pixels, top line first.</summary>
    /// <param name="pixels">The blue, green and red bytes of the block, bottom line first.</param>
    /// <param name="width">The block's width in pixels.</param>
    /// <returns>The same pixels with the lines in the opposite order.</returns>
    internal static byte[] TopLineFirst(byte[] pixels, int width)
    {
        var lineBytes = width * PixelBytes;
        var lines = pixels.Length / lineBytes;
        var result = new byte[pixels.Length];
        for (var line = 0; line < lines; line++)
        {
            pixels.AsSpan(line * lineBytes, lineBytes).CopyTo(result.AsSpan((lines - 1 - line) * lineBytes));
        }

        return result;
    }

    /// <summary>One pixel as blue, green and red.</summary>
    /// <param name="Blue">The blue byte.</param>
    /// <param name="Green">The green byte.</param>
    /// <param name="Red">The red byte.</param>
    internal readonly record struct BlueGreenRedPixel(byte Blue, byte Green, byte Red);
}
