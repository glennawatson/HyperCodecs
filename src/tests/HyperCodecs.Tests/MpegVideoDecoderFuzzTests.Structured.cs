// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Bits;

namespace HyperCodecs.Tests;

/// <summary>Writes MPEG-2 pictures with random but well-formed headers and random slice bits after a good intra frame.</summary>
public sealed partial class MpegVideoDecoderFuzzTests
{
    /// <summary>The deterministic CsCheck seed of the structured tests.</summary>
    private const string StructuredSeed = "9bLm3VtQ6xFd";

    /// <summary>The number of structured examples.</summary>
    private const int StructuredCases = 20_000;

    /// <summary>The bytes of the buffers that headers are written to.</summary>
    private const int HeaderBuffer = 1_024;

    /// <summary>The picture coding type of a predicted picture.</summary>
    private const int PredictedType = 2;

    /// <summary>The picture coding type of a bidirectional picture.</summary>
    private const int BidirectionalType = 3;

    /// <summary>The number of picture types that are chosen from.</summary>
    private const int TypeChoices = 2;

    /// <summary>The number of picture structures that are chosen from.</summary>
    private const int StructureChoices = 3;

    /// <summary>The picture structure of a frame.</summary>
    private const int FrameStructure = 3;

    /// <summary>The bits of a start code.</summary>
    private const int StartBits = 32;

    /// <summary>The picture start code.</summary>
    private const uint PictureStartCode = 0x100;

    /// <summary>The extension start code.</summary>
    private const uint ExtensionStart = 0x1B5;

    /// <summary>The bits of a temporal reference.</summary>
    private const int TemporalBits = 10;

    /// <summary>The bits of a picture type.</summary>
    private const int TypeBits = 3;

    /// <summary>The bits of the delay field of a picture header.</summary>
    private const int DelayBits = 16;

    /// <summary>The bits of a flag nibble.</summary>
    private const int NibbleBits = 4;

    /// <summary>The bits of a motion code.</summary>
    private const int CodeBits = 3;

    /// <summary>The identifier of the picture coding extension.</summary>
    private const uint CodingExtension = 8;

    /// <summary>The identifier of the quantization matrix extension.</summary>
    private const uint MatrixExtension = 3;

    /// <summary>The bytes of a quantization matrix.</summary>
    private const int MatrixSize = 64;

    /// <summary>The largest quantizer scale code of a slice.</summary>
    private const int MostQuantizer = 31;

    /// <summary>The share of pictures that carry matrices, as one in this many.</summary>
    private const int MatrixOneIn = 3;

    /// <summary>The most bytes of random slice data.</summary>
    private const int MostSliceBytes = 48;

    /// <summary>The most pictures after the first.</summary>
    private const int MostPictures = 3;

    /// <summary>The sequence extension of a progressive sequence.</summary>
    private static readonly byte[] ProgressiveExtension = [0x00, 0x00, 0x01, 0xB5, 0x14, 0x8A, 0x00, 0x01, 0x00, 0x00];

    /// <summary>The sequence extension of an interlaced sequence.</summary>
    private static readonly byte[] InterlacedExtension = [0x00, 0x00, 0x01, 0xB5, 0x14, 0x82, 0x00, 0x01, 0x00, 0x00];

    /// <summary>The sequence extension of a low delay interlaced sequence.</summary>
    private static readonly byte[] LowDelayExtension = [0x00, 0x00, 0x01, 0xB5, 0x14, 0x82, 0x00, 0x01, 0x80, 0x00];

    /// <summary>The sequence header of a 16 by 16 sequence.</summary>
    private static readonly byte[] SequenceHeader = [0x00, 0x00, 0x01, 0xB3, 0x01, 0x00, 0x10, 0x13, 0x00, 0x00, 0x60, 0xA0];

    /// <summary>An intra frame picture with its extension and slice.</summary>
    private static readonly byte[] IntraFrame =
    [
        0x00, 0x00, 0x01, 0x00, 0x00, 0x0F, 0xFF, 0xF8,
        0x00, 0x00, 0x01, 0xB5, 0x8F, 0xFF, 0xF3, 0x41, 0x80,
        0x00, 0x00, 0x01, 0x01, 0x0B, 0x34, 0xA5, 0x22, 0x20,
    ];

