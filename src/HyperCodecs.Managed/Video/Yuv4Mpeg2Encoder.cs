// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Globalization;
using System.Text.Unicode;

namespace HyperCodecs.Video;

/// <summary>Writes YUV4MPEG2 streams from caller-owned 8-bit planes without converting or resampling them.</summary>
public static class Yuv4Mpeg2Encoder
{
    /// <summary>The capacity needed for the header including six decimal Int32 values.</summary>
    private const int HeaderCapacity = 128;

    /// <summary>The maximum write request between cancellation checks.</summary>
    private const int PlaneChunkBytes = 64 * 1024;

    /// <summary>Writes a complete stream containing one frame.</summary>
    /// <param name="format">The stream's frame layout and timing.</param>
    /// <param name="frame">The frame's tightly packed BT.601 planes.</param>
    /// <param name="destination">The writer to append to.</param>
    /// <param name="cancellationToken">Cancels writing, which may leave partial output.</param>
    /// <exception cref="ArgumentNullException">The destination is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The stream format is invalid or a plane does not have its exact length.</exception>
    public static void Encode(Yuv4Mpeg2Format format, Yuv4Mpeg2Frame frame, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        cancellationToken.ThrowIfCancellationRequested();
        var layout = Yuv4Mpeg2Geometry.GetLayout(format);
        ValidateFrame(frame, layout);
        WriteStreamHeader(format, layout, destination);
        WriteFramePayload(frame, destination, cancellationToken);
    }

    /// <summary>Starts a stream. Use <see cref="WriteFrame"/> with the same format for each frame.</summary>
    /// <param name="format">The format used by every frame in the stream.</param>
    /// <param name="destination">The writer to append to.</param>
    /// <param name="cancellationToken">Cancels writing before the header is appended.</param>
    /// <exception cref="ArgumentNullException">The destination is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The stream format is invalid.</exception>
    public static void WriteHeader(Yuv4Mpeg2Format format, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        cancellationToken.ThrowIfCancellationRequested();
        var layout = Yuv4Mpeg2Geometry.GetLayout(format);
        WriteStreamHeader(format, layout, destination);
    }

    /// <summary>Appends a frame after the stream header or the preceding frame.</summary>
    /// <param name="format">The layout declared by the stream header.</param>
    /// <param name="frame">The frame's tightly packed BT.601 planes.</param>
    /// <param name="destination">The writer that received the stream header.</param>
    /// <param name="cancellationToken">Cancels writing, which may leave a partial frame.</param>
    /// <exception cref="ArgumentNullException">The destination is null.</exception>
    /// <exception cref="ArgumentOutOfRangeException">The sample layout is invalid or a plane does not have its exact length.</exception>
    public static void WriteFrame(Yuv4Mpeg2Format format, Yuv4Mpeg2Frame frame, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(destination);
        cancellationToken.ThrowIfCancellationRequested();
        var layout = Yuv4Mpeg2Geometry.GetLayout(format);
        ValidateFrame(frame, layout);
        WriteFramePayload(frame, destination, cancellationToken);
    }

    /// <summary>Checks every plane length before writing any bytes for the frame.</summary>
    /// <param name="frame">The frame's planes.</param>
    /// <param name="layout">The exact expected lengths.</param>
    /// <exception cref="ArgumentOutOfRangeException">A plane does not have its exact length.</exception>
    private static void ValidateFrame(Yuv4Mpeg2Frame frame, in Yuv4Mpeg2Layout layout)
    {
        ArgumentOutOfRangeException.ThrowIfNotEqual(frame.Y.Length, layout.LumaLength, nameof(frame));
        ArgumentOutOfRangeException.ThrowIfNotEqual(frame.ChromaBlue.Length, layout.ChromaLength, nameof(frame));
        ArgumentOutOfRangeException.ThrowIfNotEqual(frame.ChromaRed.Length, layout.ChromaLength, nameof(frame));
        ArgumentOutOfRangeException.ThrowIfNotEqual(frame.Alpha.Length, layout.AlphaLength, nameof(frame));
    }

