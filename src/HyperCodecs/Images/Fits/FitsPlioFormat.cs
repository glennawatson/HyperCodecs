// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.Runtime.CompilerServices;

namespace HyperCodecs.Images.Fits;

/// <summary>Frames FITS PLIO tiles with the original or extended IRAF line-list header.</summary>
internal static class FitsPlioFormat
{
    /// <summary>The number of bits in a run length or small level change.</summary>
    internal const int DataBits = 12;

    /// <summary>The maximum unsigned instruction operand.</summary>
    internal const int DataMask = 0xFFF;

    /// <summary>The maximum 24-bit mask value.</summary>
    internal const int MaximumLevel = 0xFF_FFFF;

    /// <summary>The initial nonzero level of each tile.</summary>
    internal const int InitialLevel = 1;

    /// <summary>The extended line-list header length in bytes.</summary>
    internal const int HeaderBytes = HeaderWords * sizeof(short);

    /// <summary>The extended line-list header length in words.</summary>
    private const int HeaderWords = 7;

    /// <summary>The original IRAF header length in words.</summary>
    private const int LegacyWords = 3;

    /// <summary>The shared word for the old length or the extended version tag.</summary>
    private const int VersionIndex = 2;

    /// <summary>The index of the first extended length word.</summary>
    private const int LengthLowIndex = 3;

    /// <summary>The index of the second extended length word.</summary>
    private const int LengthHighIndex = 4;

    /// <summary>The base-two exponent for a nonnegative word in an extended length.</summary>
    private const int LengthWordBits = 15;

    /// <summary>The tag distinguishing the extended header from an original line list.</summary>
    private const short ExtendedVersion = -100;

    /// <summary>Gets the BITPIX values that can store a PLIO mask.</summary>
    private static ReadOnlySpan<int> SupportedTypes => [(int)FitsSampleType.UnsignedByte, (int)FitsSampleType.Int16, (int)FitsSampleType.Int32, (int)FitsSampleType.Int64];

    /// <summary>Checks whether BITPIX can store a PLIO mask.</summary>
    /// <param name="type">The FITS sample type.</param>
    /// <returns>Whether the type is an integer representation.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    internal static bool Supports(FitsSampleType type) => SupportedTypes.Contains((int)type);

    /// <summary>Bounds the level by the mask format and the sample's integer range.</summary>
    /// <param name="width">The sample width in bytes.</param>
    /// <returns>The largest legal mask value for this sample width.</returns>
    internal static int LevelLimit(int width) => width switch
    {
        sizeof(byte) => byte.MaxValue,
        sizeof(short) => short.MaxValue,
        _ => MaximumLevel,
    };

    /// <summary>Writes the seven-word IRAF V2.12 line-list header.</summary>
    /// <param name="header">The exact header bytes.</param>
    /// <param name="words">The number of words in the entire line list, including the header.</param>
    internal static void WriteHeader(Span<byte> header, int words)
    {
        header.Clear();
        BinaryPrimitives.WriteUInt16BigEndian(header[sizeof(short)..], HeaderWords);
        BinaryPrimitives.WriteInt16BigEndian(header[(VersionIndex * sizeof(short))..], ExtendedVersion);
        BinaryPrimitives.WriteUInt16BigEndian(header[(LengthLowIndex * sizeof(short))..], (ushort)(words & short.MaxValue));
        BinaryPrimitives.WriteUInt16BigEndian(header[(LengthHighIndex * sizeof(short))..], (ushort)(words >> LengthWordBits));
    }

    /// <summary>Finds the instruction words in a bounded line list.</summary>
    /// <param name="bytes">The full FITS descriptor payload.</param>
    /// <returns>The instruction bytes without any buffer capacity after the line list.</returns>
    /// <exception cref="InvalidDataException">The header version or declared length is not valid.</exception>
    internal static ReadOnlySpan<byte> Instructions(ReadOnlySpan<byte> bytes)
    {
        var words = bytes.Length / sizeof(short);
        if (words < LegacyWords)
        {
            throw new InvalidDataException("The FITS PLIO tile has an incomplete line-list header.");
        }

        var marker = ReadWord(bytes, VersionIndex);
        var start = LegacyWords;
        var length = (int)marker;
        if (marker < 0)
        {
            if (marker != ExtendedVersion || words < HeaderWords)
            {
                throw new InvalidDataException("The FITS PLIO line-list version is invalid or incomplete.");
            }

            start = ReadWord(bytes, 1);
            length = ExtendedLength(bytes);
        }

        if (length <= start || length > words || (marker < 0 && start < HeaderWords))
        {
            throw new InvalidDataException("The FITS PLIO line-list length is invalid.");
        }

        return bytes.Slice(start * sizeof(short), (length - start) * sizeof(short));
    }

    /// <summary>Reads the extended length in two unsigned 15-bit parts.</summary>
    /// <param name="header">The bounded seven-word header.</param>
    /// <returns>The total line-list length in words.</returns>
    /// <exception cref="InvalidDataException">A part uses the sign bit.</exception>
    private static int ExtendedLength(ReadOnlySpan<byte> header)
    {
        var low = ReadWord(header, LengthLowIndex);
        var high = ReadWord(header, LengthHighIndex);
        return (low | high) < 0
            ? throw new InvalidDataException("The FITS PLIO line list uses a negative length part.")
            : (ushort)low | (high << LengthWordBits);
    }

    /// <summary>Reads one header word in FITS table byte order.</summary>
    /// <param name="bytes">The line-list header.</param>
    /// <param name="index">The word index.</param>
    /// <returns>The signed header word.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static short ReadWord(ReadOnlySpan<byte> bytes, int index) => BinaryPrimitives.ReadInt16BigEndian(bytes[(index * sizeof(short))..]);
}
