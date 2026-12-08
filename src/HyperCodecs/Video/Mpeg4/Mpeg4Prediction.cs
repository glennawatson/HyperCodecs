// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Mpeg4;

/// <summary>Forms the motion compensated prediction of a macroblock from a reference picture (ISO/IEC 14496-2 section 7.6).</summary>
internal sealed class Mpeg4Prediction
{
    /// <summary>The bits the sum of four luminance vectors is shifted right by to give a chroma vector.</summary>
    private const int SumShift = 3;

    /// <summary>The mask of the bits of the sum of four luminance vectors that pick the rounding.</summary>
    private const int RoundingMask = 15;

    /// <summary>The number of rows of a luminance field in a macroblock.</summary>
    private const int FieldRows = Mpeg4Constants.MacroblockSide / Mpeg4Constants.Fields;

    /// <summary>The number of rows of a chroma field in a macroblock.</summary>
    private const int ChromaFieldRows = Mpeg4Constants.BlockSide / Mpeg4Constants.Fields;

    /// <summary>The number of bits that turn a quarter sample vector into whole samples.</summary>
    private const int QuarterShift = 2;

    /// <summary>The number luminance vectors are divided by to give the vector of a chroma block.</summary>
    private const int ChromaDivisor = 2;

    /// <summary>The bit of a half sample vector component that says it is half way between samples.</summary>
    private const int HalfBit = 1;

    /// <summary>The bit of a half sample vector component that is the whole sample part's lowest bit.</summary>
    private const int WholeBit = 2;

    /// <summary>The rounding of the chroma vector of a four vector macroblock, indexed by the low four bits of the sum of the luminance vectors.</summary>
    private static readonly byte[] ChromaRounding = [0, 0, 0, 1, 1, 1, 1, 1, 0, 0, 0, 0, 0, 0, 1, 1];

    /// <summary>The window of the reference samples a block is predicted from.</summary>
    private readonly byte[] _window = new byte[(Mpeg4Constants.MacroblockSide + 1) * (Mpeg4Constants.MacroblockSide + 1)];

    /// <summary>The work buffers of the quarter sample interpolation.</summary>
    private readonly Mpeg4QuarterScratch _scratch = new();

    /// <summary>The number of bits that turn a luminance vector into whole samples.</summary>
    private int _vectorShift = 1;

    /// <summary>The number of vector units in a whole sample.</summary>
    private int _vectorUnits = Mpeg4Constants.HalfSampleUnits;

    /// <summary>Whether luminance vectors have quarter sample precision.</summary>
    private bool _quarterPixel;

    /// <summary>The width of the picture in samples, as the layer codes it.</summary>
    private int _width;

    /// <summary>The height of the picture in samples, as the layer codes it.</summary>
    private int _height;

    /// <summary>Sets what the following predictions need to know about the picture.</summary>
    /// <param name="quarterPixel">Whether luminance vectors have quarter sample precision.</param>
    /// <param name="width">The width of the picture in samples, as the layer codes it.</param>
    /// <param name="height">The height of the picture in samples, as the layer codes it.</param>
    internal void Configure(bool quarterPixel, int width, int height)
    {
        _quarterPixel = quarterPixel;
        _vectorShift = quarterPixel ? QuarterShift : 1;
        _vectorUnits = quarterPixel ? Mpeg4Constants.QuarterSampleUnits : Mpeg4Constants.HalfSampleUnits;
        _width = width;
        _height = height;
    }

    /// <summary>Predicts a macroblock with one vector.</summary>
    /// <param name="reference">The reference picture.</param>
    /// <param name="target">The picture being decoded.</param>
    /// <param name="column">The macroblock column.</param>
    /// <param name="row">The macroblock row.</param>
    /// <param name="vector">The luminance vector.</param>
    /// <param name="averaging">How to combine the prediction with the picture.</param>
    internal void PredictFrame(VideoFrame reference, VideoFrame target, int column, int row, Mpeg4Vector vector, Mpeg4Averaging averaging)
    {
        var left = (column * Mpeg4Constants.MacroblockSide) + (vector.X >> _vectorShift);
        var top = (row * Mpeg4Constants.MacroblockSide) + (vector.Y >> _vectorShift);
        var lumaStart = (row * Mpeg4Constants.MacroblockSide * target.Width) + (column * Mpeg4Constants.MacroblockSide);
        var shape = new Mpeg4BlockShape(Mpeg4Constants.MacroblockSide, Mpeg4Constants.MacroblockSide, target.Width);
        PredictLuma(reference.Y, target, new(left, top, 1), shape, Fraction(vector), target.Y.AsSpan(lumaStart), averaging);
        var chroma = _quarterPixel
            ? QuarterChroma(vector, false, column * Mpeg4Constants.BlockSide, row * Mpeg4Constants.BlockSide)
            : HalfChroma(vector, left, top);
        var chromaStart = (row * Mpeg4Constants.BlockSide * target.ChromaWidth) + (column * Mpeg4Constants.BlockSide);
        var chromaShape = new Mpeg4BlockShape(Mpeg4Constants.BlockSide, Mpeg4Constants.BlockSide, target.ChromaWidth);
        PredictChroma(reference, target, new(chroma.Left, chroma.Top, 1), chromaShape, chroma.Fraction, chromaStart, averaging);
    }

