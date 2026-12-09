// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Buffers.Binary;
using System.IO.Compression;
using HyperCodecs.Checksums;
using HyperCodecs.Compression;

namespace HyperCodecs.Tests;

/// <summary>Checks the managed RFC 1952 member reader against headers with every optional field and damaged members.</summary>
public sealed class GzipMemberTests
{
    /// <summary>The size of a gzip header without optional fields.</summary>
    private const int HeaderBytes = 10;

    /// <summary>The offset of the flag byte.</summary>
    private const int FlagsOffset = 3;

    /// <summary>The header checksum flag.</summary>
    private const byte HeaderChecksumFlag = 0b00010;

    /// <summary>The extra field flag.</summary>
    private const byte ExtraFlag = 0b00100;

    /// <summary>The name flag.</summary>
    private const byte NameFlag = 0b01000;

    /// <summary>The comment flag.</summary>
    private const byte CommentFlag = 0b10000;

    /// <summary>The size of the stored length and checksum trailer.</summary>
    private const int TrailerBytes = 8;

    /// <summary>Gets the original data used by every member.</summary>
    private static ReadOnlySpan<byte> Original => "gzip member payload gzip member payload"u8;

    /// <summary>Decodes a member with no optional fields.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after checking the output.</returns>
    [Test]
    public async Task Decode_PlainMember_ReturnsOriginal(CancellationToken cancellationToken)
    {
        var output = new byte[Original.Length];

        GzipMember.Decode(Member(0, [], [], [], withHeaderChecksum: false), output, cancellationToken);

        await Assert.That(output.AsSpan().SequenceEqual(Original)).IsTrue();
    }

    /// <summary>Decodes a member carrying every optional header field and a header checksum.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after checking the output.</returns>
    [Test]
    public async Task Decode_AllOptionalFields_ReturnsOriginal(CancellationToken cancellationToken)
    {
        var output = new byte[Original.Length];
        var member = Member(
            ExtraFlag | NameFlag | CommentFlag,
            [0x02, 0x00, 0x01, 0x02],
            "name.txt\0"u8.ToArray(),
            "comment\0"u8.ToArray(),
            withHeaderChecksum: true);

        GzipMember.Decode(member, output, cancellationToken);

        await Assert.That(output.AsSpan().SequenceEqual(Original)).IsTrue();
    }

    /// <summary>Decodes a member that has only a name.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after checking the output.</returns>
    [Test]
    public async Task Decode_NameOnly_ReturnsOriginal(CancellationToken cancellationToken)
    {
        var output = new byte[Original.Length];

        GzipMember.Decode(Member(NameFlag, [], "n\0"u8.ToArray(), [], withHeaderChecksum: false), output, cancellationToken);

        await Assert.That(output.AsSpan().SequenceEqual(Original)).IsTrue();
    }

    /// <summary>Rejects members that are shorter than the fixed header.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after checking the exception.</returns>
    [Test]
    public async Task Decode_ShortHeader_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var member = Member(0, [], [], [], withHeaderChecksum: false).AsSpan(0, HeaderBytes - 1).ToArray();
        var output = new byte[Original.Length];

