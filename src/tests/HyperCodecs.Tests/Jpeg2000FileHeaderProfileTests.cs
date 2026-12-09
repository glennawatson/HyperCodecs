// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks the ICC profile and colour space validation done before a JPEG 2000 file is written.</summary>
public sealed class Jpeg2000FileHeaderProfileTests
{
    /// <summary>The position of the profile connection space signature in an ICC header.</summary>
    private const int ConnectionSpaceOffset = 20;

    /// <summary>The number of channels of a five-colour device.</summary>
    private const int FiveChannels = 5;

    /// <summary>The number of channels of a cyan, magenta, yellow, black device.</summary>
    private const int FourChannels = 4;

    /// <summary>The number of bytes in the empty tag payload.</summary>
    private const int ProfilePayloadBytes = 12;

    /// <summary>Rejects a profile whose connection space is neither XYZ nor Lab.</summary>
    /// <param name="jpx">Whether to write a Part 2 file.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task EncodePacked_UnsupportedConnectionSpace_Throws(bool jpx, CancellationToken token)
    {
        var profile = IccLookupTestInput.CreateProfile(ProfilePayloadBytes, "GRAY"u8, false);
        "RGB "u8.CopyTo(profile.AsSpan(ConnectionSpaceOffset));

        await Assert.That(() => Encode(1, new(default, default, profile), jpx, token)).Throws<ArgumentException>();
    }

    /// <summary>Rejects a restricted JP2 profile that uses Lab, which only Part 2 allows.</summary>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodePackedJp2_LabConnectionSpace_Throws(CancellationToken token)
    {
        var profile = IccLookupTestInput.CreateProfile(ProfilePayloadBytes, "GRAY"u8, true);

        await Assert.That(() => Encode(1, new(default, default, profile), false, token)).Throws<ArgumentException>();
    }

    /// <summary>Rejects component counts that need a profile when none is supplied.</summary>
    /// <param name="channels">The number of colour channels.</param>
    /// <param name="jpx">Whether to write a Part 2 file.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(2, true)]
    [Arguments(FourChannels, false)]
    public async Task EncodePacked_NoProfileForChannelCount_Throws(int channels, bool jpx, CancellationToken token) =>
        await Assert.That(() => Encode(channels, default, jpx, token)).Throws<ArgumentException>();

    /// <summary>Accepts a profile that describes five device channels with a Lab connection space.</summary>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task EncodePackedJpx_FiveColorDevice_Writes(CancellationToken token)
    {
        var profile = IccLookupTestInput.CreateProfile(ProfilePayloadBytes, "5CLR"u8, true);

        var written = Encode(FiveChannels, new(default, default, profile), true, token);

        await Assert.That(written).IsGreaterThan(0);
    }

    /// <summary>Rejects profiles whose device signature gives a different, reserved or unknown channel count.</summary>
    /// <param name="signature">The four-character device colour space.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("ACLR")]
    [Arguments("0CLR")]
    [Arguments("ABCD")]
    public async Task EncodePackedJpx_DeviceChannelCountMismatch_Throws(string signature, CancellationToken token)
    {
        var profile = IccLookupTestInput.CreateProfile(ProfilePayloadBytes, System.Text.Encoding.ASCII.GetBytes(signature), true);

        await Assert.That(() => Encode(FiveChannels, new(default, default, profile), true, token)).Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Encodes zero-valued 8-bit samples with the given metadata.</summary>
    /// <param name="channels">The number of channels.</param>
    /// <param name="metadata">The colour metadata.</param>
    /// <param name="jpx">Whether to write Part 2 rather than JP2.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>The number of bytes written.</returns>
    private static int Encode(int channels, in Jpeg2000FileOptions metadata, bool jpx, CancellationToken token)
    {
        var layout = new Jpeg2000PackedLayout(new(1, 1), channels, Jpeg2000SamplePrecision.ByteBits);
        var writer = new ArrayBufferWriter<byte>();
        var samples = new byte[channels];
        if (jpx)
        {
            Jpeg2000Encoder.EncodePackedJpx(samples, layout, Jpeg2000EncodingOptions.Default, metadata, writer, token);
        }
        else
        {
            Jpeg2000Encoder.EncodePackedJp2(samples, layout, Jpeg2000EncodingOptions.Default, metadata, writer, token);
        }

        return writer.WrittenCount;
    }
}
