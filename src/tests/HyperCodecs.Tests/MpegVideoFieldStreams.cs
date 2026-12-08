// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Builds small interlaced MPEG-2 elementary streams from separately coded fields.</summary>
internal static class MpegVideoFieldStreams
{
    /// <summary>The sequence header of a 16 by 16 sequence and the extension that makes it interlaced.</summary>
    private static readonly byte[] SequenceBytes =
    [
        0x00, 0x00, 0x01, 0xB3, 0x01, 0x00, 0x10, 0x13, 0x00, 0x00, 0x60, 0xA0,
        0x00, 0x00, 0x01, 0xB5, 0x14, 0x82, 0x00, 0x01, 0x00, 0x00,
    ];

    /// <summary>The headers of an intra picture with a temporal reference of zero.</summary>
    private static readonly byte[] PictureHeader = [0x00, 0x00, 0x01, 0x00, 0x00, 0x0F, 0xFF, 0xF8];

    /// <summary>The extension of a top field.</summary>
    private static readonly byte[] TopExtension = [0x00, 0x00, 0x01, 0xB5, 0x8F, 0xFF, 0xF1, 0x00, 0x00];

    /// <summary>The extension of a bottom field.</summary>
    private static readonly byte[] BottomExtension = [0x00, 0x00, 0x01, 0xB5, 0x8F, 0xFF, 0xF2, 0x00, 0x00];

    /// <summary>The extension of a frame picture.</summary>
    private static readonly byte[] FrameExtension = [0x00, 0x00, 0x01, 0xB5, 0x8F, 0xFF, 0xF3, 0x00, 0x00];

    /// <summary>The slice of one intra macroblock.</summary>
    private static readonly byte[] Slice = [0x00, 0x00, 0x01, 0x01, 0x0B, 0x34, 0xA5, 0x22, 0x20];

    /// <summary>The sequence end code.</summary>
    private static readonly byte[] End = [0x00, 0x00, 0x01, 0xB7];

    /// <summary>Gets the sequence headers.</summary>
    /// <returns>The bytes.</returns>
    internal static byte[] Sequence() => SequenceBytes;

    /// <summary>Gets an intra top field.</summary>
    /// <returns>The bytes.</returns>
    internal static byte[] Top() => [.. PictureHeader, .. TopExtension, .. Slice];

    /// <summary>Gets an intra bottom field.</summary>
    /// <returns>The bytes.</returns>
    internal static byte[] Bottom() => [.. PictureHeader, .. BottomExtension, .. Slice];

    /// <summary>Gets an intra frame picture.</summary>
    /// <returns>The bytes.</returns>
    internal static byte[] Frame() => [.. PictureHeader, .. FrameExtension, .. Slice];

    /// <summary>Gets the sequence end code.</summary>
    /// <returns>The bytes.</returns>
    internal static byte[] Terminator() => End;
}
