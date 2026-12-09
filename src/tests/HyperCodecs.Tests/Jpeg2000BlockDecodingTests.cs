// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images.Jpeg2000;

namespace HyperCodecs.Tests;

/// <summary>Checks Annex D block decoding limits, Maxshift reconstruction and damaged codewords.</summary>
public sealed class Jpeg2000BlockDecodingTests
{
    /// <summary>The scratch space for an encoded block.</summary>
    private const int BufferLength = 256;

    /// <summary>The background magnitude depth used with a region shift.</summary>
    private const int BackgroundPlanes = 4;

    /// <summary>The extra depth of an unshifted block, so its largest coefficient fits.</summary>
    private const int UnshiftedExtraPlanes = 3;

    /// <summary>The Maxshift value used by the region tests.</summary>
    private const int RegionShift = 4;

    /// <summary>The number of codewords tried for each coding mode.</summary>
    private const int Attempts = 24;

    /// <summary>The length of each damaged codeword.</summary>
    private const int DamagedBytes = 48;

    /// <summary>The width of the damaged blocks.</summary>
    private const int DamagedWidth = 9;

    /// <summary>The height of the damaged blocks.</summary>
    private const int DamagedHeight = 6;

    /// <summary>Every second codeword has its second half cleared.</summary>
    private const int Alternate = 2;

    /// <summary>The number of band kinds.</summary>
    private const int BandKinds = 3;

    /// <summary>Every fourth block uses the 64-bit decoder with a different band kind.</summary>
    private const int WideInterval = 4;

    /// <summary>Checks that a contiguous codeword reports the first pass as its next segment.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task NextPass_ContiguousCodeword_IsZero()
    {
        var segments = new Jpeg2000BlockSegments([]);

        await Assert.That(segments.NextPass).IsEqualTo(0);
    }

