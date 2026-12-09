// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Platform.Video;
using HyperCodecs.Platform.Video.VaApi;

namespace HyperCodecs.Tests;

/// <summary>Checks the VA-API decoding context, on each render node of the machine, including the ways the graphics driver can refuse.</summary>
public sealed class VaDecoderSessionTests
{
    /// <summary>The VA-API profile for the H.264 high profile, which every H.264 decoder reads.</summary>
    private const int HighProfile = 7;

    /// <summary>A VA-API profile number no driver knows.</summary>
    private const int UnknownProfile = 9999;

    /// <summary>The width and height of the test surfaces.</summary>
    private const int Size = 64;

    /// <summary>The surfaces of a session.</summary>
    private const int Surfaces = 2;

    /// <summary>A surface number no session hands out.</summary>
    private const uint UnknownSurface = 0xFFFF_FFF0;

    /// <summary>The name of the render node file the folders hold.</summary>
    private const string NodeName = "renderD128";

    /// <summary>A size that is too big for any driver to make a decoding context for.</summary>
    private const int TooBig = 1 << 20;

    /// <summary>The bytes of a buffer the tests send.</summary>
    private const int BufferBytes = 16;

    /// <summary>The VA-API buffer type of picture parameters.</summary>
    private const int PictureParameterBuffer = 0;

    /// <summary>An empty folder gives the no render node failure.</summary>
    /// <returns>A task.</returns>
    [Test]
    public async Task TryOpen_FolderWithoutRenderNodes_GivesNoRenderNodeFailure()
    {
        SkipUnlessLinux();
        using var folder = new VaTestFolder();

        var session = VaDecoderSession.TryOpen(folder.Path, HighProfile, Size, Size, Surfaces, out var failure);

        await Assert.That(session).IsNull();
        await Assert.That(failure.Step).IsEqualTo("There is no DRM render node");
    }

    /// <summary>A profile no driver knows gives the cannot decode failure.</summary>
    /// <returns>A task.</returns>
    [Test]
    public Task TryOpen_UnknownProfile_GivesCannotDecodeFailure() => ForEachNode(static async path =>
    {
        var session = VaDecoderSession.TryOpen(path, UnknownProfile, Size, Size, Surfaces, out var failure);

        await Assert.That(session).IsNull();
        await Assert.That(failure.Step).IsEqualTo("The graphics driver cannot decode this coding");
    });

    /// <summary>Surfaces of no size give the surfaces failure.</summary>
    /// <returns>A task.</returns>
    [Test]
    public Task TryOpen_SurfacesOfNoSize_GivesSurfaceFailure() => ForEachSession(static async path =>
    {
        var session = VaDecoderSession.TryOpen(path, HighProfile, 0, 0, Surfaces, out var failure);

        await Assert.That(session).IsNull();
        await Assert.That(failure.Step).IsEqualTo("The graphics driver could not make surfaces");
    });

    /// <summary>Surfaces too big for the driver give the context failure.</summary>
    /// <returns>A task.</returns>
    [Test]
    public Task TryOpen_SurfacesTooBig_GivesContextFailure() => ForEachSession(static async path =>
    {
        var session = VaDecoderSession.TryOpen(path, HighProfile, TooBig, TooBig, Surfaces, out var failure);

        await Assert.That(session).IsNull();
        await Assert.That(failure.Step).IsEqualTo("The graphics driver could not make a decoding context");
    });

    /// <summary>A session hands out its surfaces, runs out, and hands one out again once it is returned.</summary>
    /// <returns>A task.</returns>
    [Test]
    public Task Rent_AllSurfacesInUse_ThrowsUntilOneIsReturned() => ForEachOpenSession(static async session =>
    {
        var first = session.Rent();
        var second = session.Rent();

        await Assert.That(first).IsNotEqualTo(second);
        await Assert.That(() => session.Rent()).Throws<InvalidDataException>();

        session.Return(first);
        await Assert.That(session.Rent()).IsEqualTo(first);
    });

