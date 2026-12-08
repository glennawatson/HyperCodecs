// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using HyperCodecs.Bits;
using HyperCodecs.Mp4;
using HyperCodecs.Video.H263;

namespace HyperCodecs.Tests;

/// <summary>Checks the fixed-header version of H.263 Annex D.</summary>
public sealed class H263UnrestrictedMotionTests
{
    /// <summary>The sub-QCIF luma width.</summary>
    private const int Width = 128;

    /// <summary>The sub-QCIF luma height.</summary>
    private const int Height = 96;

    /// <summary>The quantizer used for the test pictures.</summary>
    private const int Quantizer = 3;

    /// <summary>The first Annex X profile allowing unrestricted components.</summary>
    private const byte AnnexDProfile = 5;

    /// <summary>The signalled level for the short, high-bitrate test sequence.</summary>
    private const byte Level = 70;

    /// <summary>The number of media ticks in one second.</summary>
    private const uint TimeScale = 30_000;

    /// <summary>The number of ticks per picture.</summary>
    private const uint Duration = 1_001;

    /// <summary>A displacement of 16 pixels above and to the left, measured in half pixels.</summary>
    private const int NegativeBoundary = -32;

    /// <summary>Exercises both wraps in Annex D.2, edge extrapolation and an ordinary 3GP decode.</summary>
    /// <param name="cancellationToken">Cancels picture encoding and muxing.</param>
    /// <returns>The decoded plane checks.</returns>
    /// <exception cref="InvalidOperationException">The test file or decoder could not be opened.</exception>
    [Test]
    public async Task Decode_FixedHeaderPredictorExtremes_MatchesAnnexD(CancellationToken cancellationToken)
    {
        var intra = new ArrayBufferWriter<byte>();
        H263IntraEncoder.Encode([CreateReference()], Quantizer, intra, cancellationToken);
        var file = new ArrayBufferWriter<byte>();
        var track = new H263ThreeGpTrack(Width, Height, TimeScale, AnnexDProfile, Level);
        ThreeGpH263Writer.Write(track, [new(intra.WrittenMemory, Duration, true), new(CreatePredicted(), Duration, false)], file, cancellationToken);

        await using var input = new MemoryStream(file.WrittenSpan.ToArray(), writable: false);
        using var container = MediaContainers.Open(input) ?? throw new InvalidOperationException("The 3GP file did not open.");
        using var decoder = VideoDecoders.Create(container.Tracks.Single()) ?? throw new InvalidOperationException("No H.263 decoder was selected.");
        var packet = new MediaPacket();
        List<VideoFrame> frames = [];
        while (container.ReadPacket(packet))
        {
            decoder.Decode(packet, frames);
        }

        const int PictureCount = 2;
        await Assert.That(frames.Count).IsEqualTo(PictureCount);
        var reference = frames[0];
        var predicted = frames[1];
        await Assert.That(MatchesPrediction(reference.Y, predicted.Y, Width, chroma: false)).IsTrue();
        await Assert.That(MatchesPrediction(reference.U, predicted.U, reference.ChromaWidth, chroma: true)).IsTrue();
        await Assert.That(MatchesPrediction(reference.V, predicted.V, reference.ChromaWidth, chroma: true)).IsTrue();
    }

    /// <summary>Checks that the public encoder writes an out-of-frame vector instead of merely setting the flag.</summary>
    /// <param name="cancellationToken">Cancels encoding the test pictures.</param>
    /// <returns>The vector, signalling and decode checks.</returns>
    /// <exception cref="InvalidOperationException">The decoder could not be opened.</exception>
    [Test]
    public async Task Encode_UnrestrictedSearch_WritesTheOutOfFrameMatch(CancellationToken cancellationToken)
    {
        var encoder = new H263Encoder(Width, Height, Quantizer, H263MotionMode.Unrestricted);
        var encoded = new ArrayBufferWriter<byte>();
        var track = new MediaTrack(0, MediaTrackKind.Video, MediaCodec.H263, 0, 0, 0, Width, Height, default);
        using var decoder = VideoDecoders.Create(track) ?? throw new InvalidOperationException("No H.263 decoder was selected.");
        List<VideoFrame> frames = [];
        _ = encoder.Encode(CreateReference(), forceIntraPicture: false, encoded, cancellationToken);
        decoder.Decode(CreatePacket(encoded.WrittenSpan, intra: true), frames);

        var shifted = new VideoFrame(Width, Height, 0);
        Translate(frames[0].Y, shifted.Y, Width, NegativeBoundary);
        Translate(frames[0].U, shifted.U, shifted.ChromaWidth, NegativeBoundary >> 1);
        Translate(frames[0].V, shifted.V, shifted.ChromaWidth, NegativeBoundary >> 1);
        encoded.ResetWrittenCount();
        _ = encoder.Encode(shifted, forceIntraPicture: false, encoded, cancellationToken);
        var vector = ReadFirstVector(encoded.WrittenSpan, cancellationToken);
        await Assert.That(vector).IsEqualTo(new(NegativeBoundary, NegativeBoundary));
        decoder.Decode(CreatePacket(encoded.WrittenSpan, intra: false), frames);
        await Assert.That(BlockMatches(shifted, frames[1])).IsTrue();
    }

