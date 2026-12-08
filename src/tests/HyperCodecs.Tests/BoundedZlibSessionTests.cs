// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Compat;

namespace HyperCodecs.Tests;

/// <summary>Tests the inflater storage that decodes many zlib members in one image operation.</summary>
public sealed class BoundedZlibSessionTests
{
    /// <summary>The bytes of the data in the tests.</summary>
    private const int Length = 500;

    /// <summary>Checks that every kind of session decodes more than one member.</summary>
    /// <param name="enabled">Whether the session owns an inflater.</param>
    /// <param name="managed">Whether the session uses the managed inflater.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(true, false)]
    [Arguments(true, true)]
    [Arguments(false, false)]
    public async Task Decode_SeveralMembers_FillsEachDestination(bool enabled, bool managed)
    {
        var data = CompatTestStreams.Data(Length);
        var member = CompatTestStreams.Zlib(data);
        using var session = new BoundedZlibSession(enabled, managed);
        var first = new byte[Length];
        var second = new byte[Length];
        BoundedZlibSession.Decode(session, member, first, CancellationToken.None);
        BoundedZlibSession.Decode(session, member, second, CancellationToken.None);
        await Assert.That(first.AsSpan().SequenceEqual(data)).IsTrue();
        await Assert.That(second.AsSpan().SequenceEqual(data)).IsTrue();
    }

    /// <summary>Checks that a session made with the one argument constructor owns an inflater.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeFramework_EnabledSession_FillsTheDestination()
    {
        var data = CompatTestStreams.Data(Length);
        var destination = new byte[Length];
        using var session = new BoundedZlibSession(true);
        BoundedZlibSession.DecodeFramework(session, CompatTestStreams.Zlib(data), destination, CancellationToken.None);
        await Assert.That(destination.AsSpan().SequenceEqual(data)).IsTrue();
    }

    /// <summary>Checks that a member that is too short for the destination is refused.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_MemberShorterThanTheDestination_ThrowsInvalidData()
    {
        var member = CompatTestStreams.Zlib(CompatTestStreams.Data(Length));
        await Assert.That(() => BoundedZlibSession.Decode(new(true), member, new byte[Length + 1], CancellationToken.None)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that the framework decoder without a session fills the destination and refuses a member that expands too far.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task DecodeFramework_WithoutASession_ChecksTheLength()
    {
        var data = CompatTestStreams.Data(Length);
        var member = CompatTestStreams.Zlib(data);
        var destination = new byte[Length];
        BoundedZlib.DecodeFramework(member, destination, CancellationToken.None);
        await Assert.That(destination.AsSpan().SequenceEqual(data)).IsTrue();
        await Assert.That(() => BoundedZlib.DecodeFramework(member, new byte[Length - 1], CancellationToken.None)).Throws<InvalidDataException>();
    }
}
