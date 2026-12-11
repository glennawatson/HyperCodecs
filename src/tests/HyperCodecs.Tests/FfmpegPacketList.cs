// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Globalization;
using System.Security.Cryptography;

namespace HyperCodecs.Tests;

/// <summary>
/// Compares a container's packets with a list FFmpeg made of the same file. Each line is
/// <c>stream,time,duration,size,key,sha256</c>, grouped by stream in FFmpeg's demux order.
/// </summary>
internal static class FfmpegPacketList
{
    /// <summary>The fields of a line of a packet list.</summary>
    private const int PacketFields = 6;

    /// <summary>The field of a packet list line that holds the time.</summary>
    private const int TimeField = 1;

    /// <summary>The field of a packet list line that holds the duration.</summary>
    private const int DurationField = 2;

    /// <summary>The field of a packet list line that holds the size.</summary>
    private const int SizeField = 3;

    /// <summary>The field of a packet list line that holds the key flag.</summary>
    private const int KeyField = 4;

    /// <summary>The field of a packet list line that holds the SHA-256.</summary>
    private const int HashField = 5;

    /// <summary>Checks the fixture against its companion packet list, stream by stream.</summary>
    /// <param name="path">The container fixture path.</param>
    /// <param name="timeTolerance">The largest difference allowed between times and between durations, in seconds.</param>
    /// <param name="cancellationToken">Cancels reading the fixture or list.</param>
    /// <returns>A task representing the asynchronous check.</returns>
    internal static Task AssertMatchesAsync(string path, double timeTolerance, CancellationToken cancellationToken) =>
        AssertMatchesAsync(path, timeTolerance, int.MaxValue, cancellationToken);

    /// <summary>Checks the first tracks of a fixture against its companion packet list.</summary>
    /// <param name="path">The container fixture path.</param>
    /// <param name="timeTolerance">The largest difference allowed between times and between durations, in seconds.</param>
    /// <param name="trackCount">The tracks the list covers, which are tracks 0 up to this number; the container's other tracks are not compared.</param>
    /// <param name="cancellationToken">Cancels reading the fixture or list.</param>
    /// <returns>A task representing the asynchronous check.</returns>
    /// <exception cref="InvalidDataException">The container fixture did not open.</exception>
    internal static async Task AssertMatchesAsync(string path, double timeTolerance, int trackCount, CancellationToken cancellationToken)
    {
        using var container = MediaContainers.Open(path) ?? throw new InvalidDataException($"{Path.GetFileName(path)} did not open.");
        var expected = await File.ReadAllLinesAsync(Path.ChangeExtension(path, ".packets"), cancellationToken);
        var actual = new List<string>();
        var packet = new MediaPacket();
        while (container.ReadPacket(packet))
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (packet.Track < trackCount)
            {
                actual.Add(Describe(packet));
            }
        }

        // FFmpeg interleaves streams in its own order, so compare stream by stream.
        actual = [.. actual.OrderBy(static line => int.Parse(line.Split(',')[0], CultureInfo.InvariantCulture))];
        await Assert.That(actual.Count).IsEqualTo(expected.Length);
        for (var index = 0; index < expected.Length; index++)
        {
            await AssertSamePacketAsync(actual[index], expected[index], timeTolerance);
        }
    }

    /// <summary>Formats a packet the way the packet lists do.</summary>
    /// <param name="packet">The packet.</param>
    /// <returns>The line.</returns>
    private static string Describe(MediaPacket packet) => string.Join(
        ',',
        packet.Track.ToString(CultureInfo.InvariantCulture),
        packet.Time.ToString("R", CultureInfo.InvariantCulture),
        packet.Duration.ToString("R", CultureInfo.InvariantCulture),
        packet.Length.ToString(CultureInfo.InvariantCulture),
        packet.IsKey ? "1" : "0",
        Convert.ToHexStringLower(SHA256.HashData(packet.Data)));

    /// <summary>Checks one packet against its packet list line.</summary>
    /// <param name="actual">The packet as described.</param>
    /// <param name="expected">The line.</param>
    /// <param name="timeTolerance">The largest difference allowed between times and between durations, in seconds.</param>
    /// <returns>A task representing the asynchronous check.</returns>
    private static async Task AssertSamePacketAsync(string actual, string expected, double timeTolerance)
    {
        var ours = actual.Split(',');
        var theirs = expected.Split(',');
        await Assert.That(theirs.Length).IsEqualTo(PacketFields);
        await Assert.That(ours[0]).IsEqualTo(theirs[0]);
        await Assert.That(double.Parse(ours[TimeField], CultureInfo.InvariantCulture)).IsEqualTo(double.Parse(theirs[TimeField], CultureInfo.InvariantCulture)).Within(timeTolerance);

        // FFmpeg leaves the duration of the first AAC packet unknown; the stream clock still gives it.
        if (theirs[DurationField] != "N/A")
        {
            await Assert.That(double.Parse(ours[DurationField], CultureInfo.InvariantCulture)).IsEqualTo(double.Parse(theirs[DurationField], CultureInfo.InvariantCulture)).Within(timeTolerance);
        }

        await Assert.That(ours[SizeField]).IsEqualTo(theirs[SizeField]);
        await Assert.That(ours[KeyField]).IsEqualTo(theirs[KeyField]);
        await Assert.That(ours[HashField]).IsEqualTo(theirs[HashField]);
    }
}