    /// <summary>Starting a picture on a surface the driver does not know throws.</summary>
    /// <returns>A task.</returns>
    [Test]
    public Task Begin_UnknownSurface_Throws() => ForEachOpenSession(static async session =>
        await Assert.That(() => session.Begin(UnknownSurface)).Throws<InvalidDataException>());

    /// <summary>Finishing a picture that was never started throws.</summary>
    /// <returns>A task.</returns>
    [Test]
    public Task End_PictureNeverStarted_Throws() => ForEachOpenSession(static async session =>
        await Assert.That(() => session.End()).Throws<InvalidDataException>());

    /// <summary>Finishing a picture that has no data throws, and the buffers that were added are let go.</summary>
    /// <returns>A task.</returns>
    [Test]
    public Task End_PictureWithoutPictureData_ThrowsAndLetsTheBuffersGo() => ForEachOpenSession(static async session =>
    {
        var surface = session.Rent();
        session.Begin(surface);
        session.Add(PictureParameterBuffer, new(BufferBytes));

        await Assert.That(() => session.End()).Throws<InvalidDataException>();
        await Assert.That(() => session.End()).Throws<InvalidDataException>();
    });

    /// <summary>A buffer with no bytes and a session with no surfaces are both made, and the session closes.</summary>
    /// <returns>A task.</returns>
    [Test]
    public Task Add_EmptyBufferToSessionWithoutSurfaces_Works() => ForEachSession(static async path =>
    {
        using var session = Required.Value(VaDecoderSession.TryOpen(path, HighProfile, Size, Size, 0, out _));
        session.Add(PictureParameterBuffer, new(0));

        await Assert.That(() => session.Rent()).Throws<InvalidDataException>();
    });

    /// <summary>Reading a surface the driver does not know throws.</summary>
    /// <returns>A task.</returns>
    [Test]
    public Task Read_UnknownSurface_Throws() => ForEachOpenSession(static async session =>
    {
        var frame = new VideoFrame(Size, Size, 0);

        await Assert.That(() => session.Read(UnknownSurface, frame, 0, 0)).Throws<InvalidDataException>();
    });

    /// <summary>Reading a surface copies the planes the driver holds into the frame.</summary>
    /// <returns>A task.</returns>
    [Test]
    public Task Read_FreshSurface_FillsTheFrame() => ForEachOpenSession(static async session =>
    {
        var surface = session.Rent();
        var frame = new VideoFrame(Size, Size, 0);

        session.Read(surface, frame, 0, 0);

        await Assert.That(frame.Y.Length).IsEqualTo(Size * Size);
    });

    /// <summary>Runs a check once for each real render node, on a folder that holds only that node.</summary>
    /// <param name="check">The check, given the path of the folder.</param>
    /// <returns>A task.</returns>
    private static async Task ForEachNode(Func<string, Task> check)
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
            folder.AddLink(NodeName, node);
            await check(folder.Path);
        }
    }

    /// <summary>Runs a check once for each real render node that decodes H.264, skipping the nodes that do not.</summary>
    /// <param name="check">The check, given the path of the folder.</param>
    /// <returns>A task.</returns>
    private static async Task ForEachSession(Func<string, Task> check)
    {
        var ran = 0;
        await ForEachNode(async path =>
        {
            using var probe = VaDecoderSession.TryOpen(path, HighProfile, Size, Size, Surfaces, out _);
            if (probe is null)
            {
                return;
            }

            await check(path);
            ran++;
        });

        if (ran == 0)
        {
            Skip.Test("No render node of this machine decodes H.264.");
        }
    }

    /// <summary>Runs a check once for each real render node that decodes H.264, given an open session.</summary>
    /// <param name="check">The check.</param>
    /// <returns>A task.</returns>
    private static Task ForEachOpenSession(Func<VaDecoderSession, Task> check) => ForEachSession(async path =>
    {
        using var session = Required.Value(VaDecoderSession.TryOpen(path, HighProfile, Size, Size, Surfaces, out _));
        await check(session);
    });

    /// <summary>Skips the test when the system is not Linux, where VA-API is not used.</summary>
    private static void SkipUnlessLinux()
    {
        if (!OperatingSystem.IsLinux())
        {
            Skip.Test("VA-API is only used on Linux.");
        }
    }
}
