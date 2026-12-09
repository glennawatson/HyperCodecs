// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Containers;

namespace HyperCodecs.Tests;

/// <summary>Checks the sliding window container readers read files through.</summary>
public sealed class FileWindowTests
{
    /// <summary>The bytes the test file starts with.</summary>
    private const int FirstLength = 16;

    /// <summary>The bytes added to the test file.</summary>
    private const int AddedLength = 8;

    /// <summary>The value of every added byte.</summary>
    private const byte AddedValue = 7;

    /// <summary>Checks a read larger than the window's buffer, a jump past the bytes held and a jump back before them.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Get_LargeReadsAndJumps_GiveTheBytesAtEachOffset()
    {
        const int FileLength = 400_000;
        const int LargeRead = 70_000;
        const int FarOffset = 300_000;
        const int NearOffset = 100;
        const int Small = 10;
        var file = new byte[FileLength];
        for (var index = 0; index < file.Length; index++)
        {
            file[index] = (byte)index;
        }

        await using var stream = new MemoryStream(file);
        var window = new FileWindow(stream);
        var large = window.Get(0, LargeRead)[..LargeRead].ToArray();
        var far = window.Get(FarOffset, Small)[..Small].ToArray();
        var near = window.Get(NearOffset, Small)[..Small].ToArray();
        var held = window.Get(NearOffset + 1, 1)[0];
        var last = window.Get(FileLength - 1, Small).Length;
        window.Release();

        await Assert.That(held).IsEqualTo(file[NearOffset + 1]);
        await Assert.That(last).IsEqualTo(1);
        await Assert.That(large).IsEquivalentTo(file[..LargeRead]);
        await Assert.That(far).IsEquivalentTo(file[FarOffset..(FarOffset + Small)]);
        await Assert.That(near).IsEquivalentTo(file[NearOffset..(NearOffset + Small)]);
    }

    /// <summary>Checks that bytes before the start or past the end come back empty, and that bytes added later are found.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Get_FileThatGrows_FindsTheNewBytes()
    {
        await using var stream = new MemoryStream();
        stream.Write(new byte[FirstLength]);
        var window = new FileWindow(stream);
        await Assert.That(window.Get(-1, 1).Length).IsEqualTo(0);
        await Assert.That(window.Get(FirstLength, 1).Length).IsEqualTo(0);

        stream.Position = FirstLength;
        stream.Write(Enumerable.Repeat(AddedValue, AddedLength).ToArray());
        var added = window.Get(FirstLength, AddedLength).ToArray();
        window.Release();

        await Assert.That(window.Length).IsEqualTo(FirstLength + AddedLength);
        await Assert.That(added).IsEquivalentTo(Enumerable.Repeat(AddedValue, AddedLength).ToArray());
    }
}
