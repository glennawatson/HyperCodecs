#!/usr/bin/env -S dotnet run --file
#:property TargetFramework=net11.0

// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;

namespace HyperCodecs.Scripts;

/// <summary>Packs or restores the verified image test fixtures.</summary>
internal static class ImageTestAssets
{
    /// <summary>The exit code for invalid arguments.</summary>
    private const int UsageError = 2;

    /// <summary>The fixed date stored in each archive entry.</summary>
    private static readonly DateTimeOffset EntryDate = new(1980, 1, 1, 0, 0, 0, TimeSpan.Zero);

    /// <summary>Runs the requested fixture operation.</summary>
    /// <param name="args">The operation, manifest, fixture directory and archive path.</param>
    /// <returns>The command exit code.</returns>
    internal static async Task<int> Main(string[] args)
    {
        if (args is not [var action, var manifestPath, var assetsPath, var archivePath]
            || action is not ("pack" or "restore"))
        {
            await Console.Error.WriteLineAsync("dotnet run --file src/tools/ImageTestAssets.cs -- pack|restore <manifest.tsv> <fixture-directory> <archive.zip>");
            return UsageError;
        }

        using var cancellation = new CancellationTokenSource();
        Console.CancelKeyPress += (_, eventArgs) =>
        {
            eventArgs.Cancel = true;
            cancellation.Cancel();
        };

        var token = cancellation.Token;
        var manifest = await ReadManifest(manifestPath, token);
        if (action == "pack")
        {
            await Pack(assetsPath, archivePath, manifest, token);
        }
        else
        {
            await Restore(assetsPath, archivePath, manifest, token);
        }

        await Console.Out.WriteLineAsync($"{action}: verified {manifest.Count} files");
        return 0;
    }

    /// <summary>Reads approved fixture names, sizes and SHA-256 digests.</summary>
    /// <param name="path">The manifest path.</param>
    /// <param name="cancellationToken">The operation cancellation token.</param>
    /// <returns>The expected files indexed by their exact names.</returns>
    /// <exception cref="InvalidDataException">The manifest is empty or has an invalid entry.</exception>
    private static async Task<Dictionary<string, Asset>> ReadManifest(string path, CancellationToken cancellationToken)
    {
        var assets = new Dictionary<string, Asset>(StringComparer.Ordinal);
        await foreach (var line in File.ReadLinesAsync(path, cancellationToken))
        {
            if (string.IsNullOrWhiteSpace(line) || line.StartsWith('#'))
            {
                continue;
            }

            if (line.Split('\t') is not [var name, var bytes, var hash]
                || !IsAssetName(name)
                || !long.TryParse(bytes, NumberStyles.None, CultureInfo.InvariantCulture, out var length)
                || Convert.FromHexString(hash) is not { Length: SHA256.HashSizeInBytes } expected
                || !assets.TryAdd(name, new(length, expected)))
            {
                throw new InvalidDataException($"Invalid fixture manifest entry: {line}");
            }
        }

        return assets.Count != 0 ? assets : throw new InvalidDataException("The fixture manifest is empty.");
    }