    /// <summary>Appends the ASCII stream header after validating both ratios.</summary>
    /// <param name="format">The stream dimensions and ratios.</param>
    /// <param name="layout">The validated chroma and interlacing tags.</param>
    /// <param name="destination">The writer to append to.</param>
    /// <exception cref="ArgumentOutOfRangeException">A ratio is not positive or unknown.</exception>
    /// <exception cref="InvalidOperationException">The header does not fit in the reserved buffer.</exception>
    private static void WriteStreamHeader(in Yuv4Mpeg2Format format, in Yuv4Mpeg2Layout layout, IBufferWriter<byte> destination)
    {
        var frameRate = format.FrameRate;
        var aspect = format.SampleAspectRatio;
        ValidateRatio(frameRate, nameof(format));
        ValidateRatio(aspect, nameof(format));

        // yuv4mpeg(5), GRAMMAR: tags use single spaces, decimal ASCII and an LF terminator.
        var header = destination.GetSpan(HeaderCapacity);
        if (!Utf8.TryWrite(
            header,
            CultureInfo.InvariantCulture,
            $"YUV4MPEG2 W{format.Width} H{format.Height} F{frameRate.Numerator}:{frameRate.Denominator} I{layout.InterlaceTag} A{aspect.Numerator}:{aspect.Denominator} C{layout.ChromaTag}\n",
            out var written))
        {
            throw new InvalidOperationException("The YUV4MPEG2 stream header exceeds the reserved space.");
        }

        destination.Advance(written);
    }

    /// <summary>Rejects ratios other than two positive terms or the unknown marker.</summary>
    /// <param name="ratio">The ratio declared in the stream header.</param>
    /// <param name="parameterName">The name of the parameter that supplied the ratio.</param>
    /// <exception cref="ArgumentOutOfRangeException">The ratio is not positive or unknown.</exception>
    private static void ValidateRatio(Yuv4Mpeg2Ratio ratio, string parameterName)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(ratio.Numerator, parameterName);
        ArgumentOutOfRangeException.ThrowIfNegative(ratio.Denominator, parameterName);
        ArgumentOutOfRangeException.ThrowIfNotEqual(ratio.Numerator == 0, ratio.Denominator == 0, parameterName);
    }

    /// <summary>Writes the frame marker followed by complete planes in wire order.</summary>
    /// <param name="frame">The validated planes.</param>
    /// <param name="destination">The writer to append to.</param>
    /// <param name="cancellationToken">Cancels writing between bounded plane chunks.</param>
    private static void WriteFramePayload(Yuv4Mpeg2Frame frame, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        // yuv4mpeg(5), GRAMMAR and NOTES ON IMAGE DATA: Y, Cb, Cr, then optional alpha.
        cancellationToken.ThrowIfCancellationRequested();
        destination.Write("FRAME\n"u8);
        WritePlane(frame.Y, destination, cancellationToken);
        WritePlane(frame.ChromaBlue, destination, cancellationToken);
        WritePlane(frame.ChromaRed, destination, cancellationToken);
        WritePlane(frame.Alpha, destination, cancellationToken);
    }

    /// <summary>Copies an unchanged plane with bounded destination requests.</summary>
    /// <param name="plane">The plane to copy.</param>
    /// <param name="destination">The writer to append to.</param>
    /// <param name="cancellationToken">Cancels writing between chunks.</param>
    private static void WritePlane(ReadOnlySpan<byte> plane, IBufferWriter<byte> destination, CancellationToken cancellationToken)
    {
        while (!plane.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var length = Math.Min(plane.Length, PlaneChunkBytes);

            // The runtime's bulk copy uses the available vector width without a separate conversion pass.
            plane[..length].CopyTo(destination.GetSpan(length));
            destination.Advance(length);
            plane = plane[length..];
        }
    }
}
