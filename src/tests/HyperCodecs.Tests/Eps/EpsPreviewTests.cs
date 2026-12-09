// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using static HyperCodecs.Tests.Eps.EpsTestFile;

namespace HyperCodecs.Tests.Eps;

/// <summary>Checks the EPSI hexadecimal preview reader.</summary>
public sealed class EpsPreviewTests
{
    /// <summary>The number of pixels in the wide preview rows.</summary>
    private const int WideWidth = 16;

    /// <summary>Refuses preview headers that are incomplete, empty or have extra words.</summary>
    /// <param name="arguments">The preview comment arguments.</param>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("1 1 0 1")]
    [Arguments("1 1 8 0")]
    [Arguments("1 1 8 1 9")]
    [Arguments("0 1 8 1")]
    [Arguments("x 1 8 1")]
    public async Task GetSize_InvalidPreviewHeader_ThrowsInvalidData(string arguments, CancellationToken cancellationToken)
    {
        var source = Text(Header, "%%BoundingBox: 0 0 1 1", "%%EndComments", $"%%BeginPreview: {arguments}", "%00", "%%EndPreview");

        await Assert.That(() => EpsImages.GetSize(source, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Refuses a preview that does not end with its end comment, or has a bad data line.</summary>
    /// <param name="dataLine">The line where the data should be.</param>
    /// <param name="end">The line where the end comment should be.</param>
    /// <param name="cancellationToken">Cancels reading.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("%00", "%%EndData")]
    [Arguments("00", "%%EndPreview")]
    [Arguments("", "%%EndPreview")]
    [Arguments("%%EndPreview", "%%EndPreview")]
    public async Task GetSize_BrokenPreviewLines_ThrowsInvalidData(string dataLine, string end, CancellationToken cancellationToken)
    {
        var source = Text(Header, "%%BoundingBox: 0 0 1 1", "%%EndComments", "%%BeginPreview: 1 1 8 1", dataLine, end);

        await Assert.That(() => EpsImages.GetSize(source, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Refuses sample depths other than one, two, four and eight bits.</summary>
    /// <param name="depth">The sample depth.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(3)]
    [Arguments(16)]
    public async Task Decode_UnsupportedDepth_ThrowsNotSupported(int depth, CancellationToken cancellationToken)
    {
        var source = Preview(1, 1, depth, "%00");
        var output = new byte[ImageSize.PixelBytes];

        await Assert.That(() => EpsImages.Decode(source, output, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Refuses sample data that is too short or too long for the preview.</summary>
    /// <param name="dataLine">The sample line.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("%0")]
    [Arguments("%FFFFFF")]
    [Arguments("%FF0")]
    public async Task Decode_WrongSampleCount_ThrowsInvalidData(string dataLine, CancellationToken cancellationToken)
    {
        var source = Preview(0x02, 1, 0x08, dataLine);
        var output = new byte[0x02 * ImageSize.PixelBytes];

        await Assert.That(() => EpsImages.Decode(source, output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Unpacks each packed depth with its most significant sample first and white as zero.</summary>
    /// <param name="depth">The sample depth.</param>
    /// <param name="dataLine">The packed sample byte.</param>
    /// <param name="first">The gray of the first pixel.</param>
    /// <param name="second">The gray of the second pixel.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(1, "%80", 0x00, 0xFF)]
    [Arguments(2, "%E4", 0x00, 0x55)]
    [Arguments(4, "%F0", 0x00, 0xFF)]
    [Arguments(8, "%00FF", 0xFF, 0x00)]
    public async Task Decode_PackedDepth_InvertsTheSamples(int depth, string dataLine, int first, int second, CancellationToken cancellationToken)
    {
        var source = Preview(0x02, 1, depth, dataLine);
        var output = new byte[0x02 * ImageSize.PixelBytes];

        _ = EpsImages.Decode(source, output, cancellationToken);

        await Assert.That(output[0]).IsEqualTo((byte)first);
        await Assert.That(output[ImageSize.PixelBytes]).IsEqualTo((byte)second);
        await Assert.That(output[ImageSize.PixelBytes - 1]).IsEqualTo(byte.MaxValue);
    }

    /// <summary>Decodes eight-bit rows whose digits are broken across comment lines.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_Gray8SplitAcrossLines_MatchesTheSingleLine(CancellationToken cancellationToken)
    {
        const string Digits = "00112233445566778899AABBCCDDEEFF";
        var single = Preview(WideWidth, 1, 0x08, $"%{Digits}");
        var split = Preview(WideWidth, 1, 0x08, $"%{Digits[..0x06]}", $"%{Digits[0x06..0x0E]}", $"%{Digits[0x0E..]}");
        var expected = new byte[WideWidth * ImageSize.PixelBytes];
        var actual = new byte[WideWidth * ImageSize.PixelBytes];

        _ = EpsImages.Decode(single, expected, cancellationToken);
        _ = EpsImages.Decode(split, actual, cancellationToken);

        await Assert.That(actual).IsEquivalentTo(expected);
        await Assert.That(expected[0]).IsEqualTo((byte)0xFF);
    }
}
