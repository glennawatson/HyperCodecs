// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;

namespace HyperCodecs.Video.H263;

/// <summary>Reads and writes the extended picture syntax in H.263 sections 5.1.4 to 5.1.10.</summary>
internal static class H263ExtendedHeader
{
    /// <summary>The PTYPE source format code for PLUSPTYPE.</summary>
    internal const int SourceFormatCode = 7;

    /// <summary>The number of bytes that cover the supported fixed and extended header fields before PEI.</summary>
    internal const int HeaderBytes = 16;

    /// <summary>The header size including eight maximum-length warping parameters and the fill fields.</summary>
    internal const int MaximumHeaderBytes = 46;

    /// <summary>The width of a source format, UFEP or picture type code.</summary>
    private const int CodeBits = 3;

    /// <summary>The OPPTYPE flag and marker field width after the source format.</summary>
    private const int OptionalFlagsBits = 15;

    /// <summary>The custom picture clock flag.</summary>
    private const uint CustomClockFlag = 1U << 14;

    /// <summary>The unrestricted motion vector flag.</summary>
    private const uint UnrestrictedFlag = 1U << 13;

    /// <summary>The Annex F advanced prediction flag.</summary>
    private const uint AdvancedPredictionFlag = 1U << 11;

    /// <summary>The Annex T modified quantization flag.</summary>
    private const uint ModifiedQuantizationFlag = 1U << 4;

    /// <summary>The Annex I advanced intra coding flag.</summary>
    private const uint AdvancedIntraFlag = 1U << 10;

    /// <summary>The Annex J in-loop deblocking filter flag.</summary>
    private const uint DeblockingFlag = 1U << 9;

    /// <summary>The Annex S alternative inter code flag.</summary>
    private const uint AlternativeInterFlag = 1U << 5;

    /// <summary>The Annex K slice structure flag.</summary>
    private const uint SliceStructureFlag = 1U << 8;

    /// <summary>The OPPTYPE start code prevention bit.</summary>
    private const uint OptionalMarker = 1U << 3;

    /// <summary>The fixed OPPTYPE marker and reserved bits.</summary>
    private const uint OptionalMarkerMask = 0xF;

    /// <summary>The optional modes that this parser does not implement.</summary>
    private const uint OtherOptionalModes = 0x10C0;

    /// <summary>The width of the MPPTYPE flags and marker after the picture type.</summary>
    private const int PictureFlagsBits = 6;

    /// <summary>The MPPTYPE reduced-resolution flag.</summary>
    private const uint ReducedResolutionFlag = 0b010000;

    /// <summary>The MPPTYPE explicit resampling flag.</summary>
    private const uint ReferenceResamplingFlag = 0b100000;

    /// <summary>The MPPTYPE rounding type flag.</summary>
    private const uint RoundDownFlag = 0b001000;

    /// <summary>The MPPTYPE reserved bits and start code prevention bit.</summary>
    private const uint PictureMarkerMask = 0b000111;

    /// <summary>Reads the picture-specific values and the options to inherit in the next picture.</summary>
    /// <param name="bits">The reader positioned at UFEP.</param>
    /// <param name="temporalReference">The eight low bits of the picture clock.</param>
    /// <param name="previous">The previous picture's extended options.</param>
    /// <returns>The header before PEI.</returns>
    /// <exception cref="NotSupportedException">The picture uses unimplemented optional syntax.</exception>
    /// <exception cref="InvalidDataException">The picture header is inconsistent or truncated.</exception>
    internal static H263PictureHeader Read(scoped ref MsbBitReader bits, int temporalReference, in H263ExtendedOptions previous)
    {
        var update = bits.Read(CodeBits);
        if (update > 1 || (update == 0 && previous.Source.Code == 0))
        {
            throw new InvalidDataException("Invalid H.263 full-header update code.");
        }

        var optional = update == 1 ? ReadOptional(ref bits) : default;
        var predictive = ReadPictureType(ref bits, update == 1, out var roundsDown, out var resamples);
        if (bits.ReadBit())
        {
            throw new NotSupportedException("H.263 multipoint mode is not supported.");
        }

        var options = ReadOptions(ref bits, update == 1, optional, previous, ref temporalReference);
        var warp = resamples ? new H263WarpSignal(true, H263ReferenceWarpHeader.Read(ref bits)) : default;
        var quantizer = H263GroupHeader.ReadQuantizer(ref bits);
        if (bits.IsOverrun)
        {
            throw new InvalidDataException("Truncated H.263 extended picture header.");
        }

        var motion = new H263PictureMotion(predictive ? options.MotionMode : H263MotionMode.Bounded, roundsDown)
        {
            UsesAdvancedPrediction = predictive && options.UsesAdvancedPrediction,
            UsesDeblockingFilter = options.UsesDeblockingFilter,
        };
        return new(options, temporalReference, predictive, quantizer, motion) { Warp = warp };
    }

