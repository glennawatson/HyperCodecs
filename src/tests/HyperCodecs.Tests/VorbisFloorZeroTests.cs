// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Bits;
using HyperCodecs.Vorbis;

namespace HyperCodecs.Tests;

/// <summary>Checks Vorbis Floor 0 through the audio decoder and its packet-level validation.</summary>
public sealed class VorbisFloorZeroTests
{
    /// <summary>The number of samples returned after the first pair of blocks overlap.</summary>
    private const int OverlapSamples = 128;

    /// <summary>One step in signed 16-bit PCM.</summary>
    private const float Tolerance = 1F / 32_768F;

    /// <summary>The size of the generated malformed packet sample set.</summary>
    private const int Cases = 64;

    /// <summary>The selector bit's position in the first byte of this synthetic packet.</summary>
    private const int InvalidBook = 0x80;

    /// <summary>The high value after six amplitude bits are placed above the packet type bit.</summary>
    private const int MaximumAmplitudeField = 0x7E;

    /// <summary>Checks odd and even LSP orders, including a final codeword with one extra coefficient.</summary>
    /// <param name="order">The number of angles decoded per floor.</param>
    /// <returns>The pending assertions.</returns>
    [Test]
    [Arguments(VorbisFloorZeroInput.ShortOdd)]
    [Arguments(VorbisFloorZeroInput.ShortEven)]
    [Arguments(VorbisFloorZeroInput.LongOdd)]
    [Arguments(VorbisFloorZeroInput.LongEven)]
    public async Task Decode_FloorZero_MatchesReferencePcm(int order)
    {
        using var decoder = CreateDecoder(order);
        var output = new PcmBuffer();
        decoder.Decode(VorbisFloorZeroInput.CreatePacket(order, alternate: false), output);
        await Assert.That(output.Count).IsEqualTo(0);

        decoder.Decode(VorbisFloorZeroInput.CreatePacket(order, alternate: true), output);
        await Assert.That(output.Count).IsEqualTo(OverlapSamples);
        await Assert.That(MaximumError(output.Samples, Reference(order))).IsLessThanOrEqualTo(Tolerance);
    }

    /// <summary>Checks that a reserved codebook selector drops the packet without advancing the overlap.</summary>
    /// <returns>The pending property test.</returns>
    [Test]
    public Task Decode_GeneratedReservedSelectors_DoNotAdvanceOverlap() =>
        Gen.Byte[1, MaximumAmplitudeField >> 1].SampleAsync(AssertInvalidSelectorAsync, iter: Cases, threads: 1);

    /// <summary>Checks that an end-of-packet between amplitude and the last coefficient marks the floor unused.</summary>
    /// <returns>The pending assertions.</returns>
    /// <exception cref="InvalidDataException">The synthetic setup does not declare Floor 0.</exception>
    [Test]
    public async Task Decode_TruncatedLineSpectralPairCodewords_ReportsUnused()
    {
        var setup = VorbisSetup.Parse(VorbisFloorZeroInput.Identification, VorbisFloorZeroInput.Setup);
        var floor = setup.Floors[0].LineSpectralPair ?? throw new InvalidDataException("No Floor 0 in the synthetic setup.");
        const byte PartialPacket = 0x08;
        var reader = new LeastSignificantBitReader([PartialPacket]);
        var gains = new float[OverlapSamples];
        var presence = VorbisLineSpectralPairFloors.Decode(ref reader, floor, setup.Codebooks, OverlapSamples, gains);
        await Assert.That(presence).IsEqualTo(VorbisFloorPresence.Absent);
        await Assert.That(gains.AsSpan().IndexOfAnyExcept(0F)).IsEqualTo(-1);
    }

    /// <summary>Checks that an explicitly uncoded floor produces silence without requiring residue bits.</summary>
    /// <returns>The pending assertions.</returns>
    [Test]
    public async Task Decode_ZeroAmplitude_OutputsSilence()
    {
        const int Order = VorbisFloorZeroInput.LongOdd;
        using var decoder = CreateDecoder(Order);
        var packet = new MediaPacket();
        packet.Begin(0, 1, 0, 0, true)[0] = 0;
        var output = new PcmBuffer();
        decoder.Decode(packet, output);
        decoder.Decode(packet, output);
        await Assert.That(output.Count).IsEqualTo(OverlapSamples);
        await Assert.That(output.Samples.IndexOfAnyExcept(0F)).IsEqualTo(-1);
    }

    /// <summary>Checks that invalid analysis dimensions or a missing vector book reject the setup.</summary>
    /// <param name="order">The coded order byte.</param>
    /// <param name="rate">The low byte of the analysis rate.</param>
    /// <param name="barkSize">The low byte of the Bark map size.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(0, 1, 1)]
    [Arguments(1, 0, 1)]
    [Arguments(1, 1, 0)]
    [Arguments(1, 1, 1)]
    public async Task Read_InvalidConfiguration_RejectsTheFloor(byte order, byte rate, byte barkSize) =>
        await Assert.That(() => ReadConfiguration(order, rate, barkSize)).Throws<InvalidDataException>();