    /// <summary>Checks whether a name is a single image fixture filename.</summary>
    /// <param name="name">The manifest filename.</param>
    /// <returns>Whether the filename is valid for the fixture directory.</returns>
    private static bool IsAssetName(string name)
    {
        if (!name.StartsWith("image-", StringComparison.Ordinal)
            && !name.StartsWith("ccitt-", StringComparison.Ordinal)
            && !name.StartsWith("jbig2-", StringComparison.Ordinal))
        {
            return false;
        }

        foreach (var character in name)
        {
            if (!char.IsAsciiLetterOrDigit(character) && character is not ('.' or '-' or '_'))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Writes the verified fixtures to a new ZIP file.</summary>
    /// <param name="directory">The fixture directory.</param>
    /// <param name="output">The archive path.</param>
    /// <param name="manifest">The files eligible for inclusion.</param>
    /// <param name="cancellationToken">The operation cancellation token.</param>
    /// <returns>A task that completes when the archive is written.</returns>
    private static async Task Pack(string directory, string output, Dictionary<string, Asset> manifest, CancellationToken cancellationToken)
    {
        output = Path.GetFullPath(output);
        var parent = Directory.CreateDirectory(Path.GetDirectoryName(output.AsSpan()).ToString()).FullName;
        var temporary = Path.Combine(parent, $".image-assets-{Guid.NewGuid():N}.zip");
        try
        {
            await using (var archive = await ZipFile.OpenAsync(temporary, ZipArchiveMode.Create, cancellationToken))
            {
                var names = new string[manifest.Count];
                manifest.Keys.CopyTo(names, 0);
                Array.Sort(names, StringComparer.Ordinal);
                foreach (var name in names)
                {
                    var bytes = await File.ReadAllBytesAsync(Path.Combine(directory, name), cancellationToken);
                    Verify(bytes, name, manifest[name]);
                    var entry = archive.CreateEntry(name, CompressionLevel.NoCompression);
                    entry.LastWriteTime = EntryDate;
                    await using var payload = await entry.OpenAsync(cancellationToken);
                    await payload.WriteAsync(bytes, cancellationToken);
                }
            }

            cancellationToken.ThrowIfCancellationRequested();
            File.Move(temporary, output);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    /// <summary>Restores all fixtures after the archive passes verification.</summary>
    /// <param name="directory">The fixture directory.</param>
    /// <param name="input">The archive path.</param>
    /// <param name="manifest">The expected archive contents.</param>
    /// <param name="cancellationToken">The operation cancellation token.</param>
    /// <returns>A task that completes when the fixtures are restored.</returns>
    private static async Task Restore(string directory, string input, Dictionary<string, Asset> manifest, CancellationToken cancellationToken)
    {
        directory = Directory.CreateDirectory(directory).FullName;
        var temporary = Directory.CreateDirectory(Path.Combine(directory, $".image-assets-{Guid.NewGuid():N}")).FullName;
        try
        {
            await VerifyArchive(input, temporary, manifest, cancellationToken);
            cancellationToken.ThrowIfCancellationRequested();
            foreach (var name in manifest.Keys)
            {
                File.Move(Path.Combine(temporary, name), Path.Combine(directory, name), overwrite: true);
            }
        }
        finally
        {
            Directory.Delete(temporary, recursive: true);
        }
    }

    /// <summary>Verifies the exact archive contents in a staging directory.</summary>
    /// <param name="input">The archive path.</param>
    /// <param name="directory">The staging directory.</param>
    /// <param name="manifest">The expected archive contents.</param>
    /// <param name="cancellationToken">The operation cancellation token.</param>
    /// <returns>A task that completes when the fixtures are verified.</returns>
    /// <exception cref="InvalidDataException">The archive contents do not match the manifest.</exception>
    private static async Task VerifyArchive(string input, string directory, Dictionary<string, Asset> manifest, CancellationToken cancellationToken)
    {
        await using var archive = await ZipFile.OpenReadAsync(input, cancellationToken);
        if (archive.Entries.Count != manifest.Count)
        {
            throw new InvalidDataException("The archive entry count does not agree with the manifest.");
        }

        foreach (var (name, asset) in manifest)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var entry = archive.GetEntry(name);
            if (entry is null || entry.Length != asset.Length || asset.Length > Array.MaxLength)
            {
                throw new InvalidDataException($"Missing or incorrectly sized fixture: {name}");
            }

            await using var payload = await entry.OpenAsync(cancellationToken);
            var bytes = new byte[(int)asset.Length];
            await payload.ReadExactlyAsync(bytes, cancellationToken);
            Verify(bytes, name, asset);
            await File.WriteAllBytesAsync(Path.Combine(directory, name), bytes, cancellationToken);
        }
    }

    /// <summary>Rejects a fixture that differs from the manifest.</summary>
    /// <param name="bytes">The fixture bytes.</param>
    /// <param name="name">The fixture filename.</param>
    /// <param name="asset">The expected length and digest.</param>
    /// <exception cref="InvalidDataException">The fixture length or digest differs from the manifest.</exception>
    private static void Verify(ReadOnlySpan<byte> bytes, string name, Asset asset)
    {
        Span<byte> hash = stackalloc byte[SHA256.HashSizeInBytes];
        _ = SHA256.HashData(bytes, hash);
        if (bytes.Length != asset.Length || !CryptographicOperations.FixedTimeEquals(hash, asset.Hash))
        {
            throw new InvalidDataException($"Fixture hash or length mismatch: {name}");
        }
    }

    /// <summary>A file approved for the image test asset release.</summary>
    /// <param name="Length">The original file length in bytes.</param>
    /// <param name="Hash">The expected SHA-256 digest.</param>
    private sealed record Asset(long Length, byte[] Hash);
}
