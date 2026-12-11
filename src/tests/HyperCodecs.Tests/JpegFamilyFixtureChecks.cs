// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks JPEG XL, XR and XS fixtures through the image entry points with the same decoder contract.</summary>
internal static class JpegFamilyFixtureChecks
{
    /// <summary>The seed that makes the generated cases repeatable.</summary>
    private const string Seed = "0N0XIzNsQ0O2";

    /// <summary>The number of edits tried per format.</summary>
    private const int Cases = 50_000;

    /// <summary>The largest number of byte replacements per case.</summary>
    private const int MostChanges = 4;

    /// <summary>The allocation budget per output.</summary>
    private const int MaximumOutput = 1 << 20;

    /// <summary>Checks fixtures loaded in their repeatable filename order.</summary>
    /// <param name="pattern">The fixture filenames for one format.</param>
    /// <param name="cancellationToken">Cancels loading and decoding.</param>
    /// <returns>A task representing the asynchronous check.</returns>
    internal static async Task CheckFilesAsync(string pattern, CancellationToken cancellationToken)
    {
        var files = new List<byte[]>();
        foreach (var path in Directory.EnumerateFiles(Path.Combine(AppContext.BaseDirectory, "Fixtures"), pattern).Order(StringComparer.Ordinal))
        {
            files.Add(await File.ReadAllBytesAsync(path, cancellationToken));
        }

        await CheckFixturesAsync(files, cancellationToken);
    }

    /// <summary>Checks that each tested edit decodes or fails with a documented exception.</summary>
    /// <param name="files">The valid fixtures in their original order.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task representing the asynchronous check.</returns>
    internal static async Task CheckFixturesAsync(List<byte[]> files, CancellationToken cancellationToken)
    {
        await Assert.That(files.Count).IsGreaterThan(0);
        var damage = Gen.Int[0, files.Count - 1].SelectMany(index => FixtureByteCopies.Changes(files[index], MostChanges));
        damage.Sample(damaged => CheckDecode(damaged.Apply(), cancellationToken), seed: Seed, iter: Cases, threads: 1);
    }

    /// <summary>Decodes into a bounded output, accepting only the documented failures.</summary>
    /// <param name="file">The fixture bytes.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    private static void CheckDecode(byte[] file, CancellationToken cancellationToken)
    {
        try
        {
            var size = ImageDecoders.GetSize(file, cancellationToken);
            var output = new byte[Math.Min(size.RedGreenBlueAlphaByteCount, MaximumOutput)];
            _ = ImageDecoders.Decode(file, output, cancellationToken);
        }
        catch (Exception exception) when (exception is InvalidDataException or NotSupportedException or ArgumentOutOfRangeException)
        {
            // The documented failures for damaged data and outputs that are too small.
        }
    }
}
