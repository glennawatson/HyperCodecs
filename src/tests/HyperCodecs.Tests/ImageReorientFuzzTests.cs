// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.Intrinsics;
using CsCheck;
using HyperCodecs.Images;
using HyperCodecs.Imaging;

namespace HyperCodecs.Tests;

/// <summary>Checks upright copies of generated areas against a per-pixel reference.</summary>
public sealed class ImageReorientFuzzTests
{
    /// <summary>The generated cases.</summary>
    private const int Cases = 400;

    /// <summary>The largest generated buffer side.</summary>
    private const int SideLimit = 40;

    /// <summary>The most padding pixels after each source row.</summary>
    private const int PaddingLimit = 3;

    /// <summary>Checks every orientation of a generated area matches the reference mapping on every vector path.</summary>
    [Test]
    public void Copy_GeneratedAreas_MatchTheReference()
    {
        var shapes = Gen.Select(Gen.Int[1, SideLimit], Gen.Int[1, SideLimit], Gen.Int[0, PaddingLimit], static (width, height, padding) => new SourceShape(width, height, padding));
        Gen.Select(
                shapes,
                Gen.Int,
                Gen.Int,
                Gen.Int[0, (int)ExifOrientation.LeftBottom],
                static (shape, corner, extent, orientation) => new AreaCase(shape, corner, extent, (ExifOrientation)orientation))
            .Sample(Check, seed: "4kWm2Pq7rT9x", iter: Cases, threads: 1);
    }

    /// <summary>Copies a generated area with each vector width and compares each pixel with where Exif 2.3 says it belongs.</summary>
    /// <param name="areaCase">The case.</param>
    /// <returns>Whether every pixel matched on every path.</returns>
    private static bool Check(AreaCase areaCase)
    {
        var (shape, corner, extent, orientation) = areaCase;
        var rowPixels = shape.Width + shape.Padding;
        var source = new uint[rowPixels * shape.Height];
        for (var index = 0; index < source.Length; index++)
        {
            source[index] = (uint)index;
        }

        var x = (int)((uint)corner % (uint)shape.Width);
        var y = (int)((uint)corner / (uint)shape.Width % (uint)shape.Height);
        var area = new ImageRectangle(x, y, 1 + (int)((uint)extent % (uint)(shape.Width - x)), 1 + (int)((uint)extent / (uint)SideLimit % (uint)(shape.Height - y)));
        var size = ImageReorient.GetSize(new(area.Width, area.Height), orientation);
        var steps = ReorientSteps.For(area, rowPixels, orientation);
        var layout = ImageBufferLayout.Packed(size);
        return Matches(source, area, rowPixels, orientation, size, CopyWith(source, layout, steps, wide: false, narrow: false))
            && Matches(source, area, rowPixels, orientation, size, CopyWith(source, layout, steps, wide: false, Vector128.IsHardwareAccelerated))
            && Matches(source, area, rowPixels, orientation, size, CopyWith(source, layout, steps, Vector256.IsHardwareAccelerated, Vector128.IsHardwareAccelerated));
    }

    /// <summary>Copies with chosen vector widths into a new buffer.</summary>
    /// <param name="source">The source pixels.</param>
    /// <param name="layout">The destination layout.</param>
    /// <param name="steps">The steps.</param>
    /// <param name="wide">Whether to use 256-bit vectors.</param>
    /// <param name="narrow">Whether to use 128-bit vectors.</param>
    /// <returns>The destination pixels.</returns>
    private static uint[] CopyWith(uint[] source, ImageBufferLayout layout, ReorientSteps steps, bool wide, bool narrow)
    {
        var result = new uint[layout.Size.Width * layout.Size.Height];
        ReorientRows.Copy(source, result, layout, steps, new(wide, narrow, ReorientTile.Default), CancellationToken.None);
        return result;
    }

    /// <summary>Compares each upright pixel with the stored pixel the reference mapping names.</summary>
    /// <param name="source">The source pixels, each holding its own index.</param>
    /// <param name="area">The source area.</param>
    /// <param name="rowPixels">The source row pitch in pixels.</param>
    /// <param name="orientation">The orientation.</param>
    /// <param name="size">The upright size.</param>
    /// <param name="result">The upright pixels.</param>
    /// <returns>Whether every pixel matched.</returns>
    private static bool Matches(uint[] source, ImageRectangle area, int rowPixels, ExifOrientation orientation, ImageSize size, uint[] result)
    {
        for (var row = 0; row < size.Height; row++)
        {
            for (var column = 0; column < size.Width; column++)
            {
                var (fromColumn, fromRow) = Reference(new(column, row), area, orientation);
                if (result[(row * size.Width) + column] != source[((area.Y + fromRow) * rowPixels) + area.X + fromColumn])
                {
                    return false;
                }
            }
        }

        return true;
    }

    /// <summary>Gives the stored position of an upright pixel, as the Exif 2.3 orientation table describes.</summary>
    /// <param name="upright">The upright position.</param>
    /// <param name="area">The stored area, whose width and height are used.</param>
    /// <param name="orientation">The orientation.</param>
    /// <returns>The stored position inside the area.</returns>
    private static PixelPosition Reference(PixelPosition upright, ImageRectangle area, ExifOrientation orientation)
    {
        var (column, row) = upright;
        var lastColumn = area.Width - 1;
        var lastRow = area.Height - 1;
        return orientation switch
        {
            ExifOrientation.TopRight => new(lastColumn - column, row),
            ExifOrientation.BottomRight => new(lastColumn - column, lastRow - row),
            ExifOrientation.BottomLeft => new(column, lastRow - row),
            ExifOrientation.LeftTop => upright with { Column = row, Row = column },
            ExifOrientation.RightTop => new(row, lastRow - column),
            ExifOrientation.RightBottom => new(lastColumn - row, lastRow - column),
            ExifOrientation.LeftBottom => new(lastColumn - row, column),
            _ => upright,
        };
    }

    /// <summary>A pixel position.</summary>
    /// <param name="Column">The column.</param>
    /// <param name="Row">The row.</param>
    private readonly record struct PixelPosition(int Column, int Row);

    /// <summary>The shape of a generated source buffer.</summary>
    /// <param name="Width">The width.</param>
    /// <param name="Height">The height.</param>
    /// <param name="Padding">The padding pixels after each row.</param>
    private readonly record struct SourceShape(int Width, int Height, int Padding);

    /// <summary>A generated area copy.</summary>
    /// <param name="Shape">The source shape.</param>
    /// <param name="Corner">Picks the area's top-left corner.</param>
    /// <param name="Extent">Picks the area's size.</param>
    /// <param name="Orientation">The orientation.</param>
    private sealed record AreaCase(SourceShape Shape, int Corner, int Extent, ExifOrientation Orientation);
}
