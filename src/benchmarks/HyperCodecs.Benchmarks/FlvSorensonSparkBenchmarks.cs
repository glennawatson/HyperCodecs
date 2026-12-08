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

    /// <summary>The QCIF file, opened once for the read and seek benchmarks.</summary>
    private MediaContainer? _container;

    /// <summary>The packet the read and seek benchmarks fill.</summary>
    private MediaPacket? _packet;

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
        _container = MediaContainers.Open(FixturePath(QcifFile)) ?? throw new InvalidDataException($"{QcifFile} did not open.");
        _packet = new();
        _qcifPictures = ReadPictures(QcifFile, out var qcifTrack);
        _escapePictures = ReadPictures(EscapesFile, out var escapeTrack);
        _qcifDecoder = VideoDecoders.Create(qcifTrack);
        _escapeDecoder = VideoDecoders.Create(escapeTrack);
        _output = [];
    }

    /// <summary>Lets go of the files and decoders.</summary>
    [GlobalCleanup]
    public void Cleanup()
    {
        _container?.Dispose();
        _qcifDecoder?.Dispose();
        _escapeDecoder?.Dispose();
    }

    /// <summary>Opens the file and counts its tracks.</summary>
    /// <returns>The number of tracks.</returns>
    /// <exception cref="InvalidDataException">The file did not open.</exception>
    [Benchmark]
    public int Open()
    {
        using var container = MediaContainers.Open(FixturePath(QcifFile)) ?? throw new InvalidDataException($"{QcifFile} did not open.");
        return container.Tracks.Count;
    }

    /// <summary>Reads every packet from the start.</summary>
    /// <returns>The bytes read.</returns>
    [Benchmark]
    public long ReadAll()
    {
        _ = Required.Value(_container).Seek(TimeSpan.Zero);
        var bytes = 0L;
        while (_container.ReadPacket(Required.Value(_packet)))
        {
            bytes += Required.Value(_packet).Length;
        }

        return bytes;
    }

    /// <summary>Seeks into the file.</summary>
    /// <returns>Whether the file moved.</returns>
    [Benchmark]
    public bool SeekInside() => Required.Value(_container).Seek(TimeSpan.FromSeconds(SeekTarget));

    /// <summary>Decodes the QCIF file's fifteen pictures: two intra pictures and thirteen predicted ones.</summary>
    /// <returns>The pictures decoded.</returns>
    [Benchmark]
    public int DecodeQcif() => DecodeAll(Required.Value(_qcifDecoder), _qcifPictures);

    /// <summary>Decodes the escapes file's three pictures, which are nearly all escape-coded coefficients.</summary>
    /// <returns>The pictures decoded.</returns>
    [Benchmark]
    public int DecodeEscapes() => DecodeAll(Required.Value(_escapeDecoder), _escapePictures);

    /// <summary>Gets the path of a fixture.</summary>
    /// <param name="name">The file name.</param>
    /// <returns>The path.</returns>
    private static string FixturePath(string name) => Path.Combine(AppContext.BaseDirectory, "Fixtures", name);

    /// <summary>Reads the video packets of a file.</summary>
    /// <param name="name">The file name.</param>
    /// <param name="track">Receives the video track.</param>
    /// <returns>Copies of the packets.</returns>
    /// <exception cref="InvalidDataException">The file did not open.</exception>
    private static MediaPacket[] ReadPictures(string name, out MediaTrack track)
    {
        using var container = MediaContainers.Open(FixturePath(name)) ?? throw new InvalidDataException($"{name} did not open.");
        var index = container.FindTrack(MediaTrackKind.Video);
        track = container.Tracks[index];
        var pictures = new List<MediaPacket>();
        var packet = new MediaPacket();
        while (container.ReadPacket(packet))
        {
            if (packet.Track != index)
            {
                continue;
            }

            var copy = new MediaPacket();
            packet.Data.CopyTo(copy.Begin(packet.Track, packet.Length, packet.Time, packet.Duration, packet.IsKey));
            pictures.Add(copy);
        }

        return [.. pictures];
    }

    /// <summary>Decodes every picture from the first, giving each frame back.</summary>
    /// <param name="decoder">The decoder.</param>
    /// <param name="pictures">The coded pictures.</param>
    /// <returns>The pictures decoded.</returns>
    private int DecodeAll(VideoDecoder decoder, MediaPacket[] pictures)
    {
        decoder.Reset();
        var count = 0;
        foreach (var picture in pictures)
        {
            decoder.Decode(picture, _output);
            count += _output.Count;
            foreach (var frame in _output)
            {
                decoder.Recycle(frame);
            }

            _output.Clear();
        }

        return count;
    }
}
