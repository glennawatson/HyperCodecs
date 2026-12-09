// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Security.Cryptography;
using HyperCodecs.Compression.Zstandard;

namespace HyperCodecs.Tests;

/// <summary>Decodes frames from the libzstd encoder that use every kind of block, literal section and sequence table.</summary>
public sealed class ZstandardReferenceFramesTests
{
    /// <summary>Decodes each stored frame and compares the result with the checksum saved when the frame was made.</summary>
    /// <param name="name">The fixture name without its extension.</param>
    /// <param name="kind">The pattern the original data follows.</param>
    /// <param name="length">The number of expanded bytes.</param>
    /// <param name="cancellationToken">Cancels decoding.</param>
    /// <returns>A task that completes after checking the output.</returns>
    [Test]
    [Arguments("zstd-text-short-one-shot", ZstandardSampleKind.Text, 600)]
    [Arguments("zstd-text-fast-one-shot", ZstandardSampleKind.Text, 3_000)]
    [Arguments("zstd-text-checksum-one-shot", ZstandardSampleKind.Text, 20_000)]
    [Arguments("zstd-text-maximum-one-shot", ZstandardSampleKind.Text, 20_000)]
    [Arguments("zstd-records-four-byte-size", ZstandardSampleKind.Records, 66_000)]
    [Arguments("zstd-records-two-byte-size", ZstandardSampleKind.Records, 1_000)]
    [Arguments("zstd-records-streamed-blocks", ZstandardSampleKind.Records, 140_000)]
    [Arguments("zstd-records-maximum-blocks", ZstandardSampleKind.Records, 140_000)]
    [Arguments("zstd-pattern-fast-blocks", ZstandardSampleKind.Pattern, 300_000)]
    [Arguments("zstd-pattern-streamed-blocks", ZstandardSampleKind.Pattern, 300_000)]
    [Arguments("zstd-mixed-balanced", ZstandardSampleKind.Mixed, 12_000)]
    [Arguments("zstd-noise-stored", ZstandardSampleKind.Noise, 3_000)]
    [Arguments("zstd-zero-run", ZstandardSampleKind.Zero, 100_000)]
    [Arguments("zstd-text-streamed-checksum", ZstandardSampleKind.Text, 20_000)]
    [Arguments("zstd-text-deep-one-shot", ZstandardSampleKind.Text, 30_000)]
    public async Task Decode_ReferenceFrame_MatchesTheStoredChecksum(string name, ZstandardSampleKind kind, int length, CancellationToken cancellationToken)
    {
        var frame = await File.ReadAllBytesAsync(FixturePath($"{name}.zst"), cancellationToken);
        var expected = (await File.ReadAllTextAsync(FixturePath($"{name}.sha256"), cancellationToken)).Trim();
        var output = new byte[length];

        ZstandardFrames.Decode(frame, output, cancellationToken);

        await Assert.That(Convert.ToHexStringLower(SHA256.HashData(output))).IsEqualTo(expected);
        await Assert.That(output.AsSpan().SequenceEqual(ZstandardSampleData.Create(kind, length))).IsTrue();
    }

    /// <summary>Gets the path of a fixture.</summary>
    /// <param name="fileName">The file name.</param>
    /// <returns>The full path.</returns>
    private static string FixturePath(string fileName) => Path.Combine(AppContext.BaseDirectory, "Fixtures", fileName);
}
