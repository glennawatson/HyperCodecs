// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Platform.Audio;

namespace HyperCodecs.Tests;

/// <summary>Checks the sound output the operating system's build of the platform package gives.</summary>
public sealed class PlatformAudioOutputsTests
{
    /// <summary>The platform build gives an output on Windows, Apple and Android systems, and none on a system whose sound lives in the Linux package.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Create_ThePlatformBuild_GivesAnOutputOnlyWhereTheBuildHasOne()
    {
        using var output = PlatformAudioOutputs.Create();

        if (OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() || OperatingSystem.IsAndroid())
        {
            await Assert.That(output).IsNotNull();
        }
        else
        {
            await Assert.That(output).IsNull();
        }
    }
}
