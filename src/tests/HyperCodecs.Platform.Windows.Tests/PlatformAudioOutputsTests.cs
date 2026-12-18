// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Platform.Audio;

namespace HyperCodecs.Tests;

/// <summary>Checks the sound output the Windows build of the platform package gives.</summary>
public sealed class PlatformAudioOutputsTests
{
    /// <summary>The Windows build gives an output.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task Create_TheWindowsBuild_GivesAnOutput()
    {
        using var output = PlatformAudioOutputs.Create();

        await Assert.That(output).IsNotNull();
    }
}
