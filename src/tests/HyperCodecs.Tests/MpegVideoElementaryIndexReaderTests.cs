// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Video.MpegVideo;

namespace HyperCodecs.Tests;

/// <summary>Tests which pictures of an elementary stream can be indexed as packets.</summary>
public sealed class MpegVideoElementaryIndexReaderTests
{
    /// <summary>The bytes of an ordinary picture.</summary>
    private const long Ordinary = 4_096;

    /// <summary>Checks which combinations of length, count and missing field are accepted.</summary>
    /// <param name="length">The bytes of the picture.</param>
    /// <param name="packets">The packets indexed so far.</param>
    /// <param name="missingField">Whether a second field is missing.</param>
    /// <param name="complete">Whether the picture can be a packet.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(Ordinary, 0, false, true)]
    [Arguments(0L, 0, false, false)]
    [Arguments(-1L, 0, false, false)]
    [Arguments((long)int.MaxValue, 0, false, true)]
    [Arguments((long)int.MaxValue + 1, 0, false, false)]
    [Arguments(Ordinary, MpegVideoElementaryIndexReader.MaximumPackets - 1, false, true)]
    [Arguments(Ordinary, MpegVideoElementaryIndexReader.MaximumPackets, false, false)]
    [Arguments(Ordinary, 0, true, false)]
    public async Task IsCompletePacket_Case_AcceptsOnlyBoundedCompletePictures(long length, int packets, bool missingField, bool complete) =>
        await Assert.That(MpegVideoElementaryIndexReader.IsCompletePacket(length, packets, missingField)).IsEqualTo(complete);
}
