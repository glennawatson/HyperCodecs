// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks that damaged JPEG 2000 files are decoded or rejected with the documented exceptions only.</summary>
public sealed class Jpeg2000FuzzTests
{
    /// <summary>The seed that makes the generated cases repeatable.</summary>
    private const string Seed = "0N0XIzNsQ0O2";

    /// <summary>The cases tried for each test.</summary>
    private const int Cases = 50_000;

    /// <summary>The number of leading bytes that tests damage one at a time.</summary>
    private const int HeaderBytes = 0x70;

    /// <summary>The distance between truncations after the header.</summary>
    private const int TruncationStride = 0x11;

    /// <summary>The most bytes a case changes.</summary>
    private const int MostChanges = 4;

    /// <summary>The largest output buffer a case allocates, so damaged dimensions cannot request huge memory.</summary>
    private const int MaximumOutput = 1 << 20;

    /// <summary>Checks that files with bytes changed and their ends cut off decode or are rejected.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_DamagedFile_DecodesOrThrowsDocumentedException(CancellationToken cancellationToken)
    {
        var files = new List<byte[]>();
        foreach (var path in Seeds())
        {
            files.Add(await File.ReadAllBytesAsync(path, cancellationToken));
        }

        var damage = Gen.Int[0, files.Count - 1].SelectMany(index =>
        {
            var file = files[index];
            var changes = Gen.Select(Gen.Int[0, file.Length - 1], Gen.Byte, static (position, value) => new FuzzByteChange(position, value)).Array[1, MostChanges];
            return Gen.Select(changes, Gen.Int[1, file.Length], (edits, length) => new FuzzDamagedFile(file, edits, length));
        });
        damage.Sample(static damaged => Decode(damaged.Apply()), seed: Seed, iter: Cases, threads: 1);
        await Assert.That(files.Count).IsGreaterThan(0);
    }

    /// <summary>Checks that every truncation near the start and sampled truncations later decode or are rejected.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_TruncatedFile_DecodesOrThrowsDocumentedException(CancellationToken cancellationToken)
    {
        var count = 0;
        foreach (var path in Seeds())
        {
            var file = await File.ReadAllBytesAsync(path, cancellationToken);
            for (var length = 0; length < file.Length; length += length < HeaderBytes ? 1 : TruncationStride)
            {
                Decode(file.AsSpan(0, length).ToArray());
                count++;
            }
        }

        await Assert.That(count).IsGreaterThan(0);
    }

    /// <summary>Checks that header bytes set to boundary values decode or are rejected.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_HeaderByteSetToBoundary_DecodesOrThrowsDocumentedException(CancellationToken cancellationToken)
    {
        var count = 0;
        foreach (var path in Seeds())
        {
            var file = await File.ReadAllBytesAsync(path, cancellationToken);
            count += DecodeBoundaryValues(file);
        }

        await Assert.That(count).IsGreaterThan(0);
    }

    /// <summary>Decodes copies of a file with each leading byte set to each boundary value.</summary>
    /// <param name="file">The file.</param>
    /// <returns>The number of copies decoded.</returns>
    private static int DecodeBoundaryValues(byte[] file)
    {
        ReadOnlySpan<byte> values = [0, 1, 0x7F, 0x80, 0xFF];
        var count = 0;
        for (var position = 0; position < Math.Min(HeaderBytes, file.Length); position++)
        {
            foreach (var value in values)
            {
                var damaged = (byte[])file.Clone();
                damaged[position] = value;
                Decode(damaged);
                count++;
            }
        }

        return count;
    }

    /// <summary>Lists the OpenJPEG fixture files that seed the damaged cases.</summary>
    /// <returns>The paths.</returns>
    private static IEnumerable<string> Seeds() =>
        Directory.EnumerateFiles(Path.Combine(AppContext.BaseDirectory, "Fixtures"), "openjpeg-*")
            .Where(static path => !path.EndsWith(".sha256", StringComparison.Ordinal))
            .Order(StringComparer.Ordinal);

    /// <summary>Decodes a file, accepting only the documented failures.</summary>
    /// <param name="file">The file.</param>
    private static void Decode(byte[] file)
    {
        try
        {
            var size = ImageDecoders.GetSize(file, CancellationToken.None);
            var output = new byte[Math.Min(size.RedGreenBlueAlphaByteCount, MaximumOutput)];
            _ = ImageDecoders.Decode(file, output, CancellationToken.None);
        }
        catch (Exception exception) when (exception is InvalidDataException or NotSupportedException or ArgumentOutOfRangeException or EndOfStreamException)
        {
            // The documented failures for damaged data and outputs that are too small.
        }
    }
}
