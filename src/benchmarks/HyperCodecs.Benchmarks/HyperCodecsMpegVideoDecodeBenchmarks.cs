// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Bits;
using HyperCodecs.Video.MpegVideo;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures warmed MPEG-2 intra and predicted decoding through the video decoder factory.</summary>
public class HyperCodecsMpegVideoDecodeBenchmarks
{
    /// <summary>The number of bits per macroblock in the benchmark picture.</summary>
    private const int IntraMacroblockBits = 42;

    /// <summary>The number of bits per macroblock with zero motion and four residual blocks.</summary>
    private const int PredictedMacroblockBits = 23;

    /// <summary>The number of bits before the slice's first macroblock.</summary>
    private const int SliceHeaderBits = 6;

    /// <summary>The reusable picture packet.</summary>
    private readonly MediaPacket _packet = new();

    /// <summary>A picture with a positive residual in each luma block.</summary>
    private readonly MediaPacket _add = new();

    /// <summary>A picture with a negative residual in each luma block.</summary>
    private readonly MediaPacket _subtract = new();

    /// <summary>The reused result list.</summary>
    private readonly List<VideoFrame> _output = [];

    /// <summary>The decoder under measurement.</summary>
    private VideoDecoder? _decoder;

    /// <summary>Whether to test the negative-residual packet next.</summary>
    private bool _negativeNext;

    /// <summary>Gets or sets the height of the benchmark frame.</summary>
    [Params(480, 1080)]
    public int Height { get; set; }

    /// <summary>Builds the picture packet, then primes the decoder and frame pool.</summary>
    /// <exception cref="InvalidOperationException">The MPEG-2 decoder is not available.</exception>
    [GlobalSetup]
    public void Setup()
    {
        const int VgaHeight = 480;
        const int VgaWidth = 640;
        const int FhdWidth = 1920;
        const int MacroblockSide = MpegVideoSequence.MacroblockSide;
        var width = Height == VgaHeight ? VgaWidth : FhdWidth;
        var columns = width / MacroblockSide;
        var rows = (Height + MacroblockSide - 1) / MacroblockSide;
        var configuration = CreateConfiguration(width, Height);
        _decoder = VideoDecoders.Create(new(0, MediaTrackKind.Video, MediaCodec.Mpeg2Video, 0, 0, 0, width, Height, configuration))
            ?? throw new InvalidOperationException("The MPEG-2 decoder is unavailable.");
        FillPicture(_packet, columns, rows, false, false);
        FillPicture(_add, columns, rows, true, false);
        FillPicture(_subtract, columns, rows, true, true);
        _negativeNext = false;
        _ = DecodeIntra();
        _ = DecodePredicted();
        _ = DecodePredicted();
    }

    /// <summary>Releases the decoder.</summary>
    [GlobalCleanup]
    public void Cleanup() => _decoder?.Dispose();

    /// <summary>Reads the picture into reused frame storage.</summary>
    /// <returns>A reconstructed luminance sample.</returns>
    [Benchmark]
    public byte DecodeIntra() => Decode(_packet);

    /// <summary>Decodes one predicted picture, alternately adding and subtracting a residual from the previous anchor.</summary>
    /// <returns>A reconstructed luminance sample.</returns>
    [Benchmark]
    public byte DecodePredicted()
    {
        var sample = Decode(_negativeNext ? _subtract : _add);
        _negativeNext = !_negativeNext;
        return sample;
    }

    /// <summary>Builds a progressive 4:2:0 sequence with the requested display size and default matrices.</summary>
    /// <param name="width">The displayed luma width.</param>
    /// <param name="height">The displayed luma height.</param>
    /// <returns>The sequence header and extension.</returns>
    private static byte[] CreateConfiguration(int width, int height)
    {
        const int DimensionNibbleBits = 4;
        const int LowNibbleMask = 0xF;
        const int FirstDimensionByte = 4;
        const int SecondDimensionByte = 5;
        const int ThirdDimensionByte = 6;
        byte[] configuration =
        [
            0x00, 0x00, 0x01, 0xB3, 0x00, 0x00, 0x00, 0x13, 0x00, 0x00, 0x60, 0xA0,
            0x00, 0x00, 0x01, 0xB5, 0x14, 0x8A, 0x00, 0x01, 0x00, 0x80,
        ];
        configuration[FirstDimensionByte] = (byte)(width >> DimensionNibbleBits);
        configuration[SecondDimensionByte] = (byte)(((width & LowNibbleMask) << DimensionNibbleBits) | (height >> VideoFrame.ByteSampleBits));
        configuration[ThirdDimensionByte] = (byte)height;
        return configuration;
    }

