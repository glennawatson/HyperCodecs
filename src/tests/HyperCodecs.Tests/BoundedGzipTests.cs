// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Compat;

namespace HyperCodecs.Tests;

/// <summary>Tests the inflater that checks one gzip member against the expanded size it is expected to have.</summary>
public sealed class BoundedGzipTests
{
    /// <summary>The bytes of the data in the tests.</summary>
    private const int Length = 600;

    /// <summary>The bytes that the garbage after a member holds.</summary>
    private const int Garbage = 3;

    /// <summary>Checks that a member of the expected size is inflated.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_MemberOfTheExpectedSize_FillsTheDestination()
    {
        var data = CompatTestStreams.Data(Length);
        var destination = new byte[Length];
        using var gzip = BoundedGzip.Open();
        BoundedGzip.Decode(gzip, CompatTestStreams.Gzip(data), destination, CancellationToken.None);
        await Assert.That(destination.AsSpan().SequenceEqual(data)).IsTrue();
    }

    /// <summary>Checks that a member that expands past the destination is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_MemberLongerThanTheDestination_ThrowsInvalidData()
    {
        var member = CompatTestStreams.Gzip(CompatTestStreams.Data(Length));
        await Assert.That(() => Decode(member, Length - 1)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a member shorter than the destination is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_MemberShorterThanTheDestination_ThrowsInvalidData()
    {
        var member = CompatTestStreams.Gzip(CompatTestStreams.Data(Length));
        await Assert.That(() => Decode(member, Length + 1)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that bytes after the member are refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_BytesAfterTheMember_ThrowsInvalidData()
    {
        byte[] member = [.. CompatTestStreams.Gzip(CompatTestStreams.Data(Length)), .. new byte[Garbage]];
        await Assert.That(() => Decode(member, Length)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a cancelled token stops the decoding.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_CancelledToken_ThrowsOperationCanceled()
    {
        var member = CompatTestStreams.Gzip(CompatTestStreams.Data(Length));
        using var source = new CancellationTokenSource();
        await source.CancelAsync();
        await Assert.That(() => Decode(member, Length, source.Token)).Throws<OperationCanceledException>();
    }

    /// <summary>Inflates a member into a new destination.</summary>
    /// <param name="member">The gzip member.</param>
    /// <param name="length">The size of the destination.</param>
    /// <param name="token">Cancels the decoding.</param>
    private static void Decode(byte[] member, int length, CancellationToken token = default)
    {
        using var gzip = BoundedGzip.Open();
        BoundedGzip.Decode(gzip, member, new byte[length], token);
    }
}
