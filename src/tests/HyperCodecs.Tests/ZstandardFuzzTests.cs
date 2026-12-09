// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Compression.Zstandard;

namespace HyperCodecs.Tests;

/// <summary>Checks that damaged frames decode or fail with an invalid data error, and that the encoder's frames always decode again.</summary>
public sealed class ZstandardFuzzTests
{
    /// <summary>The seed that makes the generated cases repeatable.</summary>
    private const string Seed = "0N0XIzNsQ0O4";

    /// <summary>The cases tried for each test.</summary>
    private const int Cases = 512;

    /// <summary>The most bytes a case changes.</summary>
    private const int MostChanges = 8;

    /// <summary>The most bytes of random data to encode.</summary>
    private const int MostRandomBytes = 5_000;

    /// <summary>The number of different bytes in the repetitive random data.</summary>
    private const int RepetitiveBytes = 4;

    /// <summary>Changes bytes of stored frames and cuts them short, and expects a clean result or an invalid data error.</summary>
    /// <param name="name">The fixture name without its extension.</param>
    /// <param name="length">The number of expanded bytes.</param>
    /// <returns>A task that completes after the cases have run.</returns>
    [Test]
    [Arguments("zstd-text-short-one-shot", 600)]
    [Arguments("zstd-text-checksum-one-shot", 20_000)]
    [Arguments("zstd-text-maximum-one-shot", 20_000)]
    [Arguments("zstd-records-two-byte-size", 1_000)]
    [Arguments("zstd-mixed-balanced", 12_000)]
    [Arguments("zstd-noise-stored", 3_000)]
    [Arguments("zstd-text-streamed-checksum", 20_000)]
    public async Task Decode_DamagedFrame_DecodesOrIsInvalidData(string name, int length)
    {
        var frame = await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", $"{name}.zst"));
        var changes = Gen.Select(Gen.Int[0, frame.Length - 1], Gen.Byte, static (position, value) => new ZstandardFuzzChange(position, value)).Array[1, MostChanges];
        Gen.Select(changes, Gen.Int[0, frame.Length], static (edits, kept) => new ZstandardFuzzDamage(edits, kept))
            .Sample(damage => Decode(Damage(frame, damage), length), seed: Seed, iter: Cases, threads: 1);
        await Assert.That(frame.Length).IsGreaterThan(0);
    }

    /// <summary>Checks that any bytes the encoder is given come back unchanged.</summary>
    /// <returns>A task that completes after the cases have run.</returns>
    [Test]
    public async Task Encode_RandomBytes_DecodesToTheOriginal()
    {
        var anyBytes = Gen.Byte.Array[0, MostRandomBytes];
        var repetitive = Gen.Byte[0, RepetitiveBytes - 1].Array[0, MostRandomBytes];
        anyBytes.Sample(RoundTrip, seed: Seed, iter: Cases, threads: 1);
        repetitive.Sample(RoundTrip, seed: Seed, iter: Cases, threads: 1);
        await Assert.That(RoundTrip([])).IsTrue();
    }

    /// <summary>Applies a damage case to a copy of a frame.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="damage">The case.</param>
    /// <returns>The damaged copy.</returns>
    private static byte[] Damage(byte[] frame, ZstandardFuzzDamage damage)
    {
        var copy = frame.AsSpan(0, damage.Length).ToArray();
        foreach (var change in damage.Changes)
        {
            if (change.Position < copy.Length)
            {
                copy[change.Position] = change.Value;
            }
        }

        return copy;
    }

    /// <summary>Decodes a frame; only invalid data, or a frame that needs a dictionary, may be refused.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="length">The number of bytes expected.</param>
    private static void Decode(byte[] frame, int length)
    {
        try
        {
            ZstandardFrames.Decode(frame, new byte[length], CancellationToken.None);
        }
        catch (InvalidDataException)
        {
            // Refusing damaged data is the contract; any other exception fails the case.
        }
        catch (NotSupportedException)
        {
            // A changed descriptor can announce a dictionary, which is documented as unsupported.
        }
    }

    /// <summary>Encodes bytes and decodes them again.</summary>
    /// <param name="original">The bytes.</param>
    /// <returns>Whether the decoded bytes equal the original.</returns>
    private static bool RoundTrip(byte[] original)
    {
        var frame = new byte[ZstandardFrameEncoder.MaximumEncodedLength(original.Length)];
        var workspace = default(ZstandardEncoderWorkspace);
        int written;
        try
        {
            written = ZstandardFrameEncoder.Encode(original, frame, ref workspace, CancellationToken.None);
        }
        finally
        {
            workspace.Release();
        }

        var decoded = new byte[original.Length];
        ZstandardFrames.Decode(frame.AsSpan(0, written), decoded, CancellationToken.None);
        return decoded.AsSpan().SequenceEqual(original);
    }

    /// <summary>One byte changed in a damaged frame.</summary>
    /// <param name="Position">The offset of the byte.</param>
    /// <param name="Value">The new value.</param>
    private sealed record ZstandardFuzzChange(int Position, byte Value);

    /// <summary>A damaged frame: bytes changed and the end cut off.</summary>
    /// <param name="Changes">The changed bytes.</param>
    /// <param name="Length">The bytes kept.</param>
    private sealed record ZstandardFuzzDamage(ZstandardFuzzChange[] Changes, int Length);
}