        await Assert.That(() => GzipMember.Decode(member, output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects members with a wrong magic byte or compression method.</summary>
    /// <param name="index">The signature byte to damage.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after checking the exception.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    public async Task Decode_BadSignature_ThrowsInvalidData(int index, CancellationToken cancellationToken)
    {
        var member = Member(0, [], [], [], withHeaderChecksum: false);
        member[index] ^= 0xFF;
        var output = new byte[Original.Length];

        await Assert.That(() => GzipMember.Decode(member, output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects members with a reserved flag set.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after checking the exception.</returns>
    [Test]
    public async Task Decode_ReservedFlag_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var member = Member(0, [], [], [], withHeaderChecksum: false);
        member[FlagsOffset] = 0b00100000;
        var output = new byte[Original.Length];

        await Assert.That(() => GzipMember.Decode(member, output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects an extra field whose length bytes are missing.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after checking the exception.</returns>
    [Test]
    public async Task Decode_ExtraLengthMissing_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var member = Member(0, [], [], [], withHeaderChecksum: false).AsSpan(0, HeaderBytes).ToArray();
        member[FlagsOffset] = ExtraFlag;
        var output = new byte[Original.Length];

        await Assert.That(() => GzipMember.Decode(member, output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects an extra field that claims more bytes than the member holds.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after checking the exception.</returns>
    [Test]
    public async Task Decode_ExtraLongerThanMember_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var member = Member(0, [], [], [], withHeaderChecksum: false).AsSpan(0, HeaderBytes + sizeof(ushort)).ToArray();
        member[FlagsOffset] = ExtraFlag;
        BinaryPrimitives.WriteUInt16LittleEndian(member.AsSpan(HeaderBytes), ushort.MaxValue);
        var output = new byte[Original.Length];

        await Assert.That(() => GzipMember.Decode(member, output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a name or comment without a zero terminator.</summary>
    /// <param name="flag">The flag that announces the unterminated string.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after checking the exception.</returns>
    [Test]
    [Arguments(NameFlag)]
    [Arguments(CommentFlag)]
    public async Task Decode_UnterminatedString_ThrowsInvalidData(byte flag, CancellationToken cancellationToken)
    {
        byte[] member = [.. Member(0, [], [], [], withHeaderChecksum: false).AsSpan(0, HeaderBytes), 0x61, 0x62];
        member[FlagsOffset] = flag;
        var output = new byte[Original.Length];

        await Assert.That(() => GzipMember.Decode(member, output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a header checksum field that is cut short.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after checking the exception.</returns>
    [Test]
    public async Task Decode_HeaderChecksumMissing_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var member = Member(0, [], [], [], withHeaderChecksum: false).AsSpan(0, HeaderBytes).ToArray();
        member[FlagsOffset] = HeaderChecksumFlag;
        var output = new byte[Original.Length];

        await Assert.That(() => GzipMember.Decode(member, output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a header checksum that does not match the header.</summary>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after checking the exception.</returns>
    [Test]
    public async Task Decode_HeaderChecksumWrong_ThrowsInvalidData(CancellationToken cancellationToken)
    {
        var member = Member(0, [], [], [], withHeaderChecksum: true);
        member[HeaderBytes] ^= 0xFF;
        var output = new byte[Original.Length];

        await Assert.That(() => GzipMember.Decode(member, output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects bytes after the trailer, a wrong stored length and a wrong stored checksum.</summary>
    /// <param name="damage">The kind of damage to apply.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after checking the exception.</returns>
    [Test]
    [Arguments(0)]
    [Arguments(1)]
    [Arguments(2)]
    public async Task Decode_DamagedTrailer_ThrowsInvalidData(int damage, CancellationToken cancellationToken)
    {
        var member = Member(0, [], [], [], withHeaderChecksum: false);
        if (damage == 0)
        {
            member = [.. member, 0];
        }
        else
        {
            member[damage == 1 ? ^1 : ^TrailerBytes] ^= 0x01;
        }

        var output = new byte[Original.Length];

        await Assert.That(() => GzipMember.Decode(member, output, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Builds one gzip member with the requested optional header fields.</summary>
    /// <param name="flags">The optional-field flags.</param>
    /// <param name="extra">The extra field including its length bytes.</param>
    /// <param name="name">The zero-terminated name.</param>
    /// <param name="comment">The zero-terminated comment.</param>
    /// <param name="withHeaderChecksum">Whether to append the header checksum.</param>
    /// <returns>The complete member.</returns>
    private static byte[] Member(int flags, byte[] extra, byte[] name, byte[] comment, bool withHeaderChecksum)
    {
        using var raw = new MemoryStream();
        using (var deflate = new DeflateStream(raw, CompressionLevel.Optimal, leaveOpen: true))
        {
            deflate.Write(Original);
        }

        var header = new List<byte> { 0x1F, 0x8B, 0x08, (byte)(flags | (withHeaderChecksum ? HeaderChecksumFlag : 0)), 0, 0, 0, 0, 0, 0xFF };
        header.AddRange(extra);
        header.AddRange(name);
        header.AddRange(comment);
        if (withHeaderChecksum)
        {
            Span<byte> checksum = stackalloc byte[sizeof(ushort)];
            BinaryPrimitives.WriteUInt16LittleEndian(checksum, (ushort)CyclicRedundancyCheck32.Compute([.. header], CancellationToken.None));
            header.AddRange(checksum.ToArray());
        }

        var trailer = new byte[TrailerBytes];
        BinaryPrimitives.WriteUInt32LittleEndian(trailer, CyclicRedundancyCheck32.Compute(Original, CancellationToken.None));
        BinaryPrimitives.WriteUInt32LittleEndian(trailer.AsSpan(sizeof(uint)), (uint)Original.Length);
        return [.. header, .. raw.ToArray(), .. trailer];
    }
}
