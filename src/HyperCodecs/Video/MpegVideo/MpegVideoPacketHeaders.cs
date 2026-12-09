// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;

namespace HyperCodecs.Video.MpegVideo;

/// <summary>Validates the headers preceding the slice data of one MPEG video packet.</summary>
/// <param name="sequence">The sequence state from the preceding packet.</param>
internal ref struct MpegVideoPacketHeaders(MpegVideoSequence sequence)
{
    /// <summary>Whether the base sequence header occurred in this packet.</summary>
    private bool _hasSequence;

    /// <summary>Whether the picture header occurred in this packet.</summary>
    private bool _hasPicture;

    /// <summary>Whether an MPEG-2 picture coding extension occurred in this packet.</summary>
    private bool _hasPictureExtension;

    /// <summary>The coding type and motion ranges of the active picture.</summary>
    private MpegVideoPictureHeader _picture;

    /// <summary>The picture coding, or the implicit MPEG-1 settings.</summary>
    private MpegVideoPictureCoding _coding = MpegVideoPictureCoding.Frame;

    /// <summary>Gets the current sequence geometry.</summary>
    internal MpegVideoSequence Sequence { readonly get; private set; } = sequence;

    /// <summary>Updates the state for a header or extension before the first slice.</summary>
    /// <param name="marker">The start code.</param>
    /// <param name="source">The bounded bytes belonging to the header.</param>
    /// <param name="matrices">The writable quantization matrices.</param>
    /// <param name="cancellationToken">Cancels when reading extra header information.</param>
    /// <exception cref="InvalidDataException">The header does not follow the MPEG syntax.</exception>
    internal void Read(byte marker, scoped ReadOnlySpan<byte> source, scoped Span<byte> matrices, CancellationToken cancellationToken)
    {
        switch (marker)
        {
            case MpegVideoStartCodes.Sequence:
            {
                if (_hasPicture)
                {
                    throw new InvalidDataException("An MPEG sequence header follows the picture header.");
                }

                Sequence = MpegVideoHeaders.ReadSequence(source, matrices);
                _hasSequence = true;
                break;
            }

            case MpegVideoStartCodes.Picture:
            {
                if (_hasPicture)
                {
                    throw new InvalidDataException("An MPEG packet contains more than one picture header.");
                }

                _picture = MpegVideoHeaders.ReadPicture(source, Sequence, cancellationToken);
                _hasPicture = true;
                break;
            }

            case MpegVideoStartCodes.Extension:
            {
                ReadExtension(source, matrices);
                break;
            }
        }
    }

    /// <summary>Checks the sequence against the track and creates the slice configuration.</summary>
    /// <param name="track">The enclosing video track.</param>
    /// <returns>The validated slice configuration.</returns>
    /// <exception cref="InvalidDataException">A required picture or sequence header is missing or incompatible.</exception>
    internal readonly MpegVideoSlicePlan GetSlicePlan(MediaTrack track)
    {
        ValidateSequence(track);
        if (!_hasPicture || (Sequence.Mpeg2 && !_hasPictureExtension))
        {
            throw new InvalidDataException("An MPEG video slice has no complete picture header.");
        }

        if (Sequence.LowDelay && _picture.Type == MpegVideoPictureType.Bidirectional)
        {
            throw new InvalidDataException("An MPEG-2 low-delay sequence contains a B-picture.");
        }

        if (Sequence.Progressive && _coding.IsField)
        {
            throw new InvalidDataException("A progressive MPEG-2 sequence contains a field picture.");
        }

        return new(Sequence, _picture, _coding, default);
    }

    /// <summary>Checks the stored sequence against the declared track layout.</summary>
    /// <param name="track">The enclosing video track.</param>
    /// <exception cref="InvalidDataException">The codec or dimensions differ from the declared track.</exception>
    internal readonly void ValidateSequence(MediaTrack track)
    {
        if (Sequence.Width != track.Width || Sequence.Height != track.Height || Sequence.Mpeg2 != (track.Codec == MediaCodec.Mpeg2Video))
        {
            throw new InvalidDataException("The MPEG sequence header does not match its track.");
        }
    }

    /// <summary>Applies one syntax extension before slice decoding.</summary>
    /// <param name="source">The extension starting at its identifier.</param>
    /// <param name="matrices">The writable quantization matrices.</param>
    /// <exception cref="InvalidDataException">A required preceding header is missing or duplicated.</exception>
    /// <exception cref="NotSupportedException">The sequence uses scalable coding.</exception>
    private void ReadExtension(scoped ReadOnlySpan<byte> source, scoped Span<byte> matrices)
    {
        var bits = new MostSignificantBitReader(source);
        var identifier = bits.Read(MpegVideoHeaders.ExtensionBits);
        switch (identifier)
        {
            case MpegVideoHeaders.SequenceExtension when _hasSequence && !_hasPicture && !Sequence.Mpeg2:
            {
                Sequence = MpegVideoHeaders.ReadSequenceExtension(ref bits, Sequence);
                break;
            }

            case MpegVideoHeaders.PictureExtension when Sequence.Mpeg2 && _hasPicture && !_hasPictureExtension:
            {
                _coding = MpegVideoHeaders.ReadPictureExtension(ref bits, ref _picture);
                _hasPictureExtension = true;
                break;
            }

            case MpegVideoHeaders.MatrixExtension when Sequence.Mpeg2:
            {
                MpegVideoQuantization.ReadExtension(ref bits, matrices);
                break;
            }

            case MpegVideoHeaders.ScalableExtension:
            {
                throw new NotSupportedException("Scalable MPEG-2 video is not supported.");
            }

            case MpegVideoHeaders.SequenceExtension or MpegVideoHeaders.PictureExtension or MpegVideoHeaders.MatrixExtension:
            {
                throw new InvalidDataException("An MPEG video extension has no matching header.");
            }
        }

        MpegVideoHeaders.RequireComplete(ref bits);
    }
}
