// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Audio;

namespace HyperCodecs.Tests;

/// <summary>Checks the sample sizes the uncompressed sound decoder reads and refuses.</summary>
public sealed class PcmDecoderTests
{
    /// <summary>The sample rate of the tracks.</summary>
    private const int Hertz = 8_000;

    /// <summary>The bits of a whole number sample the decoder reads.</summary>
    private const int Bits32 = 32;

    /// <summary>The bits of a floating point sample the decoder reads.</summary>
    private const int Bits64 = 64;

    /// <summary>The bits of a sample of 5 bytes, which no decoder here reads.</summary>
    private const int FiveBytes = 40;

    /// <summary>The bits of a sample of 2 bytes.</summary>
    private const int Bits16 = 16;

    /// <summary>The 32 bit words of the test: silence, half scale and full negative scale.</summary>
    private static readonly int[] Words = [0, 0x4000_0000, int.MinValue];

    /// <summary>The samples those words stand for.</summary>
    private static readonly float[] WordSamples = [0F, 0.5F, -1F];

    /// <summary>The 64 bit floating point samples of the test.</summary>
    private static readonly double[] Doubles = [0.25D, -0.5D];

    /// <summary>The samples those doubles stand for.</summary>
    private static readonly float[] DoubleSamples = [0.25F, -0.5F];

    /// <summary>Checks that a coding and sample size the decoder does not read are refused.</summary>
    /// <param name="codec">The coding.</param>
    /// <param name="bits">The bits in a sample.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    [Arguments(MediaCodec.Pcm, FiveBytes)]
    [Arguments(MediaCodec.PcmFloat, Bits16)]
    [Arguments(MediaCodec.Mp3, Bits16)]
    public async Task Constructor_UnsupportedSample_Throws(MediaCodec codec, int bits) =>
        await Assert.That(() => Open(codec, bits)).Throws<NotSupportedException>();

    /// <summary>Checks that 32 bit whole number samples are scaled to the range from -1 to 1.</summary>
    /// <returns>The pending assertions.</returns>
    [Test]
    public async Task Decode_ThirtyTwoBitWords_ScaleToUnitRange()
    {
        var data = new byte[Words.Length * sizeof(int)];
        for (var index = 0; index < Words.Length; index++)
        {
            BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(index * sizeof(int)), Words[index]);
        }

        await Assert.That(Decode(MediaCodec.Pcm, Bits32, data)).IsEquivalentTo(WordSamples);
    }

    /// <summary>Checks that 64 bit floating point samples are narrowed to floats.</summary>
    /// <returns>The pending assertions.</returns>
    [Test]
    public async Task Decode_SixtyFourBitFloats_AreNarrowed()
    {
        var data = new byte[Doubles.Length * sizeof(double)];
        for (var index = 0; index < Doubles.Length; index++)
        {
            BinaryPrimitives.WriteDoubleLittleEndian(data.AsSpan(index * sizeof(double)), Doubles[index]);
        }

        await Assert.That(Decode(MediaCodec.PcmFloat, Bits64, data)).IsEquivalentTo(DoubleSamples);
    }

    /// <summary>Opens a decoder.</summary>
    /// <param name="codec">The coding.</param>
    /// <param name="bits">The bits in a sample.</param>
    /// <returns>The decoder.</returns>
    private static PcmDecoder Open(MediaCodec codec, int bits) => new(new(0, MediaTrackKind.Audio, codec, Hertz, 1, bits, 0, 0, Array.Empty<byte>()));

    /// <summary>Decodes one packet after a reset, which changes nothing.</summary>
    /// <param name="codec">The coding.</param>
    /// <param name="bits">The bits in a sample.</param>
    /// <param name="data">The packet bytes.</param>
    /// <returns>The samples.</returns>
    private static float[] Decode(MediaCodec codec, int bits, byte[] data)
    {
        using var decoder = Open(codec, bits);
        decoder.Reset();
        var packet = new MediaPacket();
        data.CopyTo(packet.Begin(0, data.Length, 0, 0, true));
        var output = new PcmBuffer();
        decoder.Decode(packet, output);
        return output.Samples.ToArray();
    }
}
