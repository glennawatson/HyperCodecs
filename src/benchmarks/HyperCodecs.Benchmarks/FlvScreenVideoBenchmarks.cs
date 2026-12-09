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

    /// <summary>The Screen Video version 1 file, opened once for the read benchmark.</summary>
    private MediaContainer? _container;

    /// <summary>The packet the read benchmark fills.</summary>
    private MediaPacket? _packet;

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
        _container = MediaContainers.Open(FixturePath(VersionOneFile)) ?? throw new InvalidDataException($"{VersionOneFile} did not open.");
        _packet = new();
        _versionOnePictures = ReadPictures(VersionOneFile, out var versionOneTrack);
        _trueColorPictures = ReadPictures(TrueColorFile, out var trueColorTrack);
        _hybridPictures = ReadPictures(HybridFile, out var hybridTrack);
        _versionOneDecoder = VideoDecoders.Create(versionOneTrack);
        _trueColorDecoder = VideoDecoders.Create(trueColorTrack);
        _hybridDecoder = VideoDecoders.Create(hybridTrack);
        _output = [];
    }

    /// <summary>Lets go of the files and decoders.</summary>
    [GlobalCleanup]
    public void Cleanup()
    {
        _container?.Dispose();
        _versionOneDecoder?.Dispose();
        _trueColorDecoder?.Dispose();
        _hybridDecoder?.Dispose();
    }

    /// <summary>Opens the file and counts its tracks.</summary>
    /// <returns>The number of tracks.</returns>
    /// <exception cref="InvalidDataException">The file did not open.</exception>
    [Benchmark]
    public int Open()
    {
        using var container = MediaContainers.Open(FixturePath(VersionOneFile)) ?? throw new InvalidDataException($"{VersionOneFile} did not open.");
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

    /// <summary>Decodes the version 1 file's eight pictures.</summary>
    /// <returns>The pictures decoded.</returns>
    [Benchmark]
    public int DecodeVersionOne() => DecodeAll(Required.Value(_versionOneDecoder), _versionOnePictures);

    /// <summary>Decodes the 24-bit version 2 file's eight pictures.</summary>
    /// <returns>The pictures decoded.</returns>
    [Benchmark]
    public int DecodeVersionTwoTrueColor() => DecodeAll(Required.Value(_trueColorDecoder), _trueColorPictures);

    /// <summary>Decodes the hybrid version 2 file's eight pictures.</summary>
    /// <returns>The pictures decoded.</returns>
    [Benchmark]
    public int DecodeVersionTwoHybrid() => DecodeAll(Required.Value(_hybridDecoder), _hybridPictures);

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
