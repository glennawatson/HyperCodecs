// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.H264;

namespace HyperCodecs.Tests;

/// <summary>Checks how a frame of the full H.264 engine keeps the marking of its fields and how a reference list entry names a picture.</summary>
public sealed class H264FullFrameTests
{
    /// <summary>The picture order count of the top field of the test frame.</summary>
    private const int TopOrder = 6;

    /// <summary>The picture order count of the bottom field of the test frame.</summary>
    private const int BottomOrder = 4;

    /// <summary>The identity the test frame is given.</summary>
    private const int FrameIdentity = 7;

    /// <summary>The number of identities each frame has, one for each way to refer to it.</summary>
    private const int IdentitiesPerFrame = 4;

    /// <summary>Checks that a frame whose fields are marked differently has no marking as a frame.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReferenceOf_Frame_IsUnusedWhenTheFieldsDiffer()
    {
        var frame = new H264FullFrame();
        frame.Mark(H264FullStructure.Top, H264FullReference.ShortTerm);

        await Assert.That(frame.ReferenceOf(H264FullStructure.Frame)).IsEqualTo(H264FullReference.Unused);
        await Assert.That(frame.ReferenceOf(H264FullStructure.Top)).IsEqualTo(H264FullReference.ShortTerm);
        await Assert.That(frame.ReferenceOf(H264FullStructure.Bottom)).IsEqualTo(H264FullReference.Unused);

        frame.Mark(H264FullStructure.Bottom, H264FullReference.ShortTerm);
        await Assert.That(frame.ReferenceOf(H264FullStructure.Frame)).IsEqualTo(H264FullReference.ShortTerm);
    }

    /// <summary>Checks that the count of a frame with two fields is the lower one, and that a frame with one field has that field's count.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Order_IsTheLowerCountOfTheFieldsThere()
    {
        var frame = new H264FullFrame { TopOrder = TopOrder, BottomOrder = BottomOrder, HasTop = true };
        await Assert.That(frame.Order).IsEqualTo(TopOrder);

        frame.HasTop = false;
        frame.HasBottom = true;
        await Assert.That(frame.Order).IsEqualTo(BottomOrder);

        frame.HasTop = true;
        await Assert.That(frame.Order).IsEqualTo(BottomOrder);
    }

    /// <summary>Checks that an entry that names no picture has the identity -1, and that an entry for a field has an identity of its own.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReferenceListEntry_NamesItsPicture()
    {
        var frame = new H264FullFrame { UniqueIdentifier = FrameIdentity, TopOrder = TopOrder, BottomOrder = BottomOrder, HasTop = true, HasBottom = true };
        var entry = new H264FullReferenceListEntry();
        entry.Set(null, H264FullStructure.Frame, false);
        await Assert.That(entry.Identifier).IsEqualTo(-1);

        entry.Set(frame, H264FullStructure.Bottom, true);
        await Assert.That(entry.Identifier).IsEqualTo((FrameIdentity * IdentitiesPerFrame) + (int)H264FullStructure.Bottom);
        await Assert.That(entry.Order).IsEqualTo(BottomOrder);
        await Assert.That(entry.LongTerm).IsTrue();

        var copy = new H264FullReferenceListEntry();
        copy.CopyFrom(entry);
        await Assert.That(copy.Identifier).IsEqualTo(entry.Identifier);
    }
}
