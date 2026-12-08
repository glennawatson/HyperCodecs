// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Bits;
using HyperCodecs.Mp4;
using HyperCodecs.Video.H263;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures H.263 encoding, reconstruction and elementary file indexing.</summary>
public class H263CodecBenchmarks
{
    /// <summary>The luma width at QCIF resolution.</summary>
    private const int QcifWidth = 176;

    /// <summary>The luma height at QCIF resolution.</summary>
    private const int QcifHeight = 144;

    /// <summary>The luma height at 4CIF resolution.</summary>
    private const int FourCifHeight = 576;

    /// <summary>The luma width at 4CIF resolution.</summary>
    private const int FourCifWidth = 704;

    /// <summary>The quantizer used for the benchmark source pattern.</summary>
    private const int Quantizer = 5;

    /// <summary>The 3GP media time scale for standard H.263 picture timing.</summary>
    private const uint MediaClock = 30_000;

    /// <summary>The number of media ticks in one H.263 picture period.</summary>
    private const uint PictureTicks = 1_001;

    /// <summary>The number of pictures in the muxing workload.</summary>
    private const int MultiplexedSampleCount = 48;

    /// <summary>The configured level for the QCIF muxing workload.</summary>
    private const byte QcifLevel = 30;

    /// <summary>The configured level for the 4CIF muxing workload.</summary>
    private const byte FourCifLevel = 70;

    /// <summary>The reused encoder output.</summary>
    private readonly ArrayBufferWriter<byte> _encoded = new();

    /// <summary>The decoder output queue, kept at one frame.</summary>
    private readonly List<VideoFrame> _decoded = [];

    /// <summary>The complete independent picture packet.</summary>
    private readonly MediaPacket _intra = new();

    /// <summary>The predicted picture with zero-residual macroblocks.</summary>
    private readonly MediaPacket _predicted = new();

    /// <summary>The predicted picture with half-pixel vectors at the right edge.</summary>
    private readonly MediaPacket _unrestricted = new();

    /// <summary>The extended predicted picture with Table D.3 vectors and lower rounding offsets.</summary>
    private readonly MediaPacket _extended = new();

    /// <summary>The source frames the encoder receives.</summary>
    private VideoFrame[] _frames = [];

    /// <summary>The elementary file whose headers are indexed.</summary>
    private byte[] _file = [];

    /// <summary>The 3GP track's dimensions, decoder profile and level.</summary>
    private H263ThreeGpTrack _threeGpTrack;

    /// <summary>Independent and predicted samples with one constant decode time run.</summary>
    private H263ThreeGpSample[] _constantTiming = [];

    /// <summary>The same samples with variable durations for the explicit time table.</summary>
    private H263ThreeGpSample[] _variableTiming = [];

    /// <summary>The decoder with its reference and output surfaces warmed.</summary>
    private VideoDecoder? _decoder;

    /// <summary>The encoder kept in a sequence of constantly moving pictures.</summary>
    private H263Encoder? _motionEncoder;

    /// <summary>The moving sequence encoded with Annex D prediction.</summary>
    private H263Encoder? _unrestrictedEncoder;

    /// <summary>The moving sequence encoded with extended Annex D syntax.</summary>
    private H263Encoder? _extendedEncoder;

    /// <summary>The encoder kept in a sequence of identical flat pictures.</summary>
    private H263Encoder? _skipEncoder;

    /// <summary>The alternate motion picture, offset by one half pixel.</summary>
    private VideoFrame? _shifted;

    /// <summary>The source of entirely skipped pictures.</summary>
    private VideoFrame? _flat;

    /// <summary>Whether the next source is the offset picture.</summary>
    private bool _writeShifted;

    /// <summary>Whether the next Annex D source is the offset picture.</summary>
    private bool _writeUnrestrictedShifted;

    /// <summary>Whether the next extended source is the offset picture.</summary>
    private bool _writeExtendedShifted;

    /// <summary>Gets or sets the number of luma lines in the picture.</summary>
    [Params(QcifHeight, FourCifHeight)]
    public int Height { get; set; }

