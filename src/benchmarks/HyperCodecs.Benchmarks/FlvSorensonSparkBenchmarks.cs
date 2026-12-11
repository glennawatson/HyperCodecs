// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;

namespace HyperCodecs.Benchmarks;

/// <summary>Opens, reads and seeks a Flash Video file, and decodes its Sorenson Spark pictures.</summary>
public class FlvSorensonSparkBenchmarks
{
    /// <summary>FFmpeg's QCIF Sorenson Spark file with AAC sound.</summary>
    private const string QcifFile = "flv-sorenson-qcif-aac.flv";

    /// <summary>FFmpeg's noisy Sorenson Spark file coded at the finest quantizer, full of coefficient escapes.</summary>
    private const string EscapesFile = "flv-sorenson-escapes.flv";

    /// <summary>The seconds to seek to.</summary>
    private const double SeekTarget = 0.9;

    /// <summary>The open fixture and the packet used to read it.</summary>
    private ContainerBenchmarkInput? _input;

    /// <summary>The coded pictures of the QCIF file, in order.</summary>
    private MediaPacket[] _qcifPictures = [];

    /// <summary>The coded pictures of the escapes file, in order.</summary>
    private MediaPacket[] _escapePictures = [];

    /// <summary>The decoder of the QCIF file.</summary>
    private VideoDecoder? _qcifDecoder;

    /// <summary>The decoder of the escapes file.</summary>
    private VideoDecoder? _escapeDecoder;

    /// <summary>Receives decoded pictures.</summary>
    private List<VideoFrame> _output = [];

    /// <summary>Opens the files and reads their pictures.</summary>
    /// <exception cref="InvalidDataException">A fixture did not open.</exception>
    [GlobalSetup]
    public void Setup()
    {
        _input = ContainerBenchmarkRuns.Prepare(QcifFile);
        _qcifPictures = VideoBenchmarkRuns.ReadPictures(QcifFile, out var qcifTrack);
        _escapePictures = VideoBenchmarkRuns.ReadPictures(EscapesFile, out var escapeTrack);
        _qcifDecoder = VideoDecoders.Create(qcifTrack);
        _escapeDecoder = VideoDecoders.Create(escapeTrack);
        _output = [];
    }

    /// <summary>Lets go of the files and decoders.</summary>
    [GlobalCleanup]
    public void Cleanup()
    {
        _input?.Container.Dispose();
        _qcifDecoder?.Dispose();
        _escapeDecoder?.Dispose();
    }

    /// <summary>Opens the file and counts its tracks.</summary>
    /// <returns>The number of tracks.</returns>
    /// <exception cref="InvalidDataException">The file did not open.</exception>
    [Benchmark]
    public int Open() => ContainerBenchmarkRuns.CountTracks(ContainerBenchmarkRuns.FixturePath(QcifFile), QcifFile);

    /// <summary>Reads every packet from the start.</summary>
    /// <returns>The bytes read.</returns>
    [Benchmark]
    public long ReadAll() => ContainerBenchmarkRuns.ReadAll(Required.Value(_input));

    /// <summary>Seeks into the file.</summary>
    /// <returns>Whether the file moved.</returns>
    [Benchmark]
    public bool SeekInside() => Required.Value(_input).Container.Seek(TimeSpan.FromSeconds(SeekTarget));

    /// <summary>Decodes the QCIF file's fifteen pictures: two intra pictures and thirteen predicted ones.</summary>
    /// <returns>The pictures decoded.</returns>
    [Benchmark]
    public int DecodeQcif() => VideoBenchmarkRuns.DecodeAll(Required.Value(_qcifDecoder), _qcifPictures, _output);

    /// <summary>Decodes the escapes file's three pictures, which are nearly all escape-coded coefficients.</summary>
    /// <returns>The pictures decoded.</returns>
    [Benchmark]
    public int DecodeEscapes() => VideoBenchmarkRuns.DecodeAll(Required.Value(_escapeDecoder), _escapePictures, _output);
}
