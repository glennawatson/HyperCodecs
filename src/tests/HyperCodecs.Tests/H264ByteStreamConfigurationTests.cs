// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.H264;

namespace HyperCodecs.Tests;

/// <summary>Checks how a byte stream configuration is gathered from the parameter sets of an access unit.</summary>
public sealed class H264ByteStreamConfigurationTests
{
    /// <summary>The profile that allows 4:4:4 video and high bit depths.</summary>
    private const int HighPredictive = H264TestSequenceParameterSet.HighPredictiveProfile;

    /// <summary>The chroma format of 4:4:4 video.</summary>
    private const int ChromaFormat444 = 3;

    /// <summary>The bit depth of the high bit depth set.</summary>
    private const int TenBits = 10;

    /// <summary>The length a sequence set is cut to so that it is damaged.</summary>
    private const int TruncatedLength = 3;

    /// <summary>Gets an access unit with a delimiter, a sequence set, an enhancement message, a picture set and a slice.</summary>
    private static ReadOnlySpan<byte> AccessUnit =>
    [
        0, 0, 0, 1, 0x09, 0xF0,
        0, 0, 1, 0x67, 0x42, 0x0A,
        0, 0, 1, 0x06, 0x05,
        0, 0, 0, 1, 0x68, 0xCE,
        0, 0, 1, 0x65, 0x88, 0x84,
    ];

    /// <summary>Gets the expected configuration: the two sets, each after a four-byte start code.</summary>
    private static ReadOnlySpan<byte> Expected => [0, 0, 0, 1, 0x67, 0x42, 0x0A, 0, 0, 0, 1, 0x68, 0xCE];

    /// <summary>Gets an access unit with a slice but no sequence set.</summary>
    private static ReadOnlySpan<byte> SliceOnly => [0, 0, 1, 0x68, 0xCE, 0, 0, 1, 0x41, 0x9A];

    /// <summary>Checks that the parameter sets are kept, in order, and every other unit is left out.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task From_AccessUnitWithSets_KeepsOnlyTheSets()
    {
        var configuration = H264ByteStreamConfiguration.From(AccessUnit);
        await Assert.That(configuration).IsEquivalentTo(Expected.ToArray());
    }

    /// <summary>Checks that the size of a set in a profile beyond 8 bit 4:2:0 is read, as a container must open such a stream.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SizeOf_HighBitDepthSet_GivesTheCroppedSize()
    {
        var set = new H264TestSequenceParameterSet { ProfileIndicator = HighPredictive, ChromaFormat = ChromaFormat444, BitDepthLuma = TenBits, BitDepthChroma = TenBits };
        var size = H264ByteStreamConfiguration.SizeOf(WithStartCode(set.Build()));
        await Assert.That(size).IsEqualTo(new HyperCodecs.Images.ImageSize(set.Width, set.Height));
    }

    /// <summary>Checks that a damaged sequence set gives no size rather than an exception.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SizeOf_DamagedSet_IsNull()
    {
        var set = new H264TestSequenceParameterSet().Build();
        var size = H264ByteStreamConfiguration.SizeOf(WithStartCode(set.AsSpan(0, TruncatedLength)));
        await Assert.That(size).IsNull();
    }

    /// <summary>Checks that a configuration with no sequence set gives no size.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SizeOf_NoSequenceSet_IsNull()
    {
        var size = H264ByteStreamConfiguration.SizeOf(SliceOnly);
        await Assert.That(size).IsNull();
    }

    /// <summary>Checks that an access unit with no sequence set gives no configuration, since a picture set alone cannot start decoding.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task From_NoSequenceSet_IsEmpty()
    {
        var configuration = H264ByteStreamConfiguration.From(SliceOnly);
        await Assert.That(configuration.Length).IsEqualTo(0);
    }

    /// <summary>Puts a start code before a NAL unit.</summary>
    /// <param name="unit">The NAL unit.</param>
    /// <returns>The unit after a four-byte start code.</returns>
    private static byte[] WithStartCode(ReadOnlySpan<byte> unit) => [0, 0, 0, 1, .. unit];
}