    /// <summary>Builds deterministic native pictures, coded packets and reusable surfaces.</summary>
    [GlobalSetup]
    public void Setup()
    {
        var width = Height == QcifHeight ? QcifWidth : FourCifWidth;
        _frames = [CreateFrame(width, Height)];
        _ = EncodeIntra();
        _file = _encoded.WrittenSpan.ToArray();
        _file.AsSpan().CopyTo(_intra.Begin(0, _file.Length, 0, 1, true));
        var formatCode = H263Format.FindCode(width, Height);
        MakePredictedPacket(_predicted, formatCode, H263MotionMode.Bounded);
        MakePredictedPacket(_unrestricted, formatCode, H263MotionMode.Unrestricted);
        MakePredictedPacket(_extended, formatCode, H263MotionMode.ExtendedUnlimited);
        PrepareThreeGp(width);
        var track = new MediaTrack(0, MediaTrackKind.Video, MediaCodec.H263, 0, 0, 0, width, Height, default);
        _decoder = VideoDecoders.Create(track);
        _ = DecodeIntra();
        _ = DecodePredicted();
        PreparePredictedWriters(width);
        _ = DecodeUnrestrictedMotion();
        _ = DecodeExtendedMotion();
    }

    /// <summary>Releases the decoder's reference picture.</summary>
    [GlobalCleanup]
    public void Cleanup() => _decoder?.Dispose();

    /// <summary>Encodes a complete picture into a warmed output writer.</summary>
    /// <returns>The encoded byte count.</returns>
    [Benchmark]
    public int EncodeIntra()
    {
        _encoded.ResetWrittenCount();
        H263IntraEncoder.Encode(_frames, Quantizer, _encoded, CancellationToken.None);
        return _encoded.WrittenCount;
    }

    /// <summary>Writes one predicted picture in a sequence that alternates a half-pixel shift.</summary>
    /// <returns>The encoded byte count.</returns>
    [Benchmark]
    public int EncodePredictedMotion()
    {
        _encoded.ResetWrittenCount();
        _writeShifted = !_writeShifted;
        _ = Required.Value(_motionEncoder).Encode(_writeShifted ? Required.Value(_shifted) : _frames[0], forceIntraPicture: false, _encoded, CancellationToken.None);
        return _encoded.WrittenCount;
    }

    /// <summary>Writes a half-pixel motion picture with Annex D edge prediction enabled.</summary>
    /// <returns>The encoded byte count.</returns>
    [Benchmark]
    public int EncodeUnrestrictedMotion()
    {
        _encoded.ResetWrittenCount();
        _writeUnrestrictedShifted = !_writeUnrestrictedShifted;
        _ = Required.Value(_unrestrictedEncoder).Encode(_writeUnrestrictedShifted ? Required.Value(_shifted) : _frames[0], forceIntraPicture: false, _encoded, CancellationToken.None);
        return _encoded.WrittenCount;
    }

    /// <summary>Writes one picture with an extended header and Table D.3 vectors.</summary>
    /// <returns>The encoded byte count.</returns>
    [Benchmark]
    public int EncodeExtendedMotion()
    {
        _encoded.ResetWrittenCount();
        _writeExtendedShifted = !_writeExtendedShifted;
        _ = Required.Value(_extendedEncoder).Encode(_writeExtendedShifted ? Required.Value(_shifted) : _frames[0], forceIntraPicture: false, _encoded, CancellationToken.None);
        return _encoded.WrittenCount;
    }

    /// <summary>Writes one predicted picture whose macroblocks can all be skipped.</summary>
    /// <returns>The encoded byte count.</returns>
    [Benchmark]
    public int EncodePredictedSkips()
    {
        _encoded.ResetWrittenCount();
        _ = Required.Value(_skipEncoder).Encode(Required.Value(_flat), forceIntraPicture: false, _encoded, CancellationToken.None);
        return _encoded.WrittenCount;
    }

    /// <summary>Reconstructs the independently coded picture.</summary>
    /// <returns>The reconstructed luma sample count.</returns>
    [Benchmark]
    public int DecodeIntra() => Decode(_intra);