    /// <summary>Writes a full extended header update.</summary>
    /// <param name="writer">The output after the extended source format code.</param>
    /// <param name="format">The signalled source format.</param>
    /// <param name="predictive">Whether the picture uses a reference.</param>
    /// <param name="time">The picture clock and its counter.</param>
    /// <param name="coding">The motion, resampling, quantization and intra prediction options.</param>
    internal static void Write(
        scoped ref MsbBitWriter writer,
        in H263SourceFormat format,
        bool predictive,
        H263EncodeTime time,
        in H263PictureCoding coding)
    {
        var motion = coding.Motion;
        writer.Write(1, CodeBits);
        writer.Write((uint)format.Code, CodeBits);
        writer.Write(GetOptionalFlags(coding, time.Clock.IsCustom), OptionalFlagsBits);
        writer.Write(predictive ? 1U : 0U, CodeBits);
        var flags = 1U | (predictive && motion.RoundsDown ? RoundDownFlag : 0);
        writer.Write(flags | (coding.Warp.IsExplicit ? ReferenceResamplingFlag : 0), PictureFlagsBits);
        writer.Write(0, 1);
        if (format.Code == H263SourceFormat.CustomCode)
        {
            H263CustomFormat.Write(ref writer, format);
        }

        WriteExtendedOptions(ref writer, motion, time, coding.SliceMode);
        if (coding.Warp.IsExplicit)
        {
            H263ReferenceWarpHeader.Write(ref writer, coding.Warp.Parameters);
        }
    }

    /// <summary>Builds the fixed OPPTYPE marker and the enabled coding mode flags.</summary>
    /// <param name="coding">The motion and coefficient coding modes.</param>
    /// <param name="hasCustomClock">Whether the picture signals a custom clock.</param>
    /// <returns>The bits following the source format in OPPTYPE.</returns>
    private static uint GetOptionalFlags(in H263PictureCoding coding, bool hasCustomClock) =>
        OptionalMarker | (coding.Motion.UsesExtendedVectors ? UnrestrictedFlag : 0)
        | (hasCustomClock ? CustomClockFlag : 0) | (coding.UsesModifiedQuantization ? ModifiedQuantizationFlag : 0)
        | (coding.UsesAdvancedIntra ? AdvancedIntraFlag : 0) | (coding.UsesAlternativeInterCodes ? AlternativeInterFlag : 0)
        | (coding.Motion.UsesAdvancedPrediction ? AdvancedPredictionFlag : 0)
        | (coding.Motion.UsesDeblockingFilter ? DeblockingFlag : 0)
        | (coding.SliceMode != H263SliceMode.None ? SliceStructureFlag : 0);

