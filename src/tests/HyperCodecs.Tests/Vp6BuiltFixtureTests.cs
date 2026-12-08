// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>
/// Checks that the VP6 fixture files are exactly what the stream builder writes. Set the variable named by
/// <see cref="FolderVariable"/> to a folder to write the files there instead; the recorded frame hashes come from decoding them with FFmpeg's C code
/// (<c>-cpuflags 0 -flags +bitexact -threads 1</c>), because its x86 transform differs from its C code on the extreme clip's out-of-range levels.
/// </summary>
public sealed class Vp6BuiltFixtureTests
{
    /// <summary>The environment variable that names the folder to write the fixture files to.</summary>
    private const string FolderVariable = "HYPERCODECS_VP6_FIXTURE_FOLDER";

    /// <summary>Checks that a fixture file on disk is the file the builder writes, or writes the file when asked.</summary>
    /// <param name="name">The fixture name, without its extension.</param>
    /// <param name="cancellationToken">Cancels the file access.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    /// <exception cref="InvalidOperationException">The builder has no fixture of that name.</exception>
    [Test]
    [Arguments(Vp6BuiltFixtures.InterlacedSquare)]
    [Arguments(Vp6BuiltFixtures.InterlacedTall)]
    [Arguments(Vp6BuiltFixtures.Simple)]
    [Arguments(Vp6BuiltFixtures.Flash)]
    [Arguments(Vp6BuiltFixtures.Extreme)]
    [Arguments(Vp6BuiltFixtures.Huffman)]
    [Arguments(Vp6BuiltFixtures.Alpha)]
    public async Task Fixture_IsWhatTheBuilderWrites(string name, CancellationToken cancellationToken)
    {
        var fixture = Vp6BuiltFixtures.All().Find(candidate => candidate.Name == name) ?? throw new InvalidOperationException($"No built fixture is named {name}.");
        var file = $"{name}{fixture.Extension}";
        if (Environment.GetEnvironmentVariable(FolderVariable) is { Length: > 0 } folder)
        {
            await File.WriteAllBytesAsync(Path.Combine(folder, file), fixture.Bytes, cancellationToken);
            return;
        }

        var onDisk = await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", file), cancellationToken);
        await Assert.That(onDisk).IsEquivalentTo(fixture.Bytes);
    }
}
