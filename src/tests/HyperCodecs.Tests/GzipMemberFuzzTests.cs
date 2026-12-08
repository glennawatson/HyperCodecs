// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.IO.Compression;
using CsCheck;
using HyperCodecs.Compression;

namespace HyperCodecs.Tests;

/// <summary>Checks that damaged gzip members decode or fail with an invalid data error, never anything else.</summary>
public sealed class GzipMemberFuzzTests
{
    /// <summary>The seed that makes the generated cases repeatable.</summary>
    private const string Seed = "0N0XIzNsQ0O5";

    /// <summary>The cases tried for each test.</summary>
    private const int Cases = 512;

    /// <summary>The most bytes a case changes.</summary>
    private const int MostChanges = 8;

    /// <summary>The number of different words in the original data.</summary>
    private const int DistinctWords = 17;

    /// <summary>The words in the original data.</summary>
    private const int Words = 400;

    /// <summary>Changes bytes of a gzip member and cuts it short, and expects a clean result or an invalid data error.</summary>
    /// <param name="level">The compression level of the member.</param>
    /// <returns>A task that completes after the cases have run.</returns>
    [Test]
    [Arguments(CompressionLevel.NoCompression)]
    [Arguments(CompressionLevel.Fastest)]
    [Arguments(CompressionLevel.SmallestSize)]
    public async Task Decode_DamagedMember_DecodesOrIsInvalidData(CompressionLevel level)
    {
        var original = Enumerable.Range(0, Words).SelectMany(static word => System.Text.Encoding.ASCII.GetBytes($"word{word % DistinctWords} ")).ToArray();
        await using var stream = new MemoryStream();
        await using (var compressor = new GZipStream(stream, level, leaveOpen: true))
        {
            await compressor.WriteAsync(original);
        }

        var member = stream.ToArray();
        var changes = Gen.Select(Gen.Int[0, member.Length - 1], Gen.Byte, static (position, value) => new GzipFuzzChange(position, value)).Array[1, MostChanges];
        Gen.Select(changes, Gen.Int[0, member.Length], static (edits, kept) => new GzipFuzzDamage(edits, kept))
            .Sample(damage => Decode(Damage(member, damage), original.Length), seed: Seed, iter: Cases, threads: 1);
        await Assert.That(member.Length).IsGreaterThan(0);
    }

    /// <summary>Applies a damage case to a copy of a member.</summary>
    /// <param name="member">The member.</param>
    /// <param name="damage">The case.</param>
    /// <returns>The damaged copy.</returns>
    private static byte[] Damage(byte[] member, GzipFuzzDamage damage)
    {
        var copy = member.AsSpan(0, damage.Length).ToArray();
        foreach (var change in damage.Changes)
        {
            if (change.Position < copy.Length)
            {
                copy[change.Position] = change.Value;
            }
        }

        return copy;
    }

    /// <summary>Decodes a member; only invalid data may be refused.</summary>
    /// <param name="member">The member.</param>
    /// <param name="length">The number of bytes expected.</param>
    private static void Decode(byte[] member, int length)
    {
        try
        {
            GzipMember.Decode(member, new byte[length], CancellationToken.None);
        }
        catch (InvalidDataException)
        {
            // Refusing damaged data is the contract; any other exception fails the case.
        }
    }

    /// <summary>One byte changed in a damaged member.</summary>
    /// <param name="Position">The offset of the byte.</param>
    /// <param name="Value">The new value.</param>
    private sealed record GzipFuzzChange(int Position, byte Value);

    /// <summary>A damaged member: bytes changed and the end cut off.</summary>
    /// <param name="Changes">The changed bytes.</param>
    /// <param name="Length">The bytes kept.</param>
    private sealed record GzipFuzzDamage(GzipFuzzChange[] Changes, int Length);
}
