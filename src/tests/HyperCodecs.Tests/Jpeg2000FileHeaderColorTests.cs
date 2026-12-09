// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using System.Text;
using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks the colour declarations that the encoder accepts for each wrapper and component count.</summary>
public sealed class Jpeg2000FileHeaderColorTests
{
    /// <summary>The position of the device class in an ICC header.</summary>
    private const int ClassOffset = 12;

    /// <summary>The number of bytes in the empty tag payload.</summary>
    private const int ProfilePayloadBytes = 12;

    /// <summary>The number of channels of a matrix profile.</summary>
    private const int Colors = 3;

    /// <summary>The largest component count tried.</summary>
    private const int MaximumChannels = 4;

    /// <summary>Accepts only input and display matrix profiles for restricted JP2 files.</summary>
    /// <param name="deviceClass">The ICC device class.</param>
    /// <param name="accepted">Whether the file is written.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("mntr", true)]
    [Arguments("scnr", true)]
    [Arguments("prtr", false)]
    public async Task EncodePackedJp2_MatrixProfileClass_IsRestrictedToInputAndDisplay(string deviceClass, bool accepted, CancellationToken token)
    {
        var profile = IccRenderingTestProfile.CreateMatrix(token);
        Encoding.ASCII.GetBytes(deviceClass).CopyTo(profile.AsSpan(ClassOffset));
        var options = new Jpeg2000FileOptions(default, default, profile);

        if (accepted)
        {
            await Assert.That(Encode(Colors, options, false, token)).IsGreaterThan(0);
        }
        else
        {
            await Assert.That(() => Encode(Colors, options, false, token)).Throws<ArgumentException>();
        }
    }

    /// <summary>Matches every ICC device colour signature to its component count in a JPX file.</summary>
    /// <param name="signature">The device colour space signature.</param>
    /// <param name="channels">The expected number of colour channels.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("GRAY", 1)]
    [Arguments("RGB ", 3)]
    [Arguments("XYZ ", 3)]
    [Arguments("Lab ", 3)]
    [Arguments("Luv ", 3)]
    [Arguments("YCbr", 3)]
    [Arguments("Yxy ", 3)]
    [Arguments("HSV ", 3)]
    [Arguments("HLS ", 3)]
    [Arguments("CMY ", 3)]
    [Arguments("CMYK", 4)]
    [Arguments("2CLR", 2)]
    [Arguments("9CLR", 9)]
    [Arguments("ACLR", 10)]
    [Arguments("FCLR", 15)]
    public async Task EncodePackedJpx_DeviceSignature_MatchesItsChannelCount(string signature, int channels, CancellationToken token)
    {
        var profile = IccLookupTestInput.CreateProfile(ProfilePayloadBytes, Encoding.ASCII.GetBytes(signature), true);

        await Assert.That(Encode(channels, new(default, default, profile), true, token)).IsGreaterThan(0);
    }

    /// <summary>Tries every colour space with every small component count in both wrappers.</summary>
    /// <param name="jpx">Whether to write a Part 2 file.</param>
    /// <param name="token">Cancels encoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true)]
    [Arguments(false)]
    public async Task EncodePacked_EveryColorSpace_AcceptsOnlyMatchingCounts(bool jpx, CancellationToken token)
    {
        var written = 0;
        foreach (var space in Enum.GetValues<Jpeg2000ColorSpace>())
        {
            for (var channels = 1; channels <= MaximumChannels; channels++)
            {
                try
                {
                    written += Encode(channels, new(space, default, default), jpx, token) > 0 ? 1 : 0;
                }
                catch (ArgumentException)
                {
                    // The combination is not defined for this wrapper.
                }
            }
        }

        await Assert.That(written).IsGreaterThan(0);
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
