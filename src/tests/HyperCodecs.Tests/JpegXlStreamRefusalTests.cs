// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Rejects each kind of invalid JPEG XL entropy or frame data, using a fixture with one bit flipped.</summary>
public sealed class JpegXlStreamRefusalTests
{
    /// <summary>Checks that the flipped bit produces the named invalid-data failure.</summary>
    /// <param name="fixture">The fixture file name.</param>
    /// <param name="position">The byte holding the bit.</param>
    /// <param name="bit">The bit to flip.</param>
    /// <param name="message">The text of the failure.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("jxl-modular-flat-e10.jxl", 20, 5, "ANS count repeat exceeds the alphabet")]
    [Arguments("jxl-modular-blocks-e10.jxl", 21, 4, "ANS distribution repeats a symbol")]
    [Arguments("jxl-modular-blocks-e10.jxl", 21, 3, "ANS frequency lies outside the symbol alphabet")]
    [Arguments("jxl-modular-blocks-e4.jxl", 22, 2, "ANS histogram exceeds the normalised frequency")]
    [Arguments("jxl-modular-grad-e8.jxl", 17, 5, "Modular predictor")]
    [Arguments("jxl-modular-blocks-e10.jxl", 14, 2, "hybrid integer configuration")]
    [Arguments("jxl-modular-blocks-e10.jxl", 15, 0, "hybrid integer configuration")]
    [Arguments("jxl-modular-blocks-e10.jxl", 17, 4, "hybrid integer configuration")]
    [Arguments("jxl-modular-blocks-e10.jxl", 15, 2, "hybrid integer field widths")]
    [Arguments("jxl-modular-blocks-e10.jxl", 12, 6, "Unexpected data after the last JPEG XL frame")]
    public async Task Decode_FlippedBit_IsRejectedAsInvalidData(string fixture, int position, int bit, string message, CancellationToken cancellationToken)
    {
        var file = await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", fixture), cancellationToken);
        file[position] ^= (byte)(1 << bit);
        var output = new byte[1 << 20];

        await Assert.That(() => ImageDecoders.Decode(file, output, cancellationToken)).Throws<InvalidDataException>().WithMessageContaining(message);
    }

    /// <summary>Refuses an image wider than one Modular group.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_WidthBeyondOneGroup_IsRefused(CancellationToken cancellationToken)
    {
        const int SizeByte = 3;
        const int GroupBit = 3;
        var file = await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", "jxl-modular-blocks-e1.jxl"), cancellationToken);
        file[SizeByte] ^= 1 << GroupBit;
        var output = new byte[1 << 20];

        await Assert.That(() => ImageDecoders.Decode(file, output, cancellationToken)).Throws<NotSupportedException>().WithMessageContaining("multiple Modular groups");
    }
}
