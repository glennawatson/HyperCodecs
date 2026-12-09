// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Images.Icc;

namespace HyperCodecs.Tests;

/// <summary>Checks packed ICC rows with and without separate opacity, and with black point compensation.</summary>
public sealed class IccRowOpacityTests
{
    /// <summary>The bits in each device sample.</summary>
    private const int ByteBits = 8;

    /// <summary>The bits in each compact matrix sample.</summary>
    private const int NibbleBits = 4;

    /// <summary>The number of pixels in a row.</summary>
    private const int Pixels = 1000;

    /// <summary>The seed of the generated samples.</summary>
    private const int Seed = 77;

    /// <summary>The source luminance used for compensation.</summary>
    private const double SourceBlack = 0.05;

    /// <summary>The alpha offset in a blue-green-red-alpha pixel.</summary>
    private const int Alpha = ImageSize.PixelBytes - 1;

    /// <summary>The number of device channels of the lookup profile.</summary>
    private const int LookupChannels = IccLookupTestInput.Channels;

    /// <summary>The number of device channels of the matrix profile.</summary>
    private const int MatrixChannels = 3;

    /// <summary>Renders prepared byte lookup rows that carry no separate opacity.</summary>
    /// <param name="modern">Whether to use a multi-stage rather than legacy lookup.</param>
    /// <param name="token">Cancels the work.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task PreparedByteLookup_WithoutOpacity_IsOpaque(bool modern, CancellationToken token)
    {
        var device = new byte[Pixels * LookupChannels];
        new SeededRandom(Seed).NextBytes(device);
        var output = new byte[Pixels * ImageSize.PixelBytes];
        var profile = IccRenderingTestProfile.CreateLookup(modern, lab: true, relative: true);
        IccLookupTransform.Read(IccProfile.Read(profile, token), token).TransformToBlueGreenRedAlpha(new(device, Pixels, ByteBits), output, token);
        await Assert.That(AllOpaque(output)).IsTrue();
    }

    /// <summary>Renders matrix rows with separate opacity and with compensation.</summary>
    /// <param name="compensate">Whether to apply black point compensation.</param>
    /// <param name="withOpacity">Whether the row carries separate alpha.</param>
    /// <param name="token">Cancels the work.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(false, false)]
    [Arguments(false, true)]
    [Arguments(true, false)]
    [Arguments(true, true)]
    public async Task MatrixRow_OpacityAndCompensation_WriteAlpha(bool compensate, bool withOpacity, CancellationToken token)
    {
        var device = new byte[Pixels * MatrixChannels * NibbleBits / ByteBits];
        var opacity = new byte[Pixels];
        var random = new SeededRandom(Seed);
        random.NextBytes(device);
        random.NextBytes(opacity);
        var profile = IccProfile.Read(IccRenderingTestProfile.CreateMatrix(token), token);
        var adjustment = compensate ? IccProfileConnectionSpaceAdjustment.BlackPointCompensation(SourceBlack, 0) : default;
        var transform = IccMatrixTransform.Read(profile, IccLookupIntent.RelativeColorimetric, adjustment, token);
        var output = new byte[Pixels * ImageSize.PixelBytes];
        transform.TransformToBlueGreenRedAlpha(new(device, Pixels, NibbleBits, [], withOpacity ? opacity : []), output, token);
        for (var index = 0; index < Pixels; index++)
        {
            var expected = withOpacity ? opacity[index] : byte.MaxValue;
            await Assert.That(output[(index * ImageSize.PixelBytes) + Alpha]).IsEqualTo(expected);
        }
    }

    /// <summary>Checks that every alpha byte is fully opaque.</summary>
    /// <param name="output">The blue-green-red-alpha pixels.</param>
    /// <returns>Whether all alpha bytes are 255.</returns>
    private static bool AllOpaque(ReadOnlySpan<byte> output)
    {
        for (var offset = Alpha; offset < output.Length; offset += ImageSize.PixelBytes)
        {
            if (output[offset] != byte.MaxValue)
            {
                return false;
            }
        }

        return true;
    }
}