    /// <summary>An intra top field with its extension and slice.</summary>
    private static readonly byte[] IntraTopField =
    [
        0x00, 0x00, 0x01, 0x00, 0x00, 0x0F, 0xFF, 0xF8,
        0x00, 0x00, 0x01, 0xB5, 0x8F, 0xFF, 0xF1, 0x00, 0x00,
        0x00, 0x00, 0x01, 0x01, 0x0B, 0x34, 0xA5, 0x22, 0x20,
    ];

    /// <summary>An intra bottom field with its extension and slice.</summary>
    private static readonly byte[] IntraBottomField =
    [
        0x00, 0x00, 0x01, 0x00, 0x00, 0x0F, 0xFF, 0xF8,
        0x00, 0x00, 0x01, 0xB5, 0x8F, 0xFF, 0xF2, 0x00, 0x00,
        0x00, 0x00, 0x01, 0x01, 0x0B, 0x34, 0xA5, 0x22, 0x20,
    ];

    /// <summary>Checks that pictures with random well-formed headers and random slice bits only ever give whole frames or a format error.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_RandomPicturesAfterAnIntraFrame_GiveWholeFramesOrAFormatError()
    {
        var rejected = 0;
        Gen.Int[0, int.MaxValue].Sample(
            seed =>
            {
                var outcome = DecodeStructured(seed);
                rejected += outcome == MpegVideoFuzzOutcome.Rejected ? 1 : 0;
                return outcome != MpegVideoFuzzOutcome.Broken;
            },
            seed: StructuredSeed,
            iter: StructuredCases,
            threads: 1);
        await Assert.That(rejected).IsGreaterThan(0);
    }

    /// <summary>Decodes one random clip.</summary>
    /// <param name="seed">The seed of the clip.</param>
    /// <returns>The outcome, which is rejected if any picture was.</returns>
    private static MpegVideoFuzzOutcome DecodeStructured(int seed)
    {
        var random = new SeededRandom(seed);
        var kind = random.Next(MostPictures);
        var interlaced = kind != 0;
        var extension = LowDelayExtension;
        if (kind == 0)
        {
            extension = ProgressiveExtension;
        }
        else if (kind == 1)
        {
            extension = InterlacedExtension;
        }

        byte[] configuration = [.. SequenceHeader, .. extension];
        using var decoder = Required.Value(VideoDecoders.Create(new(0, MediaTrackKind.Video, MediaCodec.Mpeg2Video, 0, 0, 0, Side, Side, configuration)));
        var first = interlaced ? [.. IntraTopField, .. IntraBottomField] : IntraFrame;
        if (MpegVideoFuzzChecks.DecodePacket(decoder, first) != MpegVideoFuzzOutcome.Whole)
        {
            return MpegVideoFuzzOutcome.Broken;
        }

        var result = MpegVideoFuzzOutcome.Whole;
        var count = 1 + random.Next(MostPictures);
        for (var index = 0; index < count; index++)
        {
            var fields = interlaced && random.Next(MostPictures) != 0;
            var packet = RandomPicture(random, interlaced, fields);
            var outcome = MpegVideoFuzzChecks.DecodePacket(decoder, packet);
            if (outcome == MpegVideoFuzzOutcome.Broken)
            {
                return outcome;
            }

            result = outcome == MpegVideoFuzzOutcome.Rejected ? outcome : result;
        }

        return result;
    }

    /// <summary>Writes one picture, or two fields, with random headers and random slices.</summary>
    /// <param name="random">The source of the choices.</param>
    /// <param name="interlaced">Whether the sequence is interlaced.</param>
    /// <param name="fields">Whether to write two fields.</param>
    /// <returns>The packet.</returns>
    private static byte[] RandomPicture(SeededRandom random, bool interlaced, bool fields)
    {
        var type = PredictedType + random.Next(TypeChoices);
        var reference = random.Next(MostPictures);
        if (!fields)
        {
            return RandomCodedPicture(random, type, reference, interlaced ? random.Next(StructureChoices) + 1 : FrameStructure);
        }

        var firstStructure = 1 + random.Next(TypeChoices);
        return [.. RandomCodedPicture(random, type, reference, firstStructure), .. RandomCodedPicture(random, type, reference, firstStructure ^ FrameStructure)];
    }

