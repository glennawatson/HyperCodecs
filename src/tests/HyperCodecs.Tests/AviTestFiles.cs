// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Assembles whole AVI files for tests and reads them back.</summary>
internal static class AviTestFiles
{
    /// <summary>The width of test video streams.</summary>
    internal const int Width = 32;

    /// <summary>The height of test video streams.</summary>
    internal const int Height = 16;

    /// <summary>The pictures a second of test video streams.</summary>
    internal const uint FramesPerSecond = 10;

    /// <summary>The bytes of a main AVI header.</summary>
    private const int MainHeaderLength = 56;

    /// <summary>Gets a video stream list with a clock of ten pictures a second.</summary>
    /// <param name="compression">The compression code.</param>
    /// <returns>The "strl" list.</returns>
    internal static byte[] VideoList(string compression) =>
        AviTestChunks.List("strl", AviTestChunks.StreamHeader("vids", compression, new(1, FramesPerSecond, 0, 0)), AviTestChunks.BitmapFormat(compression, Width, Height, []));

    /// <summary>Gets a sound stream list whose clock counts samples.</summary>
    /// <param name="sound">The format.</param>
    /// <param name="sampleSize">The sample size of the stream header.</param>
    /// <returns>The "strl" list.</returns>
    internal static byte[] SoundList(AviTestSound sound, uint sampleSize) =>
        AviTestChunks.List("strl", AviTestChunks.StreamHeader("auds", "\0\0\0\0", new(1, sound.SampleRate, 0, sampleSize)), AviTestChunks.WaveFormat(sound, []));

    /// <summary>Gets an AVI file: a header list of the given streams, then the given chunks.</summary>
    /// <param name="streams">The "strl" lists.</param>
    /// <param name="chunks">The chunks after the header list, such as the "movi" list and "idx1".</param>
    /// <returns>The file.</returns>
    internal static byte[] File(byte[][] streams, params byte[][] chunks) =>
        AviTestChunks.Riff("AVI ", [Header(streams), .. chunks]);

    /// <summary>Gets a header list.</summary>
    /// <param name="streams">The "strl" lists.</param>
    /// <returns>The "hdrl" list.</returns>
    internal static byte[] Header(params byte[][] streams) => AviTestChunks.List("hdrl", [AviTestChunks.Chunk("avih", new byte[MainHeaderLength]), .. streams]);

    /// <summary>Gets a data list.</summary>
    /// <param name="chunks">The chunks.</param>
    /// <returns>The "movi" list.</returns>
    internal static byte[] Movie(params byte[][] chunks) => AviTestChunks.List("movi", chunks);

    /// <summary>Gets a data chunk filled with one value.</summary>
    /// <param name="identifier">The chunk code.</param>
    /// <param name="length">The bytes of data.</param>
    /// <param name="fill">The value of every byte.</param>
    /// <returns>The chunk.</returns>
    internal static byte[] Data(string identifier, int length, byte fill)
    {
        var data = new byte[length];
        data.AsSpan().Fill(fill);
        return AviTestChunks.Chunk(identifier, data);
    }

    /// <summary>Opens a file held in memory.</summary>
    /// <param name="file">The file.</param>
    /// <returns>The container, or <see langword="null"/>.</returns>
    internal static MediaContainer? Open(byte[] file) => MediaContainers.Open(new MemoryStream(file));

    /// <summary>Opens a file held in memory that must be a readable AVI file.</summary>
    /// <param name="file">The file.</param>
    /// <returns>The container.</returns>
    /// <exception cref="InvalidOperationException">The file did not open.</exception>
    internal static MediaContainer OpenValid(byte[] file) => Open(file) ?? throw new InvalidOperationException("The AVI file did not open.");

    /// <summary>Reads every packet of a container.</summary>
    /// <param name="container">The container.</param>
    /// <returns>The packets in order.</returns>
    internal static List<AviTestPacket> ReadAll(MediaContainer container)
    {
        var packets = new List<AviTestPacket>();
        var packet = new MediaPacket();
        while (container.ReadPacket(packet))
        {
            packets.Add(new(packet.Track, packet.Time, packet.Duration, packet.Length, packet.IsKey, packet.Data[0]));
        }

        return packets;
    }
}
