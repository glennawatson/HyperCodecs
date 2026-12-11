// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace HyperCodecs.Benchmarks;

/// <summary>Opens and reads a Flash Video file, and decodes its Screen Video version 1 and version 2 pictures.</summary>
public class FlvScreenVideoBenchmarks
{
    /// <summary>FFmpeg's 640 by 360 Screen Video version 1 file, with two key pictures and unchanged blocks between them.</summary>
    private const string VersionOneFile = "flv-screenvideo-v1-large.flv";

    /// <summary>FFmpeg's 640 by 360 Screen Video version 2 file in 24-bit colour, whose later pictures change some lines of key blocks and prime zlib with them.</summary>
    private const string TrueColorFile = "flv-screenvideo2-truecolor-large.flv";

    /// <summary>FFmpeg's 640 by 360 Screen Video version 2 file in the 15-bit and palette colour space.</summary>
    private const string HybridFile = "flv-screenvideo2-hybrid-large.flv";

    /// <summary>The open fixture and the packet used to read it.</summary>
    private ContainerBenchmarkInput? _input;

    /// <summary>The coded pictures of the version 1 file, in order.</summary>
    private MediaPacket[] _versionOnePictures = [];

    /// <summary>The coded pictures of the 24-bit version 2 file, in order.</summary>
    private MediaPacket[] _trueColorPictures = [];

    /// <summary>The coded pictures of the hybrid version 2 file, in order.</summary>
    private MediaPacket[] _hybridPictures = [];

    /// <summary>The decoder of the version 1 file.</summary>
    private VideoDecoder? _versionOneDecoder;

    /// <summary>The decoder of the 24-bit version 2 file.</summary>
    private VideoDecoder? _trueColorDecoder;

    /// <summary>The decoder of the hybrid version 2 file.</summary>
    private VideoDecoder? _hybridDecoder;

    /// <summary>Receives decoded pictures.</summary>
    private List<VideoFrame> _output = [];

    /// <summary>Opens the files and reads their pictures.</summary>
    /// <exception cref="InvalidDataException">A fixture did not open.</exception>
    [GlobalSetup]
    public void Setup()
    {
        _input = ContainerBenchmarkRuns.Prepare(VersionOneFile);
        _versionOnePictures = VideoBenchmarkRuns.ReadPictures(VersionOneFile, out var versionOneTrack);
        _trueColorPictures = VideoBenchmarkRuns.ReadPictures(TrueColorFile, out var trueColorTrack);
        _hybridPictures = VideoBenchmarkRuns.ReadPictures(HybridFile, out var hybridTrack);
        _versionOneDecoder = VideoDecoders.Create(versionOneTrack);
        _trueColorDecoder = VideoDecoders.Create(trueColorTrack);
        _hybridDecoder = VideoDecoders.Create(hybridTrack);
        _output = [];
    }

    /// <summary>Lets go of the files and decoders.</summary>
    [GlobalCleanup]
    public void Cleanup()
    {
        _input?.Container.Dispose();
        _versionOneDecoder?.Dispose();
        _trueColorDecoder?.Dispose();
        _hybridDecoder?.Dispose();
    }

    /// <summary>Opens the file and counts its tracks.</summary>
    /// <returns>The number of tracks.</returns>
    /// <exception cref="InvalidDataException">The file did not open.</exception>
    [Benchmark]
    public int Open() => ContainerBenchmarkRuns.CountTracks(ContainerBenchmarkRuns.FixturePath(VersionOneFile), VersionOneFile);

    /// <summary>Reads every packet from the start.</summary>
    /// <returns>The bytes read.</returns>
    [Benchmark]
    public long ReadAll() => ContainerBenchmarkRuns.ReadAll(Required.Value(_input));

    /// <summary>Decodes the version 1 file's eight pictures.</summary>
    /// <returns>The pictures decoded.</returns>
    [Benchmark]
    public int DecodeVersionOne() => VideoBenchmarkRuns.DecodeAll(Required.Value(_versionOneDecoder), _versionOnePictures, _output);

    /// <summary>Decodes the 24-bit version 2 file's eight pictures.</summary>
    /// <returns>The pictures decoded.</returns>
    [Benchmark]
    public int DecodeVersionTwoTrueColor() => VideoBenchmarkRuns.DecodeAll(Required.Value(_trueColorDecoder), _trueColorPictures, _output);

    /// <summary>Decodes the hybrid version 2 file's eight pictures.</summary>
    /// <returns>The pictures decoded.</returns>
    [Benchmark]
    public int DecodeVersionTwoHybrid() => VideoBenchmarkRuns.DecodeAll(Required.Value(_hybridDecoder), _hybridPictures, _output);
}
