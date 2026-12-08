// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Mpeg4;

/// <summary>Global motion compensation of a sprite picture (ISO/IEC 14496-2 section 7.8): every sample of a macroblock is warped from the reference by an affine map.</summary>
internal sealed class Mpeg4GlobalMotion
{
    /// <summary>The number of luminance columns that one warp call covers.</summary>
    private const int HalfMacroblock = Mpeg4Constants.MacroblockSide / 2;

    /// <summary>The number of bits of the fraction of a translation, which is in sixteenths of a sample.</summary>
    private const int TranslationBits = 4;

    /// <summary>The scale of the translation fractions.</summary>
    private const int TranslationScale = 1 << TranslationBits;

    /// <summary>The bits that the sum of the translation weights is shifted by.</summary>
    private const int TranslationShift = TranslationBits * 2;

    /// <summary>The rounding offset of the translation interpolation before the rounding control bit is subtracted.</summary>
    private const int TranslationRounder = 1 << (TranslationShift - 1);

    /// <summary>The mask of the fraction bits of a translation that select a position between half samples.</summary>
    private const int TranslationHalfMask = (TranslationScale / 2) - 1;

    /// <summary>The number of bits that turn the warp accuracy into the number of fraction bits of a translation of the picture.</summary>
    private const int AccuracyBias = 3;

    /// <summary>The window of a translated block.</summary>
    private readonly byte[] _window = new byte[(Mpeg4Constants.MacroblockSide + 1) * (Mpeg4Constants.MacroblockSide + 1)];

    /// <summary>The width of the picture in samples, which a vector may not point past.</summary>
    private int _width;

    /// <summary>The height of the picture in samples, which a vector may not point past.</summary>
    private int _height;

    /// <summary>Whether half samples round down.</summary>
    private bool _roundingDown;

    /// <summary>Gets the warp.</summary>
    internal Mpeg4SpriteParameters Sprite { get; private set; }

    /// <summary>Sets the warp for the picture that follows.</summary>
    /// <param name="sprite">The warp of the picture.</param>
    /// <param name="width">The width of the picture in samples.</param>
    /// <param name="height">The height of the picture in samples.</param>
    /// <param name="roundingDown">Whether half samples round down.</param>
    internal void Configure(in Mpeg4SpriteParameters sprite, int width, int height, bool roundingDown)
    {
        Sprite = sprite;
        _width = width;
        _height = height;
        _roundingDown = roundingDown;
    }

    /// <summary>Predicts a macroblock.</summary>
    /// <param name="reference">The reference picture.</param>
    /// <param name="target">The picture being decoded.</param>
    /// <param name="column">The macroblock column.</param>
    /// <param name="row">The macroblock row.</param>
    internal void Predict(VideoFrame reference, VideoFrame target, int column, int row)
    {
        if (Sprite.WarpPoints == 1)
        {
            TranslateMacroblock(reference, target, column, row);
            return;
        }

        WarpMacroblock(reference, target, column, row);
    }

    /// <summary>Warps one block of a plane with the affine map.</summary>
    /// <param name="source">The reference plane.</param>
    /// <param name="destination">The plane being decoded.</param>
    /// <param name="plane">The plane's width, which is also its stride, and its height.</param>
    /// <param name="block">Where the block is and how big, and where its first sample maps to.</param>
    private void WarpBlock(byte[] source, byte[] destination, in Mpeg4BlockShape plane, in WarpTarget block)
    {
        var shift = Sprite.Accuracy + 1;
        var scale = 1 << shift;
        var rounder = (1 << ((Sprite.Accuracy << 1) + 1)) - (_roundingDown ? 1 : 0);
        var rowStartX = block.OffsetX;
        var rowStartY = block.OffsetY;
        for (var y = 0; y < block.Height; y++)
        {
            var positionX = rowStartX;
            var positionY = rowStartY;
            for (var x = 0; x < block.Width; x++)
            {
                var wholeX = positionX >> 16;
                var wholeY = positionY >> 16;
                var fractionX = wholeX & (scale - 1);
                var fractionY = wholeY & (scale - 1);
                wholeX >>= shift;
                wholeY >>= shift;
                var left = Math.Clamp(wholeX, 0, plane.Width - 1);
                var right = Math.Clamp(wholeX + 1, 0, plane.Width - 1);
                var top = Math.Clamp(wholeY, 0, plane.Height - 1) * plane.Width;
                var bottom = Math.Clamp(wholeY + 1, 0, plane.Height - 1) * plane.Width;
                var upper = (source[top + left] * (scale - fractionX)) + (source[top + right] * fractionX);
                var lower = (source[bottom + left] * (scale - fractionX)) + (source[bottom + right] * fractionX);
                var value = (upper * (scale - fractionY)) + (lower * fractionY) + rounder;
                destination[block.Start + (y * plane.Width) + x] = (byte)(value >> (shift << 1));
                positionX += Sprite.ColumnDeltaX;
                positionY += Sprite.ColumnDeltaY;
            }

            rowStartX += Sprite.RowDeltaX;
            rowStartY += Sprite.RowDeltaY;
        }
    }

