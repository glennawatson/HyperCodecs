// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Platform.Video;

namespace HyperCodecs.Mac.Tests;

/// <summary>Checks how the VideoToolbox decoder takes bad input. The shared system decoder tests compare its pictures.</summary>
public sealed class MacVideoDecodersTests
{
    /// <summary>The H.264 fixture, which also holds sound and a caption track.</summary>
    private const string H264File = "av-h264-aac-text.mp4";

    /// <summary>The H.265 fixture.</summary>
    private const string H265File = "h265-b.mp4";

    /// <summary>The most bytes of a random configuration record.</summary>
    private const int LongestConfiguration = 96;

    /// <summary>The number of random configuration records.</summary>
    private const int ConfigurationCases = 256;

    /// <summary>The number of damaged clips, each of which opens a decoder.</summary>
    private const int DamagedCases = 24;

    /// <summary>The number of bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The width of the random tracks.</summary>
    private const int Width = 640;

    /// <summary>The height of the random tracks.</summary>
    private const int Height = 360;

    /// <summary>A null track throws.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task NullTrack_Throws()
    {
        await Assert.That(static () => PlatformVideoDecoders.Create(null!)).Throws<ArgumentNullException>();
        await Assert.That(static () => PlatformVideoDecoders.TryCreate(null!, out _)).Throws<ArgumentNullException>();
    }

    /// <summary>A track with random bytes as its configuration record gives a decoder or a reason, never an exception.</summary>
    [Test]
    public void TryCreate_RandomConfiguration_GivesADecoderOrAReason() =>
        Gen.Select(Gen.Byte.Array[0, LongestConfiguration], Gen.Bool)
            .Sample(
                static (configuration, high) =>
                {
                    var track = new MediaTrack(0, MediaTrackKind.Video, high ? MediaCodec.H265 : MediaCodec.H264, 0, 0, 0, Width, Height, configuration);
                    using var decoder = PlatformVideoDecoders.TryCreate(track, out var reason);
                    return (decoder is null) == (reason is not null);
                },
                iter: ConfigurationCases,
                threads: 1);

    /// <summary>A clip with one packet damaged only gives pictures or a format error.</summary>
    /// <param name="file">The fixture.</param>
    /// <param name="cancellationToken">Cancels generated cases.</param>
    /// <exception cref="InvalidDataException">The fixture does not open.</exception>
    [Test]
    [Arguments(H264File)]
    [Arguments(H265File)]
    public void Decode_DamagedPacket_GivesPicturesOrAFormatError(string file, CancellationToken cancellationToken)
    {
        using var container = MediaContainers.Open(Path.Combine(AppContext.BaseDirectory, "Fixtures", file)) ?? throw new InvalidDataException($"{file} did not open.");
        var index = container.FindTrack(MediaTrackKind.Video);
        var track = container.Tracks[index];
        var packets = new List<byte[]>();
        var read = new MediaPacket();
        while (container.ReadPacket(read))
        {
            if (read.Track == index)
            {
                packets.Add(read.Data.ToArray());
            }
        }

        Gen.Select(Gen.Int[0, packets.Count - 1], Gen.Int[0, int.MaxValue])
            .Sample(
                (damaged, bit) =>
                {
                    cancellationToken.ThrowIfCancellationRequested();
                    var data = (byte[])packets[damaged].Clone();
                    data[bit / ByteBits % data.Length] ^= (byte)(1 << (bit % ByteBits));
                    using var decoder = PlatformVideoDecoders.TryCreate(track, out var reason) ?? throw new InvalidOperationException(reason);
                    var frames = new List<VideoFrame>();
                    var packet = new MediaPacket();
                    try
                    {
                        for (var position = 0; position < packets.Count; position++)
                        {
                            var coded = position == damaged ? data : packets[position];
                            coded.CopyTo(packet.Begin(0, coded.Length, position, 0, position == 0));
                            decoder.Decode(packet, frames);
                        }

                        decoder.Flush(frames);
                    }
                    catch (Exception exception) when (exception is InvalidDataException or NotSupportedException)
                    {
                        // A format error is the accepted answer for damaged input.
                    }
                },
                iter: DamagedCases,
                threads: 1);
    }
}
