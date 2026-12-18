// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Mp4;

/// <summary>Writes the fixed ISO base media headers for a self-contained video track.</summary>
internal static class Mp4VideoHeaders
{
    /// <summary>The first track and data reference indices.</summary>
    internal const int TrackIdentifier = 1;

    /// <summary>The bytes of the video media header payload.</summary>
    private const int VideoHeaderPayloadBytes = 12;

    /// <summary>The bytes of the local data reference box payload.</summary>
    private const int DataReferencePayloadBytes = 20;

    /// <summary>The bytes of a local URL box including its header.</summary>
    private const int LocalUrlBoxBytes = Mp4Boxes.HeaderSize + Mp4Boxes.FullBoxSize;

    /// <summary>The bytes of the video handler payload with an empty name.</summary>
    private const int VideoHandlerPayloadBytes = 25;

    /// <summary>The size added to a version-zero header when times are stored as 64-bit values.</summary>
    private const int WideTimeBytes = sizeof(uint) * 3;

    /// <summary>The bit position of the integer part in 16.16 fixed-point values.</summary>
    private const int IntegerShift = 16;

    /// <summary>The 16.16 fixed-point value one.</summary>
    private const uint UnitRate = 1U << IntegerShift;

    /// <summary>The 8.8 fixed-point default movie volume.</summary>
    private const ushort DefaultVolume = 0x0100;

    /// <summary>The 2.30 fixed-point value one.</summary>
    private const uint UnitPerspective = 1U << 30;

    /// <summary>The ISO-639 packed language code for an undetermined language.</summary>
    private const ushort UndeterminedLanguage = 0x55C4;

    /// <summary>The offset after the creation and modification times in a version-zero header.</summary>
    private const int NarrowDatesEnd = Mp4Boxes.FullBoxSize + sizeof(ulong);

    /// <summary>The flags for an enabled track that is part of the movie.</summary>
    private const byte EnabledInMovie = 3;

    /// <summary>Gets the complete video media header size.</summary>
    internal static ulong VideoHeaderSize => Mp4BoxOutput.Size(VideoHeaderPayloadBytes);

    /// <summary>Gets the complete data information box size.</summary>
    internal static ulong DataInformationSize => Mp4BoxOutput.Size(Mp4BoxOutput.Size(DataReferencePayloadBytes));

    /// <summary>Gets the complete video handler size.</summary>
    internal static ulong VideoHandlerSize => Mp4BoxOutput.Size(VideoHandlerPayloadBytes);

    /// <summary>Gets the complete movie header size.</summary>
    /// <param name="duration">The movie duration in clock units.</param>
    /// <returns>The narrow or wide header size.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ulong MovieHeaderSize(ulong duration) => Mp4BoxOutput.Size((uint)MoviePayloadBytes(duration));

    /// <summary>Gets the complete track header size.</summary>
    /// <param name="duration">The track duration in movie clock units.</param>
    /// <returns>The narrow or wide header size.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ulong TrackHeaderSize(ulong duration) => Mp4BoxOutput.Size((uint)TrackPayloadBytes(duration));

    /// <summary>Gets the complete media header size.</summary>
    /// <param name="duration">The media duration in track clock units.</param>
    /// <returns>The narrow or wide header size.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static ulong MediaHeaderSize(ulong duration) => Mp4BoxOutput.Size((uint)MediaPayloadBytes(duration));

    /// <summary>Writes the movie header with the same clock as the single track.</summary>
    /// <param name="destination">The output for the movie box.</param>
    /// <param name="timeScale">The number of clock units per second.</param>
    /// <param name="duration">The complete duration.</param>
    internal static void WriteMovieHeader(IBufferWriter<byte> destination, uint timeScale, ulong duration)
    {
        const int MatrixOffset = 16;
        const int NextTrackIdentifierOffset = 76;
        var payload = Mp4BoxOutput.BeginFixedBox(destination, Mp4Boxes.Mvhd, MoviePayloadBytes(duration));
        var attributes = WriteTimedFields(payload, timeScale, duration);
        BinaryPrimitives.WriteUInt32BigEndian(attributes, UnitRate);
        BinaryPrimitives.WriteUInt16BigEndian(attributes[sizeof(uint)..], DefaultVolume);
        WriteIdentityMatrix(attributes[MatrixOffset..]);
        BinaryPrimitives.WriteUInt32BigEndian(attributes[NextTrackIdentifierOffset..], TrackIdentifier + 1);
        destination.Advance(Mp4Boxes.HeaderSize + payload.Length);
    }

