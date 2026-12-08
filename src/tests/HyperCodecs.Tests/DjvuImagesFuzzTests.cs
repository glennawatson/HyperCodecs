// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Images;
using static HyperCodecs.Tests.DjvuTestFiles;

namespace HyperCodecs.Tests;

/// <summary>Checks that altered and cut-short DjVu documents are rejected or decoded inside their output.</summary>
public sealed class DjvuImagesFuzzTests
{
    /// <summary>The number of generated cases per test.</summary>
    private const int Samples = 512;

    /// <summary>The largest page the fuzz test allocates for.</summary>
    private const int MaximumDimension = 64;

    /// <summary>The bytes before the first chunk of a document form: signature, form header and form type.</summary>
    private const int DocumentChunkStart = 16;

    /// <summary>The length of a chunk header.</summary>
    private const int ChunkHeaderLength = 8;

    /// <summary>The directory flag byte for a version 1 bundled directory.</summary>
    private const byte BundledVersionOne = 0x81;

    /// <summary>The index of the first component offset in a directory payload.</summary>
    private const int FirstOffsetIndex = 3;

    /// <summary>The marker written after the page in the output buffer.</summary>
    private const byte Canary = 0x5A;

    /// <summary>Changes one byte of a valid page and decodes it.</summary>
    /// <param name="cancellationToken">Cancels generation and decoding.</param>
    [Test]
    public void Decode_AlteredByte_RejectsOrStaysInsideOutput(CancellationToken cancellationToken)
    {
        var seed = Wrap(CreateStripedPage(0x02));
        Gen.Select(Gen.Int[0, seed.Length - 1], Gen.Byte, static (offset, value) => new Alteration(offset, value))
            .Sample(alteration => DecodesSafely(Altered(seed, alteration), cancellationToken), iter: Samples, threads: 1);
    }

    /// <summary>Cuts a valid page short and decodes it.</summary>
    /// <param name="cancellationToken">Cancels generation and decoding.</param>
    [Test]
    public void Decode_CutShort_RejectsOrStaysInsideOutput(CancellationToken cancellationToken)
    {
        var seed = Wrap(CreateStripedPage(0x02));
        Gen.Int[0, seed.Length - 1]
            .Sample(length => DecodesSafely(seed[..length], cancellationToken), iter: Samples, threads: 1);
    }

    /// <summary>Changes one byte of a bundled document and reads its pages.</summary>
    /// <param name="cancellationToken">Cancels generation and decoding.</param>
    [Test]
    public void GetSize_AlteredDocument_RejectsOrReturnsSize(CancellationToken cancellationToken)
    {
        var page = CreateStripedPage(0x02);
        byte[] directory = [BundledVersionOne, 0, 1, 0, 0, 0, 0];
        var first = DocumentChunkStart + ChunkHeaderLength + directory.Length + 1;
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(directory.AsSpan(FirstOffsetIndex), (uint)first);
        var seed = Wrap(CreateForm("DJVM"u8, CreateChunk("DIRM"u8, directory), page));
        Gen.Select(Gen.Int[0, seed.Length - 1], Gen.Byte, static (offset, value) => new Alteration(offset, value))
            .Sample(alteration => ReadsSafely(Altered(seed, alteration), cancellationToken), iter: Samples, threads: 1);
    }

    /// <summary>Applies an alteration to a copy of the seed.</summary>
    /// <param name="seed">The valid document.</param>
    /// <param name="alteration">The change.</param>
    /// <returns>The altered copy.</returns>
    private static byte[] Altered(byte[] seed, Alteration alteration)
    {
        var copy = seed.ToArray();
        copy[alteration.Offset] = alteration.Value;
        return copy;
    }

    /// <summary>Reads page sizes and the count, accepting only the documented failures.</summary>
    /// <param name="source">The document.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    private static void ReadsSafely(byte[] source, CancellationToken cancellationToken)
    {
        try
        {
            var count = DjvuImages.GetPageCount(source, cancellationToken);
            for (var index = 0; index < count; index++)
            {
                _ = DjvuImages.GetSize(source, index, cancellationToken);
            }
        }
        catch (Exception exception) when (exception is InvalidDataException or NotSupportedException or ArgumentOutOfRangeException)
        {
        }
    }

    /// <summary>Decodes the first page into a guarded buffer, accepting only the documented failures.</summary>
    /// <param name="source">The document.</param>
    /// <param name="cancellationToken">Cancels the decode.</param>
    /// <exception cref="InvalidOperationException">The decoder wrote outside the page.</exception>
    private static void DecodesSafely(byte[] source, CancellationToken cancellationToken)
    {
        var output = new byte[new ImageSize(MaximumDimension, MaximumDimension).RedGreenBlueAlphaByteCount + 1];
        output[^1] = Canary;
        try
        {
            var size = DjvuImages.GetSize(source, 0, cancellationToken);
            if (size.Width > MaximumDimension || size.Height > MaximumDimension)
            {
                return;
            }

            _ = DjvuImages.Decode(source, 0, output, cancellationToken);
        }
        catch (Exception exception) when (exception is InvalidDataException or NotSupportedException)
        {
            return;
        }

        if (output[^1] != Canary)
        {
            throw new InvalidOperationException("The decoder wrote past the page.");
        }
    }

    /// <summary>One changed byte.</summary>
    /// <param name="Offset">The position.</param>
    /// <param name="Value">The new value.</param>
    private readonly record struct Alteration(int Offset, byte Value);
}
