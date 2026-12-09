// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Bits;
using HyperCodecs.Flac;

namespace HyperCodecs.Tests;

/// <summary>Checks reconstruction from stereo differences that need 33 signed bits.</summary>
public sealed class FlacWideStereoTests
{
    /// <summary>The largest supported stereo assignment.</summary>
    private const int MidSide = 10;

    /// <summary>The first supported stereo assignment.</summary>
    private const int LeftSide = 8;

    /// <summary>The sample count used by the representative tests.</summary>
    private const int BlockSize = 37;

    /// <summary>A repeatable seed for the generated wire fixtures.</summary>
    private const string Seed = "0N0XIzNsQ0O2";

    /// <summary>Checks the four subframe types and wasted bits across the three stereo assignments.</summary>
    /// <param name="assignment">The layout in the frame header.</param>
    /// <param name="coding">The coding of the side subframe.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    [Arguments(8, 0)]
    [Arguments(8, 1)]
    [Arguments(8, 2)]
    [Arguments(8, 3)]
    [Arguments(8, 4)]
    [Arguments(9, 0)]
    [Arguments(9, 1)]
    [Arguments(9, 2)]
    [Arguments(9, 3)]
    [Arguments(9, 4)]
    [Arguments(10, 0)]
    [Arguments(10, 1)]
    [Arguments(10, 2)]
    [Arguments(10, 3)]
    [Arguments(10, 4)]
    public Task Decode_WideSide_ReconstructsStereo(int assignment, int coding) =>
        CheckAsync(FlacWideStereoInput.Create(assignment, (FlacWideStereoInput.Coding)coding, BlockSize, coding));

    /// <summary>Varies subframe coding, vector tail lengths and the signs of differences.</summary>
    /// <returns>The pending property test.</returns>
    [Test]
    public Task Decode_GeneratedWideSide_ReconstructsStereo()
    {
        const int MinimumBlock = 16;
        const int MaximumBlock = 193;
        const int Cases = 128;
        return Gen.Select(
            Gen.Int[LeftSide, MidSide],
            Gen.Int[0, (int)FlacWideStereoInput.Coding.Wasted],
            Gen.Int[MinimumBlock, MaximumBlock],
            Gen.Int,
            static (assignment, coding, size, seed) => FlacWideStereoInput.Create(assignment, (FlacWideStereoInput.Coding)coding, size, seed))
            .SampleAsync(CheckAsync, seed: Seed, iter: Cases, threads: 1);
    }

    /// <summary>Checks integer reconstruction before the public float conversion drops low bits.</summary>
    /// <param name="assignment">The stereo assignment in the frame header.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    [Arguments(8)]
    [Arguments(9)]
    [Arguments(10)]
    public async Task Restore_ExtremeAndOddDifferences_PreservesEveryPcmBit(int assignment)
    {
        const int Stereo = 2;
        var fixture = FlacWideStereoInput.Create(assignment, FlacWideStereoInput.Coding.Verbatim, BlockSize, 1);
        var expected = fixture.Samples;
        var left = new int[BlockSize];
        var right = new int[BlockSize];
        var side = new long[BlockSize];
        for (var index = 0; index < side.Length; index++)
        {
            var leftSample = expected[index * Stereo];
            var rightSample = expected[(index * Stereo) + 1];
            side[index] = (long)leftSample - rightSample;
            left[index] = assignment == MidSide ? (int)(((long)leftSample + rightSample) >> 1) : leftSample;
            right[index] = rightSample;
        }

        FlacWideStereo.Restore(side, left, right, assignment);
        var actual = new int[expected.Length];
        for (var index = 0; index < side.Length; index++)
        {
            actual[index * Stereo] = left[index];
            actual[(index * Stereo) + 1] = right[index];
        }

        await Assert.That(actual.AsSpan().SequenceEqual(expected)).IsTrue();
    }

    /// <summary>Checks the signed residual boundary before wider predictor reconstruction.</summary>
    /// <param name="quotient">The number of unary zeroes.</param>
    /// <param name="remainder">The 30 low bits of the Rice symbol.</param>
    /// <param name="valid">Whether the symbol represents a permitted residual.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    [Arguments(3, 0x3FFF_FFFEU, true)]
    [Arguments(3, 0x3FFF_FFFFU, false)]
    [Arguments(4, 0U, false)]
    public async Task ReadRice_AtSignedResidualLimit_RejectsOutOfRange(int quotient, uint remainder, bool valid)
    {
        const int BufferBytes = 8;
        const int Rice5Method = 0x10;
        const int RiceHeaderBits = 6;
        const int ParameterBits = 5;
        const int Parameter = 30;
        Span<byte> encoded = stackalloc byte[BufferBytes];
        var writer = new MostSignificantBitWriter(encoded);
        writer.Write(Rice5Method, RiceHeaderBits);
        writer.Write(Parameter, ParameterBits);
        writer.Write(1, quotient + 1);
        writer.Write(remainder, Parameter);
        var length = writer.Complete();
        var reader = new MostSignificantBitReader(encoded[..length]);
        Span<long> samples = stackalloc long[1];
        var decoded = FlacResidual.Read(ref reader, 1, 0, samples);
        var value = samples[0];
        await Assert.That(decoded).IsEqualTo(valid);
        if (valid)
        {
            await Assert.That(value).IsEqualTo((long)int.MaxValue);
        }
    }

    /// <summary>Decodes one packet through the usual container and compares the normalized PCM.</summary>
    /// <param name="fixture">The complete stream and its original samples.</param>
    /// <returns>The pending assertions.</returns>
    /// <exception cref="InvalidDataException">The fixture could not be opened.</exception>
    private static async Task CheckAsync(FlacWideStereoInputFixture fixture)
    {
        await using var stream = new MemoryStream(fixture.Encoded, writable: false);
        using var container = MediaContainers.Open(stream) ?? throw new InvalidDataException("The synthesized FLAC did not open.");
        using var decoder = AudioDecoders.Create(container.Tracks[0]) ?? throw new InvalidDataException("The synthesized FLAC has no decoder.");
        var packet = new MediaPacket();
        await Assert.That(container.ReadPacket(packet)).IsTrue();
        var output = new PcmBuffer();
        decoder.Decode(packet, output);
        await Assert.That(output.Count).IsEqualTo(fixture.Samples.Length);
        var scale = MathF.ScaleB(1, 1 - FlacWideStereoInput.Depth);
        for (var index = 0; index < output.Count; index++)
        {
            var expected = BitConverter.SingleToInt32Bits(fixture.Samples[index] * scale);
            var actual = BitConverter.SingleToInt32Bits(output.Samples[index]);
            if (actual != expected)
            {
                await Assert.That(actual).IsEqualTo(expected);
            }
        }
    }
}