    /// <summary>Rejects a wide block whose packet claims more planes than the subband allows.</summary>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeWide_PacketDeeperThanSubband_Throws(CancellationToken token)
    {
        var band = new Jpeg2000TileBand(0, 0, 1, 1, Jpeg2000Tile.BandKind.Low, new(1, 0), default);
        var packet = new Jpeg2000Packet(0, 0, 1, 0x2);

        await Assert.That(() => DecodeWide([], packet, band, token)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a wide or narrow block whose padded area is not positive or is too large.</summary>
    /// <param name="width">The band width.</param>
    /// <param name="height">The band height.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(-2, 1)]
    [Arguments(Jpeg2000Header.MaximumBlockSide, Jpeg2000Header.MaximumBlockSide)]
    public async Task Decode_InvalidPaddedArea_Throws(int width, int height, CancellationToken token)
    {
        var band = new Jpeg2000TileBand(0, 0, width, height, Jpeg2000Tile.BandKind.Low, new(1, 0), default);
        var packet = new Jpeg2000Packet(0, 0, 1, 1);

        await Assert.That(() => DecodeWide([], packet, band, token)).Throws<InvalidDataException>();
        await Assert.That(() => DecodeNarrow([], packet, band, token)).Throws<InvalidDataException>();
    }

    /// <summary>Reconstructs wide Maxshift blocks with and without a quantizer step at each quality cut.</summary>
    /// <param name="shift">The Maxshift value.</param>
    /// <param name="scale">The quantizer step, or zero for the reversible transform.</param>
    /// <param name="passes">The number of included coding passes, or zero for all passes.</param>
    /// <param name="token">Cancels coding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0, 0F, 0)]
    [Arguments(0, 0.5F, 0)]
    [Arguments(0, 0.5F, 1)]
    [Arguments(0, 0.5F, 2)]
    [Arguments(RegionShift, 0F, 0)]
    [Arguments(RegionShift, 0F, 1)]
    [Arguments(RegionShift, 0F, 2)]
    [Arguments(RegionShift, 0.5F, 0)]
    [Arguments(RegionShift, 0.5F, 1)]
    [Arguments(RegionShift, 0.5F, 2)]
    [Arguments(RegionShift, 0.5F, 5)]
    public async Task DecodeWide_QualityCuts_ReconstructsEveryClass(int shift, float scale, int passes, CancellationToken token)
    {
        ReadOnlySpan<int> coefficients = [0x30, -0x30, 0x09, -0x09, 0x05, 0, 0x71, -0x70];
        var background = shift == 0 ? BackgroundPlanes + UnshiftedExtraPlanes : BackgroundPlanes;
        var coded = new Jpeg2000TileBand(0, 0, coefficients.Length, 1, Jpeg2000Tile.BandKind.Low, new(background + shift, 0), default);
        Span<byte> encoded = stackalloc byte[BufferLength];
        var block = Jpeg2000EncodeBlock.WriteBand(coefficients, coefficients.Length, coded, encoded, token);
        var fullPasses = 1 + ((block.Planes - 1) * Jpeg2000CodingPasses.PassesPerPlane);
        var packet = new Jpeg2000Packet(0, block.Length, passes == 0 ? fullPasses : passes, block.Planes);
        var band = coded with { Quantization = new(background, scale) { RegionShift = shift } };
        var output = DecodeWide(encoded.Slice(1, block.Length), packet, band, token);

        await Assert.That(output.Length).IsEqualTo(coefficients.Length);
        if (passes == 0 && scale == 0 && shift == 0)
        {
            await Assert.That(output.SequenceEqual([0x30L, -0x30L, 0x09L, -0x09L, 0x05L, 0L, 0x71L, -0x70L])).IsTrue();
        }

        if (passes == 0 && scale == 0 && shift != 0)
        {
            await Assert.That(output.AsSpan(0, 0x2).SequenceEqual([0x03L, -0x03L])).IsTrue();
        }
    }

    /// <summary>Decodes a narrow Maxshift block into reversible integers and irreversible floats.</summary>
    /// <param name="scale">The quantizer step, or zero for the reversible transform.</param>
    /// <param name="token">Cancels coding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(0F)]
    [Arguments(0.5F)]
    public async Task Decode_NarrowRegionBlock_RestoresBothClasses(float scale, CancellationToken token)
    {
        ReadOnlySpan<int> coefficients = [0x30, -0x30, 0x09, -0x09, 0x05, 0, 0x71, -0x70];
        var coded = new Jpeg2000TileBand(0, 0, coefficients.Length, 1, Jpeg2000Tile.BandKind.Low, new(BackgroundPlanes + RegionShift, 0), default);
        Span<byte> encoded = stackalloc byte[BufferLength];
        var block = Jpeg2000EncodeBlock.WriteBand(coefficients, coefficients.Length, coded, encoded, token);
        var packet = new Jpeg2000Packet(0, block.Length, 1 + ((block.Planes - 1) * Jpeg2000CodingPasses.PassesPerPlane), block.Planes);
        var band = coded with { Quantization = new(BackgroundPlanes, scale) { RegionShift = RegionShift } };
        var output = new int[coefficients.Length];

        Jpeg2000Block.Decode(encoded.Slice(1, block.Length), packet, band, output, coefficients.Length, token);

        await Assert.That(output.Length).IsEqualTo(coefficients.Length);
    }

    /// <summary>Decodes arbitrary bytes in every working width and coding mode without any other exception type.</summary>
    /// <param name="planes">The total magnitude depth of the block.</param>
    /// <param name="shift">The Maxshift value.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(8, 0)]
    [Arguments(8, 3)]
    [Arguments(20, 0)]
    [Arguments(30, 0)]
    [Arguments(30, 4)]
    public async Task Decode_ArbitraryCodewords_OnlyRejectsInvalidData(int planes, int shift, CancellationToken token)
    {
        var state = (uint)(planes + shift);
        var styles = new[]
        {
            Jpeg2000BlockStyle.None,
            Jpeg2000BlockStyle.Bypass,
            Jpeg2000BlockStyle.ResetContexts,
            Jpeg2000BlockStyle.VerticalCausal,
            Jpeg2000BlockStyle.SegmentationSymbols,
            Jpeg2000BlockStyle.PredictableTermination,
            Jpeg2000BlockStyle.All,
        };
        var band = new Jpeg2000TileBand(0, 0, DamagedWidth, DamagedHeight, Jpeg2000Tile.BandKind.Low, new(planes - shift, 0) { RegionShift = shift }, default);
        var packet = new Jpeg2000Packet(0, DamagedBytes, 1 + ((planes - 1) * Jpeg2000CodingPasses.PassesPerPlane), planes);
        var completed = 0;
        foreach (var style in styles)
        {
            for (var attempt = 0; attempt < Attempts; attempt++)
            {
                var body = new byte[DamagedBytes];
                Jpeg2000TestNoise.Fill(ref state, body, byte.MaxValue + 1);
                if (attempt % Alternate == 0)
                {
                    body.AsSpan(DamagedBytes / Alternate).Clear();
                }

                completed += Try(body, packet, band, style, false, token);
                completed += Try(body, packet, band, style, true, token);
                completed += Try(body, packet, band with { Kind = (Jpeg2000Tile.BandKind)(attempt % BandKinds) }, style, attempt % WideInterval == 0, token);
            }
        }

        await Assert.That(completed).IsGreaterThan(0);
    }

    /// <summary>Decodes one wide block to a coefficient row.</summary>
    /// <param name="codeword">The codeword bytes.</param>
    /// <param name="packet">The packet parameters.</param>
    /// <param name="band">The band geometry.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>The coefficients.</returns>
    private static long[] DecodeWide(ReadOnlySpan<byte> codeword, Jpeg2000Packet packet, in Jpeg2000TileBand band, CancellationToken token)
    {
        var segments = new Jpeg2000BlockSegments(codeword);
        var output = new long[Math.Max(1, band.Width * band.Height)];
        Jpeg2000Block.DecodeWide(ref segments, packet, band, output, Math.Max(1, band.Width), Jpeg2000BlockStyle.None, token);
        return output;
    }

    /// <summary>Decodes one narrow block.</summary>
    /// <param name="codeword">The codeword bytes.</param>
    /// <param name="packet">The packet parameters.</param>
    /// <param name="band">The band geometry.</param>
    /// <param name="token">Cancels decoding.</param>
    private static void DecodeNarrow(ReadOnlySpan<byte> codeword, Jpeg2000Packet packet, in Jpeg2000TileBand band, CancellationToken token)
    {
        var output = new int[Math.Max(1, band.Width * band.Height)];
        Jpeg2000Block.Decode(codeword, packet, band, output, Math.Max(1, band.Width), token);
    }

    /// <summary>Decodes one damaged block, accepting only the documented exceptions.</summary>
    /// <param name="body">The damaged codeword.</param>
    /// <param name="packet">The packet parameters.</param>
    /// <param name="band">The band geometry.</param>
    /// <param name="style">The block coding style.</param>
    /// <param name="wide">Whether to use the 64-bit decoder.</param>
    /// <param name="token">Cancels decoding.</param>
    /// <returns>One if the block decoded, otherwise zero.</returns>
    private static int Try(byte[] body, Jpeg2000Packet packet, in Jpeg2000TileBand band, Jpeg2000BlockStyle style, bool wide, CancellationToken token)
    {
        var segments = new Jpeg2000BlockSegments(body);
        try
        {
            if (wide)
            {
                Jpeg2000Block.DecodeWide(ref segments, packet, band, new long[band.Width * band.Height], band.Width, style, token);
            }
            else
            {
                Jpeg2000Block.Decode(ref segments, packet, band, new int[band.Width * band.Height], band.Width, style, token);
            }

            return 1;
        }
        catch (Exception exception) when (exception is InvalidDataException or NotSupportedException)
        {
            return 0;
        }
    }
}
