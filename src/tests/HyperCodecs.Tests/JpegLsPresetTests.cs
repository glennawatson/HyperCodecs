// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Images.JpegLs;
using static HyperCodecs.Tests.JpegLsTestStream;

namespace HyperCodecs.Tests;

/// <summary>Checks the coding parameters that a JPEG-LS preset segment can set.</summary>
public sealed class JpegLsPresetTests
{
    /// <summary>The size of the output buffer.</summary>
    private const int BufferBytes = 64;

    /// <summary>The largest eight-bit sample value.</summary>
    private const ushort Maximum = 255;

    /// <summary>A sample value that eight bits cannot hold.</summary>
    private const ushort BeyondEightBits = 300;

    /// <summary>The default first threshold for eight-bit samples.</summary>
    private const ushort FirstThreshold = 3;

    /// <summary>The default second threshold for eight-bit samples.</summary>
    private const ushort SecondThreshold = 7;

    /// <summary>The default third threshold for eight-bit samples.</summary>
    private const ushort ThirdThreshold = 21;

    /// <summary>The default reset value.</summary>
    private const ushort Reset = 64;

    /// <summary>A reset value below the permitted range.</summary>
    private const ushort LowReset = 2;

    /// <summary>A threshold above the maximum sample value.</summary>
    private const ushort HighThreshold = 300;

    /// <summary>A threshold between the first and the maximum.</summary>
    private const ushort MiddleThreshold = 10;

    /// <summary>A threshold above the middle one.</summary>
    private const ushort UpperThreshold = 20;

    /// <summary>A threshold larger than the others that the tests combine it with.</summary>
    private const ushort LargestThreshold = 30;

    /// <summary>The pixel that a grey sample of one decodes to.</summary>
    private static readonly byte[] GreySample = [1, 1, 1, byte.MaxValue];

    /// <summary>Checks that a preset segment of the wrong length, or with values that no sample range allows, is refused.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_InvalidPreset_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        byte[][] streams =
        [
            Grey(1, 1, Segment(PresetCode, CodingParametersType, 0, 0)),
            Grey(1, 1, Preset(BeyondEightBits, 0, 0, 0, 0)),
            Grey(1, 1, Preset(Maximum, MiddleThreshold, UpperThreshold, HighThreshold, Reset)),
            Grey(1, 1, Preset(Maximum, UpperThreshold, MiddleThreshold, LargestThreshold, Reset)),
            Grey(1, 1, Preset(Maximum, MiddleThreshold, LargestThreshold, UpperThreshold, Reset)),
            Grey(1, 1, Preset(Maximum, 0, 0, 0, LowReset)),
            Grey(1, 1, Preset(Maximum, 0, 0, 0, BeyondEightBits)),
        ];
        foreach (var stream in streams)
        {
            await Assert.That(() => JpegLsImage.Decode(stream, new byte[BufferBytes], cancellationToken)).Throws<InvalidDataException>();
        }
    }

    /// <summary>Checks that a threshold that a nonzero allowed error leaves no room for is refused.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_FirstThresholdNotAboveNear_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var stream = Join(StartOfImage, Frame(1, 1, 1), Preset(Maximum, 1, UpperThreshold, LargestThreshold, Reset), Scan(1, 0, 0, 1), [SampleOne], EndOfImage);
        await Assert.That(() => JpegLsImage.Decode(stream, new byte[BufferBytes], cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that explicit thresholds and a reset value are used in place of the defaults.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_ExplicitThresholds_ProducesTheImage(CancellationToken cancellationToken)
    {
        var stream = Grey(1, 1, Preset(Maximum, FirstThreshold, SecondThreshold, ThirdThreshold, Reset));
        var output = new byte[ImageSize.PixelBytes];
        await Assert.That(JpegLsImage.Decode(stream, output, cancellationToken)).IsEqualTo(new(1, 1));
        await Assert.That(output).IsEquivalentTo(GreySample);
    }

    /// <summary>Makes a coding parameters preset segment.</summary>
    /// <param name="maximum">The largest sample value.</param>
    /// <param name="first">The first threshold.</param>
    /// <param name="second">The second threshold.</param>
    /// <param name="third">The third threshold.</param>
    /// <param name="reset">The reset value.</param>
    /// <returns>The segment.</returns>
    private static byte[] Preset(ushort maximum, ushort first, ushort second, ushort third, ushort reset)
    {
        ushort[] values = [maximum, first, second, third, reset];
        return Segment(PresetCode, [CodingParametersType, .. values.SelectMany(static value => new[] { (byte)(value >> 8), (byte)value })]);
    }
}
