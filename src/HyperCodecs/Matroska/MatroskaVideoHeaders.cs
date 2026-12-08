// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;

namespace HyperCodecs.Matroska;

/// <summary>Writes the document and one video track's metadata before the first Cluster (RFC 9559, §§5 and 6).</summary>
internal static class MatroskaVideoHeaders
{
    /// <summary>The default nanoseconds per Segment tick (RFC 9559, §5.1.2.9).</summary>
    private const ulong TimestampScale = 1_000_000;

    /// <summary>The EBML identifier of the muxing application.</summary>
    private const uint MuxingApplicationIdentifier = 0x4D80;

    /// <summary>The EBML identifier of the writing application.</summary>
    private const uint WritingApplicationIdentifier = 0x5741;

    /// <summary>The EBML identifier of the track's unique identifier.</summary>
    private const uint TrackUidIdentifier = 0x73C5;

    /// <summary>The EBML identifier of the track's lacing permission.</summary>
    private const uint FlagLacingIdentifier = 0x9C;

    /// <summary>The one track's number and identifier within the document.</summary>
    private const uint TrackNumber = 1;

    /// <summary>The TrackType value for video.</summary>
    private const uint VideoType = 1;

    /// <summary>Gets the library identifier stored in the required application elements.</summary>
    private static ReadOnlySpan<byte> ApplicationName => "HyperCodecs"u8;

    /// <summary>Gets the fixed EBML header with Matroska DocType and minimum read version 2 for SimpleBlock.</summary>
    private static ReadOnlySpan<byte> DocumentHeader =>
    [
        0x1A, 0x45, 0xDF, 0xA3, 0xA3,
        0x42, 0x86, 0x81, 0x01,
        0x42, 0xF7, 0x81, 0x01,
        0x42, 0xF2, 0x81, 0x04,
        0x42, 0xF3, 0x81, 0x08,
        0x42, 0x82, 0x88, (byte)'m', (byte)'a', (byte)'t', (byte)'r', (byte)'o', (byte)'s', (byte)'k', (byte)'a',
        0x42, 0x87, 0x81, 0x02,
        0x42, 0x85, 0x81, 0x02,
    ];

    /// <summary>Gets the length of the Segment metadata before the Clusters.</summary>
    /// <param name="track">The validated track properties.</param>
    /// <param name="codecIdentifierLength">The length of the serialized codec ID.</param>
    /// <param name="frameNanoseconds">The default duration, or zero when not set.</param>
    /// <returns>The total length of the Info and Tracks elements.</returns>
    internal static ulong Measure(in MatroskaVideoTrack track, int codecIdentifierLength, ulong frameNanoseconds) =>
        EbmlOutput.ElementLength(MatroskaIdentifiers.Information, InformationSize(frameNanoseconds != 0))
        + EbmlOutput.ElementLength(MatroskaIdentifiers.Tracks, EbmlOutput.ElementLength(MatroskaIdentifiers.TrackEntry, TrackSize(in track, codecIdentifierLength, frameNanoseconds)));

    /// <summary>Appends the EBML and Segment headers, followed by Info and Tracks.</summary>
    /// <param name="destination">The output for the prefix of the document.</param>
    /// <param name="track">The validated track properties.</param>
    /// <param name="codecIdentifier">The ASCII CodecID from the Matroska mapping.</param>
    /// <param name="layout">The complete Segment size and its duration values.</param>
    /// <param name="cancellationToken">Cancels while writing the metadata.</param>
    internal static void Write(
        IBufferWriter<byte> destination,
        in MatroskaVideoTrack track,
        ReadOnlySpan<byte> codecIdentifier,
        in MatroskaVideoSegmentSize layout,
        CancellationToken cancellationToken)
    {
        EbmlOutput.WritePayload(destination, DocumentHeader, cancellationToken);
        EbmlOutput.WriteHeader(destination, MatroskaIdentifiers.Segment, layout.PayloadLength);
        WriteInformation(destination, layout.Duration, cancellationToken);
        WriteTrack(destination, in track, codecIdentifier, layout.FrameNanoseconds, cancellationToken);
    }

    /// <summary>Appends the Info element (RFC 9559, §5.1.2).</summary>
    /// <param name="destination">The output for the complete Info element.</param>
    /// <param name="duration">The Segment duration in milliseconds, or zero when not known.</param>
    /// <param name="cancellationToken">Cancels the application-name copies.</param>
    private static void WriteInformation(IBufferWriter<byte> destination, double duration, CancellationToken cancellationToken)
    {
        EbmlOutput.WriteHeader(destination, MatroskaIdentifiers.Information, InformationSize(duration != 0));
        EbmlOutput.WriteUnsigned(destination, MatroskaIdentifiers.TimestampScale, TimestampScale);
        if (duration != 0)
        {
            EbmlOutput.WriteFloat(destination, MatroskaIdentifiers.Duration, duration);
        }

        WriteBytes(destination, MuxingApplicationIdentifier, ApplicationName, cancellationToken);
        WriteBytes(destination, WritingApplicationIdentifier, ApplicationName, cancellationToken);
    }

