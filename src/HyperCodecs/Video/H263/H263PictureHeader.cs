// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;
using HyperCodecs.Bits;

namespace HyperCodecs.Video.H263;

/// <summary>The picture syntax and initial quantizer of one H.263 picture.</summary>
/// <param name="Options">The source format and announced coding modes.</param>
/// <param name="TemporalReference">The picture clock, modulo 256 or 1024.</param>
/// <param name="IsPredictive">Whether the picture can refer to the preceding picture.</param>
/// <param name="Quantizer">The initial quantizer for the picture.</param>
/// <param name="Motion">The motion vector and interpolation rules for the picture.</param>
internal readonly record struct H263PictureHeader(
    H263ExtendedOptions Options,
    int TemporalReference,
    bool IsPredictive,
    int Quantizer,
    H263PictureMotion Motion)
{
    /// <summary>The minimum bytes before supplemental data in the fixed header.</summary>
    internal const int FixedHeaderBytes = 7;

    /// <summary>The mask of the start-code bits in a big-endian file prefix.</summary>
    private const uint PicturePrefixMask = 0xFFFF_FC00;

    /// <summary>The value of the start-code bits in a big-endian file prefix.</summary>
    private const uint PicturePrefix = 0x0000_8000;

    /// <summary>The width of a picture or end-of-sequence start code.</summary>
    private const int StartCodeBits = 22;

    /// <summary>The byte-aligned picture start code in H.263 section 5.1.1.</summary>
    private const int PictureStart = 0x20;

    /// <summary>The optional end-of-sequence code in H.263 section 5.1.27.</summary>
    private const int EndOfSequence = 0x3F;

    /// <summary>The two fixed bits that start the picture type field.</summary>
    private const uint PictureTypeMarker = 0b10;

    /// <summary>The width of the picture type marker.</summary>
    private const int PictureTypeMarkerBits = 2;

    /// <summary>The width of the three fixed-format presentation flags and source format fields.</summary>
    private const int PictureTypeFieldBits = 3;

    /// <summary>The number of optional coding mode flags after the picture type.</summary>
    private const int OptionalModes = 4;

    /// <summary>The PTYPE bit enabling Annex D when PLUSPTYPE is absent.</summary>
    private const uint UnrestrictedMotionFlag = 0b1000;

    /// <summary>The Annex F advanced prediction flag in the baseline PTYPE field.</summary>
    private const uint AdvancedPredictionFlag = 0b0010;

    /// <summary>The width of each supplemental information byte and the temporal reference.</summary>
    private const int ByteBits = 8;

    /// <summary>Gets the visible and coded picture geometry.</summary>
    internal H263Format Format => Options.Source.Geometry;

    /// <summary>Gets the optional settings that the next extended picture may inherit.</summary>
    internal H263ExtendedOptions ExtendedOptions => Options.MotionMode >= H263MotionMode.ExtendedBounded ? Options : default;

    /// <summary>Gets the optional reference warping parameters.</summary>
    internal H263WarpSignal Warp { get; init; }

    /// <summary>Gets whether this is a Sorenson Spark disposable picture, which no later picture uses as its reference.</summary>
    internal bool IsDisposable { get; init; }

    /// <summary>Gets whether a predicted size change may invoke implicit resampling.</summary>
    internal bool CanResampleReference => IsPredictive && Options.MotionMode >= H263MotionMode.ExtendedBounded;

    /// <summary>Reads the picture header through its supplemental information.</summary>
    /// <param name="bits">The packet bit reader.</param>
    /// <param name="previous">The options inherited from the preceding picture.</param>
    /// <param name="cancellationToken">Cancels skipping supplemental information.</param>
    /// <returns>The picture header.</returns>
    /// <exception cref="InvalidDataException">The packet does not start with a complete H.263 header.</exception>
    /// <exception cref="NotSupportedException">The picture requires an optional coding mode.</exception>
    internal static H263PictureHeader Read(scoped ref MostSignificantBitReader bits, in H263ExtendedOptions previous, CancellationToken cancellationToken)
    {
        var header = ReadFixed(ref bits, previous);
        while (bits.ReadBit())
        {
            cancellationToken.ThrowIfCancellationRequested();
            bits.Skip(ByteBits);
        }

        if (bits.IsOverrun)
        {
            throw new InvalidDataException("Truncated H.263 picture header.");
        }

        return header;
    }

    /// <summary>Recognizes the 22-bit picture start code in the first four file bytes.</summary>
    /// <param name="prefix">The file prefix read as a big-endian word.</param>
    /// <returns>Whether the prefix starts an H.263 picture.</returns>
    internal static bool HasStartPrefix(uint prefix) => (prefix & PicturePrefixMask) == PicturePrefix;

    /// <summary>Reads the H.263 header before supplemental information.</summary>
    /// <param name="bits">The reader at the start of the picture.</param>
    /// <param name="previous">The options inherited from the preceding picture.</param>
    /// <returns>The format, temporal reference, coding mode and quantizer.</returns>
    /// <exception cref="InvalidDataException">The header is invalid or truncated.</exception>
    /// <exception cref="NotSupportedException">The picture requires an optional coding mode.</exception>
    internal static H263PictureHeader ReadFixed(scoped ref MostSignificantBitReader bits, in H263ExtendedOptions previous)
    {
        if (bits.Read(StartCodeBits) != PictureStart)
        {
            throw new InvalidDataException("Missing H.263 picture start code.");
        }

        var temporalReference = (int)bits.Read(ByteBits);
        if (bits.Read(PictureTypeMarkerBits) != PictureTypeMarker)
        {
            throw new InvalidDataException("Invalid H.263 picture type marker.");
        }

        bits.Skip(PictureTypeFieldBits);
        var formatCode = (int)bits.Read(PictureTypeFieldBits);
        return formatCode == H263ExtendedHeader.SourceFormatCode
            ? H263ExtendedHeader.Read(ref bits, temporalReference, previous)
            : ReadClassic(ref bits, temporalReference, H263SourceFormat.FromCode(formatCode));
    }

    /// <summary>Writes a picture header.</summary>
    /// <param name="writer">The byte-aligned picture writer.</param>
    /// <param name="format">The source format to write.</param>
    /// <param name="time">The picture clock and its counter.</param>
    /// <param name="quantizer">The initial picture quantizer.</param>
    /// <param name="predictive">Whether inter macroblocks may occur.</param>
    /// <param name="motion">The motion vector and interpolation rules for predictive pictures.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static void Write(
        scoped ref MostSignificantBitWriter writer,
        in H263SourceFormat format,
        H263EncodeTime time,
        int quantizer,
        bool predictive,
        H263PictureMotion motion) => WriteWithCoding(ref writer, format, time, quantizer, predictive, new(motion, default, false));

    /// <summary>Writes a picture header including optional explicit reference resampling.</summary>
    /// <param name="writer">The byte-aligned picture writer.</param>
    /// <param name="format">The source format to write.</param>
    /// <param name="time">The picture clock and its counter.</param>
    /// <param name="quantizer">The initial picture quantizer.</param>
    /// <param name="predictive">Whether inter macroblocks may occur.</param>
    /// <param name="coding">The motion, resampling and quantization flags.</param>
    internal static void WriteWithCoding(
        scoped ref MostSignificantBitWriter writer,
        in H263SourceFormat format,
        H263EncodeTime time,
        int quantizer,
        bool predictive,
        in H263PictureCoding coding)
    {
        const int MultipointAndSupplementalBits = 2;
        var motion = coding.Motion;
        writer.Write(PictureStart, StartCodeBits);
        writer.Write((uint)(time.Reference & byte.MaxValue), H263EncodeTime.LowBits);
        writer.Write(PictureTypeMarker, PictureTypeMarkerBits);
        writer.Write(0, PictureTypeFieldBits);
        writer.Write((uint)(motion.UsesExtendedHeader ? H263ExtendedHeader.SourceFormatCode : format.Code), PictureTypeFieldBits);
        if (motion.UsesExtendedHeader)
        {
            H263ExtendedHeader.Write(ref writer, format, predictive, time, coding);
        }
        else
        {
            writer.Write(predictive ? 1U : 0U, 1);
            var optionalModes = (motion.Mode == H263MotionMode.Unrestricted ? UnrestrictedMotionFlag : 0)
                | (motion.UsesAdvancedPrediction ? AdvancedPredictionFlag : 0);
            writer.Write(predictive ? optionalModes : 0, OptionalModes);
        }

        writer.Write((uint)quantizer, H263GroupHeader.QuantizerBits);
        writer.Write(0, motion.UsesExtendedHeader ? 1 : MultipointAndSupplementalBits);
    }

    /// <summary>Checks the picture's optional end marker and terminal zero fill.</summary>
    /// <param name="bits">The packet reader after the last macroblock.</param>
    /// <param name="predictive">Whether the picture uses predictive macroblock syntax.</param>
    /// <param name="cancellationToken">Cancels while reading terminal stuffing.</param>
    /// <exception cref="InvalidDataException">The packet is truncated or contains unrelated bits after its picture.</exception>
    internal static void VerifyEnd(scoped ref MostSignificantBitReader bits, bool predictive, CancellationToken cancellationToken)
    {
        const int IntraStuffingBits = 9;
        var stuffingBits = predictive ? IntraStuffingBits + 1 : IntraStuffingBits;
        while (bits.BitsLeft >= stuffingBits && bits.Peek(stuffingBits) == 1)
        {
            cancellationToken.ThrowIfCancellationRequested();
            bits.Skip(stuffingBits);
        }

        if (bits.BitsLeft >= StartCodeBits)
        {
            ReadEndMarker(ref bits);
        }

        var remaining = bits.BitsLeft;
        if (remaining is < 0 or >= ByteBits || bits.Read((int)remaining) != 0)
        {
            throw new InvalidDataException("Invalid H.263 picture boundary.");
        }
    }

    /// <summary>Reads the rest of a picture header with no PLUSPTYPE field.</summary>
    /// <param name="bits">The reader after the source format.</param>
    /// <param name="temporalReference">The picture clock.</param>
    /// <param name="format">The standard format signalled in PTYPE.</param>
    /// <returns>The header before PEI.</returns>
    /// <exception cref="NotSupportedException">The picture requires an unsupported optional mode.</exception>
    /// <exception cref="InvalidDataException">The picture header is incomplete.</exception>
    private static H263PictureHeader ReadClassic(scoped ref MostSignificantBitReader bits, int temporalReference, in H263SourceFormat format)
    {
        var predictive = bits.ReadBit();
        var optionalModes = bits.Read(OptionalModes);
        var quantizer = H263GroupHeader.ReadQuantizer(ref bits);
        var multipoint = bits.ReadBit();
        if ((optionalModes & ~(UnrestrictedMotionFlag | AdvancedPredictionFlag)) != 0 || multipoint)
        {
            throw new NotSupportedException("The H.263 picture requires an optional coding mode.");
        }

        var motionMode = (optionalModes & UnrestrictedMotionFlag) != 0 ? H263MotionMode.Unrestricted : H263MotionMode.Bounded;
        var advancedPrediction = (optionalModes & AdvancedPredictionFlag) != 0;
        return new(
            new(format, motionMode, 0) { UsesAdvancedPrediction = advancedPrediction },
            temporalReference,
            predictive,
            quantizer,
            new(motionMode, false) { UsesAdvancedPrediction = predictive && advancedPrediction });
    }

    /// <summary>Reads the end-of-sequence marker, allowing its optional preceding zero fill.</summary>
    /// <param name="bits">The packet reader before the end marker.</param>
    /// <exception cref="InvalidDataException">The expected end code or its padding is invalid.</exception>
    private static void ReadEndMarker(scoped ref MostSignificantBitReader bits)
    {
        if (bits.Peek(StartCodeBits) != EndOfSequence && !H263GroupHeader.TrySkipAlignment(ref bits))
        {
            throw new InvalidDataException("Invalid H.263 picture end padding.");
        }

        if (bits.Read(StartCodeBits) != EndOfSequence)
        {
            throw new InvalidDataException("Unexpected code after the H.263 picture.");
        }
    }
}
