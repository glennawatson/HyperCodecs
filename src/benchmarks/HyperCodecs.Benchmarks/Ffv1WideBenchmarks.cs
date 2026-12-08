// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Video;
using HyperCodecs.Video.Ffv1;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures native-precision FFV1 and preview conversion with warmed buffers.</summary>
public class Ffv1WideBenchmarks
{
    /// <summary>The width of each input plane.</summary>
    private const int Width = 352;

    /// <summary>The height of each input plane.</summary>
    private const int Height = 288;

    /// <summary>The precision of the grayscale workload.</summary>
    private const int GrayBits = 12;

    /// <summary>The encoding destination.</summary>
    private readonly ArrayBufferWriter<byte> _output = new();

    /// <summary>The decoding destination.</summary>
    private readonly List<VideoFrame> _frames = [];

    /// <summary>The pre-encoded input.</summary>
    private readonly MediaPacket _packet = new();

    /// <summary>The destination for both unscaled and scaled previews.</summary>
    private readonly byte[] _blueGreenRedAlpha = new byte[Width * Height * sizeof(int)];

    /// <summary>The scaler for the downsampled preview.</summary>
    private readonly VideoScaler _scaler = new(Width >> 1, Height >> 1);

    /// <summary>The warmed decoder and its reusable state.</summary>
    private Ffv1Decoder? _decoder;

    /// <summary>The decoded input picture for preview conversion.</summary>
    private VideoFrame? _preview;

    /// <summary>The writer's stream configuration.</summary>
    private Ffv1Format _format;

    /// <summary>The input grayscale or luma samples.</summary>
    private ushort[] _y = [];

    /// <summary>The input blue-difference samples.</summary>
    private ushort[] _chromaBlue = [];

    /// <summary>The input red-difference samples.</summary>
    private ushort[] _chromaRed = [];

    /// <summary>Gets or sets whether the input is textured 16-bit YCbCr instead of sparse 12-bit grayscale.</summary>
    [Params(false, true)]
    public bool Chroma { get; set; }

    /// <summary>Creates the inputs and grows the reusable buffers before measuring.</summary>
    /// <exception cref="InvalidDataException">The configured input packet cannot be decoded.</exception>
    [GlobalSetup]
    public void Setup()
    {
        var bits = Chroma ? Ffv1WideSamples.MaximumBits : GrayBits;
        _format = new(Width, Height, Chroma ? Ffv1PixelFormat.LumaChroma444 : Ffv1PixelFormat.Gray16) { BitsPerSample = bits };
        _y = MakePlane(Chroma, 0);
        _chromaBlue = Chroma ? MakePlane(true, 1) : [];
        _chromaRed = Chroma ? MakePlane(true, -1) : [];
        var configuration = new ArrayBufferWriter<byte>();
        Ffv1Encoder.WriteConfiguration(_format, configuration, CancellationToken.None);
        _ = EncodeFrame();
        var external = Chroma ? Environment.GetEnvironmentVariable("HYPERCODECS_FFV1_WIDE_BENCHMARK_MATROSKA") : null;
        _decoder = string.IsNullOrEmpty(external) ? PrepareGenerated(configuration.WrittenMemory) : PrepareExternal(external);
        _decoder.Decode(_packet, _frames);
        _preview = _frames[0];
        _frames.Clear();
        _ = DecodeFrame();
        _ = ScalePreview();
    }

    /// <summary>Releases the reusable decoder.</summary>
    [GlobalCleanup]
    public void Cleanup() => _decoder?.Dispose();

    /// <summary>Encodes a native-precision keyframe into a reusable destination.</summary>
    /// <returns>The number of bytes written.</returns>
    [Benchmark]
    public int EncodeFrame()
    {
        _output.ResetWrittenCount();
        if (Chroma)
        {
            Ffv1Encoder.EncodeHighPrecision(_format, _y, _chromaBlue, _chromaRed, _output, CancellationToken.None);
        }
        else
        {
            Ffv1Encoder.EncodeHighPrecision(_format, _y, _output, CancellationToken.None);
        }

        return _output.WrittenCount;
    }

