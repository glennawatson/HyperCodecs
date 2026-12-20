// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Platform.Video.AndroidMedia;

/// <summary>Unpacks byte-addressable YUV 4:2:0 output into the engine's three planes.</summary>
internal static class CopyMediaPicture
{
    /// <summary>Android COLOR_FormatYUV420Planar.</summary>
    internal const int Planar = 19;

    /// <summary>Android COLOR_FormatYUV420SemiPlanar.</summary>
    internal const int Interleaved = 21;

    /// <summary>One chroma sample covers two pixels on each axis.</summary>
    private const int Subsampling = 2;

    /// <summary>Interleaved output stores one byte for each chroma component.</summary>
    private const int PairBytes = 2;

    /// <summary>Reads the decoder's row padding, crop origin and chroma packing.</summary>
    /// <typeparam name="TApi">Android system calls.</typeparam>
    /// <param name="codec">Started decoder.</param>
    /// <returns>Current output layout.</returns>
    /// <exception cref="InvalidDataException">No format was available.</exception>
    internal static PictureLayout Layout<TApi>(MediaCodecHandle<TApi> codec)
        where TApi : IMediaCodec
    {
        var format = TApi.OutputFormat(codec);
        if (format == 0)
        {
            throw new InvalidDataException("MediaCodec returned no output format.");
        }

        try
        {
            var stride = Read<TApi>(format, "stride"u8);
            var rows = Read<TApi>(format, "slice-height"u8);
            return new(
                Read<TApi>(format, "color-format"u8),
                stride > 0 ? stride : Read<TApi>(format, "width"u8),
                rows > 0 ? rows : Read<TApi>(format, "height"u8),
                Read<TApi>(format, "crop-left"u8),
                Read<TApi>(format, "crop-top"u8));
        }
        finally
        {
            _ = TApi.DeleteFormat(format);
        }
    }

    /// <summary>Checks all offsets against the returned bytes before copying any samples.</summary>
    /// <param name="source">Picture bytes.</param>
    /// <param name="offset">Start of the decoder payload.</param>
    /// <param name="layout">Native plane layout.</param>
    /// <param name="frame">Destination picture.</param>
    /// <exception cref="InvalidDataException">The format or dimensions are invalid.</exception>
    internal static void Copy(MediaCodecBuffer source, int offset, in PictureLayout layout, VideoFrame frame)
    {
        var (format, stride, rows, left, top) = layout;
        var luma = (long)stride * rows;
        var length = (long)source.ByteLength - offset;
        if (!layout.Fits(frame) || luma > length)
        {
            throw new InvalidDataException("MediaCodec returned an unsupported YUV layout.");
        }

        var pitch = (stride + 1L) / Subsampling;
        var plane = pitch * ((rows + 1L) / Subsampling);
        var step = format == Planar ? 1 : PairBytes;
        var start = ((top / Subsampling) * pitch) + (left / Subsampling);
        var end = start + ((frame.ChromaHeight - 1L) * pitch) + frame.ChromaWidth;
        if (luma + (step == 1 ? plane + end : PairBytes * end) > length)
        {
            throw new InvalidDataException("MediaCodec returned truncated chroma planes.");
        }

        CopyPlane(source, offset + (top * stride) + left, stride, frame.Width, frame.Y);
        var blue = offset + (int)(luma + (start * step));
        if (format == Planar)
        {
            CopyPlane(source, blue, (int)pitch, frame.ChromaWidth, frame.U);
            CopyPlane(source, blue + (int)plane, (int)pitch, frame.ChromaWidth, frame.V);
        }
        else
        {
            CopyInterleaved(source, blue, (int)(pitch * step), frame);
        }
    }

    /// <summary>Reads an optional integer from a media format.</summary>
    /// <typeparam name="TApi">Android system calls.</typeparam>
    /// <param name="format">Media format.</param>
    /// <param name="key">Null-terminated UTF-8 key.</param>
    /// <returns>The value or zero.</returns>
    private static int Read<TApi>(nint format, ReadOnlySpan<byte> key)
        where TApi : IMediaCodec =>
        TApi.GetInt(format, key, out var value) != 0 ? value : 0;

    /// <summary>Copies a plane, skipping row padding and adjacent chroma samples.</summary>
    /// <param name="source">Decoder buffer.</param>
    /// <param name="offset">First visible sample.</param>
    /// <param name="stride">Bytes between rows.</param>
    /// <param name="width">Samples per row.</param>
    /// <param name="destination">Tightly packed plane.</param>
    private static void CopyPlane(MediaCodecBuffer source, int offset, int stride, int width, Span<byte> destination)
    {
        if (stride == width)
        {
            source.ReadSpan((ulong)offset, destination);
            return;
        }

        while (!destination.IsEmpty)
        {
            source.ReadSpan((ulong)offset, destination[..width]);
            destination = destination[width..];
            offset += stride;
        }
    }

    /// <summary>Separates UV samples in bounded blocks regardless of the video dimensions.</summary>
    /// <param name="source">Decoder buffer.</param>
    /// <param name="offset">First visible pair.</param>
    /// <param name="stride">Bytes between rows.</param>
    /// <param name="frame">Destination picture.</param>
    private static void CopyInterleaved(MediaCodecBuffer source, int offset, int stride, VideoFrame frame)
    {
        const int BlockBytes = 1024;
        Span<byte> block = stackalloc byte[BlockBytes];
        var blue = frame.U;
        var red = frame.V;
        var sample = 0;
        for (var row = 0; row < frame.ChromaHeight; row++)
        {
            var bytes = frame.ChromaWidth * PairBytes;
            for (var start = 0; start < bytes; start += BlockBytes)
            {
                var count = Math.Min(BlockBytes, bytes - start);
                source.ReadSpan((ulong)(offset + start), block[..count]);
                for (var index = 0; index < count; index += PairBytes)
                {
                    blue[sample] = block[index];
                    red[sample] = block[index + 1];
                    sample++;
                }
            }

            offset += stride;
        }
    }
}
