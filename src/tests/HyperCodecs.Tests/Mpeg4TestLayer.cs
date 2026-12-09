// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>The fields of a hand-made MPEG-4 video object layer header, with the values of a small Advanced Simple Profile progressive layer.</summary>
internal sealed record Mpeg4TestLayer
{
    /// <summary>The start code of a video object layer.</summary>
    internal const byte StartCode = 0x20;

    /// <summary>The bits of the object type.</summary>
    private const int ObjectTypeBits = 8;

    /// <summary>The bits of the version.</summary>
    private const int VersionBits = 4;

    /// <summary>The bits of the priority.</summary>
    private const int PriorityBits = 3;

    /// <summary>The bits of the aspect ratio code.</summary>
    private const int AspectBits = 4;

    /// <summary>The aspect ratio code that is followed by an explicit ratio.</summary>
    private const int ExtendedAspect = 15;

    /// <summary>The bits of an explicit pixel aspect ratio.</summary>
    private const int ExtendedAspectBits = 16;

    /// <summary>The bits of the chroma format.</summary>
    private const int ChromaFormatBits = 2;

    /// <summary>The bits of the variable buffer verifier parameters, markers included.</summary>
    private const int BufferParameterBits = 79;

    /// <summary>The bits of the shape.</summary>
    private const int ShapeBits = 2;

    /// <summary>The bits of the time increment resolution.</summary>
    private const int ResolutionBits = 16;

    /// <summary>The bits of the width and the height.</summary>
    private const int ExtentBits = 13;

    /// <summary>The bits of the sprite usage after version one.</summary>
    private const int SpriteUsageBits = 2;

    /// <summary>The bits of the number of warping points.</summary>
    private const int WarpPointBits = 6;

    /// <summary>The bits of the warping accuracy.</summary>
    private const int AccuracyBits = 2;

    /// <summary>The bits of the quantiser precision and of the pixel depth.</summary>
    private const int PrecisionBits = 4;

    /// <summary>The bits of a matrix entry.</summary>
    private const int MatrixEntryBits = 8;

    /// <summary>The sprite usage of global motion compensation.</summary>
    private const int GlobalMotionUsage = 2;

    /// <summary>The bits of a picture quantiser when the layer does not state its precision.</summary>
    private const int StandardQuantiserBits = 5;

    /// <summary>The samples across a macroblock.</summary>
    private const int MacroblockSide = 16;

    /// <summary>Gets the object type: 1 for Simple, 0x11 for Advanced Simple.</summary>
    internal int ObjectType { get; init; } = 0x11;

    /// <summary>Gets a value indicating whether the layer is identified, which gives it a version.</summary>
    internal bool Identified { get; init; } = true;

    /// <summary>Gets the version of an identified layer.</summary>
    internal int Version { get; init; } = 2;

    /// <summary>Gets the pixel aspect ratio code.</summary>
    internal int Aspect { get; init; } = 1;

    /// <summary>Gets a value indicating whether the layer has control parameters.</summary>
    internal bool ControlParameters { get; init; }

    /// <summary>Gets the low delay flag of the control parameters.</summary>
    internal bool LowDelay { get; init; } = true;

    /// <summary>Gets a value indicating whether the control parameters have buffer parameters.</summary>
    internal bool BufferParameters { get; init; }

    /// <summary>Gets the shape: 0 is rectangular.</summary>
    internal int Shape { get; init; }

    /// <summary>Gets the time increment resolution.</summary>
    internal int Resolution { get; init; } = 30;

    /// <summary>Gets a value indicating whether the layer has a fixed picture rate, which is followed by a frame time.</summary>
    internal bool FixedRate { get; init; }

    /// <summary>Gets the width in samples.</summary>
    internal int Width { get; init; } = 32;

    /// <summary>Gets the height in samples.</summary>
    internal int Height { get; init; } = 32;

    /// <summary>Gets a value indicating whether the layer is interlaced.</summary>
    internal bool Interlaced { get; init; }

    /// <summary>Gets the sprite usage: 0 none, 1 static, 2 global motion.</summary>
    internal int SpriteUsage { get; init; }

    /// <summary>Gets the number of warping points.</summary>
    internal int WarpPoints { get; init; }

    /// <summary>Gets the warping accuracy code.</summary>
    internal int WarpAccuracy { get; init; }

    /// <summary>Gets a value indicating whether the sprite changes brightness.</summary>
    internal bool BrightnessChange { get; init; }

    /// <summary>Gets a value indicating whether the layer states its quantiser precision and pixel depth.</summary>
    internal bool StatesPrecision { get; init; }

    /// <summary>Gets the stated quantiser precision.</summary>
    internal int QuantiserPrecision { get; init; } = 5;

    /// <summary>Gets the stated pixel depth.</summary>
    internal int PixelDepth { get; init; } = 8;

    /// <summary>Gets a value indicating whether the layer uses MPEG quantisation.</summary>
    internal bool MpegQuantisation { get; init; }

    /// <summary>Gets the intra matrix in zigzag order, or <see langword="null"/> to use the default.</summary>
    internal byte[]? IntraMatrix { get; init; }

    /// <summary>Gets the inter matrix in zigzag order, or <see langword="null"/> to use the default.</summary>
    internal byte[]? InterMatrix { get; init; }

    /// <summary>Gets a value indicating whether the layer uses quarter sample motion.</summary>
    internal bool QuarterSample { get; init; }

    /// <summary>Gets the complexity estimation header after its disable flag, or <see langword="null"/> when the estimation is disabled.</summary>
    internal Mpeg4TestBits? Complexity { get; init; }

    /// <summary>Gets a value indicating whether resynchronisation markers are not used.</summary>
    internal bool ResynchronisationMarkersDisabled { get; init; }