    /// <summary>Warps a macroblock when the warp is more than a translation.</summary>
    /// <param name="reference">The reference picture.</param>
    /// <param name="target">The picture being decoded.</param>
    /// <param name="column">The macroblock column.</param>
    /// <param name="row">The macroblock row.</param>
    private void WarpMacroblock(VideoFrame reference, VideoFrame target, int column, int row)
    {
        var sprite = Sprite;
        var lumaX = sprite.LumaOffsetX + (sprite.ColumnDeltaX * column * Mpeg4Constants.MacroblockSide) + (sprite.RowDeltaX * row * Mpeg4Constants.MacroblockSide);
        var lumaY = sprite.LumaOffsetY + (sprite.ColumnDeltaY * column * Mpeg4Constants.MacroblockSide) + (sprite.RowDeltaY * row * Mpeg4Constants.MacroblockSide);
        var lumaStart = (row * Mpeg4Constants.MacroblockSide * target.Width) + (column * Mpeg4Constants.MacroblockSide);
        var lumaPlane = new Mpeg4BlockShape(target.Width, target.Height, target.Width);
        var leftHalf = new WarpTarget(lumaStart, lumaX, lumaY, HalfMacroblock, Mpeg4Constants.MacroblockSide);
        WarpBlock(reference.Y, target.Y, lumaPlane, leftHalf);
        var rightHalf = new WarpTarget(
            lumaStart + HalfMacroblock,
            lumaX + (sprite.ColumnDeltaX * HalfMacroblock),
            lumaY + (sprite.ColumnDeltaY * HalfMacroblock),
            HalfMacroblock,
            Mpeg4Constants.MacroblockSide);
        WarpBlock(reference.Y, target.Y, lumaPlane, rightHalf);

        var chromaX = sprite.ChromaOffsetX + (sprite.ColumnDeltaX * column * Mpeg4Constants.BlockSide) + (sprite.RowDeltaX * row * Mpeg4Constants.BlockSide);
        var chromaY = sprite.ChromaOffsetY + (sprite.ColumnDeltaY * column * Mpeg4Constants.BlockSide) + (sprite.RowDeltaY * row * Mpeg4Constants.BlockSide);
        var chromaStart = (row * Mpeg4Constants.BlockSide * target.ChromaWidth) + (column * Mpeg4Constants.BlockSide);
        var chromaPlane = new Mpeg4BlockShape(target.ChromaWidth, target.ChromaHeight, target.ChromaWidth);
        var chromaTarget = new WarpTarget(chromaStart, chromaX, chromaY, Mpeg4Constants.BlockSide, Mpeg4Constants.BlockSide);
        WarpBlock(reference.U, target.U, chromaPlane, chromaTarget);
        WarpBlock(reference.V, target.V, chromaPlane, chromaTarget);
    }

    /// <summary>Translates a macroblock when the warp has a single point.</summary>
    /// <param name="reference">The reference picture.</param>
    /// <param name="target">The picture being decoded.</param>
    /// <param name="column">The macroblock column.</param>
    /// <param name="row">The macroblock row.</param>
    private void TranslateMacroblock(VideoFrame reference, VideoFrame target, int column, int row)
    {
        var luma = new TranslateTarget(column * Mpeg4Constants.MacroblockSide, row * Mpeg4Constants.MacroblockSide, Mpeg4Constants.MacroblockSide, new(_width, _height, target.Width));
        TranslateBlock(reference.Y, target.Y, luma, new(Sprite.LumaOffsetX, Sprite.LumaOffsetY));
        var chromaArea = new Mpeg4BlockShape(_width >> 1, _height >> 1, target.ChromaWidth);
        var chroma = new TranslateTarget(column * Mpeg4Constants.BlockSide, row * Mpeg4Constants.BlockSide, Mpeg4Constants.BlockSide, chromaArea);
        TranslateBlock(reference.U, target.U, chroma, new(Sprite.ChromaOffsetX, Sprite.ChromaOffsetY));
        TranslateBlock(reference.V, target.V, chroma, new(Sprite.ChromaOffsetX, Sprite.ChromaOffsetY));
    }

