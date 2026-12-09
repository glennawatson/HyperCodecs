// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers;
using BenchmarkDotNet.Attributes;
using HyperCodecs.Video.Ffv1;

namespace HyperCodecs.Benchmarks;

/// <summary>Measures warmed FFV1 Golomb-Rice encoding and decoding with reusable output.</summary>
public class Ffv1RiceBenchmarks
{
    /// <summary>The luma width of the input frame.</summary>
    private const int Width = 352;

    /// <summary>The luma height of the input frame.</summary>
    private const int Height = 288;

    /// <summary>The sample count per input plane.</summary>
    private const int Area = Width * Height;

    /// <summary>The repeated encoding destination.</summary>
    private readonly ArrayBufferWriter<byte> _output = new();

    /// <summary>The repeated decoding destination.</summary>
    private readonly List<VideoFrame> _frames = [];

    /// <summary>The keyframe submitted each time.</summary>
    private readonly MediaPacket _packet = new();

    /// <summary>The storage and configuration of the warmed decoder.</summary>
    private Ffv1Decoder? _decoder;

    /// <summary>The encoder's frame layout.</summary>
    private Ffv1Format _format;

    /// <summary>The grayscale or luma samples.</summary>
    private byte[] _y = [];

    /// <summary>The blue-difference samples.</summary>
    private byte[] _chromaBlue = [];

    /// <summary>The red-difference samples.</summary>
    private byte[] _chromaRed = [];

    /// <summary>Gets or sets whether to measure textured colour rather than sparse grayscale.</summary>
    [Params(false, true)]
    public bool Chroma { get; set; }

    /// <summary>Prepares the planes, packet, and warm state.</summary>
    [GlobalSetup]
    public void Setup()
    {
        _format = new(Width, Height, Chroma ? Ffv1PixelFormat.LumaChroma444 : Ffv1PixelFormat.Gray8) { Coding = Ffv1Coding.GolombRice };
        _y = MakePlane(Chroma, 0);
        _chromaBlue = Chroma ? MakePlane(true, 1) : [];
        _chromaRed = Chroma ? MakePlane(true, -1) : [];
        var configuration = new ArrayBufferWriter<byte>();
        Ffv1Encoder.WriteConfiguration(_format, configuration, CancellationToken.None);
        _ = EncodeFrame();
        var external = Chroma ? Environment.GetEnvironmentVariable("HYPERCODECS_FFV1_RICE_BENCHMARK_MATROSKA") : null;
        _decoder = string.IsNullOrEmpty(external) ? PrepareGenerated(configuration.WrittenMemory) : PrepareExternal(external);
        _ = DecodeFrame();
    }

    /// <summary>Disposes the reusable decoder.</summary>
    [GlobalCleanup]
    public void Cleanup() => _decoder?.Dispose();

    /// <summary>Appends one complete keyframe to a warmed byte buffer.</summary>
    /// <returns>The compressed bytes.</returns>
    [Benchmark]
    public int EncodeFrame()
    {
        _output.ResetWrittenCount();
        if (Chroma)
        {
            Ffv1Encoder.Encode(_format, _y, _chromaBlue, _chromaRed, _output, CancellationToken.None);
        }
        else
        {
            Ffv1Encoder.Encode(_format, _y, _output, CancellationToken.None);
        }

        return _output.WrittenCount;
    }

    /// <summary>Decodes one keyframe and returns its storage for reuse.</summary>
    /// <returns>The reconstructed luma bytes.</returns>
    [Benchmark]
    public int DecodeFrame()
    {
        Required.Value(_decoder).Decode(_packet, _frames);
        var frame = _frames[0];
        _frames.Clear();
        _decoder.Recycle(frame);
        return frame.Y.Length;
    }

    /// <summary>Builds a textured plane or a plane with long flat regions.</summary>
    /// <param name="textured">Whether to introduce per-sample differences.</param>
    /// <param name="bias">An offset that distinguishes chroma planes.</param>
    /// <returns>The prepared plane.</returns>
    private static byte[] MakePlane(bool textured, int bias)
    {
        const int TextureMask = 0x07;
        const int GrayStep = 44;
        const int RowBands = 24;
        const int BiasScale = 103;
        var plane = new byte[Area];
        for (var row = 0; row < Height; row++)
        {
            for (var column = 0; column < Width; column++)
            {
                var texture = ((row + column) & TextureMask) == 0 ? row * column : 0;
                var shade = textured ? row + column + texture + (bias * BiasScale) : (row / RowBands) + (column / GrayStep);
                plane[(row * Width) + column] = (byte)shade;
            }
        }

        return plane;
    }

    /// <summary>Prepares the packet written by this benchmark.</summary>
    /// <param name="configuration">The codec configuration produced by the writer.</param>
    /// <returns>The decoder for the packet.</returns>
    /// <exception cref="InvalidDataException">The generated profile cannot be opened.</exception>
    private Ffv1Decoder PrepareGenerated(ReadOnlyMemory<byte> configuration)
    {
        var track = new MediaTrack(0, MediaTrackKind.Video, MediaCodec.Ffv1, 0, 0, 0, Width, Height, configuration);
        _output.WrittenSpan.CopyTo(_packet.Begin(0, _output.WrittenCount, 0, 0, true));
        return Ffv1Decoder.Create(track) ?? throw new InvalidDataException("The generated FFV1 configuration did not open.");
    }

    /// <summary>Optionally prepares a packet produced by an independent encoder.</summary>
    /// <param name="path">The external Matroska file.</param>
    /// <returns>The decoder for its first keyframe.</returns>
    /// <exception cref="InvalidDataException">The file does not begin with a supported FFV1 keyframe.</exception>
    private Ffv1Decoder PrepareExternal(string path)
    {
        using var file = MediaContainers.Open(path) ?? throw new InvalidDataException("The external FFV1 file did not open.");
        if (!file.ReadPacket(_packet) || !_packet.IsKey)
        {
            throw new InvalidDataException("The external FFV1 file did not begin with a keyframe.");
        }

        return Ffv1Decoder.Create(file.Tracks[_packet.Track]) ?? throw new InvalidDataException("The external FFV1 track was not supported.");
    }
}
