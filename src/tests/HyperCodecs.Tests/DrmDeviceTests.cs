// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Platform.Video.VaApi;

namespace HyperCodecs.Tests;

/// <summary>Checks that a DRM render node file is opened and closed.</summary>
public sealed class DrmDeviceTests
{
    /// <summary>The name of the file the tests open.</summary>
    private const string FileName = "renderD128";

    /// <summary>A path that does not exist gives no device.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task TryOpen_MissingPath_GivesNull()
    {
        SkipUnlessLinux();
        using var folder = new VaTestFolder();

        var device = DrmDevice.TryOpen(Path.Combine(folder.Path, FileName));

        await Assert.That(device).IsNull();
    }

    /// <summary>A file that opens gives a device with a descriptor, which is closed when the device is disposed.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task TryOpen_ExistingFile_GivesADeviceThatCloses()
    {
        SkipUnlessLinux();
        using var folder = new VaTestFolder();
        folder.AddFile(FileName);

        var device = Required.Value(DrmDevice.TryOpen(Path.Combine(folder.Path, FileName)));
        var descriptor = device.Descriptor;
        device.Dispose();

        await Assert.That(descriptor).IsGreaterThan(0);
        await Assert.That(device.IsClosed).IsTrue();
    }

    /// <summary>Skips the test when the system is not Linux, where VA-API is not used.</summary>
    private static void SkipUnlessLinux()
    {
        if (!OperatingSystem.IsLinux())
        {
            Skip.Test("VA-API is only used on Linux.");
        }
    }
}
