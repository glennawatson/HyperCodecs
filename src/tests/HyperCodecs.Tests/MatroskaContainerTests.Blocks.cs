// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Matroska;

namespace HyperCodecs.Tests;

/// <summary>Tests how the Matroska reader treats laced blocks whose lacing is damaged, and the numbers it reads.</summary>
public sealed partial class MatroskaContainerTests
{
    /// <summary>The flag bits of Xiph lacing.</summary>
    private const int XiphFlags = 0x02;

    /// <summary>The flag bits of EBML lacing.</summary>
    private const int EbmlFlags = 0x06;

    /// <summary>The flag bits of fixed size lacing.</summary>
    private const int FixedFlags = 0x04;

    /// <summary>The count byte of a laced block of three frames.</summary>
    private const byte ThreeFrames = 2;

    /// <summary>A four byte floating point number.</summary>
    private const float Single = 1.5F;

    /// <summary>An eight byte floating point number.</summary>
    private const double Double = 2.25D;

    /// <summary>Checks that a laced block with no frame count is damaged.</summary>
    /// <param name="flags">The lacing flag bits.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(XiphFlags)]
    [Arguments(FixedFlags)]
    [Arguments(EbmlFlags)]
    public async Task Block_LacedWithoutAFrameCount_GivesNoFrames(int flags)
    {
        var block = MakeBlock(flags, 0);
        await Assert.That(Split(block, block.Length).Count).IsEqualTo(0);
    }

    /// <summary>Checks that laced blocks whose lengths are damaged give no frames.</summary>
    /// <param name="flags">The lacing flag bits.</param>
    /// <param name="lacing">The bytes after the frame count.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(EbmlFlags, new byte[] { 0x00, 0x00 })]
    [Arguments(EbmlFlags, new byte[] { 0x80, 0x00 })]
    [Arguments(XiphFlags, new byte[] { 0xFF })]
    [Arguments(XiphFlags, new byte[] { 0x7F, 0x7F })]
    public async Task Block_WithDamagedLacing_GivesNoFrames(int flags, byte[] lacing)
    {
        var block = MakeBlock(flags, lacing.Length + 1);
        block[BlockHeader] = ThreeFrames;
        lacing.CopyTo(block, BlockHeader + 1);
        await Assert.That(Split(block, block.Length).Count).IsEqualTo(0);
    }

    /// <summary>Checks the floating point numbers that EBML allows.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadFloat_FourEightAndOtherLengths_ReadsTheNumberOrZero()
    {
        byte[] four = [0x3F, 0xC0, 0x00, 0x00];
        byte[] eight = [0x40, 0x02, 0x00, 0x00, 0x00, 0x00, 0x00, 0x00];
        await Assert.That(Ebml.ReadFloat(four)).IsEqualTo(Single);
        await Assert.That(Ebml.ReadFloat(eight)).IsEqualTo(Double);
        await Assert.That(Ebml.ReadFloat(four.AsSpan(0, 1))).IsEqualTo(0D);
    }
}