    /// <summary>Decodes into the picture recycled from the previous invocation.</summary>
    /// <returns>The luma sample count.</returns>
    [Benchmark]
    public int DecodeFrame()
    {
        Required.Value(_decoder).Decode(_packet, _frames);
        var frame = _frames[0];
        _frames.Clear();
        _decoder.Recycle(frame);
        return frame.Y16.Length;
    }

    /// <summary>Converts native-precision samples to BGRA at the source dimensions.</summary>
    /// <returns>The first blue channel.</returns>
    [Benchmark]
    public byte ConvertPreview()
    {
        var frame = Required.Value(_preview);
        LumaChromaConverter.ToBlueGreenRedAlpha(frame, ColorMatrix.For(frame.Height), _blueGreenRedAlpha);
        return _blueGreenRedAlpha[0];
    }

    /// <summary>Resizes and converts native-precision samples to BGRA.</summary>
    /// <returns>The first blue channel.</returns>
    [Benchmark]
    public byte ScalePreview()
    {
        _scaler.Scale(Required.Value(_preview), _blueGreenRedAlpha);
        return _blueGreenRedAlpha[0];
    }

    /// <summary>Creates a smooth plane or a plane with dense large differences.</summary>
    /// <param name="textured">Whether to add a changing texture.</param>
    /// <param name="bias">Distinguishes the component planes.</param>
    /// <returns>The source samples.</returns>
    private static ushort[] MakePlane(bool textured, int bias)
    {
        const int TextureMask = 0x07;
        const int GrayStep = 44;
        const int RowBands = 24;
        const int BiasScale = 12_113;
        const int HorizontalSlope = 31;
        const int VerticalSlope = 47;
        var plane = new ushort[Width * Height];
        for (var row = 0; row < Height; row++)
        {
            for (var column = 0; column < Width; column++)
            {
                var texture = ((row + column) & TextureMask) == 0 ? row * column : 0;
                var shade = textured ? (row * VerticalSlope) + (column * HorizontalSlope) + texture + (bias * BiasScale) : (row / RowBands) + (column / GrayStep);
                plane[(row * Width) + column] = (ushort)shade;
            }
        }

        return plane;
    }

    /// <summary>Prepares decoding from the generated packet.</summary>
    /// <param name="configuration">The configuration emitted by the writer.</param>
    /// <returns>The initialized decoder.</returns>
    /// <exception cref="InvalidDataException">The writer produced an unsupported configuration.</exception>
    private Ffv1Decoder PrepareGenerated(ReadOnlyMemory<byte> configuration)
    {
        var track = new MediaTrack(0, MediaTrackKind.Video, MediaCodec.Ffv1, 0, 0, 0, Width, Height, configuration);
        _output.WrittenSpan.CopyTo(_packet.Begin(0, _output.WrittenCount, 0, 0, true));
        return Ffv1Decoder.Create(track) ?? throw new InvalidDataException("The generated FFV1 track did not open.");
    }

    /// <summary>Prepares an independently encoded packet when one is provided.</summary>
    /// <param name="path">The external Matroska file.</param>
    /// <returns>The decoder for the packet.</returns>
    /// <exception cref="InvalidDataException">An appropriate high-precision keyframe could not be loaded.</exception>
    private Ffv1Decoder PrepareExternal(string path)
    {
        using var file = MediaContainers.Open(path) ?? throw new InvalidDataException("The external FFV1 file did not open.");
        if (!file.ReadPacket(_packet) || !_packet.IsKey)
        {
            throw new InvalidDataException("The external FFV1 file did not begin with a keyframe.");
        }

        var track = file.Tracks[_packet.Track];
        if (track.Width != Width || track.Height != Height)
        {
            throw new InvalidDataException("The external FFV1 picture does not match the benchmark dimensions.");
        }

        return Ffv1Decoder.Create(track) ?? throw new InvalidDataException("The external FFV1 track was not supported.");
    }
}
