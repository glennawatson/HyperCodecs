// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using BenchmarkDotNet.Attributes;
using HyperCodecs.Platform.Video;

namespace HyperCodecs.Benchmarks;

/// <summary>
/// Decodes the same files with the C# decoder and with the decoder the system provides (the graphics hardware where there is one, whatever the
/// picture size), keeping the decoder from run to run so the cost of starting it is not counted.
/// </summary>
public class HyperCodecsPlatformVideoDecodeBenchmarks
{
    /// <summary>The coded pictures, read once.</summary>
    private List<MediaPacket>? _packets;

    /// <summary>The decoded pictures, cleared as they are handed back.</summary>
    private List<VideoFrame>? _frames;

    /// <summary>The decoder under test, kept between runs.</summary>
    private VideoDecoder? _decoder;

    /// <summary>Gets or sets the file under test.</summary>
    [Params("h264-b-cabac-deblock.mp4", "h265-b.mp4")]
    public string Source { get; set; } = "h264-b-cabac-deblock.mp4";

    /// <summary>Gets or sets a value indicating whether to use the system's decoder instead of the C# one.</summary>
    [Params(false, true)]
    public bool System { get; set; }

    /// <summary>Reads the coded pictures of the file and makes the decoder.</summary>
    /// <exception cref="InvalidDataException">The file did not open.</exception>
    /// <exception cref="NotSupportedException">No decoder handles the track.</exception>
    [GlobalSetup]
    public void Setup()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", Source);
        using var container = MediaContainers.Open(path) ?? throw new InvalidDataException($"{Source} did not open.");
        var index = container.FindTrack(MediaTrackKind.Video);
        var track = container.Tracks[index];
        _packets = [];
        var packet = new MediaPacket();
        while (container.ReadPacket(packet))
        {
            if (packet.Track != index)
            {
                continue;
            }

            var copy = new MediaPacket();
            packet.Data.CopyTo(copy.Begin(packet.Track, packet.Length, packet.Time, packet.Duration, packet.IsKey));
            _packets.Add(copy);
        }

        _frames = [];
        _decoder = (System ? CreateSystem(track) : VideoDecoders.Create(track)) ?? throw new NotSupportedException("No decoder for the track.");
    }

    /// <summary>Lets go of the decoder.</summary>
    [GlobalCleanup]
    public void Cleanup() => _decoder?.Dispose();

    /// <summary>Decodes every picture.</summary>
    /// <returns>The number of pictures.</returns>
    [Benchmark]
    public int DecodeAll()
    {
        var decoder = Required.Value(_decoder);
        decoder.Reset();
        var count = 0;
        foreach (var packet in Required.Value(_packets))
        {
            decoder.Decode(packet, Required.Value(_frames));
            count += Recycle(decoder);
        }

        decoder.Flush(Required.Value(_frames));
        return count + Recycle(decoder);
    }

    /// <summary>Makes the decoder this system provides: Linux has its own package, the other systems their own target framework.</summary>
    /// <param name="track">The picture track.</param>
    /// <returns>The decoder, or <see langword="null"/>.</returns>
    private static VideoDecoder? CreateSystem(MediaTrack track) => OperatingSystem.IsLinux() ? LinuxVideoDecoders.TryCreate(track, out _) : PlatformVideoDecoders.TryCreateNative(track, out _);

    /// <summary>Hands the pictures back to the decoder, as the player does once it has shown them.</summary>
    /// <param name="decoder">The decoder.</param>
    /// <returns>The number of pictures.</returns>
    private int Recycle(VideoDecoder decoder)
    {
        var count = Required.Value(_frames).Count;
        foreach (var frame in _frames)
        {
            decoder.Recycle(frame);
        }

        _frames.Clear();
        return count;
    }
}
