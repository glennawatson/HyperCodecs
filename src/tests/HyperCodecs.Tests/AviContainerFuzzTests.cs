// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using CsCheck;

namespace HyperCodecs.Tests;

/// <summary>Checks that damaged AVI files either fail to open or read to their end without throwing.</summary>
public sealed class AviContainerFuzzTests
{
    /// <summary>The seed that makes the generated cases repeatable.</summary>
    private const string Seed = "0N0XIzNsQ0O2";

    /// <summary>The cases tried for each test.</summary>
    private const int Cases = 512;

    /// <summary>The longest random file.</summary>
    private const int LongestRandomFile = 512;

    /// <summary>Checks that files with bytes changed and their ends cut off open or not without throwing, and read every packet they hold.</summary>
    /// <param name="name">The fixture name, without its extension.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(Vp6BuiltFixtures.InterlacedSquare)]
    [Arguments(Vp6BuiltFixtures.Simple)]
    [Arguments("avi-flv1-mp3")]
    [Arguments("avi-ffv1-aac")]
    public async Task Open_DamagedFile_OpensOrNotWithoutThrowing(string name)
    {
        var file = await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", $"{name}.avi"));
        ContainerFuzzCases.DamagedFiles(file)
            .Sample(static damage => ContainerFuzzCases.ReadAndSeek(damage.Apply(), CancellationToken.None), seed: Seed, iter: Cases, threads: 1);
        await Assert.That(file.Length).IsGreaterThan(0);
    }

    /// <summary>Checks a damaged file whose timestamps add up to more than a <see cref="TimeSpan"/> holds, which once threw an overflow.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_DamagedFileWithEndlessLength_DoesNotOpen()
    {
        var file = await File.ReadAllBytesAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", $"{Vp6BuiltFixtures.InterlacedSquare}.avi"));
        ContainerFuzzCases.DamagedFiles(file)
            .Sample(static damage => ContainerFuzzCases.ReadAndSeek(damage.Apply(), CancellationToken.None), seed: "4chH0Mr0GMS4", iter: 1, threads: 1);
        await Assert.That(file.Length).IsGreaterThan(0);
    }

    /// <summary>Checks that random bytes behind a RIFF AVI header open or not without throwing.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task Open_RandomContent_OpensOrNotWithoutThrowing()
    {
        byte[] header = [0x52, 0x49, 0x46, 0x46, 0, 0, 0, 0, 0x41, 0x56, 0x49, 0x20];
        Gen.Byte.Array[0, LongestRandomFile].Sample(content => ContainerFuzzCases.ReadAndSeek([.. header, .. content], CancellationToken.None), seed: Seed, iter: Cases, threads: 1);
        await Assert.That(header.Length).IsGreaterThan(0);
    }
}