    /// <summary>Gets a value indicating whether the data is partitioned.</summary>
    internal bool DataPartitioning { get; init; }

    /// <summary>Gets a value indicating whether partitioned data uses reversible codes.</summary>
    internal bool Reversible { get; init; }

    /// <summary>Gets a value indicating whether the layer uses new prediction.</summary>
    internal bool NewPrediction { get; init; }

    /// <summary>Gets a value indicating whether the layer uses reduced resolution pictures.</summary>
    internal bool ReducedResolution { get; init; }

    /// <summary>Gets a value indicating whether the layer is scalable.</summary>
    internal bool Scalability { get; init; }

    /// <summary>Gets the number of bits of a picture's time increment.</summary>
    internal int TimeIncrementBits => System.Numerics.BitOperations.Log2((uint)Math.Max(Resolution - 1, 1)) + 1;

    /// <summary>Gets the number of bits of a picture's quantiser.</summary>
    internal int QuantiserBits => StatesPrecision ? QuantiserPrecision : StandardQuantiserBits;

    /// <summary>Gets the width in macroblocks.</summary>
    internal int Columns => (Width + MacroblockSide - 1) / MacroblockSide;

    /// <summary>Gets the height in macroblocks.</summary>
    internal int Rows => (Height + MacroblockSide - 1) / MacroblockSide;

    /// <summary>Writes the header, with its start code.</summary>
    /// <returns>The bytes, ending with stuffing.</returns>
    internal byte[] ToBytes()
    {
        var bits = new Mpeg4TestBits();
        bits.StartCode(StartCode);
        bits.Flag(false);
        bits.Write(ObjectType, ObjectTypeBits);
        bits.Flag(Identified);
        if (Identified)
        {
            bits.Write(Version, VersionBits);
            bits.Write(0, PriorityBits);
        }

        bits.Write(Aspect, AspectBits);
        if (Aspect == ExtendedAspect)
        {
            bits.Write(0, ExtendedAspectBits);
        }

        WriteControlParameters(bits);
        bits.Write(Shape, ShapeBits);
        bits.Marker();
        bits.Write(Resolution, ResolutionBits);
        bits.Marker();
        bits.Flag(FixedRate);
        if (FixedRate)
        {
            bits.Write(1, TimeIncrementBits);
        }

        WritePictureParameters(bits);
        bits.Stuff();
        return bits.ToArray();
    }

    /// <summary>Writes the load flag of a matrix and the matrix.</summary>
    /// <param name="bits">The writer.</param>
    /// <param name="matrix">The matrix in zigzag order, or <see langword="null"/> for the default.</param>
    private static void WriteMatrix(Mpeg4TestBits bits, byte[]? matrix)
    {
        bits.Flag(matrix is not null);
        foreach (var entry in matrix ?? [])
        {
            bits.Write(entry, MatrixEntryBits);
        }
    }

    /// <summary>Writes the control parameters.</summary>
    /// <param name="bits">The writer.</param>
    private void WriteControlParameters(Mpeg4TestBits bits)
    {
        bits.Flag(ControlParameters);
        if (!ControlParameters)
        {
            return;
        }

        bits.Write(1, ChromaFormatBits);
        bits.Flag(LowDelay);
        bits.Flag(BufferParameters);
        if (BufferParameters)
        {
            bits.Write(0, BufferParameterBits);
        }
    }

    /// <summary>Writes the fields from the first marker after the time increment on.</summary>
    /// <param name="bits">The writer.</param>
    private void WritePictureParameters(Mpeg4TestBits bits)
    {
        bits.Marker();
        bits.Write(Width, ExtentBits);
        bits.Marker();
        bits.Write(Height, ExtentBits);
        bits.Marker();
        bits.Flag(Interlaced);
        bits.Marker();
        bits.Write(SpriteUsage, Identified && Version != 1 ? SpriteUsageBits : 1);
        if (SpriteUsage == GlobalMotionUsage)
        {
            bits.Write(WarpPoints, WarpPointBits);
            bits.Write(WarpAccuracy, AccuracyBits);
            bits.Flag(BrightnessChange);
        }

        bits.Flag(StatesPrecision);
        if (StatesPrecision)
        {
            bits.Write(QuantiserPrecision, PrecisionBits);
            bits.Write(PixelDepth, PrecisionBits);
        }

        WriteMatrices(bits);
        WriteTools(bits);
    }

    /// <summary>Writes the quarter sample flag, the complexity estimation, the error resilience tools and the scalability flag.</summary>
    /// <param name="bits">The writer.</param>
    private void WriteTools(Mpeg4TestBits bits)
    {
        var hasVersion = Identified && Version != 1;
        if (hasVersion)
        {
            bits.Flag(QuarterSample);
        }

        bits.Flag(Complexity is null);
        if (Complexity is not null)
        {
            bits.Append(Complexity);
        }

        bits.Flag(ResynchronisationMarkersDisabled);
        bits.Flag(DataPartitioning);
        if (DataPartitioning)
        {
            bits.Flag(Reversible);
        }

        if (hasVersion)
        {
            bits.Flag(NewPrediction);
            bits.Flag(ReducedResolution);
        }

        bits.Flag(Scalability);
    }

    /// <summary>Writes the quantisation type and the custom matrices.</summary>
    /// <param name="bits">The writer.</param>
    private void WriteMatrices(Mpeg4TestBits bits)
    {
        bits.Flag(MpegQuantisation);
        if (!MpegQuantisation)
        {
            return;
        }

        WriteMatrix(bits, IntraMatrix);
        WriteMatrix(bits, InterMatrix);
    }
}