    /// <summary>Writes the custom clock, unrestricted motion range and slice submode fields.</summary>
    /// <param name="writer">The writer after the source format fields.</param>
    /// <param name="motion">The selected vector range.</param>
    /// <param name="time">The picture clock and its counter.</param>
    /// <param name="sliceMode">The slice submodes, if the picture uses slices.</param>
    private static void WriteExtendedOptions(scoped ref MsbBitWriter writer, H263PictureMotion motion, H263EncodeTime time, H263SliceMode sliceMode)
    {
        const int UnlimitedCodeBits = 2;
        const int ClockCodeBits = 8;
        if (time.Clock.IsCustom)
        {
            writer.Write(time.Clock.Code, ClockCodeBits);
            writer.Write((uint)time.Reference >> H263EncodeTime.LowBits, H263EncodeTime.HighBits);
        }

        if (motion.UsesExtendedVectors)
        {
            writer.Write(1, motion.Mode == H263MotionMode.ExtendedUnlimited ? UnlimitedCodeBits : 1);
        }

        if (sliceMode != H263SliceMode.None)
        {
            writer.Write((uint)(sliceMode & ~H263SliceMode.Enabled), H263SliceHeaders.SubmodeBits);
        }
    }

    /// <summary>Reads source geometry and the presence of optional picture fields.</summary>
    /// <param name="bits">The reader at OPPTYPE.</param>
    /// <returns>The signalled options.</returns>
    /// <exception cref="InvalidDataException">The marker or source format is invalid.</exception>
    /// <exception cref="NotSupportedException">An enabled optional mode is not supported.</exception>
    private static OptionalFlags ReadOptional(scoped ref MsbBitReader bits)
    {
        var format = (int)bits.Read(CodeBits);
        var flags = bits.Read(OptionalFlagsBits);
        if (bits.IsOverrun || format is 0 or SourceFormatCode || (flags & OptionalMarkerMask) != OptionalMarker)
        {
            throw new InvalidDataException("Invalid H.263 extended source format or optional marker.");
        }

        if ((flags & OtherOptionalModes) != 0)
        {
            throw new NotSupportedException("The H.263 extended header requires an unsupported coding mode.");
        }

        return new(
            format,
            (flags & CustomClockFlag) != 0,
            (flags & UnrestrictedFlag) != 0,
            (flags & AdvancedPredictionFlag) != 0,
            (flags & DeblockingFlag) != 0,
            (flags & ModifiedQuantizationFlag) != 0,
            (flags & AdvancedIntraFlag) != 0,
            (flags & AlternativeInterFlag) != 0,
            (flags & SliceStructureFlag) != 0);
    }

    /// <summary>Reads the picture type and its interpolation rounding flag.</summary>
    /// <param name="bits">The reader at MPPTYPE.</param>
    /// <param name="updatesOptions">Whether OPPTYPE was present.</param>
    /// <param name="roundsDown">Receives the interpolation rounding flag.</param>
    /// <param name="resamples">Receives whether explicit resampling parameters appear in the header.</param>
    /// <returns>Whether the picture uses a reference.</returns>
    /// <exception cref="NotSupportedException">The extended picture type or mode is not implemented.</exception>
    /// <exception cref="InvalidDataException">A marker or picture flag is invalid.</exception>
    private static bool ReadPictureType(scoped ref MsbBitReader bits, bool updatesOptions, out bool roundsDown, out bool resamples)
    {
        var type = bits.Read(CodeBits);
        var flags = bits.Read(PictureFlagsBits);
        roundsDown = (flags & RoundDownFlag) != 0;
        resamples = (flags & ReferenceResamplingFlag) != 0;
        if ((flags & PictureMarkerMask) != 1 || (type == 0 && (!updatesOptions || roundsDown || resamples)))
        {
            throw new InvalidDataException("Invalid H.263 extended picture type marker or flags.");
        }

        return type <= 1 && (flags & ReducedResolutionFlag) == 0
            ? type == 1
            : throw new NotSupportedException("The H.263 extended picture type or mode is not supported.");
    }

