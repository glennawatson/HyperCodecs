// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>Validates Part 15 declarations and selects high throughput rather than Part 1 block coding.</summary>
internal static class Jpeg2000HighThroughputCoding
{
    /// <summary>The T.800 A.5.2 extended capabilities marker.</summary>
    internal const ushort CapabilitiesMarker = 0xFF50;

    /// <summary>The T.814 A.6 corresponding profiles marker.</summary>
    internal const ushort ProfilesMarker = 0xFF59;

    /// <summary>The high throughput code-block flag in the COD and COC options.</summary>
    internal const Jpeg2000BlockStyle Style = (Jpeg2000BlockStyle)0x40;

    /// <summary>The mixed code-block flag, used together with the high throughput style bit.</summary>
    internal const Jpeg2000BlockStyle MixedStyle = (Jpeg2000BlockStyle)0x80;

    /// <summary>The ordinal for the exclusive end of the first high throughput set.</summary>
    internal const int PassesPerSet = 3;

    /// <summary>The Rsiz flag declaring extended capabilities in T.800 A.5.1.</summary>
    private const ushort Extended = 0x4000;

    /// <summary>Pcap bit 17 identifies Part 15 as the only extended capability used here.</summary>
    private const uint Part15 = 0x00020000;

    /// <summary>The reserved bits of Ccap15, as defined by T.814 Table A.2.</summary>
    private const ushort Reserved = 0x07C0;

    /// <summary>The capability bit for mixed code-blocks within a tile-component.</summary>
    private const ushort Mixed = 0x4000;

    /// <summary>The top Ccap15 bit allows different block coding for different tile-components.</summary>
    private const ushort Declared = 0x8000;

    /// <summary>The byte position of Rsiz after the SOC, SIZ and segment length.</summary>
    private const int ProfileOffset = sizeof(ushort) * 3;

    /// <summary>The largest second byte following a 0xFF anywhere in an high throughput segment (T.814 7.1.1).</summary>
    private const byte MarkerLimit = 0x8F;

    /// <summary>Checks the extended capability marker before using its block coding mode.</summary>
    /// <param name="data">The CAP payload, excluding the marker and length.</param>
    /// <param name="previous">The already signalled capability word, or null.</param>
    /// <returns>The signalled Part 15 capability word.</returns>
    /// <exception cref="InvalidDataException">The marker has an invalid length or a reserved bit is set.</exception>
    /// <exception cref="NotSupportedException">The codestream declares capabilities not handled by the block decoder.</exception>
    internal static ushort Read(ReadOnlySpan<byte> data, ushort? previous)
    {
        if (previous.HasValue)
        {
            throw new InvalidDataException("Duplicate JPEG 2000 CAP marker.");
        }

        if (data.Length < sizeof(uint) || (data.Length & 1) != 0)
        {
            throw new InvalidDataException("Invalid JPEG 2000 CAP marker length.");
        }

        if (BinaryPrimitives.ReadUInt32BigEndian(data) != Part15)
        {
            throw new NotSupportedException("The JPEG 2000 CAP marker declares other extended capabilities.");
        }

        if (data.Length != sizeof(uint) + sizeof(ushort))
        {
            throw new InvalidDataException("Missing or extra JPEG 2000 Part 15 capability data.");
        }

        var flags = BinaryPrimitives.ReadUInt16BigEndian(data[sizeof(uint)..]);
        if ((flags & Reserved) != 0 || (flags & (Declared | Mixed)) == Mixed)
        {
            throw new InvalidDataException("Reserved JPEG 2000 Part 15 capabilities are set.");
        }

        return flags;
    }

    /// <summary>Checks actual SIZ and COD declarations against the available Part 15 capabilities.</summary>
    /// <param name="source">The complete codestream starting with SOC and SIZ.</param>
    /// <param name="capabilities">The parsed CAP word, or null if the codestream lacks it.</param>
    /// <param name="coding">The parsed COD coding parameters.</param>
    /// <returns>The effective block coding parameters.</returns>
    /// <exception cref="InvalidDataException">An high throughput declaration is missing a matching CAP or SIZ flag.</exception>
    internal static Jpeg2000HeaderCoding Apply(ReadOnlySpan<byte> source, ushort? capabilities, in Jpeg2000HeaderCoding coding)
    {
        if (IsExtended(source) != capabilities.HasValue || (capabilities is null && (coding.BlockStyle & Style) != 0))
        {
            throw new InvalidDataException("JPEG 2000 HT block coding requires matching SIZ and CAP markers.");
        }

        if ((coding.BlockStyle & MixedStyle) != 0 && (capabilities.GetValueOrDefault() & Mixed) == 0)
        {
            throw new InvalidDataException("A mixed JPEG 2000 block style requires the mixed CAP flag.");
        }

        return capabilities.HasValue ? ApplyStyle(capabilities.Value, coding) : coding;
    }