    /// <summary>Appends one TrackEntry and its Video child (RFC 9559, §5.1.4).</summary>
    /// <param name="destination">The output for the complete Tracks element.</param>
    /// <param name="track">The validated track properties.</param>
    /// <param name="codecIdentifier">The ASCII CodecID from the Matroska mapping.</param>
    /// <param name="frameNanoseconds">The default duration, or zero when not set.</param>
    /// <param name="cancellationToken">Cancels while copying codec initialization data.</param>
    private static void WriteTrack(IBufferWriter<byte> destination, in MatroskaVideoTrack track, ReadOnlySpan<byte> codecIdentifier, ulong frameNanoseconds, CancellationToken cancellationToken)
    {
        var entrySize = TrackSize(in track, codecIdentifier.Length, frameNanoseconds);
        EbmlOutput.WriteHeader(destination, MatroskaIdentifiers.Tracks, EbmlOutput.ElementLength(MatroskaIdentifiers.TrackEntry, entrySize));
        EbmlOutput.WriteHeader(destination, MatroskaIdentifiers.TrackEntry, entrySize);
        EbmlOutput.WriteUnsigned(destination, MatroskaIdentifiers.TrackNumber, TrackNumber);
        EbmlOutput.WriteUnsigned(destination, TrackUidIdentifier, TrackNumber);
        EbmlOutput.WriteUnsigned(destination, MatroskaIdentifiers.TrackType, VideoType);
        EbmlOutput.WriteUnsigned(destination, FlagLacingIdentifier, 0);
        WriteBytes(destination, MatroskaIdentifiers.CodecIdentifier, codecIdentifier, cancellationToken);
        if (!track.CodecPrivate.IsEmpty)
        {
            WriteBytes(destination, MatroskaIdentifiers.CodecPrivate, track.CodecPrivate.Span, cancellationToken);
        }

        if (frameNanoseconds != 0)
        {
            EbmlOutput.WriteUnsigned(destination, MatroskaIdentifiers.DefaultDuration, frameNanoseconds);
        }

        EbmlOutput.WriteHeader(destination, MatroskaIdentifiers.Video, VideoSize(in track));
        EbmlOutput.WriteUnsigned(destination, MatroskaIdentifiers.PixelWidth, (ulong)track.Width);
        EbmlOutput.WriteUnsigned(destination, MatroskaIdentifiers.PixelHeight, (ulong)track.Height);
    }

    /// <summary>Measures the Info payload.</summary>
    /// <param name="hasDuration">Whether to include the Segment duration.</param>
    /// <returns>The Info payload length in bytes.</returns>
    private static ulong InformationSize(bool hasDuration) =>
        EbmlOutput.UnsignedLength(MatroskaIdentifiers.TimestampScale, TimestampScale)
        + EbmlOutput.ElementLength(MuxingApplicationIdentifier, (ulong)ApplicationName.Length)
        + EbmlOutput.ElementLength(WritingApplicationIdentifier, (ulong)ApplicationName.Length)
        + (hasDuration ? EbmlOutput.ElementLength(MatroskaIdentifiers.Duration, sizeof(double)) : 0);

    /// <summary>Measures the TrackEntry payload.</summary>
    /// <param name="track">The validated track properties.</param>
    /// <param name="codecIdentifierLength">The ASCII byte count of the CodecID.</param>
    /// <param name="frameNanoseconds">The default duration, or zero when not set.</param>
    /// <returns>The TrackEntry payload length in bytes.</returns>
    private static ulong TrackSize(in MatroskaVideoTrack track, int codecIdentifierLength, ulong frameNanoseconds) =>
        EbmlOutput.UnsignedLength(MatroskaIdentifiers.TrackNumber, TrackNumber)
        + EbmlOutput.UnsignedLength(TrackUidIdentifier, TrackNumber)
        + EbmlOutput.UnsignedLength(MatroskaIdentifiers.TrackType, VideoType)
        + EbmlOutput.UnsignedLength(FlagLacingIdentifier, 0)
        + EbmlOutput.ElementLength(MatroskaIdentifiers.CodecIdentifier, (ulong)codecIdentifierLength)
        + EbmlOutput.ElementLength(MatroskaIdentifiers.Video, VideoSize(in track))
        + (track.CodecPrivate.IsEmpty ? 0 : EbmlOutput.ElementLength(MatroskaIdentifiers.CodecPrivate, (ulong)track.CodecPrivate.Length))
        + (frameNanoseconds == 0 ? 0 : EbmlOutput.UnsignedLength(MatroskaIdentifiers.DefaultDuration, frameNanoseconds));

    /// <summary>Measures the Video payload for the coded dimensions.</summary>
    /// <param name="track">The validated track properties.</param>
    /// <returns>The Video payload length in bytes.</returns>
    private static ulong VideoSize(in MatroskaVideoTrack track) =>
        EbmlOutput.UnsignedLength(MatroskaIdentifiers.PixelWidth, (ulong)track.Width)
        + EbmlOutput.UnsignedLength(MatroskaIdentifiers.PixelHeight, (ulong)track.Height);

    /// <summary>Appends a binary or string element with a known length.</summary>
    /// <param name="destination">The output for the complete element.</param>
    /// <param name="identifier">The wire-form EBML identifier.</param>
    /// <param name="bytes">The payload bytes without padding.</param>
    /// <param name="cancellationToken">Cancels copying the payload.</param>
    private static void WriteBytes(IBufferWriter<byte> destination, uint identifier, ReadOnlySpan<byte> bytes, CancellationToken cancellationToken)
    {
        EbmlOutput.WriteHeader(destination, identifier, (ulong)bytes.Length);
        EbmlOutput.WritePayload(destination, bytes, cancellationToken);
    }
}
