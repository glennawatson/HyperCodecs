// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.Vp6;

/// <summary>The state of one VP6 stream: the colour stream, or the alpha stream of a VP6A picture.</summary>
/// <remarks>The settings, probabilities and reference pictures carry from picture to picture, as the reference decoder keeps them.</remarks>
internal sealed class Vp6Stream
{
    /// <summary>The number of reference kinds that keep a last first-coefficient value: current, previous and golden.</summary>
    internal const int PredictionReferences = 3;

    /// <summary>The number of planes that keep a last first-coefficient value.</summary>
    internal const int Planes = 3;

    /// <summary>The number of left-neighbour slots: two luma rows, Cb and Cr.</summary>
    internal const int LeftSlots = 4;

    /// <summary>The number of nearby vectors kept.</summary>
    internal const int CandidateCount = 2;

    /// <summary>The coded indexes that keep a Huffman zero-block run: the first coefficient and the first later one.</summary>
    internal const int ZeroBlockRunIndexes = 2;

    /// <summary>The above-neighbour slots per macroblock column: two luma, one Cb and one Cr.</summary>
    private const int AboveSlotsPerColumn = 4;

    /// <summary>The above-neighbour slots beyond those per column, which pad each plane's run of slots.</summary>
    private const int AboveSlotsSpare = 6;

    /// <summary>The spare whole pictures kept for reuse.</summary>
    private readonly List<Vp6Planes> _spare = [];

    /// <summary>Initializes a new instance of the <see cref="Vp6Stream"/> class.</summary>
    /// <param name="isAlpha">Whether this stream carries a VP6A alpha plane.</param>
    internal Vp6Stream(bool isAlpha) => IsAlpha = isAlpha;

    /// <summary>Gets a value indicating whether this stream carries an alpha plane instead of colour.</summary>
    internal bool IsAlpha { get; }

    /// <summary>Gets the adaptive probabilities.</summary>
    internal Vp6Model Model { get; } = new();

    /// <summary>Gets or sets the encoder version from the last key picture: 6 for VP6.0, 7 for VP6.1 and 8 for VP6.2, or 0 before any.</summary>
    internal int Version { get; set; }

    /// <summary>Gets or sets a value indicating whether the stream uses the Advanced profile's filter fields.</summary>
    internal bool HasFilterHeader { get; set; }

    /// <summary>Gets or sets a value indicating whether macroblocks may be coded as two fields.</summary>
    internal bool IsInterlaced { get; set; }

    /// <summary>Gets or sets a value indicating whether predictions that cross a block edge are smoothed.</summary>
    internal bool UsesLoopFilter { get; set; }

    /// <summary>Gets or sets the luma interpolation: 0 bilinear, 1 bicubic, 2 chosen per block.</summary>
    internal int FilterMode { get; set; }

    /// <summary>Gets or sets the block variance below which an automatically chosen filter is bilinear.</summary>
    internal int VarianceThreshold { get; set; }

    /// <summary>Gets or sets the vector length in quarter samples above which an automatically chosen filter is bilinear.</summary>
    internal int LongestBicubicVector { get; set; }

    /// <summary>Gets or sets the bicubic filter set.</summary>
    internal int FilterSet { get; set; }

    /// <summary>Gets or sets the first-coefficient dequantization factor.</summary>
    internal short FirstFactor { get; set; }

    /// <summary>Gets or sets the later-coefficient dequantization factor.</summary>
    internal short LaterFactor { get; set; }

    /// <summary>Gets or sets the loop filter limit of the current picture's quantizer.</summary>
    internal int LoopFilterLimit { get; set; }

    /// <summary>Gets or sets the width in macroblocks, or zero before the first key picture.</summary>
    internal int Columns { get; set; }

    /// <summary>Gets or sets the height in macroblocks.</summary>
    internal int Rows { get; set; }

    /// <summary>Gets or sets the picture being decoded.</summary>
    internal Vp6Planes? Current { get; set; }

    /// <summary>Gets or sets the previous decoded picture.</summary>
    internal Vp6Planes? Previous { get; set; }

    /// <summary>Gets or sets the golden picture.</summary>
    internal Vp6Planes? Golden { get; set; }

    /// <summary>Gets the coding mode of each macroblock in the current picture.</summary>
    internal byte[] Modes { get; private set; } = [];

    /// <summary>Gets the vector of each macroblock, x then y.</summary>
    internal short[] Vectors { get; private set; } = [];

    /// <summary>Gets the reference used by each above-neighbour block slot.</summary>
    internal byte[] AboveReference { get; private set; } = [];

    /// <summary>Gets the first coefficient of each above-neighbour block slot.</summary>
    internal short[] AboveValue { get; private set; } = [];

    /// <summary>Gets whether each above-neighbour block slot coded a nonzero first coefficient.</summary>
    internal byte[] AboveNonZero { get; private set; } = [];

    /// <summary>Gets the reference used by each left-neighbour slot.</summary>
    internal byte[] LeftReference { get; } = new byte[LeftSlots];