    /// <summary>Rejects a nonfinite floor response before it can reach audio output.</summary>
    /// <param name="frequencyCount">The number of singular frequencies, including a full vector.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(1)]
    [Arguments(4)]
    public async Task Evaluate_SingularResponse_IsInvalid(int frequencyCount)
    {
        const double TwiceCosineAtZero = 2D;
        Span<double> angles = [0D];
        var bands = new VorbisLineSpectralPairBand[frequencyCount];
        bands.AsSpan().Fill(new(1, TwiceCosineAtZero));
        var finite = VorbisLineSpectralPairResponse.Evaluate(angles, bands, 1, 1, new float[frequencyCount]);
        await Assert.That(finite).IsFalse();
    }

    /// <summary>Reads synthetic Floor 0 settings without supplying a vector book.</summary>
    /// <param name="order">The coded order byte.</param>
    /// <param name="rate">The low byte of the sample rate.</param>
    /// <param name="barkSize">The low byte of the Bark map size.</param>
    /// <returns>The parsed configuration if accepted.</returns>
    private static VorbisLineSpectralPairFloor ReadConfiguration(byte order, byte rate, byte barkSize)
    {
        // The following fields are all zero, including the reference to the missing book zero.
        var reader = new LeastSignificantBitReader([order, rate, 0, barkSize, 0, 0, 0, 0, 0]);
        return VorbisLineSpectralPairFloors.Read(ref reader, [], OverlapSamples, OverlapSamples);
    }

    /// <summary>Checks a randomized nonzero amplitude followed by the reserved book selector.</summary>
    /// <param name="amplitude">The raw six-bit amplitude.</param>
    /// <returns>The pending assertions.</returns>
    private static async Task AssertInvalidSelectorAsync(byte amplitude)
    {
        const int Order = VorbisFloorZeroInput.LongOdd;
        using var decoder = CreateDecoder(Order);
        var output = new PcmBuffer();
        decoder.Decode(VorbisFloorZeroInput.CreatePacket(Order, alternate: false), output);
        var invalid = new MediaPacket();
        invalid.Begin(0, 1, 0, 0, true)[0] = (byte)(InvalidBook | (amplitude << 1));
        decoder.Decode(invalid, output);
        await Assert.That(output.Count).IsEqualTo(0);

        decoder.Decode(VorbisFloorZeroInput.CreatePacket(Order, alternate: true), output);
        await Assert.That(output.Count).IsEqualTo(OverlapSamples);
        await Assert.That(MaximumError(output.Samples, Reference(Order))).IsLessThanOrEqualTo(Tolerance);
    }

    /// <summary>Creates the normal decoder for a synthetic floor.</summary>
    /// <param name="order">The number of LSP angles.</param>
    /// <returns>The open decoder.</returns>
    /// <exception cref="InvalidDataException">The setup was rejected by the factory.</exception>
    private static AudioDecoder CreateDecoder(int order) =>
        AudioDecoders.Create(VorbisFloorZeroInput.CreateTrack(order)) ?? throw new InvalidDataException("The synthetic Floor 0 track did not open.");

    /// <summary>Measures the greatest sample difference in the checked prefix.</summary>
    /// <param name="actual">The managed decoder output.</param>
    /// <param name="expected">IEEE 754 bits from libvorbis output for our generated packets.</param>
    /// <returns>The greatest absolute difference.</returns>
    private static float MaximumError(ReadOnlySpan<float> actual, ReadOnlySpan<uint> expected)
    {
        var largest = 0F;
        for (var index = 0; index < expected.Length; index++)
        {
            largest = Math.Max(largest, Math.Abs(actual[index] - BitConverter.UInt32BitsToSingle(expected[index])));
        }

        return largest;
    }

    /// <summary>Returns the first libvorbis samples from each test stream, as IEEE 754 bits.</summary>
    /// <param name="order">The number of LSP angles in the fixture.</param>
    /// <returns>The reference prefix for the order.</returns>
    private static ReadOnlySpan<uint> Reference(int order) => order switch
    {
        VorbisFloorZeroInput.ShortOdd => [0x3AC3A736, 0xB8541C3F, 0x3AD18F05, 0xB8689F2F, 0x3AFFBF95, 0xB88804A2, 0x3B507857, 0xBABA729A, 0xBBF8F2F8, 0xBA77C348, 0xBAA10795, 0xB9F1BB80],
        VorbisFloorZeroInput.ShortEven => [0x3D6FAD3A, 0xBD41233A, 0x3D1DFBB6, 0xBCE9F95B, 0x3CA75C35, 0xBC0E7650, 0x3A553974, 0x3C6ED70E, 0xBD028AF6, 0x3CC057AD, 0xBC972908, 0x3C424841],
        VorbisFloorZeroInput.LongOdd => [0x3ACFA0E3, 0x39D6BD65, 0x3ADA9916, 0x39E26F56, 0x3AE51BCA, 0x39A4992D, 0x3B298CDC, 0xBAF62A76, 0xBBECB724, 0xBAF53694, 0xBACA2171, 0xBA69670F],
        _ => [0x3B20E397, 0xBAB51D35, 0x3B2ACB76, 0xBAC292B9, 0x3B46CCC1, 0xBAB3AD45, 0x3B922E53, 0xBA026CE4, 0xBC2149B9, 0x3A9F71B3, 0xBABBFD07, 0xB826959F],
    };
}
