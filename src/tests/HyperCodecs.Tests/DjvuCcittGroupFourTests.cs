// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using static HyperCodecs.Tests.DjvuTestFiles;

namespace HyperCodecs.Tests;

/// <summary>Checks the DjVu Smmr header and stripe framing around the Group 4 data.</summary>
public sealed class DjvuCcittGroupFourTests
{
    /// <summary>The length of the common Smmr header.</summary>
    private const int HeaderLength = 8;

    /// <summary>The offset of the flag byte.</summary>
    private const int FlagOffset = 3;

    /// <summary>The offset of the width field's low byte.</summary>
    private const int WidthLowOffset = 5;

    /// <summary>The offset of the stripe height field.</summary>
    private const int StripeHeightOffset = HeaderLength;

    /// <summary>The offset of the first stripe length.</summary>
    private const int FirstStripeLengthOffset = HeaderLength + sizeof(ushort);

    /// <summary>The flag value for an unknown bit.</summary>
    private const byte UnknownFlag = 0x04;

    /// <summary>Rejects headers that are short, have the wrong magic or disagree with INFO.</summary>
    /// <param name="kind">Which defect to build.</param>
    /// <param name="cancellationToken">Cancels the decode.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("short")]
    [Arguments("magic")]
    [Arguments("width")]
    public async Task Decode_DamagedHeader_ThrowsInvalidData(string kind, CancellationToken cancellationToken)
    {
        var payload = CreateStripedPayload(0x02);
        payload = kind switch
        {
            "short" => payload[..(HeaderLength - 1)],
            "magic" => [(byte)'X', .. payload[1..]],
            _ => WithByte(payload, WidthLowOffset, MaskWidth + 1),
        };

        await AssertRejectsAsync(payload, cancellationToken);
    }

    /// <summary>Rejects flag bits the format does not define.</summary>
    /// <param name="cancellationToken">Cancels the decode.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_UnknownFlag_ThrowsNotSupported(CancellationToken cancellationToken)
    {
        var payload = WithByte(CreateStripedPayload(0x02), FlagOffset, UnknownFlag);
        var source = Wrap(CreatePage(CreateChunk("Smmr"u8, payload)));
        var output = new byte[new ImageSize(MaskWidth, MaskRows).RedGreenBlueAlphaByteCount];

        await Assert.That(() => DjvuImages.Decode(source, 0, output, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Rejects striped data that is cut off or inconsistent.</summary>
    /// <param name="kind">Which defect to build.</param>
    /// <param name="cancellationToken">Cancels the decode.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("no-height")]
    [Arguments("zero-height")]
    [Arguments("no-length")]
    [Arguments("long-stripe")]
    [Arguments("extra-data")]
    public async Task Decode_DamagedStripes_ThrowsInvalidData(string kind, CancellationToken cancellationToken)
    {
        var payload = CreateStripedPayload(0x02);
        payload = kind switch
        {
            "no-height" => payload[..StripeHeightOffset],
            "zero-height" => [.. payload[..StripeHeightOffset], 0, 0],
            "no-length" => payload[..(FirstStripeLengthOffset + 1)],
            "long-stripe" => WithByte(payload, FirstStripeLengthOffset + sizeof(uint) - 1, byte.MaxValue),
            _ => [.. payload, 0],
        };

        await AssertRejectsAsync(payload, cancellationToken);
    }

    /// <summary>Applies one byte change to a copy of the payload.</summary>
    /// <param name="payload">The original payload.</param>
    /// <param name="offset">The byte to change.</param>
    /// <param name="value">The new value.</param>
    /// <returns>The changed copy.</returns>
    private static byte[] WithByte(byte[] payload, int offset, int value)
    {
        var copy = payload.ToArray();
        copy[offset] = (byte)value;
        return copy;
    }

    /// <summary>Checks that a page holding the payload is rejected as damaged.</summary>
    /// <param name="payload">The Smmr payload.</param>
    /// <param name="cancellationToken">Cancels the decode.</param>
    /// <returns>A task representing the asynchronous check.</returns>
    private static async Task AssertRejectsAsync(byte[] payload, CancellationToken cancellationToken)
    {
        var source = Wrap(CreatePage(CreateChunk("Smmr"u8, payload)));
        var output = new byte[new ImageSize(MaskWidth, MaskRows).RedGreenBlueAlphaByteCount];

        await Assert.That(() => DjvuImages.Decode(source, 0, output, cancellationToken)).Throws<InvalidDataException>();
    }
}
