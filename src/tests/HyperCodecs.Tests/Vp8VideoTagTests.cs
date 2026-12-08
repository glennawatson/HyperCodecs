// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using HyperCodecs.Video.Vp8;

namespace HyperCodecs.Tests;

/// <summary>Checks that the VP8 frame tag is read and that every damaged tag or keyframe prefix is refused.</summary>
public sealed class Vp8VideoTagTests
{
    /// <summary>The track width used by the packets.</summary>
    private const int Width = 48;

    /// <summary>The track height used by the packets.</summary>
    private const int Height = 32;

    /// <summary>The size of the control partition the valid packets declare.</summary>
    private const int ControlBytes = 4;

    /// <summary>The bytes after the prefix.</summary>
    private const int Payload = 8;

    /// <summary>The first version that VP8 does not define.</summary>
    private const int UndefinedVersion = 4;

    /// <summary>The length of the frame tag.</summary>
    private const int TagBytes = 3;

    /// <summary>The length of the keyframe prefix.</summary>
    private const int KeyBytes = 10;

    /// <summary>The offset of the control partition size inside the tag.</summary>
    private const int SizeShift = 5;

    /// <summary>The offset of the version inside the tag.</summary>
    private const int VersionShift = 1;

    /// <summary>The show flag of the tag.</summary>
    private const int ShowFlag = 0x10;

    /// <summary>The offset of the start code.</summary>
    private const int StartCodeAt = 3;

    /// <summary>The offset of the width.</summary>
    private const int WidthAt = 6;

    /// <summary>The offset of the height.</summary>
    private const int HeightAt = 8;

    /// <summary>The bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>Checks the fields of a valid keyframe and a valid interframe.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Read_ValidFrames_ReturnTheTagFields()
    {
        var key = Vp8VideoTag.Read(Build(key: true, 0, show: true, ControlBytes), Width, Height);
        await Assert.That(key.Key).IsTrue();
        await Assert.That(key.Show).IsTrue();
        await Assert.That(key.Prefix).IsEqualTo(KeyBytes);
        await Assert.That(key.ControlBytes).IsEqualTo(ControlBytes);

        var inter = Vp8VideoTag.Read(Build(key: false, UndefinedVersion - 1, show: false, ControlBytes), Width, Height);
        await Assert.That(inter.Key).IsFalse();
        await Assert.That(inter.Show).IsFalse();
        await Assert.That(inter.Version).IsEqualTo(UndefinedVersion - 1);
        await Assert.That(inter.Prefix).IsEqualTo(TagBytes);
    }

    /// <summary>Checks that a truncated tag, an undefined version and impossible control partition sizes are refused.</summary>
    /// <param name="shape">Which part of the packet is damaged.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments("")]
    [Arguments("version")]
    [Arguments("tiny")]
    [Arguments("huge")]
    public async Task Read_DamagedTag_ThrowsInvalidData(string shape)
    {
        var packet = shape switch
        {
            "" => new byte[TagBytes - 1],
            "version" => Build(key: false, UndefinedVersion, show: true, ControlBytes),
            "tiny" => Build(key: false, 0, show: true, 1),
            _ => Build(key: false, 0, show: true, Payload + 1),
        };
        await Assert.That(() => Vp8VideoTag.Read(packet, Width, Height)).Throws<InvalidDataException>();
    }

    /// <summary>Checks that a wrong start code and wrong dimensions in a keyframe are refused.</summary>
    /// <param name="offset">The offset of the byte to damage.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(StartCodeAt)]
    [Arguments(WidthAt)]
    [Arguments(HeightAt)]
    public async Task Read_DamagedKeyframePrefix_ThrowsInvalidData(int offset)
    {
        var packet = Build(key: true, 0, show: true, ControlBytes);
        packet[offset] ^= byte.MaxValue;
        await Assert.That(() => Vp8VideoTag.Read(packet, Width, Height)).Throws<InvalidDataException>();
    }

    /// <summary>Builds a packet with a tag, an optional keyframe prefix and zero filled partitions.</summary>
    /// <param name="key">Whether the frame is a keyframe.</param>
    /// <param name="version">The version field.</param>
    /// <param name="show">Whether the frame is shown.</param>
    /// <param name="controlBytes">The control partition size the tag declares.</param>
    /// <returns>The packet bytes.</returns>
    private static byte[] Build(bool key, int version, bool show, int controlBytes)
    {
        var tag = (key ? 0 : 1) | (version << VersionShift) | (show ? ShowFlag : 0) | (controlBytes << SizeShift);
        var packet = new byte[(key ? KeyBytes : TagBytes) + Payload];
        packet[0] = (byte)tag;
        packet[1] = (byte)(tag >> ByteBits);
        packet[TagBytes - 1] = (byte)(tag >> (ByteBits + ByteBits));
        if (key)
        {
            Convert.FromHexString("9D012A").CopyTo(packet, StartCodeAt);
            BinaryPrimitives.WriteUInt16LittleEndian(packet.AsSpan(WidthAt), Width);
            BinaryPrimitives.WriteUInt16LittleEndian(packet.AsSpan(HeightAt), Height);
        }

        return packet;
    }
}