    /// <summary>Gets the first coefficient of each left-neighbour slot.</summary>
    internal short[] LeftValue { get; } = new short[LeftSlots];

    /// <summary>Gets whether each left-neighbour slot coded a nonzero first coefficient.</summary>
    internal byte[] LeftNonZero { get; } = new byte[LeftSlots];

    /// <summary>Gets the above-neighbour slot of each block in the current macroblock.</summary>
    internal int[] AboveSlot { get; } = new int[Vp6Geometry.BlocksPerMacroblock];

    /// <summary>Gets the last first coefficient by plane and reference, used when a block has no usable neighbour.</summary>
    internal short[] LastValue { get; } = new short[Planes * PredictionReferences];

    /// <summary>Gets the coefficients of the six blocks of the current macroblock, in transposed raster order.</summary>
    internal short[] Coefficients { get; } = new short[Vp6Geometry.BlocksPerMacroblock * Vp6Tables.BlockSize];

    /// <summary>Gets the inverse transform choice of each block.</summary>
    internal int[] TransformChoice { get; } = new int[Vp6Geometry.BlocksPerMacroblock];

    /// <summary>Gets the vector of each block, x then y.</summary>
    internal short[] BlockVectors { get; } = new short[Vp6Geometry.BlocksPerMacroblock * Vp6Geometry.VectorParts];

    /// <summary>Gets the two nearby vectors, x then y.</summary>
    internal short[] Candidates { get; } = new short[CandidateCount * Vp6Geometry.VectorParts];

    /// <summary>Gets or sets the search position of the first nearby vector.</summary>
    internal int CandidatePosition { get; set; }

    /// <summary>Gets or sets the mode of the previous macroblock.</summary>
    internal Vp6Mode LastMode { get; set; }

    /// <summary>Gets the remaining Huffman runs of blocks with a zero first coefficient and with no later coefficients, per plane type.</summary>
    internal int[] ZeroBlockRuns { get; } = new int[ZeroBlockRunIndexes * Vp6Model.PlaneTypes];

    /// <summary>Gets or sets the probability that a macroblock is coded as fields.</summary>
    internal int FieldProbability { get; set; }

    /// <summary>Gets or sets a value indicating whether the current macroblock is coded as fields.</summary>
    internal bool IsFieldMacroblock { get; set; }

    /// <summary>Gets the prediction window and filter work space.</summary>
    internal byte[] Window { get; } = new byte[Vp6Prediction.WindowLength];

    /// <summary>Sets the picture size and sizes the per-picture arrays, dropping the references.</summary>
    /// <param name="columns">The width in macroblocks.</param>
    /// <param name="rows">The height in macroblocks.</param>
    internal void Resize(int columns, int rows)
    {
        Columns = columns;
        Rows = rows;
        Modes = new byte[columns * rows];
        Vectors = new short[columns * rows * Vp6Geometry.VectorParts];
        var aboveSlots = (AboveSlotsPerColumn * columns) + AboveSlotsSpare;
        AboveReference = new byte[aboveSlots];
        AboveValue = new short[aboveSlots];
        AboveNonZero = new byte[aboveSlots];
        Current = null;
        Previous = null;
        Golden = null;
        _spare.Clear();
    }

    /// <summary>Gets a whole picture to decode into that is neither reference.</summary>
    /// <returns>The picture.</returns>
    internal Vp6Planes RentPicture()
    {
        // Only pictures that stopped being references are kept, and a kept picture becomes one again only by being rented.
        if (_spare.Count == 0)
        {
            return new(Columns, Rows, !IsAlpha);
        }

        var spare = _spare[^1];
        _spare.RemoveAt(_spare.Count - 1);
        return spare;
    }

    /// <summary>Makes the decoded picture the previous picture, and the golden one when asked, keeping freed pictures for reuse.</summary>
    /// <param name="current">The decoded picture.</param>
    /// <param name="refreshGolden">Whether the decoded picture becomes the golden picture.</param>
    internal void Publish(Vp6Planes current, bool refreshGolden)
    {
        var oldPrevious = Previous;
        var oldGolden = Golden;
        Previous = current;
        if (refreshGolden)
        {
            Golden = current;
        }

        Keep(oldPrevious);
        if (oldGolden != oldPrevious)
        {
            Keep(oldGolden);
        }

        Current = null;
    }

    /// <summary>Forgets the reference pictures, so the next picture must be a key picture, and keeps every buffer for reuse.</summary>
    internal void Forget()
    {
        var current = Current;
        var previous = Previous;
        var golden = Golden;
        Current = null;
        Previous = null;
        Golden = null;

        // A picture can hold more than one role, and a failed picture leaves its current picture behind.
        Keep(current);
        Keep(previous == current ? null : previous);
        Keep(golden == current || golden == previous ? null : golden);
    }

    /// <summary>Keeps a picture for reuse when it is no longer a reference.</summary>
    /// <param name="picture">The picture, or null.</param>
    private void Keep(Vp6Planes? picture)
    {
        if (picture is not null && picture != Previous && picture != Golden)
        {
            _spare.Add(picture);
        }
    }
}