    /// <summary>Writes the headers and a random slice of one picture.</summary>
    /// <param name="random">The source of the choices.</param>
    /// <param name="type">The picture coding type.</param>
    /// <param name="reference">The temporal reference.</param>
    /// <param name="structure">The picture structure.</param>
    /// <returns>The bytes.</returns>
    private static byte[] RandomCodedPicture(SeededRandom random, int type, int reference, int structure)
    {
        var matrices = random.Next(MatrixOneIn) == 0 ? WriteMatrices(random) : [];
        byte[] headers = [.. WritePictureHeader(random, type, reference), .. WriteCodingExtension(random, structure), .. matrices];
        var slice = new byte[1 + random.Next(MostSliceBytes)];
        random.NextBytes(slice);
        slice[0] = (byte)(((1 + random.Next(MostQuantizer)) << CodeBits) | (slice[0] & (CodeBits - 1)));
        return [.. headers, 0, 0, 1, 1, .. slice];
    }

    /// <summary>Writes a picture header with its start code, rounded to a whole byte.</summary>
    /// <param name="random">The source of the choices.</param>
    /// <param name="type">The picture coding type.</param>
    /// <param name="reference">The temporal reference.</param>
    /// <returns>The header bytes.</returns>
    private static byte[] WritePictureHeader(SeededRandom random, int type, int reference)
    {
        Span<byte> storage = stackalloc byte[HeaderBuffer];
        var writer = new MostSignificantBitWriter(storage);
        writer.Write(PictureStartCode, StartBits);
        writer.Write((uint)reference, TemporalBits);
        writer.Write((uint)type, TypeBits);
        writer.Write(ushort.MaxValue, DelayBits);
        writer.Write((uint)random.Next(1 << NibbleBits), NibbleBits);
        if (type == BidirectionalType)
        {
            writer.Write((uint)random.Next(1 << NibbleBits), NibbleBits);
        }

        writer.Write(0, 1);
        return storage[..writer.Complete()].ToArray();
    }

    /// <summary>Writes a picture coding extension with random flags.</summary>
    /// <param name="random">The source of the choices.</param>
    /// <param name="structure">The picture structure.</param>
    /// <returns>The extension bytes.</returns>
    private static byte[] WriteCodingExtension(SeededRandom random, int structure)
    {
        const int Flags = 10;
        const int CodeCount = 4;
        const int PrecisionBits = 2;
        Span<byte> storage = stackalloc byte[HeaderBuffer];
        var writer = new MostSignificantBitWriter(storage);
        writer.Write(ExtensionStart, StartBits);
        writer.Write(CodingExtension, NibbleBits);
        for (var code = 0; code < CodeCount; code++)
        {
            writer.Write((uint)(1 + random.Next(MostPictures + MostPictures)), NibbleBits);
        }

        writer.Write((uint)random.Next(1 << PrecisionBits), PrecisionBits);
        writer.Write((uint)structure, PrecisionBits);
        writer.Write((uint)random.Next(1 << Flags), Flags);
        return storage[..writer.Complete()].ToArray();
    }

    /// <summary>Writes a quantization matrix extension with random matrices.</summary>
    /// <param name="random">The source of the choices.</param>
    /// <returns>The extension bytes.</returns>
    private static byte[] WriteMatrices(SeededRandom random)
    {
        const int Matrices = 4;
        Span<byte> storage = stackalloc byte[HeaderBuffer];
        var writer = new MostSignificantBitWriter(storage);
        writer.Write(ExtensionStart, StartBits);
        writer.Write(MatrixExtension, NibbleBits);
        var loads = (uint)random.Next(1 << Matrices);
        writer.Write(loads, Matrices);
        for (var matrix = 0; matrix < Matrices; matrix++)
        {
            if ((loads & (1U << matrix)) == 0)
            {
                continue;
            }

            for (var entry = 0; entry < MatrixSize; entry++)
            {
                writer.Write((uint)(1 + random.Next(byte.MaxValue)), ByteBits);
            }
        }

        return storage[..writer.Complete()].ToArray();
    }
}
