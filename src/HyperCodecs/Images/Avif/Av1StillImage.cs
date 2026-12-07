// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Avif;

/// <summary>Decodes AV1 items in the reduced 8-bit monochrome single-tile subset.</summary>
internal static class Av1StillImage
{
    /// <summary>Decodes the primary AV1 item and verifies that its dimensions agree with the container.</summary>
    /// <param name="item">The primary item's compressed bytes.</param>
    /// <param name="target">The expected coded dimensions and visible output tile.</param>
    /// <param name="destination">The packed RGBA output buffer.</param>
    /// <param name="cancellationToken">Cancels OBU parsing or pixel decoding.</param>
    /// <exception cref="ArgumentOutOfRangeException">The destination is too short.</exception>
    /// <exception cref="InvalidDataException">The sequence or frame is missing, out of order, or has inconsistent dimensions.</exception>
    internal static void Decode(ReadOnlySpan<byte> item, in Av1RasterTarget target, Span<byte> destination, CancellationToken cancellationToken)
    {
        ReadItem(item, out var sequencePayload, out var framePayload, cancellationToken);
        var sequence = Av1StillHeaders.ReadSequence(sequencePayload, cancellationToken);
        if (sequence.Size != target.Coded)
        {
            throw new InvalidDataException("AV1 frame dimensions disagree with AVIF image spatial extents.");
        }

        var required = (((target.Visible.Height - 1) * target.Stride) + target.Visible.Width) * ImageSize.PixelBytes;
        ArgumentOutOfRangeException.ThrowIfLessThan(destination.Length, required, nameof(destination));

        var frame = Av1StillHeaders.ReadFrame(framePayload);
        var layout = new Av1TileDecode(Av1StillBlock.Pad(sequence.Size), target, frame, sequence.FullRange);
        Av1StillBlock.Decode(framePayload[frame.TileOffset..], in layout, destination[..required], cancellationToken);
    }

    /// <summary>Finds exactly one nonempty sequence header and one frame OBU in that order.</summary>
    /// <param name="item">The compressed AV1 bytes.</param>
    /// <param name="sequence">Receives the sequence header payload.</param>
    /// <param name="frame">Receives the combined frame header and tile payload.</param>
    /// <param name="cancellationToken">Cancels OBU traversal.</param>
    /// <exception cref="InvalidDataException">Required OBUs are missing, repeated, empty or out of order.</exception>
    /// <exception cref="NotSupportedException">The item contains unsupported coding data.</exception>
    private static void ReadItem(ReadOnlySpan<byte> item, out ReadOnlySpan<byte> sequence, out ReadOnlySpan<byte> frame, CancellationToken cancellationToken)
    {
        sequence = default;
        frame = default;
        while (!item.IsEmpty)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var payload = Av1Obu.Read(item, out var type, out var consumed);
            switch (type)
            {
                case Av1Obu.SequenceHeader when sequence.IsEmpty && !payload.IsEmpty:
                {
                    sequence = payload;
                    break;
                }

                case Av1Obu.Frame when !sequence.IsEmpty && frame.IsEmpty && !payload.IsEmpty:
                {
                    frame = payload;
                    break;
                }

                case Av1Obu.Metadata or Av1Obu.Padding or Av1Obu.TemporalDelimiter:
                {
                    break;
                }

                default:
                {
                    throw UnsupportedObu(type);
                }
            }

            item = item[consumed..];
        }

        if (sequence.IsEmpty || frame.IsEmpty)
        {
            throw new InvalidDataException("AVIF primary item requires an AV1 sequence header and frame.");
        }
    }

    /// <summary>Distinguishes an invalid mandatory OBU from an unimplemented OBU kind.</summary>
    /// <param name="type">The AV1 OBU type.</param>
    /// <returns>The exception describing the unsupported or invalid OBU.</returns>
    private static Exception UnsupportedObu(int type) => type is Av1Obu.SequenceHeader or Av1Obu.Frame
        ? new InvalidDataException("AV1 sequence or frame OBU is empty, repeated or out of order.")
        : new NotSupportedException("AVIF decoding does not support independent tile groups or other AV1 coding OBUs.");
}
