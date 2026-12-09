// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.JpegXl;

/// <summary>The prefix stream's optional LZ77 length coding.</summary>
/// <param name="Threshold">The first token representing a run rather than a literal.</param>
/// <param name="Minimum">The shortest run.</param>
/// <param name="Configuration">The hybrid coding of the length above the minimum.</param>
internal readonly record struct JpegXlRunCode(int Threshold, int Minimum, JpegXlHybridInteger Configuration)
{
    /// <summary>Gets whether the stream has an LZ77 distance context.</summary>
    internal bool Enabled => Minimum != 0;

    /// <summary>Reads LZ77 control fields from the stream.</summary>
    /// <param name="bits">The entropy reader.</param>
    /// <returns>The LZ77 coding settings.</returns>
    internal static JpegXlRunCode Read(ref JpegXlBits bits)
    {
        if (!bits.Flag())
        {
            return default;
        }

        var threshold = ReadThreshold(ref bits);
        var minimum = ReadMinimum(ref bits);
        const int LengthAlphabetLog = 8;
        return new(threshold, minimum, JpegXlHybridInteger.Read(ref bits, LengthAlphabetLog));
    }

    /// <summary>Reads the first run token selector.</summary>
    /// <param name="bits">The entropy reader.</param>
    /// <returns>The first run token.</returns>
    private static int ReadThreshold(ref JpegXlBits bits)
    {
        const int Standard = 224;
        const int Medium = 512;
        const int Large = 4096;
        const int CustomBits = 15;
        const int CustomBase = 8;
        return bits.Read(JpegXlBits.Selector) switch
        {
            0 => Standard,
            1 => Medium,
            JpegXlBits.Selector => Large,
            _ => CustomBase + (int)bits.Read(CustomBits),
        };
    }

    /// <summary>Reads the run length selector.</summary>
    /// <param name="bits">The entropy reader.</param>
    /// <returns>The shortest run length.</returns>
    private static int ReadMinimum(ref JpegXlBits bits)
    {
        const int Short = 3;
        const int Medium = 4;
        const int SmallBase = 5;
        const int LargeBase = 9;
        const int LargeBits = 8;
        return bits.Read(JpegXlBits.Selector) switch
        {
            0 => Short,
            1 => Medium,
            JpegXlBits.Selector => SmallBase + (int)bits.Read(JpegXlBits.Selector),
            _ => LargeBase + (int)bits.Read(LargeBits),
        };
    }
}
