// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Icc;

/// <summary>Identifies the standard ICC.1 device channel arrangements.</summary>
internal static class IccDeviceSpace
{
    /// <summary>The grayscale colour space signature.</summary>
    internal const uint Gray = 0x47524159;

    /// <summary>The red-green-blue colour space signature.</summary>
    internal const uint RedGreenBlue = 0x52474220;

    /// <summary>The cyan-magenta-yellow-black colour space signature.</summary>
    internal const uint CyanMagentaYellowBlack = 0x434D594B;

    /// <summary>The four process colour channels.</summary>
    internal const int InkChannels = 4;

    /// <summary>The Luv colour space signature.</summary>
    private const uint Luv = 0x4C757620;

    /// <summary>The luma-chroma colour space signature.</summary>
    private const uint LumaChroma = 0x59436272;

    /// <summary>The Yxy colour space signature.</summary>
    private const uint Yxy = 0x59787920;

    /// <summary>The hue-saturation-value colour space signature.</summary>
    private const uint HueSaturationValue = 0x48535620;

    /// <summary>The hue-lightness-saturation colour space signature.</summary>
    private const uint HueLightnessSaturation = 0x484C5320;

    /// <summary>The cyan-magenta-yellow colour space signature.</summary>
    private const uint CyanMagentaYellow = 0x434D5920;

    /// <summary>Gets the signatures of the standard three-channel colour spaces.</summary>
    private static ReadOnlySpan<uint> ThreeChannelSpaces =>
    [
        RedGreenBlue,
        IccLookupProfileConnectionSpace.Xyz,
        IccLookupProfileConnectionSpace.Lab,
        Luv,
        LumaChroma,
        Yxy,
        HueSaturationValue,
        HueLightnessSaturation,
        CyanMagentaYellow,
    ];

    /// <summary>Reads standard and extended signatures from ICC.1 section 7.2.6.</summary>
    /// <param name="signature">The device space signature.</param>
    /// <returns>The device channel count, or zero for an unknown signature.</returns>
    internal static int Count(uint signature)
    {
        const uint Colorants = 0x00434C52;
        const uint SuffixMask = 0x00FFFFFF;
        const int PrefixShift = 24;
        if (signature == Gray)
        {
            return 1;
        }

        if (signature == CyanMagentaYellowBlack)
        {
            return InkChannels;
        }

        if (ThreeChannelSpaces.Contains(signature))
        {
            return IccLookupColorLookupTable.ProfileConnectionSpaceChannels;
        }

        return (signature & SuffixMask) == Colorants ? ReadDigit((byte)(signature >> PrefixShift)) : 0;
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
