// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Webp;

namespace HyperCodecs.Tests;

/// <summary>Checks the prefix code length reader on streams it must reject.</summary>
public sealed class WebpCodeLengthsTests
{
    /// <summary>The alphabet size smaller than the symbol count the stream declares.</summary>
    private const int SmallAlphabet = 3;

    /// <summary>The initial capacity of the tree storage.</summary>
    private const int Capacity = 8;

    /// <summary>Rejects a length list whose declared symbol count exceeds the alphabet.</summary>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Read_SymbolCountPastTheAlphabet_Throws()
    {
        // Normal code, four length codes (17 and 18 get length 1), a limit field of two plus three symbols.
        byte[] stream = [0x20, 0x01, 0x62, 0, 0, 0, 0, 0];
        await Assert.That(() => ReadLengths(stream)).Throws<InvalidDataException>();
    }

    /// <summary>Reads code lengths for a small alphabet from the stream.</summary>
    /// <param name="stream">The packed bits.</param>
    /// <returns>The number of added symbols.</returns>
    private static int ReadLengths(byte[] stream)
    {
        var bits = new WebpBits(stream);
        var trees = new WebpPrefixTrees(Capacity);
        try
        {
            return WebpCodeLengths.Read(ref bits, ref trees, SmallAlphabet);
        }
        finally
        {
            trees.Dispose();
        }
    }
}