    /// <summary>Translates one block of a plane by a vector in the units of the warp accuracy.</summary>
    /// <param name="source">The reference plane.</param>
    /// <param name="destination">The plane being decoded.</param>
    /// <param name="block">The block position and size, and the size of the area a vector may point into.</param>
    /// <param name="offset">The translation in warp units.</param>
    private void TranslateBlock(byte[] source, byte[] destination, in TranslateTarget block, in Mpeg4Vector offset)
    {
        var shift = Sprite.Accuracy + 1;
        var unitShift = AccuracyBias - Sprite.Accuracy;
        var fractionX = offset.X << unitShift;
        var fractionY = offset.Y << unitShift;
        var left = Math.Clamp(block.Left + (offset.X >> shift), -block.Side, block.Area.Width);
        if (left == block.Area.Width)
        {
            fractionX = 0;
        }

        var top = Math.Clamp(block.Top + (offset.Y >> shift), -block.Side, block.Area.Height);
        if (top == block.Area.Height)
        {
            fractionY = 0;
        }

        var windowSide = block.Side + 1;
        var window = _window.AsSpan(0, windowSide * windowSide);
        Mpeg4SampleFetch.Copy(source, block.Area.Stride, source.Length / block.Area.Stride, new(left, top, 1), windowSide, windowSide, window);
        var destinationStart = (block.Top * block.Area.Stride) + block.Left;
        if (block.Side == Mpeg4Constants.MacroblockSide && ((fractionX | fractionY) & TranslationHalfMask) == 0)
        {
            var half = ((fractionX >> AccuracyBias) & 1) | ((fractionY >> (AccuracyBias - 1)) & Mpeg4HalfPixel.VerticalHalf);
            var shape = new Mpeg4BlockShape(block.Side, block.Side, block.Area.Stride);
            Mpeg4HalfPixel.Predict(window, destination.AsSpan(destinationStart), shape, half, _roundingDown ? Mpeg4Averaging.PutRoundingDown : Mpeg4Averaging.Put);
            return;
        }

        Interpolate(window, destination.AsSpan(destinationStart), block, new(fractionX & (TranslationScale - 1), fractionY & (TranslationScale - 1)));
    }

    /// <summary>Interpolates a translated block bilinearly.</summary>
    /// <param name="window">The window of the reference, one sample wider and taller than the block.</param>
    /// <param name="destination">The picture samples starting at the block.</param>
    /// <param name="block">The block position and size.</param>
    /// <param name="fraction">The fraction of the position in sixteenths of a sample.</param>
    private void Interpolate(ReadOnlySpan<byte> window, Span<byte> destination, in TranslateTarget block, in Mpeg4Vector fraction)
    {
        var rounder = TranslationRounder - (_roundingDown ? 1 : 0);
        var windowStride = block.Side + 1;
        for (var y = 0; y < block.Side; y++)
        {
            for (var x = 0; x < block.Side; x++)
            {
                var index = (y * windowStride) + x;
                var upper = (window[index] * (TranslationScale - fraction.X)) + (window[index + 1] * fraction.X);
                var lower = (window[index + windowStride] * (TranslationScale - fraction.X)) + (window[index + windowStride + 1] * fraction.X);
                destination[(y * block.Area.Stride) + x] = (byte)(((upper * (TranslationScale - fraction.Y)) + (lower * fraction.Y) + rounder) >> TranslationShift);
            }
        }
    }

    /// <summary>Where a block of a warped plane is and where its first sample maps to.</summary>
    /// <param name="Start">The index of the block's first sample in the plane.</param>
    /// <param name="OffsetX">The horizontal position the first sample maps to.</param>
    /// <param name="OffsetY">The vertical position the first sample maps to.</param>
    /// <param name="Width">The width of the block.</param>
    /// <param name="Height">The height of the block.</param>
    private readonly record struct WarpTarget(int Start, int OffsetX, int OffsetY, int Width, int Height);

    /// <summary>Where a translated block is.</summary>
    /// <param name="Left">The column of the block's first sample.</param>
    /// <param name="Top">The row of the block's first sample.</param>
    /// <param name="Side">The width and height of the block.</param>
    /// <param name="Area">The width and height of the area a vector may point into, and the stride of the planes.</param>
    private readonly record struct TranslateTarget(int Left, int Top, int Side, Mpeg4BlockShape Area);
}
