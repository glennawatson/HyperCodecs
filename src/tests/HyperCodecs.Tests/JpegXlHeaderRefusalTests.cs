// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Refuses each JPEG XL header feature outside the supported subset, using a fixture with one header bit flipped.</summary>
public sealed class JpegXlHeaderRefusalTests
{
    /// <summary>Checks that the flipped image header bit turns on the named unsupported feature and the decoder says so.</summary>
    /// <param name="fixture">The fixture file name.</param>
    /// <param name="position">The byte holding the bit.</param>
    /// <param name="bit">The bit to flip.</param>
    /// <param name="feature">The feature named in the refusal.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("jxl-modular-blocks-e10.jxl", 2, 0, "custom grayscale white points")]
    [Arguments("jxl-modular-blocks-e10.jxl", 5, 4, "custom grayscale white points")]
    [Arguments("jxl-modular-blocks-e10.jxl", 5, 5, "custom grayscale white points")]
    [Arguments("jxl-modular-blocks-e10.jxl", 5, 1, "embedded ICC colour")]
    [Arguments("jxl-modular-blocks-e10.jxl", 5, 0, "image extensions or custom transform data")]
    [Arguments("jxl-modular-blocks-e10.jxl", 7, 1, "image extensions or custom transform data")]
    [Arguments("jxl-modular-rgba-half-e4.jxl", 5, 4, "image extensions or custom transform data")]
    [Arguments("jxl-modular-blocks-e10.jxl", 2, 1, "non-8-bit samples")]
    [Arguments("jxl-modular-rgba-half-e4.jxl", 3, 6, "non-8-bit samples")]
    [Arguments("jxl-modular-rgba-half-e4.jxl", 4, 3, "non-8-bit samples")]
    [Arguments("jxl-modular-blocks-e10.jxl", 5, 2, "non-default RGB colour encoding")]
    [Arguments("jxl-modular-rgba-half-e4.jxl", 2, 0, "non-default RGB colour encoding")]
    [Arguments("jxl-modular-rgba-half-e4.jxl", 5, 1, "non-default RGB colour encoding")]
    [Arguments("jxl-modular-blocks-e10.jxl", 4, 5, "non-default extra channels")]
    [Arguments("jxl-modular-rgba-half-e4.jxl", 4, 6, "non-default extra channels")]
    [Arguments("jxl-modular-rgba-half-e4.jxl", 4, 7, "non-default extra channels")]
    [Arguments("jxl-modular-blocks-e10.jxl", 5, 6, "non-sRGB grayscale transfer")]
    [Arguments("jxl-modular-blocks-e10.jxl", 6, 1, "non-sRGB grayscale transfer")]
    [Arguments("jxl-modular-blocks-e10.jxl", 6, 4, "non-sRGB grayscale transfer")]
    [Arguments("jxl-modular-blocks-e10.jxl", 14, 0, "non-default global Modular data")]
    [Arguments("jxl-modular-rgba-half-e4.jxl", 12, 0, "non-default global Modular data")]
    [Arguments("jxl-modular-rgba-half-e4.jxl", 12, 1, "non-default global Modular data")]
    [Arguments("jxl-modular-blocks-e10.jxl", 14, 3, "compressed entropy context maps")]
    [Arguments("jxl-modular-rgba-half-e4.jxl", 13, 3, "compressed entropy context maps")]
    [Arguments("jxl-modular-rgba-half-e4.jxl", 13, 6, "compressed entropy context maps")]
    [Arguments("jxl-modular-rgba-half-e4.jxl", 13, 0, "more than eight Modular transforms")]
    [Arguments("jxl-modular-rgba-half-e4.jxl", 13, 4, "more than eight Modular transforms")]
    public Task Decode_FlippedImageHeaderBit_NamesTheUnsupportedFeature(string fixture, int position, int bit, string feature, CancellationToken cancellationToken) =>
        AssertRefused(fixture, position, bit, feature, cancellationToken);