    /// <summary>Writes the track header with identity display transform and no audio volume.</summary>
    /// <param name="destination">The output for the track box.</param>
    /// <param name="width">The displayed width in pixels.</param>
    /// <param name="height">The displayed height in pixels.</param>
    /// <param name="duration">The track duration in movie clock units.</param>
    internal static void WriteTrackHeader(IBufferWriter<byte> destination, int width, int height, ulong duration)
    {
        const int DurationAfterTrackIdentifier = sizeof(ulong);
        const int MatrixAfterDuration = 16;
        const int MatrixBytes = sizeof(uint) * 9;
        var payload = Mp4BoxOutput.BeginFixedBox(destination, Mp4Boxes.Tkhd, TrackPayloadBytes(duration));
        var identifierOffset = VersionedOffset(payload, duration);
        payload[Mp4Boxes.FullBoxSize - 1] = EnabledInMovie;
        BinaryPrimitives.WriteUInt32BigEndian(payload[identifierOffset..], TrackIdentifier);
        var attributes = WriteDuration(payload[(identifierOffset + DurationAfterTrackIdentifier)..], duration);
        var matrix = attributes[MatrixAfterDuration..];
        WriteIdentityMatrix(matrix);
        BinaryPrimitives.WriteUInt32BigEndian(matrix[MatrixBytes..], (uint)width << IntegerShift);
        BinaryPrimitives.WriteUInt32BigEndian(matrix[(MatrixBytes + sizeof(uint))..], (uint)height << IntegerShift);
        destination.Advance(Mp4Boxes.HeaderSize + payload.Length);
    }

    /// <summary>Writes the media clock and the video handler declaration.</summary>
    /// <param name="destination">The output for the media box.</param>
    /// <param name="timeScale">The number of track clock units per second.</param>
    /// <param name="duration">The media duration in track clock units.</param>
    internal static void WriteMediaHeaders(IBufferWriter<byte> destination, uint timeScale, ulong duration)
    {
        var payload = Mp4BoxOutput.BeginFixedBox(destination, Mp4Boxes.Mdhd, MediaPayloadBytes(duration));
        var language = WriteTimedFields(payload, timeScale, duration);
        BinaryPrimitives.WriteUInt16BigEndian(language, UndeterminedLanguage);
        destination.Advance(Mp4Boxes.HeaderSize + payload.Length);

        payload = Mp4BoxOutput.BeginFixedBox(destination, Mp4Boxes.Hdlr, VideoHandlerPayloadBytes);
        "vide"u8.CopyTo(payload[(Mp4Boxes.FullBoxSize + sizeof(uint))..]);
        destination.Advance(Mp4Boxes.HeaderSize + payload.Length);
    }

    /// <summary>Writes video media information and one self-contained data reference.</summary>
    /// <param name="destination">The output for the media information box.</param>
    internal static void WriteVideoInformation(IBufferWriter<byte> destination)
    {
        var header = Mp4BoxOutput.BeginFixedBox(destination, Mp4Boxes.Type("vmhd"u8), VideoHeaderPayloadBytes);
        header[Mp4Boxes.FullBoxSize - 1] = 1;
        destination.Advance(Mp4Boxes.HeaderSize + header.Length);

        Mp4BoxOutput.WriteHeader(destination, Mp4Boxes.Type("dinf"u8), Mp4BoxOutput.Size(DataReferencePayloadBytes));
        var reference = Mp4BoxOutput.BeginFixedBox(destination, Mp4Boxes.Type("dref"u8), DataReferencePayloadBytes);
        BinaryPrimitives.WriteUInt32BigEndian(reference[Mp4Boxes.FullBoxSize..], 1);
        var localUrl = reference[(Mp4Boxes.FullBoxSize + sizeof(uint))..];
        BinaryPrimitives.WriteUInt32BigEndian(localUrl, LocalUrlBoxBytes);
        "url "u8.CopyTo(localUrl[sizeof(uint)..]);
        localUrl[^1] = 1;
        destination.Advance(Mp4Boxes.HeaderSize + reference.Length);
    }