    /// <summary>Reconstructs a predicted picture containing co-located copies and half-pixel predictions.</summary>
    /// <returns>The reconstructed luma sample count.</returns>
    [Benchmark]
    public int DecodePredicted() => Decode(_predicted);

    /// <summary>Reconstructs half-pixel predictions including samples beyond the right edge.</summary>
    /// <returns>The reconstructed luma sample count.</returns>
    [Benchmark]
    public int DecodeUnrestrictedMotion() => Decode(_unrestricted);

    /// <summary>Reconstructs a picture with Table D.3 vectors, edge extension and lower interpolation offsets.</summary>
    /// <returns>The reconstructed luma sample count.</returns>
    [Benchmark]
    public int DecodeExtendedMotion() => Decode(_extended);

    /// <summary>Recognizes the elementary stream and builds its picture index.</summary>
    /// <returns>The indexed duration.</returns>
    [Benchmark]
    public TimeSpan OpenElementary()
    {
        using var input = new MemoryStream(_file, writable: false);
        using var container = MediaContainers.Open(input);
        return Required.Value(container).Duration;
    }

    /// <summary>Muxes a short H.263 track with constant picture durations into a warmed output buffer.</summary>
    /// <returns>The size of the complete 3GP file.</returns>
    [Benchmark]
    public int WriteThreeGpConstantTiming() => WriteThreeGp(_constantTiming);

    /// <summary>Muxes an H.263 track whose sample durations alternate.</summary>
    /// <returns>The size of the complete 3GP file.</returns>
    [Benchmark]
    public int WriteThreeGpVariableTiming() => WriteThreeGp(_variableTiming);

    /// <summary>Builds a luma gradient with discontinuities across the transform grid.</summary>
    /// <param name="width">The picture width.</param>
    /// <param name="height">The picture height.</param>
    /// <returns>The packed 4:2:0 picture.</returns>
    private static VideoFrame CreateFrame(int width, int height)
    {
        const int HorizontalSlope = 3;
        const int VerticalSlope = 7;
        const byte BlueDifference = 114;
        const byte RedDifference = 156;
        var frame = new VideoFrame(width, height, 0);
        for (var row = 0; row < height; row++)
        {
            for (var column = 0; column < width; column++)
            {
                frame.Y[(row * width) + column] = unchecked((byte)((column * HorizontalSlope) + (row * VerticalSlope)));
            }
        }

        frame.U.AsSpan().Fill(BlueDifference);
        frame.V.AsSpan().Fill(RedDifference);
        return frame;
    }

    /// <summary>Writes half-pixel test macroblocks separated by skips with zero motion.</summary>
    /// <param name="packet">Receives the coded picture.</param>
    /// <param name="formatCode">The fixed source format code.</param>
    /// <param name="mode">Whether the last macroblock can interpolate past the right edge.</param>
    private static void MakePredictedPacket(MediaPacket packet, int formatCode, H263MotionMode mode)
    {
        const uint HalfPixelMacroblock = 0b0111_0101;
        const uint ExtendedHalfPixelMacroblock = 0b0111_0001;
        const int HalfPixelBits = 8;
        var motion = new H263PictureMotion(mode, mode == H263MotionMode.ExtendedUnlimited);
        var format = H263Format.FromCode(formatCode);
        var capacity = H263ExtendedHeader.HeaderBytes + (format.Rows * format.Columns);
        var bytes = packet.Begin(0, capacity, 1, 1, false);
        var writer = new MostSignificantBitWriter(bytes);
        H263PictureHeader.Write(ref writer, H263SourceFormat.FromCode(formatCode), new(1, default), Quantizer, predictive: true, motion);
        var halfPixelMacroblock = motion.UsesExtendedVectors ? ExtendedHalfPixelMacroblock : HalfPixelMacroblock;
        for (var row = 0; row < format.Rows; row++)
        {
            for (var column = 0; column < format.Columns; column++)
            {
                var interpolate = (row & 1) != 0 && (column + 1 == format.Columns ? motion.ExtendsReference : (column & 1) != 0);
                writer.Write(interpolate ? halfPixelMacroblock : 1U, interpolate ? HalfPixelBits : 1);
            }
        }

        var length = writer.Complete();
        _ = packet.Begin(0, length, 1, 1, false);
    }

