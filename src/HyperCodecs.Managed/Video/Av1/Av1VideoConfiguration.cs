// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Images.Avif;

namespace HyperCodecs.Video.Av1;

/// <summary>Reads the AV1 ISO Base Media File Format binding's codec configuration record.</summary>
internal static class Av1VideoConfiguration
{
    /// <summary>The maximum dimension of a supported single superblock.</summary>
    private const int MaximumDimension = 128;

    /// <summary>Reads the optional out-of-band sequence for a supported track.</summary>
    /// <param name="track">The requested video track.</param>
    /// <param name="sequence">Receives a sequence when one is present in the codec record.</param>
    /// <returns>Whether the track can be opened by this decoder.</returns>
    /// <exception cref="InvalidDataException">The codec configuration is malformed.</exception>
    internal static bool TryRead(MediaTrack track, out Av1VideoSequence? sequence)
    {
        sequence = null;
        var size = new ImageSize(track.Width, track.Height);
        if (track.Kind != MediaTrackKind.Video || track.Codec != MediaCodec.Av1 || !SupportedSize(size))
        {
            return false;
        }

        if (track.Configuration.IsEmpty)
        {
            return true;
        }

        try
        {
            sequence = ReadRecord(track.Configuration.Span, size, CancellationToken.None);
            return true;
        }
        catch (NotSupportedException)
        {
            return false;
        }
    }

    /// <summary>Checks whether the fixed track fits the decoding tools selected by a sequence.</summary>
    /// <param name="sequence">The decoded sequence header.</param>
    /// <param name="size">The track size.</param>
    /// <exception cref="NotSupportedException">The track cannot be represented by one supported AV1 block.</exception>
    internal static void CheckSequence(in Av1VideoSequence sequence, ImageSize size)
    {
        if (size.Width > sequence.Size.Width || size.Height > sequence.Size.Height
            || Av1StillBlock.GetSquareBlockSize(Av1StillBlock.Pad(size)) > sequence.Superblock)
        {
            throw new NotSupportedException("The AV1 sequence cannot represent the requested single-block track dimensions.");
        }
    }

    /// <summary>Tests whether the cropped track can occupy one square coding block.</summary>
    /// <param name="size">The track dimensions.</param>
    /// <returns>Whether the dimensions fit.</returns>
    private static bool SupportedSize(ImageSize size) =>
        size.Width is > 0 and <= MaximumDimension && size.Height is > 0 and <= MaximumDimension
        && Av1StillBlock.GetSquareBlockSize(Av1StillBlock.Pad(size)) != 0;

    /// <summary>Reads the fixed record fields followed by optional configuration OBUs.</summary>
    /// <param name="data">The complete codec record.</param>
    /// <param name="size">The fixed track size.</param>
    /// <param name="cancellationToken">Cancels parsing of the configuration.</param>
    /// <returns>The in-record sequence when present.</returns>
    private static Av1VideoSequence? ReadRecord(ReadOnlySpan<byte> data, ImageSize size, CancellationToken cancellationToken)
    {
        const int HeaderLength = 4;
        CheckRecordHeader(data);
        Av1VideoSequence? sequence = null;
        data = data[HeaderLength..];
        while (!data.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var payload = Av1OpenBitstreamUnit.ReadVideo(data, out var type, out var count);
            data = data[count..];
            if (type is not (Av1OpenBitstreamUnit.Metadata or Av1OpenBitstreamUnit.Padding))
            {
                sequence = ReadSequence(payload, type, sequence.HasValue, size, cancellationToken);
            }
        }

        return sequence;
    }

    /// <summary>Checks the marker, version, reserved fields, and profile signalling.</summary>
    /// <param name="data">The codec record.</param>
    /// <exception cref="InvalidDataException">The fixed fields are missing or invalid.</exception>
    /// <exception cref="NotSupportedException">The record specifies an unavailable profile or sample layout.</exception>
    private static void CheckRecordHeader(ReadOnlySpan<byte> data)
    {
        const byte MarkerAndVersion = 0x81;
        const byte ProfileMask = 0xE0;
        const byte LayoutMask = 0x70;
        const byte MonoEightBit = 0x10;
        const byte ReservedMask = 0xE0;
        const byte DelayFlag = 0x10;
        const byte DelayValueMask = 0x0F;
        const int LayoutOffset = 2;
        const int DelayOffset = 3;
        if (data.Length <= DelayOffset || data[0] != MarkerAndVersion || (data[DelayOffset] & ReservedMask) != 0
            || ((data[DelayOffset] & DelayFlag) == 0 && (data[DelayOffset] & DelayValueMask) != 0))
        {
            throw new InvalidDataException("Invalid AV1 codec configuration record.");
        }

        if ((data[1] & ProfileMask) != 0 || (data[LayoutOffset] & LayoutMask) != MonoEightBit)
        {
            throw new NotSupportedException("Managed AV1 video requires the eight-bit monochrome Main profile.");
        }
    }

    /// <summary>Reads the single permitted sequence header in the codec record.</summary>
    /// <param name="payload">The configuration OBU payload.</param>
    /// <param name="type">The OBU type.</param>
    /// <param name="alreadyRead">Whether one sequence header already appeared.</param>
    /// <param name="size">The track dimensions.</param>
    /// <param name="cancellationToken">Cancels sequence parsing.</param>
    /// <returns>The sequence header.</returns>
    /// <exception cref="InvalidDataException">The record contains a duplicate or unexpected OBU.</exception>
    private static Av1VideoSequence ReadSequence(ReadOnlySpan<byte> payload, int type, bool alreadyRead, ImageSize size, CancellationToken cancellationToken)
    {
        if (type != Av1OpenBitstreamUnit.SequenceHeader || alreadyRead)
        {
            throw new InvalidDataException("Unexpected OBU in AV1 codec configuration record.");
        }

        var sequence = Av1SequenceHeader.Read(payload, cancellationToken);
        CheckSequence(sequence, size);
        return sequence;
    }
}
