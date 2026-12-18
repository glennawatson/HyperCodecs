// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Fits;

/// <summary>The Rice block header and residual widths for one sample representation.</summary>
/// <param name="SampleBits">The width of a sample and a directly coded residual.</param>
/// <param name="HeaderBits">The width of the block's Rice parameter.</param>
/// <param name="Direct">The parameter that signals fixed-width residuals.</param>
internal readonly record struct FitsRiceFormat(int SampleBits, int HeaderBits, uint Direct)
{
    /// <summary>The default Rice block length in FITS Tiled Image Compression section 6.1.</summary>
    internal const int DefaultBlockSize = 32;

    /// <summary>The other block length defined by section 6.1.</summary>
    internal const int SmallBlockSize = 16;

    /// <summary>The default sample width in bytes when BYTEPIX is absent.</summary>
    internal const int DefaultSampleBytes = sizeof(int);

    /// <summary>The number of bits in a byte.</summary>
    internal const int ByteBits = 8;

    /// <summary>The maximum supported residual width.</summary>
    internal const int WordBits = sizeof(uint) * ByteBits;

    /// <summary>Gets the maximum folded residual for this sample width.</summary>
    internal uint Mask => uint.MaxValue >> (WordBits - SampleBits);

    /// <summary>Checks whether the image type has an interoperable lossless Rice representation.</summary>
    /// <param name="type">The FITS image sample type.</param>
    /// <returns>Whether lossless Rice can store the type.</returns>
    internal static bool Supports(FitsSampleType type) => type is FitsSampleType.UnsignedByte or FitsSampleType.Int16 or FitsSampleType.Int32;

    /// <summary>Selects the Rice parameters for a validated sample width.</summary>
    /// <param name="width">The sample width in bytes.</param>
    /// <returns>The block framing.</returns>
    internal static FitsRiceFormat ForWidth(int width)
    {
        const int ByteHeader = 3;
        const int ShortHeader = 4;
        const int IntegerHeader = 5;
        const uint ByteDirect = 7;
        const uint ShortDirect = 15;
        const uint IntegerDirect = 26;
        return width switch
        {
            sizeof(byte) => new(ByteBits, ByteHeader, ByteDirect),
            sizeof(short) => new(sizeof(short) * ByteBits, ShortHeader, ShortDirect),
            _ => new(WordBits, IntegerHeader, IntegerDirect),
        };
    }
}
