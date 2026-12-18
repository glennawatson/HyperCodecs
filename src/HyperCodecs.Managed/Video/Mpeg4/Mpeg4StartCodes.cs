// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Mpeg4;

/// <summary>The start code values of ISO/IEC 14496-2 Table 6-3 and a search for the next one.</summary>
internal static class Mpeg4StartCodes
{
    /// <summary>The last video object start code.</summary>
    internal const byte LastVideoObject = 0x1F;

    /// <summary>The first video object layer start code.</summary>
    internal const byte FirstLayer = 0x20;

    /// <summary>The last video object layer start code.</summary>
    internal const byte LastLayer = 0x2F;

    /// <summary>The visual object sequence start code.</summary>
    internal const byte Sequence = 0xB0;

    /// <summary>The user data start code.</summary>
    internal const byte UserData = 0xB2;

    /// <summary>The group of video object planes start code.</summary>
    internal const byte Group = 0xB3;

    /// <summary>The visual object start code.</summary>
    internal const byte VisualObject = 0xB5;

    /// <summary>The video object plane start code.</summary>
    internal const byte Plane = 0xB6;

    /// <summary>The number of bytes in the start code prefix and its value.</summary>
    internal const int Length = 4;

    /// <summary>The short video header start code, which H.263 baseline pictures use in place of the MPEG-4 layers.</summary>
    internal const int ShortHeaderMask = 0xFC;

    /// <summary>The value of the third byte of a short video header start code once the low two bits are masked.</summary>
    internal const int ShortHeaderValue = 0x80;

    /// <summary>Finds the next start code prefix.</summary>
    /// <param name="data">The bytes to search.</param>
    /// <param name="start">The index to begin the search at.</param>
    /// <returns>The index of the first zero byte of the prefix, or -1 when no complete start code remains.</returns>
    internal static int FindNext(ReadOnlySpan<byte> data, int start)
    {
        ReadOnlySpan<byte> prefix = [0, 0, 1];
        if (start > data.Length - Length)
        {
            return -1;
        }

        var found = data[start..].IndexOf(prefix);
        return found < 0 || start + found > data.Length - Length ? -1 : start + found;
    }

    /// <summary>Tests whether a picture begins with the short video header start code.</summary>
    /// <param name="data">The picture bytes.</param>
    /// <returns><see langword="true"/> for an H.263 baseline picture start code.</returns>
    internal static bool IsShortHeader(ReadOnlySpan<byte> data) =>
        data.Length >= 3 && data[0] == 0 && data[1] == 0 && (data[2] & ShortHeaderMask) == ShortHeaderValue;
}
