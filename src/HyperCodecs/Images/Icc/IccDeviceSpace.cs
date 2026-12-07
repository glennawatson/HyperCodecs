// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Icc;

/// <summary>Identifies the standard ICC.1 device channel arrangements.</summary>
internal static class IccDeviceSpace
{
    /// <summary>The grayscale colour space signature.</summary>
    internal const uint Gray = 0x47524159;

    /// <summary>The RGB colour space signature.</summary>
    internal const uint Rgb = 0x52474220;

    /// <summary>The CMYK colour space signature.</summary>
    internal const uint Cmyk = 0x434D594B;

    /// <summary>The four process colour channels.</summary>
    internal const int InkChannels = 4;

    /// <summary>Reads standard and extended signatures from ICC.1 section 7.2.6.</summary>
    /// <param name="signature">The device space signature.</param>
    /// <returns>The device channel count, or zero for an unknown signature.</returns>
    internal static int Count(uint signature)
    {
        const uint Luv = 0x4C757620;
        const uint Ycbcr = 0x59436272;
        const uint Yxy = 0x59787920;
        const uint Hsv = 0x48535620;
        const uint Hls = 0x484C5320;
        const uint Cmy = 0x434D5920;
        const uint Colorants = 0x00434C52;
        const uint SuffixMask = 0x00FFFFFF;
        const int PrefixShift = 24;
        return signature switch
        {
            Gray => 1,
            Cmyk => InkChannels,
            Rgb or IccLookupPcs.Xyz or IccLookupPcs.Lab or Luv or Ycbcr or Yxy or Hsv or Hls or Cmy => IccLookupClut.PcsChannels,
            _ when (signature & SuffixMask) == Colorants => ReadDigit((byte)(signature >> PrefixShift)),
            _ => 0,
        };
    }

    /// <summary>Parses the leading digit of a multichannel colour signature.</summary>
    /// <param name="digit">The leading hexadecimal digit.</param>
    /// <returns>The channel count, or zero for a reserved signature.</returns>
    private static int ReadDigit(byte digit)
    {
        const int HexA = 10;
        return digit switch
        {
            >= (byte)'2' and <= (byte)'9' => digit - '0',
            >= (byte)'A' and <= (byte)'F' => digit - 'A' + HexA,
            _ => 0,
        };
    }
}
