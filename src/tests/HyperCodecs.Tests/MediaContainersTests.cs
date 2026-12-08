// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Tests how media files are recognized and how a packet takes its time.</summary>
public sealed class MediaContainersTests
{
    /// <summary>The bytes of the data that no container recognizes.</summary>
    private const int UnknownBytes = 64;

    /// <summary>The time set on the packet.</summary>
    private const double PacketTime = 1.5;

    /// <summary>The duration set on the packet.</summary>
    private const double PacketDuration = 0.25;

    /// <summary>Checks that a stream that cannot seek is not recognized as a video stream, and that no other container takes it either.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_StreamThatCannotSeek_GivesNull()
    {
        await using var input = new NonSeekableStream(new byte[UnknownBytes]);
        await Assert.That(MediaContainers.Open(input)).IsNull();
    }

    /// <summary>Checks that a file that no container recognizes is closed again and gives no container.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_FileNoContainerRecognizes_GivesNullAndReleasesTheFile()
    {
        var path = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        await File.WriteAllBytesAsync(path, new byte[UnknownBytes]);
        try
        {
            await Assert.That(MediaContainers.Open(path)).IsNull();
            File.Delete(path);
            await Assert.That(File.Exists(path)).IsFalse();
        }
        finally
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
    }

    /// <summary>Checks that the time and duration of a packet can be changed after it was filled.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SetTime_AfterBegin_ChangesTimeAndDuration()
    {
        var packet = new MediaPacket();
        _ = packet.Begin(0, 1, 0, 0, true);
        packet.SetTime(PacketTime, PacketDuration);
        await Assert.That(packet.Time).IsEqualTo(PacketTime);
        await Assert.That(packet.Duration).IsEqualTo(PacketDuration);
    }
}
