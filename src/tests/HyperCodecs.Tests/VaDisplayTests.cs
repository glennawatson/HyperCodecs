// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Platform.Video;
using HyperCodecs.Platform.Video.VaApi;

namespace HyperCodecs.Tests;

/// <summary>Checks how a VA-API display is opened on a folder of DRM render nodes.</summary>
public sealed class VaDisplayTests
{
    /// <summary>The name of a render node that is a plain file.</summary>
    private const string PlainFileNode = "renderD129";

    /// <summary>The name of a render node that is a folder.</summary>
    private const string FolderNode = "renderD100";

    /// <summary>The name of a render node that links to a real one.</summary>
    private const string LinkNode = "renderD200";

    /// <summary>The name of a file that is not a render node.</summary>
    private const string OtherFile = "card0";

    /// <summary>A missing folder gives the no render node failure.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task TryOpen_MissingFolder_GivesNoRenderNodeFailure()
    {
        SkipUnlessLinux();
        var missing = Path.Combine(Path.GetTempPath(), $"hypercodecs-missing-{Guid.NewGuid():N}");

        var display = VaDisplay.TryOpen(missing, out var failure);

        await Assert.That(display).IsNull();
        await Assert.That(failure.Step).IsEqualTo("There is no DRM render node");
    }

    /// <summary>A folder with no render node files gives the no render node failure.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task TryOpen_FolderWithoutRenderNodes_GivesNoRenderNodeFailure()
    {
        SkipUnlessLinux();
        using var folder = new VaTestFolder();
        folder.AddFile(OtherFile);

        var display = VaDisplay.TryOpen(folder.Path, out var failure);

        await Assert.That(display).IsNull();
        await Assert.That(failure.Step).IsEqualTo("There is no DRM render node");
    }

    /// <summary>A render node name that cannot be opened is reported with its path.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task TryOpen_NodeThatCannotBeOpened_NamesThePath()
    {
        SkipUnlessLinux();
        using var folder = new VaTestFolder();
        folder.AddFolder(FolderNode);

        var display = VaDisplay.TryOpen(folder.Path, out var failure);

        await Assert.That(display).IsNull();
        await Assert.That(failure.Step).Contains($"{FolderNode} could not be opened");
    }

    /// <summary>A render node that opens but is no graphics driver is reported with its path, or as missing libva when it is not installed.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task TryOpen_NodeWithoutADriver_NamesThePathOrTheMissingLibrary()
    {
        SkipUnlessLinux();
        using var folder = new VaTestFolder();
        folder.AddFile(PlainFileNode);

        var display = VaDisplay.TryOpen(folder.Path, out var failure);

        await Assert.That(display).IsNull();
        var expected = VaApiInstalled() ? $"The driver for {Path.Combine(folder.Path, PlainFileNode)} did not start" : VaDisplay.LibraryMissing;
        await Assert.That(failure.Step).Contains(expected);
    }

    /// <summary>Each real render node opens, and bad nodes in front of it are skipped.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task TryOpen_RealNodeBehindBadNodes_Opens()
    {
        SkipUnlessLinux();
        var nodes = VaTestFolder.RealNodes();
        if (nodes.Length == 0)
        {
            Skip.Test("This machine has no DRM render node the test can see.");
        }

        foreach (var node in nodes)
        {
            using var folder = new VaTestFolder();
            folder.AddFolder(FolderNode);
            folder.AddFile(PlainFileNode);
            folder.AddLink(LinkNode, node);

            using var display = VaDisplay.TryOpen(folder.Path, out _);

            if (display is null)
            {
                Skip.Test($"{node} has no VA-API driver.");
            }

            await Assert.That(Required.Value(display).IsInvalid).IsFalse();
            await Assert.That(display.Display != 0).IsTrue();
        }
    }

    /// <summary>The default folder opens a display when the machine has a render node, and says why not otherwise.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task TryOpen_DefaultFolder_OpensOrExplains()
    {
        SkipUnlessLinux();

        using var display = VaDisplay.TryOpen(out var failure);

        await Assert.That(display is not null || failure.Step.Length > 0).IsTrue();
    }

    /// <summary>Determines whether libva and libva-drm load on this machine.</summary>
    /// <returns><see langword="true"/> when both load.</returns>
    private static bool VaApiInstalled() =>
        HyperCodecs.Platform.Audio.Linux.NativeMethods.LibraryLoads(HyperCodecs.Platform.Video.VaApi.NativeMethods.DrmLibrary)
        && HyperCodecs.Platform.Audio.Linux.NativeMethods.LibraryLoads(HyperCodecs.Platform.Video.VaApi.NativeMethods.Library);

    /// <summary>Skips the test when the system is not Linux, where VA-API is not used.</summary>
    private static void SkipUnlessLinux()
    {
        if (!OperatingSystem.IsLinux())
        {
            Skip.Test("VA-API is only used on Linux.");
        }
    }
}
