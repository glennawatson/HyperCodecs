// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Images;
using HyperCodecs.Images.Avif;

namespace HyperCodecs.Tests;

/// <summary>Checks the HEIF grid descriptor independently of the AV1 tile bitstream.</summary>
public sealed class AvifGridLayoutTests
{
    /// <summary>Reads a version-zero descriptor with 32-bit big-endian dimensions.</summary>
    /// <returns>The pending assertions.</returns>
    [Test]
    public async Task Read_WideDescriptor_UsesThirtyTwoBitDimensions()
    {
        const int Width = 0x10002;
        const int Height = 0x10003;
        const int Rows = 2;
        const int Columns = 3;
        var layout = AvifGridLayout.Read([0x00, 0x01, 0x01, 0x02, 0x00, 0x01, 0x00, 0x02, 0x00, 0x01, 0x00, 0x03]);
        await Assert.That(layout).IsEqualTo(new(new(Width, Height), Columns, Rows));
    }

    /// <summary>Rejects supported-length descriptors that use unknown control values or empty dimensions.</summary>
    /// <param name="version">The descriptor version field.</param>
    /// <param name="flags">The descriptor flags byte.</param>
    /// <param name="width">The low byte of the image width.</param>
    /// <param name="height">The low byte of the image height.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(1, 0, 64, 64)]
    [Arguments(0, 2, 64, 64)]
    [Arguments(0, 0, 0, 64)]
    [Arguments(0, 0, 64, 0)]
    public async Task Read_InvalidDescriptorFields_RejectsTheGrid(int version, int flags, int width, int height) =>
        await Assert.That(() => AvifGridLayout.Read([(byte)version, (byte)flags, 0, 0, 0, (byte)width, 0, (byte)height])).Throws<InvalidDataException>();

    /// <summary>Joins reversed descriptor extents before validating the output buffer.</summary>
    /// <param name="cancellationToken">Cancels reading the descriptor.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    public async Task Decode_SplitDescriptor_ReachesDestinationValidation(CancellationToken cancellationToken)
    {
        const int Width = 2;
        const int Height = 3;
        var metadata = Convert.FromHexString(
            "00000028696C6F6301000000440000010001000100000002" // iloc version 1, one item with two idat extents
            + "00000008000000040000000000000004" // read bytes 8 to 11, then 0 to 3
            + "000000146964617400020003FFFFFFFF00000000"); // idat: dimensions, gap, descriptor header
        var size = new ImageSize(Width, Height);
        await Assert.That(() => AvifGridDecoder.Decode(metadata, new(0, 0, metadata.Length), 1, size, [], cancellationToken))
            .Throws<ArgumentOutOfRangeException>();
    }

    /// <summary>Rejects nominal tile layouts that are too small, exceed the canvas, or leave part of it uncovered.</summary>
    /// <param name="width">The uniform coded tile width.</param>
    /// <param name="height">The uniform coded tile height.</param>
    /// <returns>The pending assertion.</returns>
    [Test]
    [Arguments(63, 64)]
    [Arguments(64, 63)]
    [Arguments(128, 64)]
    [Arguments(64, 128)]
    public async Task ValidateTiles_IncompatibleTileGeometry_RejectsTheGrid(int width, int height)
    {
        const int VisibleSide = AvifGridLayout.TileSide + 1;
        var layout = AvifGridLayout.Create(new(VisibleSide, VisibleSide));
        await Assert.That(() => layout.ValidateTiles(new(width, height))).Throws<InvalidDataException>();
    }
}