    /// <summary>Resolves the default block coding for an HT-only or explicitly declared tile-component.</summary>
    /// <param name="capabilities">The validated Ccap15 word.</param>
    /// <param name="coding">The current COD parameters.</param>
    /// <returns>The effective coding parameters.</returns>
    internal static Jpeg2000HeaderCoding ApplyStyle(ushort capabilities, in Jpeg2000HeaderCoding coding) =>
        (capabilities & Declared) == 0 ? coding with { BlockOptions = (byte)(Style | (coding.BlockStyle & Jpeg2000BlockStyle.VerticalCausal)) } : coding;

    /// <summary>Checks the legal style combinations from T.800 A.19 and T.814 A.3–4.</summary>
    /// <param name="value">The BlockOptions byte from COD.</param>
    /// <returns>Whether the option bits can be handled by one of the two coders.</returns>
    internal static bool IsSupportedStyle(byte value)
    {
        const Jpeg2000BlockStyle Forbidden = Jpeg2000BlockStyle.Bypass | Jpeg2000BlockStyle.TerminateEachPass;
        var mixed = (Jpeg2000BlockStyle)value & (Style | MixedStyle | Forbidden);
        return value <= (byte)Jpeg2000BlockStyle.All || value is (byte)Style or (byte)(Style | Jpeg2000BlockStyle.VerticalCausal) || mixed == (Style | MixedStyle);
    }

    /// <summary>Resolves the block style signalled by the first nonempty contribution in a mixed tile-component.</summary>
    /// <param name="style">The tile-component's block style.</param>
    /// <param name="cleanup">The block's persistent packet state.</param>
    /// <returns>The selected Part 1 or high throughput block style.</returns>
    internal static Jpeg2000BlockStyle ForBlock(Jpeg2000BlockStyle style, Jpeg2000HighThroughputPacket.Cleanup cleanup)
    {
        if ((style & MixedStyle) == 0)
        {
            return style;
        }

        return cleanup == Jpeg2000HighThroughputPacket.Cleanup.Legacy ? style & Jpeg2000BlockStyle.All : Style | (style & Jpeg2000BlockStyle.VerticalCausal);
    }

    /// <summary>Checks that a JPH wrapper holds a codestream with extended SIZ as required by T.814 D.5.</summary>
    /// <param name="source">The contents of the JP2C box.</param>
    /// <exception cref="InvalidDataException">The first box does not contain an high throughput codestream.</exception>
    internal static void ValidateWrappedCodestream(ReadOnlySpan<byte> source)
    {
        if (source.Length < ProfileOffset + sizeof(ushort) || !source.StartsWith(Jpeg2000Image.CodestreamSignature) || !IsExtended(source))
        {
            throw new InvalidDataException("A JPH wrapper requires an HTJ2K codestream.");
        }
    }

    /// <summary>Rejects embedded marker pairs and a final FF byte in an high throughput segment (T.814 7.1.1).</summary>
    /// <param name="segment">A complete cleanup or refinement segment.</param>
    /// <exception cref="InvalidDataException">The segment contains a reserved byte pattern.</exception>
    internal static void ValidateSegment(ReadOnlySpan<byte> segment)
    {
        var marker = segment.IndexOf(byte.MaxValue);
        while (marker >= 0)
        {
            var following = marker + 1;
            if (following == segment.Length || segment[following] > MarkerLimit)
            {
                throw new InvalidDataException("Invalid marker emulation inside a JPEG 2000 HT segment.");
            }

            segment = segment[(following + 1)..];
            marker = segment.IndexOf(byte.MaxValue);
        }
    }

    /// <summary>Reads the extended capability bit in Rsiz when SIZ is known to be present.</summary>
    /// <param name="source">The complete codestream.</param>
    /// <returns>Whether JPEG 2000 extended capabilities are declared.</returns>
    private static bool IsExtended(ReadOnlySpan<byte> source) => (BinaryPrimitives.ReadUInt16BigEndian(source[ProfileOffset..]) & Extended) != 0;
}