    /// <summary>Predicts a macroblock with a vector for each luminance block.</summary>
    /// <param name="reference">The reference picture.</param>
    /// <param name="target">The picture being decoded.</param>
    /// <param name="column">The macroblock column.</param>
    /// <param name="row">The macroblock row.</param>
    /// <param name="vectors">The four luminance vectors.</param>
    /// <param name="averaging">How to combine the prediction with the picture.</param>
    internal void PredictFourVectors(VideoFrame reference, VideoFrame target, int column, int row, scoped ReadOnlySpan<Mpeg4Vector> vectors, Mpeg4Averaging averaging)
    {
        var sumX = 0;
        var sumY = 0;
        for (var block = 0; block < Mpeg4Constants.LuminanceBlocks; block++)
        {
            PredictBlock(reference, target, column, row, block, vectors[block], averaging);
            sumX += _quarterPixel ? vectors[block].X / ChromaDivisor : vectors[block].X;
            sumY += _quarterPixel ? vectors[block].Y / ChromaDivisor : vectors[block].Y;
        }

        var x = RoundChroma(sumX);
        var y = RoundChroma(sumY);
        var fraction = ((y & 1) << 1) | (x & 1);
        var chromaWidth = _width >> 1;
        var chromaHeight = _height >> 1;
        var left = Math.Clamp((column * Mpeg4Constants.BlockSide) + (x >> 1), -Mpeg4Constants.BlockSide, chromaWidth);
        var top = Math.Clamp((row * Mpeg4Constants.BlockSide) + (y >> 1), -Mpeg4Constants.BlockSide, chromaHeight);
        if (left == chromaWidth)
        {
            fraction &= ~Mpeg4HalfPixel.HorizontalHalf;
        }

        if (top == chromaHeight)
        {
            fraction &= ~Mpeg4HalfPixel.VerticalHalf;
        }

        var chromaStart = (row * Mpeg4Constants.BlockSide * target.ChromaWidth) + (column * Mpeg4Constants.BlockSide);
        var chromaShape = new Mpeg4BlockShape(Mpeg4Constants.BlockSide, Mpeg4Constants.BlockSide, target.ChromaWidth);
        PredictChroma(reference, target, new(left, top, 1), chromaShape, fraction, chromaStart, averaging);
    }

    /// <summary>Predicts a macroblock whose two fields have a vector each.</summary>
    /// <param name="reference">The reference picture.</param>
    /// <param name="target">The picture being decoded.</param>
    /// <param name="column">The macroblock column.</param>
    /// <param name="row">The macroblock row.</param>
    /// <param name="vectors">The vectors of the top and bottom field.</param>
    /// <param name="sources">The reference field, 0 for top and 1 for bottom, each field is predicted from.</param>
    /// <param name="averaging">How to combine the prediction with the picture.</param>
    internal void PredictFields(
        VideoFrame reference,
        VideoFrame target,
        int column,
        int row,
        scoped ReadOnlySpan<Mpeg4Vector> vectors,
        scoped ReadOnlySpan<byte> sources,
        Mpeg4Averaging averaging)
    {
        for (var field = 0; field < Mpeg4Constants.Fields; field++)
        {
            PredictField(reference, target, column, row, new(vectors[field], field, sources[field]), averaging);
        }
    }

    /// <summary>Derives the chroma position of a half sample vector.</summary>
    /// <param name="vector">The luminance vector.</param>
    /// <param name="lumaLeft">The column of the luminance window.</param>
    /// <param name="lumaTop">The row of the luminance window.</param>
    /// <returns>The chroma window position and half sample bits.</returns>
    private static ChromaPosition HalfChroma(Mpeg4Vector vector, int lumaLeft, int lumaTop)
    {
        var horizontal = (vector.X & HalfBit) | ((vector.X & WholeBit) >> 1);
        var vertical = ((vector.Y & HalfBit) << 1) | (vector.Y & WholeBit);
        return new(lumaLeft >> 1, lumaTop >> 1, horizontal | vertical);
    }

