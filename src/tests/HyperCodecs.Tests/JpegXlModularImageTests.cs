// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Security.Cryptography;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks lossless JPEG XL files made by libjxl at several effort levels against its decoder's output.</summary>
public sealed class JpegXlModularImageTests
{
    /// <summary>The width of every fixture.</summary>
    private const int Width = 37;

    /// <summary>The height of every fixture.</summary>
    private const int Height = 25;

    /// <summary>Supplies the names of the fixtures.</summary>
    /// <returns>The fixture file names.</returns>
    public static IEnumerable<Func<string>> Fixtures() =>
        Directory.EnumerateFiles(Path.Combine(AppContext.BaseDirectory, "Fixtures"), "jxl-modular-*.jxl")
            .Select(static path => Required.Value(Path.GetFileName(path)))
            .Order(StringComparer.Ordinal)
            .Select(static name => (Func<string>)(() => name));

    /// <summary>Checks that the decoded samples match the reference decoder.</summary>
    /// <param name="name">The fixture file name.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodDataSource(nameof(Fixtures))]
    public async Task Decode_LosslessModular_MatchesReference(string name, CancellationToken cancellationToken)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Fixtures", name);
        var source = await File.ReadAllBytesAsync(path, cancellationToken);
        var reference = await File.ReadAllTextAsync($"{path}.sha256", cancellationToken);
        var size = ImageDecoders.GetSize(source, cancellationToken);
        await Assert.That(size).IsEqualTo(new(Width, Height));
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        var decoded = ImageDecoders.Decode(source, pixels, cancellationToken);
        await Assert.That(decoded).IsEqualTo(size);
        await Assert.That(Convert.ToHexString(SHA256.HashData(pixels))).IsEqualTo(reference.Trim());
    }
}
