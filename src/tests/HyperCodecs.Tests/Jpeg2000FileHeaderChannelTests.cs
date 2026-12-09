// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks which colour declarations the file header writer accepts and how ICC device signatures map to channel counts.</summary>
public sealed class Jpeg2000FileHeaderChannelTests
{
    /// <summary>One more than the largest colour space code, so that codes between and beyond the defined ones are tried.</summary>
    private const int LastCode = 0x20;

    /// <summary>Maps each ICC device colour signature to its channel count.</summary>
    /// <param name="signature">The ICC data colour space.</param>
    /// <param name="channels">The expected channel count.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0x47524159U, 1)]
    [Arguments(0x434D594BU, 0x4)]
    [Arguments(0x52474220U, 0x3)]
    [Arguments(0x58595A20U, 0x3)]
    [Arguments(0x4C616220U, 0x3)]
    [Arguments(0x4C757620U, 0x3)]
    [Arguments(0x59436272U, 0x3)]
    [Arguments(0x59787920U, 0x3)]
    [Arguments(0x48535620U, 0x3)]
    [Arguments(0x484C5320U, 0x3)]
    [Arguments(0x434D5920U, 0x3)]
    [Arguments(0x35434C52U, 0x5)]
    [Arguments(0x31434C52U, 0)]
    [Arguments(0x12345678U, 0)]
    [Arguments(0U, 0)]
    [Arguments(0x434D5900U, 0)]
    [Arguments(0x47524158U, 0)]
    [Arguments(0x434D594CU, 0)]
    [Arguments(0x4C616221U, 0)]
    [Arguments(0x4C757621U, 0)]
    [Arguments(0x48535621U, 0)]
    [Arguments(0x59787921U, 0)]
    [Arguments(0x59436273U, 0)]
    [Arguments(0x5A000000U, 0)]
    [Arguments(0xFFFFFFFFU, 0)]
    [Arguments(0x41434C52U, 0xA)]
    [Arguments(0x46434C52U, 0xF)]
    public async Task ProfileChannelCount_DeviceSignature_ReturnsTheChannelCount(uint signature, int channels) =>
        await Assert.That(Jpeg2000FileHeader.ProfileChannelCount(signature)).IsEqualTo(channels);

    /// <summary>Reads the hexadecimal channel count of an nCLR signature and rejects reserved digits.</summary>
    /// <param name="digit">The first signature byte.</param>
    /// <param name="channels">The expected channel count.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments((byte)'2', 0x2)]
    [Arguments((byte)'9', 0x9)]
    [Arguments((byte)'A', 0xA)]
    [Arguments((byte)'F', 0xF)]
    [Arguments((byte)'0', 0)]
    [Arguments((byte)'1', 0)]
    [Arguments((byte)':', 0)]
    [Arguments((byte)'@', 0)]
    [Arguments((byte)'G', 0)]
    public async Task MultiInkChannels_Digit_ReturnsTheChannelCount(byte digit, int channels) =>
        await Assert.That(Jpeg2000FileHeader.MultiInkChannels(digit)).IsEqualTo(channels);

    /// <summary>Writes a header for every colour space, wrapper and channel count and accepts only argument errors.</summary>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodePackedFile_EveryColorSpaceAndChannelCount_WritesOrRejectsTheArguments(CancellationToken token)
    {
        var written = 0;
        for (var code = 0; code <= LastCode; code++)
        {
            for (var channels = 1; channels <= 0x5; channels++)
            {
                var space = (Jpeg2000ColorSpace)code;
                written += TryWrite(space, channels, true, token) + TryWrite(space, channels, false, token);
            }
        }

        await Assert.That(written).IsGreaterThan(0);
    }

    /// <summary>Encodes one pixel with the given colour declaration.</summary>
    /// <param name="space">The colour space.</param>
    /// <param name="channels">The component count.</param>
    /// <param name="jpx">Whether to write JPX rather than JP2.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>One when the header was accepted, otherwise zero.</returns>
    private static int TryWrite(Jpeg2000ColorSpace space, int channels, bool jpx, CancellationToken token)
    {
        var file = new Jpeg2000FileOptions(space, default, default);
        var layout = new Jpeg2000PackedLayout(new(1, 1), channels, Jpeg2000SamplePrecision.ByteBits);
        var writer = new ArrayBufferWriter<byte>();
        try
        {
            if (jpx)
            {
                Jpeg2000Encoder.EncodePackedJpx(new byte[channels], layout, Jpeg2000EncodingOptions.Default, file, writer, token);
            }
            else
            {
                Jpeg2000Encoder.EncodePackedJp2(new byte[channels], layout, Jpeg2000EncodingOptions.Default, file, writer, token);
            }

            return 1;
        }
        catch (ArgumentException)
        {
            return 0;
        }
    }
}