    /// <summary>Reads the custom clock, extended temporal reference and vector range.</summary>
    /// <param name="bits">The reader after CPM.</param>
    /// <param name="updatesOptions">Whether OPPTYPE was present.</param>
    /// <param name="optional">The current OPPTYPE flags if present.</param>
    /// <param name="previous">The options to inherit when OPPTYPE is absent.</param>
    /// <param name="temporalReference">The picture time, completed with the high bits when present.</param>
    /// <returns>The options to carry to the next picture.</returns>
    private static H263ExtendedOptions ReadOptions(
        scoped ref MsbBitReader bits,
        bool updatesOptions,
        OptionalFlags optional,
        in H263ExtendedOptions previous,
        ref int temporalReference)
    {
        var source = previous.Source;
        var ticks = previous.CustomClockTicks;
        if (updatesOptions)
        {
            source = optional.FormatCode == H263SourceFormat.CustomCode
                ? H263CustomFormat.Read(ref bits)
                : H263SourceFormat.FromCode(optional.FormatCode);
            ticks = ReadClock(ref bits, optional.CustomClock);
        }

        if (ticks != 0)
        {
            temporalReference |= (int)bits.Read(H263EncodeTime.HighBits) << H263EncodeTime.LowBits;
        }

        return updatesOptions
            ? new(source, ReadVectorRange(ref bits, optional.Unrestricted), ticks)
            {
                UsesModifiedQuantization = optional.ModifiedQuantization,
                UsesAdvancedIntra = optional.AdvancedIntra,
                UsesAdvancedPrediction = optional.AdvancedPrediction,
                UsesDeblockingFilter = optional.DeblockingFilter,
                UsesAlternativeInterCodes = optional.AlternativeInterCodes,
                SliceMode = optional.SliceStructured ? H263SliceMode.Enabled | (H263SliceMode)bits.Read(H263SliceHeaders.SubmodeBits) : H263SliceMode.None,
            }
            : previous;
    }

    /// <summary>Reads the period of a custom picture clock in common time-base ticks.</summary>
    /// <param name="bits">The reader before CPCFC.</param>
    /// <param name="custom">Whether CPCFC is present.</param>
    /// <returns>The custom clock period, or zero for the standard clock.</returns>
    /// <exception cref="InvalidDataException">The custom divisor is zero.</exception>
    private static int ReadClock(scoped ref MsbBitReader bits, bool custom)
    {
        if (!custom)
        {
            return 0;
        }

        const int Conversion = 1_000;
        const int DivisorBits = 7;
        var factor = bits.ReadBit() ? Conversion + 1 : Conversion;
        var divisor = (int)bits.Read(DivisorBits);
        return divisor != 0 ? factor * divisor : throw new InvalidDataException("The H.263 custom clock divisor is zero.");
    }

    /// <summary>Reads the UUI code when unrestricted motion is enabled.</summary>
    /// <param name="bits">The reader before UUI.</param>
    /// <param name="unrestricted">Whether UUI is present.</param>
    /// <returns>The signalled vector range.</returns>
    /// <exception cref="InvalidDataException">The UUI code is reserved.</exception>
    private static H263MotionMode ReadVectorRange(scoped ref MsbBitReader bits, bool unrestricted)
    {
        if (!unrestricted)
        {
            return H263MotionMode.ExtendedBounded;
        }

        if (bits.ReadBit())
        {
            return H263MotionMode.ExtendedLimited;
        }

        return bits.ReadBit() ? H263MotionMode.ExtendedUnlimited : throw new InvalidDataException("Invalid H.263 vector range code.");
    }

    /// <summary>The OPPTYPE flags that govern parsing the remaining picture fields.</summary>
    /// <param name="FormatCode">The signalled source format code.</param>
    /// <param name="CustomClock">Whether the picture uses a custom clock.</param>
    /// <param name="Unrestricted">Whether unrestricted vectors are enabled.</param>
    /// <param name="AdvancedPrediction">Whether Annex F is enabled.</param>
    /// <param name="DeblockingFilter">Whether Annex J is enabled.</param>
    /// <param name="ModifiedQuantization">Whether Annex T is enabled.</param>
    /// <param name="AdvancedIntra">Whether Annex I is enabled.</param>
    /// <param name="AlternativeInterCodes">Whether Annex S is enabled.</param>
    /// <param name="SliceStructured">Whether Annex K is enabled.</param>
    private readonly record struct OptionalFlags(
        int FormatCode,
        bool CustomClock,
        bool Unrestricted,
        bool AdvancedPrediction,
        bool DeblockingFilter,
        bool ModifiedQuantization,
        bool AdvancedIntra,
        bool AlternativeInterCodes,
        bool SliceStructured);
}
