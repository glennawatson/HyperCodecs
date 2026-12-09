// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;

namespace HyperCodecs.Video.MpegVideo;

/// <summary>Reads the sequence and picture header fields that affect reconstruction.</summary>
internal static class MpegVideoHeaders
{
    /// <summary>The H.262 sequence extension identifier.</summary>
    internal const uint SequenceExtension = 1;

    /// <summary>The H.262 quantizer matrix extension identifier.</summary>
    internal const uint MatrixExtension = 3;

    /// <summary>The H.262 scalable sequence extension identifier.</summary>
    internal const uint ScalableExtension = 5;

    /// <summary>The H.262 picture coding extension identifier.</summary>
    internal const uint PictureExtension = 8;

    /// <summary>The width of an extension identifier.</summary>
    internal const int ExtensionBits = 4;

    /// <summary>The width of the base sequence dimensions.</summary>
    private const int DimensionBits = 12;

    /// <summary>The width of the extension dimensions and small coding fields.</summary>
    private const int PairBits = 2;

    /// <summary>Reads the base sequence header and any supplied quantization matrices.</summary>
    /// <param name="source">The sequence header after its start code.</param>
    /// <param name="matrices">Receives the luma and chroma matrices.</param>
    /// <returns>The base sequence geometry.</returns>
    /// <exception cref="InvalidDataException">A required dimension is zero.</exception>
    internal static MpegVideoSequence ReadSequence(ReadOnlySpan<byte> source, Span<byte> matrices)
    {
        const int AspectRatioBits = 4;
        const int FrameRateBits = 4;
        const int BitRateBits = 18;
        const int VideoBufferingVerifierAndConstrained = 11;
        var bits = new MostSignificantBitReader(source);
        var width = (int)bits.Read(DimensionBits);
        var height = (int)bits.Read(DimensionBits);
        if (width == 0 || height == 0)
        {
            throw new InvalidDataException("An MPEG sequence dimension is zero.");
        }

        bits.Skip(AspectRatioBits);
        var frameRateCode = (MpegVideoFrameRate)bits.Read(FrameRateBits);
        if (!MpegVideoEncodeRate.TryFromCode(frameRateCode, out var frameRate))
        {
            throw new InvalidDataException("The MPEG sequence uses a reserved frame rate code.");
        }

        bits.Skip(BitRateBits);
        ReadMarker(ref bits);
        bits.Skip(VideoBufferingVerifierAndConstrained);
        MpegVideoQuantization.ReadSequence(ref bits, matrices);
        RequireComplete(ref bits);
        return new(width, height, ChromaSampling.Yuv420, true, false, false, frameRate);
    }

    /// <summary>Reads the geometry and chroma layout of an MPEG-2 sequence extension.</summary>
    /// <param name="bits">The extension after its identifier.</param>
    /// <param name="sequence">The preceding base sequence.</param>
    /// <returns>The extended MPEG-2 sequence geometry.</returns>
    /// <exception cref="InvalidDataException">The extension has a reserved chroma format.</exception>
    internal static MpegVideoSequence ReadSequenceExtension(scoped ref MostSignificantBitReader bits, MpegVideoSequence sequence)
    {
        const int ProfileBits = 8;
        const int VideoBufferingVerifierExtensionBits = 8;
        const int RateNumeratorBits = 2;
        const int RateDenominatorBits = 5;
        bits.Skip(ProfileBits);
        var progressive = bits.ReadBit();
        var chroma = (int)bits.Read(PairBits);
        var width = sequence.Width | ((int)bits.Read(PairBits) << DimensionBits);
        var height = sequence.Height | ((int)bits.Read(PairBits) << DimensionBits);
        bits.Skip(DimensionBits);
        ReadMarker(ref bits);
        bits.Skip(VideoBufferingVerifierExtensionBits);
        var lowDelay = bits.ReadBit();
        var rateNumerator = 1 + (int)bits.Read(RateNumeratorBits);
        var rateDenominator = 1 + (int)bits.Read(RateDenominatorBits);
        RequireComplete(ref bits);
        if (chroma == 0)
        {
            throw new InvalidDataException("Reserved MPEG-2 chroma format.");
        }

        var frameRate = sequence.FrameRate with { Numerator = sequence.FrameRate.Numerator * rateNumerator, Denominator = sequence.FrameRate.Denominator * rateDenominator };
        return new(width, height, chroma, progressive, true, lowDelay, frameRate);
    }

    /// <summary>Reads the picture type and the MPEG-1 motion vector flags.</summary>
    /// <param name="source">The picture header after its start code.</param>
    /// <param name="sequence">The active sequence header.</param>
    /// <param name="cancellationToken">Cancels while reading the extra picture information.</param>
    /// <returns>The new picture header.</returns>
    /// <exception cref="InvalidDataException">The picture coding type is reserved.</exception>
    internal static MpegVideoPictureHeader ReadPicture(ReadOnlySpan<byte> source, MpegVideoSequence sequence, CancellationToken cancellationToken)
    {
        const int VideoBufferingVerifierDelayBits = 16;
        var bits = new MostSignificantBitReader(source);
        var header = ReadPictureIdentity(ref bits, sequence.Mpeg2);
        bits.Skip(VideoBufferingVerifierDelayBits);
        var forward = header.Type is MpegVideoPictureType.Predictive or MpegVideoPictureType.Bidirectional ? ReadMpeg1Motion(ref bits) : default;
        var backward = header.Type == MpegVideoPictureType.Bidirectional ? ReadMpeg1Motion(ref bits) : default;
        ReadExtraInformation(ref bits, cancellationToken);
        RequireComplete(ref bits);
        return header with { Forward = forward, Backward = backward };
    }