    /// <summary>Derives the chroma position of a quarter sample vector.</summary>
    /// <param name="vector">The luminance vector.</param>
    /// <param name="fieldBased">Whether the vector predicts a field, whose vertical component is halved by shifting.</param>
    /// <param name="left">The column of the macroblock's first chroma sample.</param>
    /// <param name="top">The row of the macroblock's first chroma sample, in the rows the vector addresses.</param>
    /// <returns>The chroma window position and half sample bits.</returns>
    private static ChromaPosition QuarterChroma(Mpeg4Vector vector, bool fieldBased, int left, int top)
    {
        var x = vector.X / ChromaDivisor;
        var y = fieldBased ? vector.Y >> 1 : vector.Y / ChromaDivisor;
        x = (x >> 1) | (x & 1);
        y = (y >> 1) | (y & 1);
        return new(left + (x >> 1), top + (y >> 1), (x & 1) | ((y & 1) << 1));
    }

    /// <summary>Derives the chroma vector of a four vector macroblock from the sum of its luminance vectors.</summary>
    /// <param name="sum">The sum of the four luminance vectors in half samples.</param>
    /// <returns>The chroma vector in half samples.</returns>
    private static int RoundChroma(int sum) => ChromaRounding[sum & RoundingMask] + (sum >> SumShift);

    /// <summary>Gets the fractional part of a vector.</summary>
    /// <param name="vector">The vector.</param>
    /// <returns>The fraction of each component, in vector units.</returns>
    private Mpeg4Vector Fraction(Mpeg4Vector vector)
    {
        var mask = _vectorUnits - 1;
        return new(vector.X & mask, vector.Y & mask);
    }

    /// <summary>Predicts the luminance of a block from a window of the reference.</summary>
    /// <param name="plane">The reference luminance plane.</param>
    /// <param name="target">The picture being decoded.</param>
    /// <param name="source">Where the window starts and how its rows step.</param>
    /// <param name="shape">The block width, height and destination stride.</param>
    /// <param name="fraction">The fractional part of the vector, in vector units.</param>
    /// <param name="destination">The picture samples starting at the block.</param>
    /// <param name="averaging">How to combine the prediction with the picture.</param>
    private void PredictLuma(byte[] plane, VideoFrame target, in Mpeg4WindowOrigin source, in Mpeg4BlockShape shape, in Mpeg4Vector fraction, Span<byte> destination, Mpeg4Averaging averaging)
    {
        var window = _window.AsSpan(0, (shape.Width + 1) * (shape.Height + 1));
        Mpeg4SampleFetch.Copy(plane, target.Width, target.Height, source, shape.Width + 1, shape.Height + 1, window);
        if (_quarterPixel)
        {
            Mpeg4QuarterPixel.Predict(window, shape.Width, fraction, destination, shape.Stride, averaging, _scratch);
            return;
        }

        var half = (fraction.X & 1) | ((fraction.Y & 1) << 1);
        Mpeg4HalfPixel.Predict(window, destination, shape, half, averaging);
    }

    /// <summary>Predicts the chroma of a macroblock, or of one field of it, from the same window position in both colour planes.</summary>
    /// <param name="reference">The reference picture.</param>
    /// <param name="target">The picture being decoded.</param>
    /// <param name="source">Where the windows start and how their rows step.</param>
    /// <param name="shape">The block width, height and destination stride.</param>
    /// <param name="fraction">The half sample bits of the position.</param>
    /// <param name="start">The index of the block's first sample in each colour plane.</param>
    /// <param name="averaging">How to combine the prediction with the picture.</param>
    private void PredictChroma(VideoFrame reference, VideoFrame target, in Mpeg4WindowOrigin source, in Mpeg4BlockShape shape, int fraction, int start, Mpeg4Averaging averaging)
    {
        var window = _window.AsSpan(0, (shape.Width + 1) * (shape.Height + 1));
        Mpeg4SampleFetch.Copy(reference.U, target.ChromaWidth, target.ChromaHeight, source, shape.Width + 1, shape.Height + 1, window);
        Mpeg4HalfPixel.Predict(window, target.U.AsSpan(start), shape, fraction, averaging);
        Mpeg4SampleFetch.Copy(reference.V, target.ChromaWidth, target.ChromaHeight, source, shape.Width + 1, shape.Height + 1, window);
        Mpeg4HalfPixel.Predict(window, target.V.AsSpan(start), shape, fraction, averaging);
    }

