// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Images.Dng;
using HyperCodecs.Images.Tiff;

namespace HyperCodecs.Tests;

/// <summary>Checks how Digital Negative files choose directories and what they do with damaged directory structure.</summary>
public sealed class DngStructureTests
{
    /// <summary>The photometric code for a colour filter array.</summary>
    private const ushort ColorFilterArray = 32_803;

    /// <summary>The width of the largest preview.</summary>
    private const int LargePreview = 0x04;

    /// <summary>The width of the smaller preview.</summary>
    private const int SmallPreview = 0x02;

    /// <summary>A version older than the backward compatibility version in the damaged file.</summary>
    private static readonly byte[] OldVersion = [1, 0x04, 0, 0];

    /// <summary>The version that the damaged file claims to need.</summary>
    private static readonly byte[] NewVersion = [1, 0x06, 0, 0];

    /// <summary>A version beyond the ones this reader knows.</summary>
    private static readonly byte[] FutureVersion = [1, 0x07, 0, 0];

    /// <summary>Rejects a version field that declares no elements.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetPreviewSize_EmptyVersionField_Throws(CancellationToken cancellationToken)
    {
        var composer = new DngComposer();
        var root = composer.AddDirectory();
        composer.Raw(root, DngComposer.Version, DngComposer.ByteType, 0, []);
        var file = composer.Build();
        await Assert.That(() => DngImages.GetPreviewSize(file, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects a compatibility version above the file version, and one above the supported version.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetPreviewSize_BackwardVersionTooHigh_Throws(CancellationToken cancellationToken)
    {
        var older = new DngComposer();
        var olderRoot = older.AddDirectory();
        older.Bytes(olderRoot, DngComposer.Version, OldVersion);
        older.Bytes(olderRoot, DngComposer.BackwardVersion, NewVersion);
        var olderFile = older.Build();
        var newer = new DngComposer();
        var newerRoot = newer.AddDirectory();
        newer.Bytes(newerRoot, DngComposer.Version, FutureVersion);
        newer.Bytes(newerRoot, DngComposer.BackwardVersion, FutureVersion);
        var newerFile = newer.Build();
        await Assert.That(() => DngImages.GetPreviewSize(olderFile, cancellationToken)).Throws<InvalidDataException>();
        await Assert.That(() => DngImages.GetPreviewSize(newerFile, cancellationToken)).Throws<NotSupportedException>();
    }

    /// <summary>Rejects a main chain that loops back to a directory it has already read.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetPreviewSize_MainChainCycle_Throws(CancellationToken cancellationToken)
    {
        var composer = new DngComposer();
        var root = composer.AddDirectory();
        var second = composer.AddDirectory();
        composer.Bytes(root, DngComposer.Version, NewVersion);
        composer.Long(second, DngComposer.NewSubfileType, 0);
        composer.SetNext(root, second);
        composer.SetNext(second, second);
        var file = composer.Build();
        await Assert.That(() => DngImages.GetPreviewSize(file, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects child pointers that return to the parent or to the first directory.</summary>
    /// <param name="chained">Whether the pointer sits in a later main chain directory instead of the root.</param>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task GetPreviewSize_CircularChild_Throws(bool chained, CancellationToken cancellationToken)
    {
        var composer = new DngComposer();
        var root = composer.AddDirectory();
        composer.Bytes(root, DngComposer.Version, NewVersion);
        if (chained)
        {
            var second = composer.AddDirectory();
            composer.SetNext(root, second);
            composer.Pointers(second, DngComposer.SubImageFileDirectories, root);
        }
        else
        {
            composer.Pointers(root, DngComposer.SubImageFileDirectories, root);
        }

        var file = composer.Build();
        await Assert.That(() => DngImages.GetPreviewSize(file, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Keeps the largest preview and reports no preview when there is none.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task GetPreviewSize_SeveralOrNoPreviews_PicksTheLargest(CancellationToken cancellationToken)
    {
        var composer = new DngComposer();
        var root = composer.AddDirectory();
        var large = composer.AddDirectory();
        var small = composer.AddDirectory();
        composer.Bytes(root, DngComposer.Version, NewVersion);
        composer.Pointers(root, DngComposer.SubImageFileDirectories, large, small);
        AddPreviewFields(composer, large, LargePreview);
        AddPreviewFields(composer, small, SmallPreview);
        var none = new DngComposer();
        var noneRoot = none.AddDirectory();
        none.Bytes(noneRoot, DngComposer.Version, NewVersion);
        await Assert.That(DngImages.GetPreviewSize(composer.Build(), cancellationToken)).IsEqualTo(new ImageSize(LargePreview, LargePreview));
        await Assert.That(DngImages.GetPreviewSize(none.Build(), cancellationToken)).IsNull();
    }

    /// <summary>Rejects colour plane codes that are not stored as bytes.</summary>
    /// <param name="cancellationToken">Cancels the test.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadMetadata_PlaneColorsNotBytes_Throws(CancellationToken cancellationToken)
    {
        var composer = new DngComposer();
        var root = composer.AddDirectory();
        var raw = composer.AddDirectory();
        composer.Bytes(root, DngComposer.Version, NewVersion);
        composer.Raw(root, DngComposer.UniqueCameraModel, DngComposer.AsciiType, 0x05, "Test\0"u8.ToArray());
        composer.Pointers(root, DngComposer.SubImageFileDirectories, raw);
        composer.Long(raw, DngComposer.NewSubfileType, 0);
        composer.Long(raw, DngComposer.Width, 0x04);
        composer.Long(raw, DngComposer.Height, 0x04);
        composer.Short(raw, DngComposer.BitsPerSample, 0x08);
        composer.Short(raw, DngComposer.Photometric, ColorFilterArray);
        composer.Short(raw, DngComposer.ColorFilterArrayRepeat, 0x02, 0x02);
        composer.Bytes(raw, DngComposer.ColorFilterArrayPattern, 0, 1, 1, 0x02);
        composer.Short(raw, DngComposer.ColorFilterArrayPlaneColor, 0, 1, 0x02);
        var file = composer.Build();
        await Assert.That(() => DngImages.ReadMetadata(file, cancellationToken)).Throws<InvalidDataException>();
    }

    /// <summary>Rejects an element index past the end of a field.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task ReadUnsigned_PastTheLastElement_Throws() => await Assert.That(ReadsPastEnd()).IsTrue();

    /// <summary>Reads past the end of a one-element field.</summary>
    /// <returns>Whether the read was rejected as invalid data.</returns>
    private static bool ReadsPastEnd()
    {
        var field = new DngField(TiffFieldType.Byte, 1, new byte[1], default);
        try
        {
            _ = field.ReadUnsigned(1);
            return false;
        }
        catch (InvalidDataException)
        {
            return true;
        }
    }

    /// <summary>Adds the fields that mark a directory as a rendered preview.</summary>
    /// <param name="composer">The file composer.</param>
    /// <param name="directory">The directory index.</param>
    /// <param name="edge">The square preview size.</param>
    private static void AddPreviewFields(DngComposer composer, int directory, int edge)
    {
        composer.Long(directory, DngComposer.NewSubfileType, 1);
        composer.Long(directory, DngComposer.Width, (uint)edge);
        composer.Long(directory, DngComposer.Height, (uint)edge);
        composer.Short(directory, DngComposer.Photometric, 0x02);
    }
}