    /// <summary>Reads only the coding type and temporal reference, leaving the cursor after them.</summary>
    /// <param name="bits">The picture header after its start code.</param>
    /// <param name="mpeg2">Whether MPEG-2 picture syntax applies.</param>
    /// <returns>The picture identity for indexing.</returns>
    /// <exception cref="InvalidDataException">The picture type is reserved or the identity is truncated.</exception>
    internal static MpegVideoPictureHeader ReadPictureIdentity(scoped ref MostSignificantBitReader bits, bool mpeg2)
    {
        const int TemporalBits = 10;
        const int PictureTypeBits = 3;
        var temporal = (int)bits.Read(TemporalBits);
        var type = (MpegVideoPictureType)bits.Read(PictureTypeBits);
        if (type == 0 || type > MpegVideoPictureType.ConstantCoefficientsOnly || (type == MpegVideoPictureType.ConstantCoefficientsOnly && mpeg2) || bits.IsOverrun)
        {
            throw new InvalidDataException("Invalid MPEG picture type or temporal reference.");
        }

        return new(type, temporal, default, default);
    }

    /// <summary>Reads the transform flags and DC precision of an MPEG-2 picture.</summary>
    /// <param name="bits">The picture coding extension after its identifier.</param>
    /// <param name="header">The picture header, whose motion vector codes are replaced by the MPEG-2 ones.</param>
    /// <returns>The intra transform parameters.</returns>
    /// <exception cref="InvalidDataException">The picture structure is reserved.</exception>
    internal static MpegVideoPictureCoding ReadPictureExtension(scoped ref MostSignificantBitReader bits, ref MpegVideoPictureHeader header)
    {
        const int SamplingAndProgressiveFlags = 2;
        const int CompositeDisplayBits = 20;
        header = new(header.Type, header.TemporalReference, ReadMpeg2Motion(ref bits), ReadMpeg2Motion(ref bits));
        var precision = (int)bits.Read(PairBits);
        var structure = (MpegVideoPictureStructure)bits.Read(PairBits);
        if (structure == 0)
        {
            throw new InvalidDataException("Reserved MPEG-2 picture structure.");
        }

        var topFieldFirst = bits.ReadBit();
        var framePrediction = bits.ReadBit();
        var conceal = bits.ReadBit();
        var coding = new MpegVideoPictureCoding(precision, framePrediction, bits.ReadBit(), bits.ReadBit(), bits.ReadBit(), topFieldFirst, structure, conceal, bits.ReadBit());
        bits.Skip(SamplingAndProgressiveFlags);
        if (bits.ReadBit())
        {
            bits.Skip(CompositeDisplayBits);
        }

        RequireComplete(ref bits);
        if (structure != MpegVideoPictureStructure.Frame && framePrediction)
        {
            throw new InvalidDataException("An MPEG-2 field picture declares frame-based prediction.");
        }

        return coding;
    }

    /// <summary>Reads a series of one-bit flags and associated extra information bytes.</summary>
    /// <param name="bits">The bitstream at the first extra information flag.</param>
    /// <param name="cancellationToken">Cancels while reading the extra information.</param>
    internal static void ReadExtraInformation(scoped ref MostSignificantBitReader bits, CancellationToken cancellationToken)
    {
        while (bits.ReadBit())
        {
            cancellationToken.ThrowIfCancellationRequested();
            bits.Skip(VideoFrame.ByteSampleBits);
        }
    }

    /// <summary>Rejects a header that consumed bits beyond its bounded unit.</summary>
    /// <param name="bits">The bounded bitstream cursor.</param>
    /// <exception cref="InvalidDataException">The unit ended inside a field.</exception>
    internal static void RequireComplete(scoped ref MostSignificantBitReader bits)
    {
        if (bits.IsOverrun)
        {
            throw new InvalidDataException("Truncated MPEG video header.");
        }
    }

    /// <summary>Reads a required one-bit marker.</summary>
    /// <param name="bits">The bitstream at the marker position.</param>
    /// <exception cref="InvalidDataException">The marker is missing or zero.</exception>
    private static void ReadMarker(scoped ref MostSignificantBitReader bits)
    {
        if (!bits.ReadBit())
        {
            throw new InvalidDataException("Missing MPEG video header marker.");
        }
    }

    /// <summary>Reads the original MPEG motion vector precision and shared axis code.</summary>
    /// <param name="bits">The picture header at a motion vector flag.</param>
    /// <returns>The same range code for both axes.</returns>
    private static MpegVideoVectorCode ReadMpeg1Motion(scoped ref MostSignificantBitReader bits)
    {
        const int RangeBits = 3;
        var fullPixel = bits.ReadBit();
        var range = (int)bits.Read(RangeBits);
        return new(range, range, fullPixel);
    }

    /// <summary>Reads the two H.262 motion vector range codes of one prediction direction.</summary>
    /// <param name="bits">The extension at the horizontal f_code for a direction.</param>
    /// <returns>The separate horizontal and vertical codes.</returns>
    private static MpegVideoVectorCode ReadMpeg2Motion(scoped ref MostSignificantBitReader bits)
    {
        const int RangeBits = 4;
        return new((int)bits.Read(RangeBits), (int)bits.Read(RangeBits), false);
    }
}