    /// <summary>Writes Table 14 differences across the top row and in the bottom-right block.</summary>
    /// <returns>The byte-aligned picture.</returns>
    private static byte[] CreatePredicted()
    {
        const int BufferLength = 128;
        const int InterWithoutResidual = 0b0111;
        const int MacroblockPrefixBits = 4;
        const int ShortDifferenceBits = 3;
        const int LongDifferenceBits = 13;
        const int NegativeThirtyTwoCode = 0b00101;
        const int NegativeThirtyOneCode = 0b00111;
        const int NegativeOneCode = 0b011;
        const int PositiveOneCode = 0b010;
        const int PositiveThirtyOneCode = 0b00110;
        const int Columns = Width / H263Format.MacroblockSide;
        const int Rows = Height / H263Format.MacroblockSide;
        ReadOnlySpan<byte> differences =
        [
            NegativeThirtyTwoCode, NegativeThirtyOneCode, NegativeOneCode, PositiveThirtyOneCode,
            PositiveOneCode, PositiveThirtyOneCode, PositiveOneCode, PositiveThirtyOneCode,
        ];
        ReadOnlySpan<byte> lengths =
        [
            LongDifferenceBits, LongDifferenceBits, ShortDifferenceBits, LongDifferenceBits,
            ShortDifferenceBits, LongDifferenceBits, ShortDifferenceBits, LongDifferenceBits,
        ];
        Span<byte> buffer = stackalloc byte[BufferLength];
        var writer = new MostSignificantBitWriter(buffer);
        var format = H263SourceFormat.FromCode(H263Format.FindCode(Width, Height));
        H263PictureHeader.Write(ref writer, format, new(1, default), Quantizer, predictive: true, new(H263MotionMode.Unrestricted, false));
        for (var column = 0; column < Columns; column++)
        {
            writer.Write(InterWithoutResidual, MacroblockPrefixBits);
            writer.Write(differences[column], lengths[column]);
            writer.Write(differences[column], lengths[column]);
        }

        for (var block = Columns; block < (Rows * Columns) - 1; block++)
        {
            writer.Write(1, 1);
        }

        writer.Write(InterWithoutResidual, MacroblockPrefixBits);
        writer.Write(PositiveThirtyOneCode, LongDifferenceBits);
        writer.Write(PositiveThirtyOneCode, LongDifferenceBits);
        return buffer[..writer.Complete()].ToArray();
    }

