// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Vp6;

/// <summary>Predicts and reconstructs the blocks of one macroblock.</summary>
/// <remarks>
/// A field macroblock (interlaced streams only) puts luma blocks 0 and 1 on the even rows and blocks 2 and 3 on the odd rows.
/// An alpha stream renders only its four luma blocks; it still reads and predicts the two chroma blocks, whose first
/// coefficients the reference decoder then clears.
/// </remarks>
internal static class Vp6MacroblockRenderer
{
    /// <summary>The index of the second block in a block row.</summary>
    private const int RightBlock = 1;

    /// <summary>The index of the first block of the second block row.</summary>
    private const int LowerBlock = 2;

    /// <summary>Renders the macroblock whose coefficients and vectors the stream holds.</summary>
    /// <param name="stream">The stream.</param>
    /// <param name="current">The picture being decoded into.</param>
    /// <param name="mode">The coding mode.</param>
    /// <param name="row">The macroblock row.</param>
    /// <param name="column">The macroblock column.</param>
    internal static void Render(Vp6Stream stream, Vp6Planes current, Vp6Mode mode, int row, int column)
    {
        var reference = (Vp6Reference)Vp6Tables.ModeReference[(int)mode];
        Vp6AveragePrediction.Add(stream, reference);

        // A key picture has no reference picture, and its intra blocks never read the source.
        var source = (reference == Vp6Reference.Golden ? stream.Golden : stream.Previous) ?? current;
        var blocks = stream.IsAlpha ? Vp6Geometry.LumaBlocks : Vp6Geometry.BlocksPerMacroblock;
        for (var block = 0; block < blocks; block++)
        {
            var target = Locate(stream, current, block, row, column);
            var coefficients = stream.Coefficients.AsSpan(block * Vp6Tables.BlockSize, Vp6Tables.BlockSize);
            var destination = current.Plane(target.Plane).AsSpan();
            var choice = stream.TransformChoice[block];
            if (mode == Vp6Mode.Intra)
            {
                Vp6InverseTransform.Put(destination, target.Offset, target.Stride, coefficients, choice);
                continue;
            }

            var prediction = source.Plane(target.Plane);
            if (mode is Vp6Mode.InterNoVector or Vp6Mode.GoldenNoVector)
            {
                CopyBlock(prediction, destination, target.Offset, target.Stride);
            }
            else
            {
                Vp6Prediction.Predict(stream, target, prediction, destination);
            }

            Vp6InverseTransform.Add(destination, target.Offset, target.Stride, coefficients, choice);
        }

        if (stream.IsAlpha)
        {
            stream.Coefficients.AsSpan(Vp6Geometry.ChromaBlueBlock * Vp6Tables.BlockSize).Clear();
        }
    }

    /// <summary>Finds where a block lies.</summary>
    /// <param name="stream">The stream.</param>
    /// <param name="picture">The picture being decoded.</param>
    /// <param name="block">The block, from 0 to 5.</param>
    /// <param name="row">The macroblock row.</param>
    /// <param name="column">The macroblock column.</param>
    /// <returns>The block's position and vector.</returns>
    private static Vp6BlockTarget Locate(Vp6Stream stream, Vp6Planes picture, int block, int row, int column)
    {
        var vectorX = stream.BlockVectors[block * Vp6Geometry.VectorParts];
        var vectorY = stream.BlockVectors[(block * Vp6Geometry.VectorParts) + 1];
        if (block >= Vp6Geometry.LumaBlocks)
        {
            var chromaX = column * Vp6Geometry.BlockSize;
            var chromaY = row * Vp6Geometry.BlockSize;
            var width = picture.ChromaWidth;
            return new(Vp6Geometry.BlockPlane[block], chromaX, chromaY, (chromaY * width) + chromaX, width, 1, width, picture.ChromaHeight, vectorX, vectorY);
        }

        var isField = stream.IsFieldMacroblock;
        var x = (column * Vp6Geometry.MacroblockSize) + ((block & RightBlock) != 0 ? Vp6Geometry.BlockSize : 0);
        var y = row * Vp6Geometry.MacroblockSize;
        if (block >= LowerBlock)
        {
            y += isField ? 1 : Vp6Geometry.BlockSize;
        }

        var lumaWidth = picture.LumaWidth;
        var rowStep = isField ? Vp6Geometry.FieldRowStep : 1;
        return new(0, x, y, (y * lumaWidth) + x, lumaWidth * rowStep, rowStep, lumaWidth, picture.LumaHeight, vectorX, vectorY);
    }

    /// <summary>Copies the co-located block of the reference picture.</summary>
    /// <param name="reference">The reference plane.</param>
    /// <param name="destination">The current plane.</param>
    /// <param name="offset">The block's first sample.</param>
    /// <param name="stride">The distance between the block's rows.</param>
    private static void CopyBlock(ReadOnlySpan<byte> reference, Span<byte> destination, int offset, int stride)
    {
        for (var line = 0; line < Vp6Geometry.BlockSize; line++)
        {
            var start = offset + (line * stride);
            reference.Slice(start, Vp6Geometry.BlockSize).CopyTo(destination.Slice(start, Vp6Geometry.BlockSize));
        }
    }
}
