// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Containers.Asf;

namespace HyperCodecs.Tests;

/// <summary>Checks that the cursor over a data packet reads fields of each length type and refuses to read past the end.</summary>
public sealed class AsfByteCursorTests
{
    /// <summary>The length type of a field that is absent.</summary>
    private const int AbsentType = 0;

    /// <summary>The length type of a field coded in a byte.</summary>
    private const int ByteType = 1;

    /// <summary>The length type of a field coded in a word.</summary>
    private const int WordType = 2;

    /// <summary>The length type of a field coded in a double word.</summary>
    private const int DoubleWordType = 3;

    /// <summary>The value of the byte field.</summary>
    private const uint ByteValue = 0x11;

    /// <summary>The value of the word field.</summary>
    private const uint WordValue = 0x2233;

    /// <summary>The value of the double word field.</summary>
    private const uint DoubleWordValue = 0x4455_6677;

    /// <summary>The bytes the three fields take.</summary>
    private const int FieldBytes = 7;

    /// <summary>The bytes of a double word.</summary>
    private const int DoubleWordBytes = 4;

    /// <summary>The position the cursor starts at in the position test.</summary>
    private const int StartPosition = 2;

    /// <summary>Checks that a field is read with the width its length type gives, and an absent field is 0 and takes no bytes.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadValue_EachLengthType_ReadsThatManyBytes()
    {
        byte[] data = [(byte)ByteValue, 0x33, 0x22, 0x77, 0x66, 0x55, 0x44];
        var cursor = new AsfByteCursor(data, 0);

        var absent = cursor.ReadValue(AbsentType);
        var single = cursor.ReadValue(ByteType);
        var word = cursor.ReadValue(WordType);
        var doubleWord = cursor.ReadValue(DoubleWordType);
        var position = cursor.Position;
        var remaining = cursor.Remaining;

        await Assert.That(absent).IsEqualTo(0U);
        await Assert.That(single).IsEqualTo(ByteValue);
        await Assert.That(word).IsEqualTo(WordValue);
        await Assert.That(doubleWord).IsEqualTo(DoubleWordValue);
        await Assert.That(position).IsEqualTo(FieldBytes);
        await Assert.That(remaining).IsEqualTo(0);
    }

    /// <summary>Checks that the cursor starts where it is told and counts the bytes left from there.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Constructor_StartPosition_CountsTheBytesLeftFromThere()
    {
        var cursor = new AsfByteCursor(new byte[DoubleWordBytes], StartPosition);
        var position = cursor.Position;
        var remaining = cursor.Remaining;

        await Assert.That(position).IsEqualTo(StartPosition);
        await Assert.That(remaining).IsEqualTo(StartPosition);
    }

    /// <summary>Checks that taking more bytes than are left fails, and so does a negative count.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Take_MoreThanIsLeft_Throws()
    {
        var tooMany = static () =>
        {
            var cursor = new AsfByteCursor(new byte[DoubleWordBytes], 0);
            return cursor.Take(DoubleWordBytes + 1).Length;
        };
        var negative = static () =>
        {
            var cursor = new AsfByteCursor(new byte[DoubleWordBytes], 0);
            return cursor.Take(-1).Length;
        };

        await Assert.That(tooMany).Throws<InvalidDataException>();
        await Assert.That(negative).Throws<InvalidDataException>();
    }

    /// <summary>Checks that every field length fails when the packet ends inside the field.</summary>
    /// <param name="lengthType">The length type of the field.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(AbsentType + ByteType)]
    [Arguments(WordType)]
    [Arguments(DoubleWordType)]
    public async Task ReadValue_PacketEndsInsideTheField_Throws(int lengthType)
    {
        var read = () =>
        {
            var cursor = new AsfByteCursor(default, 0);
            return cursor.ReadValue(lengthType);
        };

        await Assert.That(read).Throws<InvalidDataException>();
    }
}
