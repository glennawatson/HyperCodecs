// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Mp3;

namespace HyperCodecs.Tests;

/// <summary>Checks the free bit rate of layers 1 and 2: how a header with no rate is read and how the length of its frames is found.</summary>
public sealed class Mp2FreeFormatTests
{
    /// <summary>A layer 2 header of MPEG 1 with the free bit rate, 44.1 kHz, no padding and a single channel.</summary>
    private const string LayerTwoHeader = "FFFD00C0";

    /// <summary>The same header with the padding bit set.</summary>
    private const string LayerTwoPaddedHeader = "FFFD02C0";

    /// <summary>The same header at 48 kHz, which is another stream.</summary>
    private const string LayerTwoOtherRateHeader = "FFFD04C0";

    /// <summary>A layer 1 header of MPEG 1 with the free bit rate, 44.1 kHz, no padding and a single channel.</summary>
    private const string LayerOneHeader = "FFFF00C0";

    /// <summary>The same layer 1 header with the padding bit set.</summary>
    private const string LayerOnePaddedHeader = "FFFF02C0";

    /// <summary>A header with a fixed rate: layer 2, 128 kilobits a second.</summary>
    private const string FixedHeader = "FFFD80C0";

    /// <summary>The bytes of the frames the tests build, without padding.</summary>
    private const int Unpadded = 24;

    /// <summary>The bytes of a header.</summary>
    private const int HeaderLength = 4;

    /// <summary>The bytes of a layer 1 padding slot.</summary>
    private const int LayerOneSlot = 4;

    /// <summary>Checks that the next header of the same stream gives the length, with padding taken off, and that look-alikes are passed over.</summary>
    /// <param name="first">The first header.</param>
    /// <param name="second">The header after the frame.</param>
    /// <param name="frameLength">The distance to the second header.</param>
    /// <param name="expected">The expected bytes of a frame without padding, or -1.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(LayerTwoHeader, LayerTwoHeader, 24, 24)]
    [Arguments(LayerTwoPaddedHeader, LayerTwoHeader, 25, 24)]
    [Arguments(LayerOneHeader, LayerOneHeader, 24, 24)]
    [Arguments(LayerOnePaddedHeader, LayerOneHeader, 28, 24)]
    [Arguments(LayerTwoHeader, LayerTwoOtherRateHeader, 24, -1)]
    [Arguments(LayerTwoHeader, "00000000", 24, -1)]
    public async Task FindUnpaddedLength_NextHeaderOfTheSameStream_GivesTheLength(string first, string second, int frameLength, int expected)
    {
        var data = new byte[frameLength + HeaderLength];
        Convert.FromHexString(first).CopyTo(data, 0);
        Convert.FromHexString(second).CopyTo(data, frameLength);
        data[HeaderLength + 1] = 0xFF;
        _ = Mp3FrameHeader.TryParseFreeFormat(data, out var header);

        await Assert.That(Mp3FreeFormat.FindUnpaddedLength(data, header)).IsEqualTo(expected);
    }

    /// <summary>Checks that the search ends at the end of the data when no later header is there.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FindUnpaddedLength_NoLaterHeader_IsMinusOne()
    {
        var data = new byte[Unpadded];
        Convert.FromHexString(LayerTwoHeader).CopyTo(data, 0);
        _ = Mp3FrameHeader.TryParseFreeFormat(data, out var header);

        await Assert.That(Mp3FreeFormat.FindUnpaddedLength(data, header)).IsEqualTo(-1);
    }

    /// <summary>Checks that a free format header gets its frame length from the unpadded length, with one slot for padding.</summary>
    /// <param name="header">The header.</param>
    /// <param name="expected">The expected frame length.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(LayerTwoHeader, Unpadded)]
    [Arguments(LayerTwoPaddedHeader, Unpadded + 1)]
    [Arguments(LayerOneHeader, Unpadded)]
    [Arguments(LayerOnePaddedHeader, Unpadded + LayerOneSlot)]
    public async Task WithLength_AddsThePaddingSlot(string header, int expected)
    {
        _ = Mp3FrameHeader.TryParseFreeFormat(Convert.FromHexString(header), out var parsed);

        await Assert.That(Mp3FreeFormat.WithLength(parsed, Unpadded).FrameLength).IsEqualTo(expected);
    }

    /// <summary>Checks that a free rate is read only when asked for, and then has no rate and no length.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task TryParse_FreeBitRate_IsReadOnlyAsFreeFormat()
    {
        var free = Convert.FromHexString(LayerTwoHeader);

        await Assert.That(Mp3FrameHeader.TryParse(free, out _)).IsFalse();
        await Assert.That(Mp3FrameHeader.TryParseFreeFormat(free, out var header)).IsTrue();
        await Assert.That(header.IsFreeFormat).IsTrue();
        await Assert.That(header.BitRate).IsEqualTo(0);
        await Assert.That(header.FrameLength).IsEqualTo(0);
        await Assert.That(header.PaddingBytes).IsEqualTo(1);
        await Assert.That(Mp3FrameHeader.TryParse(Convert.FromHexString(FixedHeader), out var fixedRate)).IsTrue();
        await Assert.That(fixedRate.IsFreeFormat).IsFalse();
        await Assert.That(Mp3FrameHeader.TryParseFreeFormat(Convert.FromHexString(LayerOneHeader), out var layerOne)).IsTrue();
        await Assert.That(layerOne.PaddingBytes).IsEqualTo(LayerOneSlot);
    }
}