    /// <summary>Writes one picture containing a slice for each macroblock row.</summary>
    /// <param name="packet">The reusable packet.</param>
    /// <param name="columns">The count of macroblocks per row.</param>
    /// <param name="rows">The count of macroblock rows, including padding.</param>
    /// <param name="predicted">Whether the macroblocks predict from the last anchor.</param>
    /// <param name="negative">Whether the predicted picture subtracts its luma residuals.</param>
    private static void FillPicture(MediaPacket packet, int columns, int rows, bool predicted, bool negative)
    {
        const int StartCodeBytes = sizeof(uint);
        const int ByteBits = VideoFrame.ByteSampleBits;
        var header = GetHeader(predicted);
        var macroblockBits = predicted ? PredictedMacroblockBits : IntraMacroblockBits;
        var sliceBytes = (SliceHeaderBits + (columns * macroblockBits) + ByteBits - 1) / ByteBits;
        var length = header.Length + (rows * (StartCodeBytes + sliceBytes));
        var destination = packet.Begin(0, length, 0, 0, true);
        header.CopyTo(destination);
        var offset = header.Length;
        for (var row = 1; row <= rows; row++)
        {
            ReadOnlySpan<byte> start = [0, 0, 1, (byte)row];
            start.CopyTo(destination[offset..]);
            offset += StartCodeBytes;
            WriteSlice(destination.Slice(offset, sliceBytes), columns, predicted, negative);
            offset += sliceBytes;
        }
    }

    /// <summary>Gets the frame picture header, with MPEG-2 motion ranges for a predicted picture.</summary>
    /// <param name="predicted">Whether the picture uses forward motion.</param>
    /// <returns>The header and its MPEG-2 coding extension.</returns>
    private static ReadOnlySpan<byte> GetHeader(bool predicted) => predicted
        ? [0x00, 0x00, 0x01, 0x00, 0x00, 0x17, 0xFF, 0xFB, 0x80, 0x00, 0x00, 0x01, 0xB5, 0x81, 0x1F, 0xF3, 0x41, 0x80]
        : [0x00, 0x00, 0x01, 0x00, 0x00, 0x0F, 0xFF, 0xF8, 0x00, 0x00, 0x01, 0xB5, 0x8F, 0xFF, 0xF3, 0x41, 0x80];

    /// <summary>Writes one level-one AC coefficient in each luma block and constant chroma.</summary>
    /// <param name="destination">The reserved bytes of the slice.</param>
    /// <param name="columns">The number of macroblocks.</param>
    /// <param name="predicted">Whether the macroblocks use prediction and residuals.</param>
    /// <param name="negative">Whether the residual sign is negative.</param>
    private static void WriteSlice(Span<byte> destination, int columns, bool predicted, bool negative)
    {
        const uint ScaleFour = 0b001000;
        const uint AddressAndType = 0b11;
        const int AddressAndTypeBits = 2;
        const uint LumaBlocks = 0x9A9A9A9A;
        const int LumaBits = 32;
        const uint ChromaBlocks = 0x22;
        var bits = new MostSignificantBitWriter(destination);
        bits.Write(ScaleFour, SliceHeaderBits);
        for (var column = 0; column < columns; column++)
        {
            if (predicted)
            {
                WritePrediction(ref bits, negative);
                continue;
            }

            bits.Write(AddressAndType, AddressAndTypeBits);
            bits.Write(LumaBlocks, LumaBits);
            bits.Write(ChromaBlocks, VideoFrame.ByteSampleBits);
        }

        _ = bits.Complete();
    }

    /// <summary>Writes a zero-motion prediction and one signed coefficient in each luminance block.</summary>
    /// <param name="bits">The benchmark slice writer.</param>
    /// <param name="negative">Whether the coefficient is negative.</param>
    private static void WritePrediction(scoped ref MostSignificantBitWriter bits, bool negative)
    {
        const uint AddressModeVectorsAndMask = 0x7F;
        const int PredictionHeaderBits = 7;
        const uint PositiveResidual = 0xAAAA;
        const uint NegativeResidual = 0xEEEE;
        const int ResidualBits = 16;
        bits.Write(AddressModeVectorsAndMask, PredictionHeaderBits);
        bits.Write(negative ? NegativeResidual : PositiveResidual, ResidualBits);
    }

    /// <summary>Decodes and hands back the frame storage for use by the next benchmark operation.</summary>
    /// <param name="packet">The current picture packet.</param>
    /// <returns>One reconstructed luminance sample.</returns>
    private byte Decode(MediaPacket packet)
    {
        Required.Value(_decoder).Decode(packet, _output);
        var frame = _output[0];
        var sample = frame.Y[0];
        _decoder.Recycle(frame);
        _output.Clear();
        return sample;
    }
}
