// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Containers;
using HyperCodecs.Containers.Asf;

namespace HyperCodecs.Tests;

/// <summary>Checks that an object's identifier and size are read, and that offsets and sizes that do not make an object are refused.</summary>
public sealed class AsfObjectHeaderTests
{
    /// <summary>The size the objects of these tests state.</summary>
    private const int Size = 100;

    /// <summary>The bytes the files of these tests hold.</summary>
    private const int FileLength = 200;

    /// <summary>The offset of an object after some bytes.</summary>
    private const int Offset = 30;

    /// <summary>A size smaller than an object header.</summary>
    private const int TooSmall = 10;

    /// <summary>Checks the identifier, offset and size of an object, and where its data and the next object start.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_WholeHeader_GivesItsFields()
    {
        var bytes = new AsfTestWriter().Zeros(Offset).ObjectHeader(AsfGuids.Data, Size).Zeros(Size).ToArray();
        await using var stream = new MemoryStream(bytes);
        var window = new FileWindow(stream);

        var header = Required.Value(AsfObjectHeader.Read(window, Offset, window.Length));
        window.Release();

        await Assert.That(header.Identifier).IsEqualTo(AsfGuids.Data);
        await Assert.That(header.Offset).IsEqualTo(Offset);
        await Assert.That(header.Size).IsEqualTo(Size);
        await Assert.That(header.Data).IsEqualTo(Offset + AsfObjectHeader.Length);
        await Assert.That(header.Next).IsEqualTo(Offset + Size);
    }

    /// <summary>Checks that an object fits before an offset exactly when its end is not past it.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task FitsWithin_EndOfTheObject_IsTheLimit()
    {
        var header = new AsfObjectHeader(AsfGuids.Data, Offset, Size);

        await Assert.That(header.FitsWithin(Offset + Size)).IsTrue();
        await Assert.That(header.FitsWithin(Offset + Size - 1)).IsFalse();
    }

    /// <summary>Checks that offsets and sizes that cannot start an object give nothing.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_NoRoomOrNoSize_IsNull()
    {
        var small = new AsfTestWriter().ObjectHeader(AsfGuids.Data, TooSmall).Zeros(Size).ToArray();
        var negative = new AsfTestWriter().ObjectHeader(AsfGuids.Data, -1).Zeros(Size).ToArray();
        await using var smallStream = new MemoryStream(small);
        await using var negativeStream = new MemoryStream(negative);
        var smallWindow = new FileWindow(smallStream);
        var negativeWindow = new FileWindow(negativeStream);

        await Assert.That(AsfObjectHeader.Read(smallWindow, -1, smallWindow.Length)).IsNull();
        await Assert.That(AsfObjectHeader.Read(smallWindow, smallWindow.Length, smallWindow.Length)).IsNull();
        await Assert.That(AsfObjectHeader.Read(smallWindow, 0, AsfObjectHeader.Length - 1)).IsNull();
        await Assert.That(AsfObjectHeader.Read(smallWindow, 0, smallWindow.Length)).IsNull();
        await Assert.That(AsfObjectHeader.Read(negativeWindow, 0, negativeWindow.Length)).IsNull();
        smallWindow.Release();
        negativeWindow.Release();
    }

    /// <summary>Checks that a file that holds fewer bytes than it claims gives no header past what it holds.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_FileShorterThanItsLength_IsNull()
    {
        await using var stream = new AsfTestLyingStream(new byte[TooSmall], FileLength);
        var window = new FileWindow(stream);

        await Assert.That(AsfObjectHeader.Read(window, 0, window.Length)).IsNull();
        window.Release();
    }
}