    /// <summary>Gets the movie header payload size.</summary>
    /// <param name="duration">The movie duration.</param>
    /// <returns>The payload size.</returns>
    private static int MoviePayloadBytes(ulong duration)
    {
        const int NarrowPayloadBytes = 100;
        return NarrowPayloadBytes + (duration >= uint.MaxValue ? WideTimeBytes : 0);
    }

    /// <summary>Gets the track header payload size.</summary>
    /// <param name="duration">The track duration in movie clock units.</param>
    /// <returns>The payload size.</returns>
    private static int TrackPayloadBytes(ulong duration)
    {
        const int NarrowPayloadBytes = 84;
        return NarrowPayloadBytes + (duration >= uint.MaxValue ? WideTimeBytes : 0);
    }

    /// <summary>Gets the media header payload size.</summary>
    /// <param name="duration">The media duration.</param>
    /// <returns>The payload size.</returns>
    private static int MediaPayloadBytes(ulong duration)
    {
        const int NarrowPayloadBytes = 24;
        return NarrowPayloadBytes + (duration >= uint.MaxValue ? WideTimeBytes : 0);
    }

    /// <summary>Writes the version and shared movie or media timing fields.</summary>
    /// <param name="payload">The movie or media header payload.</param>
    /// <param name="timeScale">The number of clock units per second.</param>
    /// <param name="duration">The total duration.</param>
    /// <returns>The remainder of the box payload after the timing fields.</returns>
    private static Span<byte> WriteTimedFields(Span<byte> payload, uint timeScale, ulong duration)
    {
        var scaleOffset = VersionedOffset(payload, duration);
        BinaryPrimitives.WriteUInt32BigEndian(payload[scaleOffset..], timeScale);
        return WriteDuration(payload[(scaleOffset + sizeof(uint))..], duration);
    }

    /// <summary>Sets version one if the duration needs 64 bits and finds a field after the creation and modification times.</summary>
    /// <param name="payload">The zeroed header payload.</param>
    /// <param name="duration">The header duration.</param>
    /// <returns>The offset for the selected version.</returns>
    private static int VersionedOffset(Span<byte> payload, ulong duration)
    {
        // An all-ones duration means unknown, so it cannot represent a known length.
        if (duration < uint.MaxValue)
        {
            return NarrowDatesEnd;
        }

        payload[0] = 1;
        return NarrowDatesEnd + sizeof(ulong);
    }

    /// <summary>Writes the duration field in the width required by the chosen header version.</summary>
    /// <param name="payload">The bytes starting at the duration field.</param>
    /// <param name="duration">The duration in clock units.</param>
    /// <returns>The bytes after the duration.</returns>
    private static Span<byte> WriteDuration(Span<byte> payload, ulong duration)
    {
        if (duration < uint.MaxValue)
        {
            BinaryPrimitives.WriteUInt32BigEndian(payload, (uint)duration);
            return payload[sizeof(uint)..];
        }

        BinaryPrimitives.WriteUInt64BigEndian(payload, duration);
        return payload[sizeof(ulong)..];
    }

    /// <summary>Writes the nonzero elements of the identity matrix.</summary>
    /// <param name="matrix">The zeroed matrix payload.</param>
    private static void WriteIdentityMatrix(Span<byte> matrix)
    {
        const int Middle = sizeof(uint) * 4;
        const int End = sizeof(uint) * 8;
        BinaryPrimitives.WriteUInt32BigEndian(matrix, UnitRate);
        BinaryPrimitives.WriteUInt32BigEndian(matrix[Middle..], UnitRate);
        BinaryPrimitives.WriteUInt32BigEndian(matrix[End..], UnitPerspective);
    }
}