    /// <summary>Checks each predicted block against the expected signed displacements in half-pixel units.</summary>
    /// <param name="reference">The decoded reference plane.</param>
    /// <param name="predicted">The plane to check.</param>
    /// <param name="stride">The plane width.</param>
    /// <param name="chroma">Whether to convert vectors using Table 18.</param>
    /// <returns>Whether the plane matches the expected samples.</returns>
    private static bool MatchesPrediction(byte[] reference, byte[] predicted, int stride, bool chroma)
    {
        const int HalfPixels = 2;
        ReadOnlySpan<int> lumaVectors = [-32, -63, 0, 31, 32, 63, 0, 31];
        ReadOnlySpan<int> chromaVectors = [-16, -31, 0, 15, 16, 31, 0, 15];
        var vectors = chroma ? chromaVectors : lumaVectors;
        var side = stride / vectors.Length;
        var lastBlockRow = (reference.Length / stride) - side;
        for (var index = 0; index < predicted.Length; index++)
        {
            var column = index % stride;
            var row = index / stride;
            var displacement = 0;
            if (row < side)
            {
                displacement = vectors[column / side];
            }
            else if (row >= lastBlockRow && column >= stride - side)
            {
                displacement = vectors[^1];
            }

            if (predicted[index] != Sample(reference, stride, (HalfPixels * column) + displacement, (HalfPixels * row) + displacement))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Clips the continuous reference position before bilinear interpolation.</summary>
    /// <param name="reference">The reference plane.</param>
    /// <param name="stride">The packed width.</param>
    /// <param name="column">The column in half-pixel units.</param>
    /// <param name="row">The row in half-pixel units.</param>
    /// <returns>The expected sample.</returns>
    private static byte Sample(byte[] reference, int stride, int column, int row)
    {
        const int HalfPixels = 2;
        const int FourTaps = 4;
        var clippedColumn = Math.Clamp(column, 0, HalfPixels * (stride - 1));
        var clippedRow = Math.Clamp(row, 0, HalfPixels * ((reference.Length / stride) - 1));
        var left = clippedColumn / HalfPixels;
        var top = (clippedRow / HalfPixels) * stride;
        var right = left + (clippedColumn % HalfPixels);
        var bottom = top + ((clippedRow % HalfPixels) * stride);
        return (byte)((reference[top + left] + reference[top + right] + reference[bottom + left] + reference[bottom + right] + HalfPixels) / FourTaps);
    }

    /// <summary>Reads the first vector of the encoder's predicted picture.</summary>
    /// <param name="data">The encoded picture.</param>
    /// <param name="cancellationToken">Cancels parsing the header.</param>
    /// <returns>The signalled motion vector.</returns>
    /// <exception cref="InvalidDataException">The picture does not begin with a coded Annex D vector.</exception>
    private static H263MotionVector ReadFirstVector(ReadOnlySpan<byte> data, CancellationToken cancellationToken)
    {
        var reader = new MostSignificantBitReader(data);
        var header = H263PictureHeader.Read(ref reader, default, cancellationToken);
        var quantizer = header.Quantizer;
        var macroblock = H263Macroblock.Read(ref reader, header.IsPredictive, header.Options, ref quantizer);
        if (header.Motion.Mode != H263MotionMode.Unrestricted || macroblock.IsSkipped || macroblock.IsIntra)
        {
            throw new InvalidDataException("Expected a coded Annex D vector.");
        }

        return H263Motion.ReadVector(ref reader, [], default, resetAbove: true, 0, header.Motion);
    }

    /// <summary>Creates a packet for the public decoder.</summary>
    /// <param name="bytes">The coded picture.</param>
    /// <param name="intra">Whether the picture is independently decodable.</param>
    /// <returns>The packet.</returns>
    private static MediaPacket CreatePacket(ReadOnlySpan<byte> bytes, bool intra)
    {
        var packet = new MediaPacket();
        bytes.CopyTo(packet.Begin(0, bytes.Length, intra ? 0 : 1, 1, intra));
        return packet;
    }

    /// <summary>Creates a varying test picture so misplaced predictions are visible.</summary>
    /// <returns>The source picture.</returns>
    private static VideoFrame CreateReference()
    {
        const int Seed = 63;
        var frame = new VideoFrame(Width, Height, 0);
        var random = new SeededRandom(Seed);
        random.NextBytes(frame.Y);
        random.NextBytes(frame.U);
        random.NextBytes(frame.V);
        return frame;
    }

    /// <summary>Offsets both axes of a plane using the independent sample calculation.</summary>
    /// <param name="source">The decoded reference plane.</param>
    /// <param name="target">The new source plane.</param>
    /// <param name="stride">The plane's width.</param>
    /// <param name="displacement">The signed half-pixel movement on both axes.</param>
    private static void Translate(byte[] source, byte[] target, int stride, int displacement)
    {
        const int HalfPixels = 2;
        for (var index = 0; index < target.Length; index++)
        {
            target[index] = Sample(source, stride, (HalfPixels * (index % stride)) + displacement, (HalfPixels * (index / stride)) + displacement);
        }
    }

    /// <summary>Checks all three planes of the first macroblock.</summary>
    /// <param name="source">The picture the encoder was given.</param>
    /// <param name="decoded">The reconstructed picture.</param>
    /// <returns>Whether the first macroblock is exact.</returns>
    private static bool BlockMatches(VideoFrame source, VideoFrame decoded)
    {
        const int Side = H263Format.MacroblockSide;
        const int ChromaSide = Side >> 1;
        for (var row = 0; row < Side; row++)
        {
            var offset = row * Width;
            if (!source.Y.AsSpan(offset, Side).SequenceEqual(decoded.Y.AsSpan(offset, Side)))
            {
                return false;
            }
        }

        for (var row = 0; row < ChromaSide; row++)
        {
            var offset = row * source.ChromaWidth;
            if (!source.U.AsSpan(offset, ChromaSide).SequenceEqual(decoded.U.AsSpan(offset, ChromaSide))
                || !source.V.AsSpan(offset, ChromaSide).SequenceEqual(decoded.V.AsSpan(offset, ChromaSide)))
            {
                return false;
            }
        }

        return true;
    }
}