    /// <summary>Predicts one luminance block of a four vector macroblock.</summary>
    /// <param name="reference">The reference picture.</param>
    /// <param name="target">The picture being decoded.</param>
    /// <param name="column">The macroblock column.</param>
    /// <param name="row">The macroblock row.</param>
    /// <param name="block">The block number.</param>
    /// <param name="vector">The block's vector.</param>
    /// <param name="averaging">How to combine the prediction with the picture.</param>
    private void PredictBlock(VideoFrame reference, VideoFrame target, int column, int row, int block, Mpeg4Vector vector, Mpeg4Averaging averaging)
    {
        var mask = _vectorUnits - 1;
        var blockLeft = (column * Mpeg4Constants.MacroblockSide) + ((block & 1) * Mpeg4Constants.BlockSide);
        var blockTop = (row * Mpeg4Constants.MacroblockSide) + ((block >> 1) * Mpeg4Constants.BlockSide);
        var left = Math.Clamp(blockLeft + (vector.X >> _vectorShift), -Mpeg4Constants.MacroblockSide, _width);
        var top = Math.Clamp(blockTop + (vector.Y >> _vectorShift), -Mpeg4Constants.MacroblockSide, _height);

        // A block that points past the right or bottom edge of the picture keeps only its whole sample position.
        var fraction = new Mpeg4Vector(left == _width ? 0 : vector.X & mask, top == _height ? 0 : vector.Y & mask);
        var shape = new Mpeg4BlockShape(Mpeg4Constants.BlockSide, Mpeg4Constants.BlockSide, target.Width);
        PredictLuma(reference.Y, target, new(left, top, 1), shape, fraction, target.Y.AsSpan((blockTop * target.Width) + blockLeft), averaging);
    }

    /// <summary>Predicts one field of a macroblock.</summary>
    /// <param name="reference">The reference picture.</param>
    /// <param name="target">The picture being decoded.</param>
    /// <param name="column">The macroblock column.</param>
    /// <param name="row">The macroblock row.</param>
    /// <param name="motion">The field, its vector and the reference field it predicts from.</param>
    /// <param name="averaging">How to combine the prediction with the picture.</param>
    private void PredictField(VideoFrame reference, VideoFrame target, int column, int row, in FieldMotion motion, Mpeg4Averaging averaging)
    {
        var vector = motion.Vector;
        var left = (column * Mpeg4Constants.MacroblockSide) + (vector.X >> _vectorShift);
        var top = (row * FieldRows) + (vector.Y >> _vectorShift);
        var lumaStart = (((row * Mpeg4Constants.MacroblockSide) + motion.Field) * target.Width) + (column * Mpeg4Constants.MacroblockSide);
        var origin = new Mpeg4WindowOrigin(left, (top * Mpeg4Constants.Fields) + motion.Source, Mpeg4Constants.Fields);
        var stride = target.Width * Mpeg4Constants.Fields;
        if (_quarterPixel)
        {
            // The field is filtered as two blocks of 8, each mirroring at its own edges.
            var shape = new Mpeg4BlockShape(Mpeg4Constants.BlockSide, Mpeg4Constants.BlockSide, stride);
            PredictLuma(reference.Y, target, origin, shape, Fraction(vector), target.Y.AsSpan(lumaStart), averaging);
            PredictLuma(reference.Y, target, origin with { Left = left + Mpeg4Constants.BlockSide }, shape, Fraction(vector), target.Y.AsSpan(lumaStart + Mpeg4Constants.BlockSide), averaging);
        }
        else
        {
            var shape = new Mpeg4BlockShape(Mpeg4Constants.MacroblockSide, FieldRows, stride);
            PredictLuma(reference.Y, target, origin, shape, Fraction(vector), target.Y.AsSpan(lumaStart), averaging);
        }

        var chroma = _quarterPixel
            ? QuarterChroma(vector, true, column * Mpeg4Constants.BlockSide, row * ChromaFieldRows)
            : HalfChroma(vector, left, top);
        var chromaStart = (((row * Mpeg4Constants.BlockSide) + motion.Field) * target.ChromaWidth) + (column * Mpeg4Constants.BlockSide);
        var chromaShape = new Mpeg4BlockShape(Mpeg4Constants.BlockSide, ChromaFieldRows, target.ChromaWidth * Mpeg4Constants.Fields);
        var chromaOrigin = new Mpeg4WindowOrigin(chroma.Left, (chroma.Top * Mpeg4Constants.Fields) + motion.Source, Mpeg4Constants.Fields);
        PredictChroma(reference, target, chromaOrigin, chromaShape, chroma.Fraction, chromaStart, averaging);
    }

    /// <summary>The prediction of one field of a macroblock.</summary>
    /// <param name="Vector">The field's vector.</param>
    /// <param name="Field">The field that is predicted, 0 for top and 1 for bottom.</param>
    /// <param name="Source">The reference field the prediction reads, 0 for top and 1 for bottom.</param>
    private readonly record struct FieldMotion(Mpeg4Vector Vector, int Field, int Source);

    /// <summary>The position of a chroma window and its half sample bits.</summary>
    /// <param name="Left">The window column.</param>
    /// <param name="Top">The window row.</param>
    /// <param name="Fraction">The half sample bits.</param>
    private readonly record struct ChromaPosition(int Left, int Top, int Fraction);
}
