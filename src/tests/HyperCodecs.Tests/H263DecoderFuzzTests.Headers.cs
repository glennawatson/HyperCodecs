// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Bits;

namespace HyperCodecs.Tests;

/// <summary>Damages the picture headers of H.263 clips and writes headers of mostly zero bits, so the damage reaches the header checks.</summary>
public sealed partial class H263DecoderFuzzTests
{
    /// <summary>The deterministic CsCheck seed of the header tests.</summary>
    private const string HeaderSeed = "1kXQ8dHj3vNa";

    /// <summary>The number of header examples.</summary>
    private const int HeaderCases = 6_000;

    /// <summary>The bytes at the start of a picture that hold its header.</summary>
    private const int HeaderBytes = 20;

    /// <summary>The most bytes of a header that are changed.</summary>
    private const int MostHeaderChanges = 4;

    /// <summary>The bits of the picture start code.</summary>
    private const int StartCodeBits = 22;

    /// <summary>The picture start code.</summary>
    private const uint StartCode = 0x20;

    /// <summary>The source format code that says an extended header follows.</summary>
    private const int ExtendedFormat = 7;

    /// <summary>The bits written after the type field.</summary>
    private const int SparseBits = 600;

    /// <summary>The bytes of a header of sparse bits.</summary>
    private const int SparseBytes = 128;

    /// <summary>The share of sparse bits that are one, as one in this many.</summary>
    private const int OneInEvery = 5;

    /// <summary>The share of headers that use a source format other than the extended one, as one in this many.</summary>
    private const int StandardOneIn = 4;

    /// <summary>The bits of the type marker at the start of the type field.</summary>
    private const int TypeMarkerBits = 2;

    /// <summary>The marker bits of the type field.</summary>
    private const uint TypeMarker = 0b10;

    /// <summary>The bits of the three flags of the type field.</summary>
    private const int TypeFlagBits = 3;

    /// <summary>The bits of the source format field.</summary>
    private const int FormatBits = 3;

    /// <summary>The standard source formats that are not the extended one.</summary>
    private const int StandardFormats = 5;

    /// <summary>Checks that a clip with some bytes of a header changed only ever gives whole frames or a format error.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_DamagedHeader_GivesWholeFramesOrAFormatError()
    {
        var rejected = 0;
        var anyInt = Gen.Int[0, int.MaxValue];
        Gen.Select(anyInt, anyInt, Gen.Int[0, Pictures - 1], static (seed, damage, picture) => new Mutation(seed, picture, damage, 0)).Sample(
            mutation =>
            {
                var clip = Encode(mutation.Seed);
                if (clip is null)
                {
                    return true;
                }

                var packets = clip.Packets.ToList();
                packets[mutation.Picture] = ChangeHeader(packets[mutation.Picture], new(mutation.Length));
                var outcome = DecodeAll(clip, packets);
                rejected += outcome == Outcome.Rejected ? 1 : 0;
                return outcome != Outcome.Broken;
            },
            seed: HeaderSeed,
            iter: HeaderCases,
            threads: 1);
        await Assert.That(rejected).IsGreaterThan(0);
    }

    /// <summary>Checks that headers of mostly zero bits behind a good first picture only ever give whole frames or a format error.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_SparseHeader_GivesWholeFramesOrAFormatError()
    {
        var rejected = 0;
        var clip = Required.Value(Encode(0));
        Gen.Int[0, int.MaxValue].Sample(
            seed =>
            {
                var outcome = DecodeAll(clip, [clip.Packets[0], SparsePicture(new(seed))]);
                rejected += outcome == Outcome.Rejected ? 1 : 0;
                return outcome != Outcome.Broken;
            },
            seed: HeaderSeed,
            iter: HeaderCases,
            threads: 1);
        await Assert.That(rejected).IsGreaterThan(0);
    }

    /// <summary>Changes a few bytes at the start of a picture.</summary>
    /// <param name="data">The picture.</param>
    /// <param name="random">The source of the changes.</param>
    /// <returns>The changed copy.</returns>
    private static byte[] ChangeHeader(byte[] data, SeededRandom random)
    {
        var copy = data.ToArray();
        var count = 1 + random.Next(MostHeaderChanges);
        for (var change = 0; change < count; change++)
        {
            copy[random.Next(Math.Min(HeaderBytes, copy.Length))] = (byte)random.Next(byte.MaxValue + 1);
        }

        return copy;
    }

    /// <summary>Writes a picture start code, a temporal reference, a type field and then bits that are mostly zero.</summary>
    /// <param name="random">The source of the bits.</param>
    /// <returns>The picture bytes.</returns>
    private static byte[] SparsePicture(SeededRandom random)
    {
        Span<byte> storage = stackalloc byte[SparseBytes];
        var writer = new MostSignificantBitWriter(storage);
        writer.Write(StartCode, StartCodeBits);
        writer.Write((uint)random.Next(byte.MaxValue + 1), ByteBits);
        writer.Write(TypeMarker, TypeMarkerBits);
        writer.Write((uint)random.Next(1 << TypeFlagBits), TypeFlagBits);
        writer.Write(random.Next(StandardOneIn) == 0 ? (uint)(1 + random.Next(StandardFormats)) : ExtendedFormat, FormatBits);
        for (var bit = 0; bit < SparseBits; bit++)
        {
            writer.Write(random.Next(OneInEvery) == 0 ? 1U : 0U, 1);
        }

        return storage[..writer.Complete()].ToArray();
    }
}