    /// <summary>Prepares the encoded samples and their durations outside the measured calls.</summary>
    /// <param name="width">The current luma width.</param>
    private void PrepareThreeGp(int width)
    {
        const int KeyInterval = 8;
        _threeGpTrack = new(width, Height, MediaClock, 0, Height == QcifHeight ? QcifLevel : FourCifLevel);
        var predictedBytes = _predicted.Data.ToArray();
        _constantTiming = new H263ThreeGpSample[MultiplexedSampleCount];
        _variableTiming = new H263ThreeGpSample[MultiplexedSampleCount];
        for (var index = 0; index < MultiplexedSampleCount; index++)
        {
            var isKey = index % KeyInterval == 0;
            var sample = new H263ThreeGpSample(isKey ? _file : predictedBytes, PictureTicks, isKey);
            _constantTiming[index] = sample;
            _variableTiming[index] = (index & 1) == 0 ? sample : sample with { Duration = PictureTicks + PictureTicks };
        }
    }

    /// <summary>Writes a complete 3GP file into the reused output buffer.</summary>
    /// <param name="samples">The encoded samples in order.</param>
    /// <returns>The bytes written.</returns>
    private int WriteThreeGp(ReadOnlySpan<H263ThreeGpSample> samples)
    {
        _encoded.ResetWrittenCount();
        ThreeGpH263Writer.Write(_threeGpTrack, samples, _encoded, CancellationToken.None);
        return _encoded.WrittenCount;
    }

    /// <summary>Prepares the reference sequences outside the measured bodies.</summary>
    /// <param name="width">The current luma width.</param>
    private void PreparePredictedWriters(int width)
    {
        const byte FlatSample = 96;
        _motionEncoder = new(width, Height, Quantizer);
        _unrestrictedEncoder = new(width, Height, Quantizer, H263MotionMode.Unrestricted);
        _extendedEncoder = new(width, Height, Quantizer, H263MotionMode.ExtendedUnlimited);
        _skipEncoder = new(width, Height, Quantizer);
        _shifted = new(width, Height, 0);
        _flat = new(width, Height, 0);
        _flat.Y.AsSpan().Fill(FlatSample);
        _flat.U.AsSpan().Fill(FlatSample);
        _flat.V.AsSpan().Fill(FlatSample);
        var original = _frames[0];
        original.U.AsSpan().CopyTo(_shifted.U);
        original.V.AsSpan().CopyTo(_shifted.V);
        for (var row = 0; row < Height; row++)
        {
            var start = row * width;
            for (var column = 0; column < width; column++)
            {
                var next = start + Math.Min(column + 1, width - 1);
                _shifted.Y[start + column] = (byte)((original.Y[start + column] + original.Y[next] + 1) >> 1);
            }
        }

        _ = _motionEncoder.Encode(original, forceIntraPicture: true, _encoded, CancellationToken.None);
        _ = _unrestrictedEncoder.Encode(original, forceIntraPicture: true, _encoded, CancellationToken.None);
        _ = _extendedEncoder.Encode(original, forceIntraPicture: true, _encoded, CancellationToken.None);
        _ = _skipEncoder.Encode(_flat, forceIntraPicture: true, _encoded, CancellationToken.None);
        _ = EncodePredictedMotion();
        _ = EncodeUnrestrictedMotion();
        _ = EncodeExtendedMotion();
        _ = EncodePredictedSkips();
    }

    /// <summary>Reconstructs one packet and returns the output surface to the decoder.</summary>
    /// <param name="packet">The picture being decoded.</param>
    /// <returns>The luma sample count.</returns>
    private int Decode(MediaPacket packet)
    {
        var decoder = Required.Value(_decoder);
        decoder.Decode(packet, _decoded);
        var frame = _decoded[0];
        _decoded.Clear();
        decoder.Recycle(frame);
        return frame.Y.Length;
    }
}
