// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Images.WindowsIcons;

namespace HyperCodecs.Tests;

/// <summary>Checks the directory of Windows icon and cursor files directly.</summary>
public sealed class WindowsIconDirectoryTests
{
    /// <summary>The size of the file header.</summary>
    private const int HeaderLength = 6;

    /// <summary>The size of a directory entry.</summary>
    private const int EntryLength = 16;

    /// <summary>The number of payload bytes after the directory.</summary>
    private const int PayloadLength = 4;

    /// <summary>Rejects short cursor prefixes that carry only a signature.</summary>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Matches_CursorSignatureWithoutHeader_ReturnsFalse() =>
        await Assert.That(WindowsIconDirectory.Matches([0, 0, 0x02, 0, 1], WindowsIconDirectory.CursorType)).IsFalse();

    /// <summary>Rejects a header that is not followed by an entry table.</summary>
    /// <param name="count">The declared entry count.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(0x02)]
    public async Task ReadCount_BadEntryCount_Throws(int count) =>
        await Assert.That(() => WindowsIconDirectory.ReadCount(File(WindowsIconDirectory.IconType, count, new byte[EntryLength]), WindowsIconDirectory.IconType, CancellationToken.None))
            .Throws<InvalidDataException>();

    /// <summary>Rejects a file that has the wrong type word or is too short.</summary>
    /// <param name="type">The file's type word.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(WindowsIconDirectory.CursorType)]
    [Arguments(0)]
    public async Task ReadCount_WrongSignature_Throws(ushort type) =>
        await Assert.That(() => WindowsIconDirectory.ReadCount(File(type, 1, new byte[EntryLength]), WindowsIconDirectory.IconType, CancellationToken.None))
            .Throws<InvalidDataException>();

    /// <summary>Rejects a file shorter than the directory header.</summary>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task ReadCount_ShortFile_Throws() =>
        await Assert.That(static () => WindowsIconDirectory.ReadCount(new byte[HeaderLength - 1], WindowsIconDirectory.IconType, CancellationToken.None))
            .Throws<InvalidDataException>();

    /// <summary>Keeps the first of two entries when the second is smaller.</summary>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task SelectLargest_SmallerSecondEntry_KeepsTheFirst()
    {
        var first = Entry(0x20, 0x20, HeaderLength + (EntryLength * 0x02));
        var second = Entry(0x10, 0x10, HeaderLength + (EntryLength * 0x02));
        var entry = WindowsIconDirectory.SelectLargest(File(WindowsIconDirectory.IconType, 0x02, first, second, new byte[PayloadLength]), WindowsIconDirectory.IconType, CancellationToken.None);
        await Assert.That(entry.Size).IsEqualTo(new(0x20, 0x20));
    }

    /// <summary>Assembles a file from entries.</summary>
    /// <param name="type">The type word.</param>
    /// <param name="count">The declared entry count.</param>
    /// <param name="parts">The entries and payload.</param>
    /// <returns>The file bytes.</returns>
    private static byte[] File(ushort type, int count, params byte[][] parts)
    {
        List<byte> bytes = [0, 0, (byte)type, (byte)(type >> 8), (byte)count, (byte)(count >> 8)];
        foreach (var part in parts)
        {
            bytes.AddRange(part);
        }

        return [.. bytes];
    }

    /// <summary>Builds one directory entry whose payload sits at the given offset.</summary>
    /// <param name="width">The width byte.</param>
    /// <param name="height">The height byte.</param>
    /// <param name="offset">The payload offset.</param>
    /// <returns>The entry.</returns>
    private static byte[] Entry(int width, int height, int offset)
    {
        var entry = new byte[EntryLength];
        entry[0] = (byte)width;
        entry[1] = (byte)height;
        BinaryPrimitives.WriteInt32LittleEndian(entry.AsSpan(0x08), PayloadLength);
        BinaryPrimitives.WriteInt32LittleEndian(entry.AsSpan(0x0C), offset);
        return entry;
    }
}