    /// <summary>Checks that the flipped frame header bit turns on the named unsupported feature and the decoder says so.</summary>
    /// <param name="fixture">The fixture file name.</param>
    /// <param name="position">The byte holding the bit.</param>
    /// <param name="bit">The bit to flip.</param>
    /// <param name="feature">The feature named in the refusal.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("jxl-modular-blocks-e10.jxl", 8, 0, "VarDCT or non-regular frames")]
    [Arguments("jxl-modular-rgba-half-e4.jxl", 6, 0, "VarDCT or non-regular frames")]
    [Arguments("jxl-modular-rgba-half-e4.jxl", 6, 3, "VarDCT or non-regular frames")]
    [Arguments("jxl-modular-rgba-half-e4.jxl", 7, 1, "alpha upsampling")]
    [Arguments("jxl-modular-rgba-half-e4.jxl", 7, 2, "alpha upsampling")]
    [Arguments("jxl-modular-blocks-e10.jxl", 8, 7, "colour upsampling")]
    [Arguments("jxl-modular-rgba-half-e4.jxl", 6, 7, "colour upsampling")]
    [Arguments("jxl-modular-rgba-half-e4.jxl", 7, 0, "colour upsampling")]
    [Arguments("jxl-modular-blocks-e10.jxl", 10, 7, "frame extensions")]
    [Arguments("jxl-modular-rgba-half-e4.jxl", 9, 3, "frame extensions")]
    [Arguments("jxl-modular-rgba-half-e4.jxl", 9, 6, "frame extensions")]
    [Arguments("jxl-modular-blocks-e10.jxl", 8, 4, "frame flags or YCbCr colour")]
    [Arguments("jxl-modular-rgba-half-e4.jxl", 6, 4, "frame flags or YCbCr colour")]
    [Arguments("jxl-modular-rgba-half-e4.jxl", 6, 6, "frame flags or YCbCr colour")]
    [Arguments("jxl-modular-blocks-e10.jxl", 10, 0, "multiple frames")]
    [Arguments("jxl-modular-rgba-half-e4.jxl", 8, 4, "multiple frames")]
    [Arguments("jxl-modular-blocks-e10.jxl", 10, 1, "named frames")]
    [Arguments("jxl-modular-rgba-half-e4.jxl", 8, 5, "named frames")]
    [Arguments("jxl-modular-rgba-half-e4.jxl", 8, 6, "named frames")]
    [Arguments("jxl-modular-rgba-half-e4.jxl", 8, 2, "non-replacement alpha blending")]
    [Arguments("jxl-modular-rgba-half-e4.jxl", 8, 3, "non-replacement alpha blending")]
    [Arguments("jxl-modular-blocks-e10.jxl", 9, 6, "non-replacement blending")]
    [Arguments("jxl-modular-rgba-half-e4.jxl", 8, 0, "non-replacement blending")]
    [Arguments("jxl-modular-rgba-half-e4.jxl", 8, 1, "non-replacement blending")]
    [Arguments("jxl-modular-blocks-e10.jxl", 11, 3, "permuted group offsets")]
    [Arguments("jxl-modular-rgba-half-e4.jxl", 9, 7, "permuted group offsets")]
    [Arguments("jxl-modular-blocks-e10.jxl", 9, 3, "progressive or cropped frames")]
    [Arguments("jxl-modular-rgba-half-e4.jxl", 7, 5, "progressive or cropped frames")]
    [Arguments("jxl-modular-rgba-half-e4.jxl", 7, 7, "progressive or cropped frames")]
    [Arguments("jxl-modular-blocks-e10.jxl", 10, 3, "restoration filters")]
    [Arguments("jxl-modular-rgba-half-e4.jxl", 8, 7, "restoration filters")]
    [Arguments("jxl-modular-rgba-half-e4.jxl", 9, 2, "restoration filters")]
    public Task Decode_FlippedFrameHeaderBit_NamesTheUnsupportedFeature(string fixture, int position, int bit, string feature, CancellationToken cancellationToken) =>
        Decode_FlippedImageHeaderBit_NamesTheUnsupportedFeature(fixture, position, bit, feature, cancellationToken);

    /// <summary>Flips one bit of a fixture and checks that decoding is refused for the named feature.</summary>
    /// <param name="fixture">The fixture file name.</param>
    /// <param name="position">The byte holding the bit.</param>
    /// <param name="bit">The bit to flip.</param>
    /// <param name="feature">The feature named in the refusal.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous check.</returns>
    private static async Task AssertRefused(string fixture, int position, int bit, string feature, CancellationToken cancellationToken)
    {
        var file = await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", fixture), cancellationToken);
        file[position] ^= (byte)(1 << bit);
        var output = new byte[1 << 20];

        await Assert.That(() => ImageDecoders.Decode(file, output, cancellationToken)).Throws<NotSupportedException>().WithMessageContaining(feature);
    }
}
