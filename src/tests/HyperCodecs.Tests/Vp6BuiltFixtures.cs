// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>The VP6 fixture files the test project builds itself, and their names.</summary>
internal static class Vp6BuiltFixtures
{
    /// <summary>The name of the interlaced 32 by 32 AVI file.</summary>
    internal const string InterlacedSquare = "vp6-built-interlaced-32x32";

    /// <summary>The name of the interlaced 32 by 64 AVI file.</summary>
    internal const string InterlacedTall = "vp6-built-interlaced-32x64";

    /// <summary>The name of the AVI file of the Flash orientation with the simple profile.</summary>
    internal const string Simple = "vp6f-built-simple-48x48";

    /// <summary>The name of the range coded Flash Video file.</summary>
    internal const string Flash = "vp6f-built-clip";

    /// <summary>The name of the Flash Video file whose levels run up to the largest the token categories can code.</summary>
    internal const string Extreme = "vp6f-built-extreme";

    /// <summary>The name of the Huffman coded Flash Video file.</summary>
    internal const string Huffman = "vp6f-built-huffman";

    /// <summary>The name of the Flash Video file with an alpha plane.</summary>
    internal const string Alpha = "vp6a-built-alpha";

    /// <summary>The AVI extension.</summary>
    internal const string AviExtension = ".avi";

    /// <summary>The Flash Video extension.</summary>
    internal const string FlvExtension = ".flv";

    /// <summary>The width and height of the simple profile clip.</summary>
    private const int SimpleSide = 48;

    /// <summary>The width of the interlaced clips.</summary>
    private const int InterlacedWidth = 32;

    /// <summary>The height of the square interlaced clip.</summary>
    private const int SquareHeight = 32;

    /// <summary>The height of the tall interlaced clip.</summary>
    private const int TallHeight = 64;

    /// <summary>The crop byte of the range coded clip: two columns and one row cut, so 46 by 31.</summary>
    private const byte FlashCrop = 0x21;

    /// <summary>The crop byte of the Huffman clip: one column and three rows cut, so 63 by 45.</summary>
    private const byte HuffmanCrop = 0x13;

    /// <summary>The crop byte of the alpha clip: one column and one row cut, so 47 by 31.</summary>
    private const byte AlphaCrop = 0x11;

    /// <summary>Builds every fixture file.</summary>
    /// <returns>The files.</returns>
    internal static List<Vp6BuiltFixture> All() =>
    [
        new(InterlacedSquare, AviExtension, Vp6TestVideoFiles.Avi("VP60", InterlacedWidth, SquareHeight, Vp6BuiltClips.InterlacedSquare())),
        new(InterlacedTall, AviExtension, Vp6TestVideoFiles.Avi("VP62", InterlacedWidth, TallHeight, Vp6BuiltClips.InterlacedTall())),
        new(Simple, AviExtension, Vp6TestVideoFiles.Avi("VP6F", SimpleSide, SimpleSide, Vp6BuiltClips.Simple())),
        new(Flash, FlvExtension, Vp6TestVideoFiles.Flv(Vp6TestVideoFiles.FlvVp6Codec, FlashCrop, Vp6BuiltClips.Flash())),
        new(Extreme, FlvExtension, Vp6TestVideoFiles.Flv(Vp6TestVideoFiles.FlvVp6Codec, 0, Vp6BuiltClips.Extreme())),
        new(Huffman, FlvExtension, Vp6TestVideoFiles.Flv(Vp6TestVideoFiles.FlvVp6Codec, HuffmanCrop, Vp6BuiltClips.Huffman())),
        new(Alpha, FlvExtension, Vp6TestVideoFiles.Flv(Vp6TestVideoFiles.FlvVp6AlphaCodec, AlphaCrop, Vp6BuiltClips.Alpha())),
    ];
}
