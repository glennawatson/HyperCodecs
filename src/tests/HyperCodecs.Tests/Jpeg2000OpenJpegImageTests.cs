// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Security.Cryptography;
using HyperCodecs.Images;

namespace HyperCodecs.Tests;

/// <summary>Checks JPEG 2000 files made by OpenJPEG with several progression orders, tilings, layers and resolutions against its decoder's output.</summary>
public sealed class Jpeg2000OpenJpegImageTests
{
    /// <summary>The width of every fixture.</summary>
    private const int Width = 61;

    /// <summary>The height of every fixture.</summary>
    private const int Height = 47;

    /// <summary>The name of the fixture whose fourth component has no channel definition.</summary>
    private const string Unsupported = "openjpeg-unsupported-rgba-RPCL.j2k";

    /// <summary>Gets the directory holding the fixtures.</summary>
    private static string FixtureDirectory { get; } = Path.Combine(AppContext.BaseDirectory, "Fixtures");

    /// <summary>Supplies the names of the fixtures that decode.</summary>
    /// <returns>The fixture file names.</returns>
    public static IEnumerable<Func<string>> Fixtures() =>
        Directory.EnumerateFiles(FixtureDirectory, "openjpeg-*")
            .Where(static path => !path.EndsWith(".sha256", StringComparison.Ordinal) && !path.EndsWith(Unsupported, StringComparison.Ordinal))
            .Select(static path => Required.Value(Path.GetFileName(path)))
            .Order(StringComparer.Ordinal)
            .Select(static name => (Func<string>)(() => name));

    /// <summary>Checks that the decoded samples match the reference decoder.</summary>
    /// <param name="name">The fixture file name.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [MethodDataSource(nameof(Fixtures))]
    public async Task Decode_OpenJpegFile_MatchesReference(string name, CancellationToken cancellationToken)
    {
        var path = Path.Combine(FixtureDirectory, name);
        var source = await File.ReadAllBytesAsync(path, cancellationToken);
        var reference = await File.ReadAllTextAsync($"{path}.sha256", cancellationToken);
        var size = ImageDecoders.GetSize(source, cancellationToken);
        await Assert.That(size).IsEqualTo(new(Width, Height));
        var pixels = new byte[size.RedGreenBlueAlphaByteCount];
        var decoded = ImageDecoders.Decode(source, pixels, cancellationToken);
        await Assert.That(decoded).IsEqualTo(size);
        await Assert.That(Convert.ToHexString(SHA256.HashData(pixels))).IsEqualTo(reference.Trim());
    }

    /// <summary>Rejects a raw codestream with a fourth component, because it has no channel definition box.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Decode_FourComponentCodestream_ThrowsNotSupported(CancellationToken cancellationToken)
    {
        var source = await File.ReadAllBytesAsync(Path.Combine(FixtureDirectory, Unsupported), cancellationToken);
        var pixels = new byte[new ImageSize(Width, Height).RedGreenBlueAlphaByteCount];
        await Assert.That(() => ImageDecoders.Decode(source, pixels, cancellationToken)).Throws<NotSupportedException>();
    }
}
