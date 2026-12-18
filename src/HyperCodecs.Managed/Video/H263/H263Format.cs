// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.H263;

/// <summary>The visible dimensions and group layout of an H.263 picture.</summary>
/// <param name="Width">The luma width in pixels.</param>
/// <param name="Height">The luma height in pixels.</param>
/// <param name="RowsPerGroup">The number of macroblock rows in a group.</param>
internal readonly record struct H263Format(int Width, int Height, int RowsPerGroup)
{
    /// <summary>The luma width and height of one macroblock.</summary>
    internal const int MacroblockSide = 16;

    /// <summary>The maximum custom luma width in section 4.1.</summary>
    internal const int MaximumWidth = 2_048;

    /// <summary>The maximum custom luma height in section 4.1.</summary>
    internal const int MaximumHeight = 1_152;

    /// <summary>The macroblocks across the largest permitted picture.</summary>
    internal const int MaximumColumns = MaximumWidth / MacroblockSide;

    /// <summary>The largest permitted number of macroblocks in a picture.</summary>
    internal const int MaximumMacroblocks = MaximumColumns * (MaximumHeight / MacroblockSide);

    /// <summary>The largest profile number defined in Annex X.</summary>
    internal const byte HighestAnnexXProfile = 8;

    /// <summary>The number of samples represented by one custom dimension unit.</summary>
    internal const int CustomUnit = 4;

    /// <summary>The sub-QCIF source format code.</summary>
    private const int SubQcifCode = 1;

    /// <summary>The QCIF source format code.</summary>
    private const int QcifCode = 2;

    /// <summary>The CIF source format code.</summary>
    private const int CifCode = 3;

    /// <summary>The 4CIF source format code.</summary>
    private const int FourCifCode = 4;

    /// <summary>The 16CIF source format code.</summary>
    private const int SixteenCifCode = 5;

    /// <summary>The luma width of a sub-QCIF picture.</summary>
    private const int SubQcifWidth = 128;

    /// <summary>The luma height of a sub-QCIF picture.</summary>
    private const int SubQcifHeight = 96;

    /// <summary>The luma width of a QCIF picture.</summary>
    private const int QcifWidth = 176;

    /// <summary>The luma height of a QCIF picture.</summary>
    private const int QcifHeight = 144;

    /// <summary>The luma width of a CIF picture.</summary>
    private const int CifWidth = QcifWidth + QcifWidth;

    /// <summary>The luma height of a CIF picture.</summary>
    private const int CifHeight = QcifHeight + QcifHeight;

    /// <summary>The luma width of a 4CIF picture.</summary>
    private const int FourCifWidth = CifWidth + CifWidth;

    /// <summary>The luma height of a 4CIF picture.</summary>
    private const int FourCifHeight = CifHeight + CifHeight;

    /// <summary>The luma width of a 16CIF picture.</summary>
    private const int SixteenCifWidth = FourCifWidth + FourCifWidth;

    /// <summary>The luma height of a 16CIF picture.</summary>
    private const int SixteenCifHeight = FourCifHeight + FourCifHeight;

    /// <summary>Gets the macroblocks across the picture.</summary>
    internal int Columns => CodedWidth / MacroblockSide;

    /// <summary>Gets the macroblock rows in the picture.</summary>
    internal int Rows => CodedHeight / MacroblockSide;

    /// <summary>Gets the luma stride including the rightmost partial macroblock.</summary>
    internal int CodedWidth => AlignToMacroblock(Width);

    /// <summary>Gets the luma height including the bottom partial macroblock.</summary>
    internal int CodedHeight => AlignToMacroblock(Height);

    /// <summary>Gets whether the last row or column of macroblocks extends beyond the visible picture.</summary>
    internal bool RequiresCrop => ((Width | Height) & (MacroblockSide - 1)) != 0;

    /// <summary>Looks up a fixed H.263 source format.</summary>
    /// <param name="code">The source format field in the picture header.</param>
    /// <returns>The picture format.</returns>
    /// <exception cref="InvalidDataException">The source format value is reserved.</exception>
    internal static H263Format FromCode(int code)
    {
        const int FourCifRows = 2;
        const int SixteenCifRows = 4;
        return code switch
        {
            SubQcifCode => new(SubQcifWidth, SubQcifHeight, 1),
            QcifCode => new(QcifWidth, QcifHeight, 1),
            CifCode => new(CifWidth, CifHeight, 1),
            FourCifCode => new(FourCifWidth, FourCifHeight, FourCifRows),
            SixteenCifCode => new(SixteenCifWidth, SixteenCifHeight, SixteenCifRows),
            _ => throw new InvalidDataException("The H.263 source format is reserved."),
        };
    }

    /// <summary>Finds the H.263 format code for fixed picture dimensions.</summary>
    /// <param name="width">The luma width in pixels.</param>
    /// <param name="height">The luma height in pixels.</param>
    /// <returns>The format code, or zero if the size is not defined.</returns>
    internal static int FindCode(int width, int height) => width switch
    {
        SubQcifWidth when height == SubQcifHeight => SubQcifCode,
        QcifWidth when height == QcifHeight => QcifCode,
        CifWidth when height == CifHeight => CifCode,
        FourCifWidth when height == FourCifHeight => FourCifCode,
        SixteenCifWidth when height == SixteenCifHeight => SixteenCifCode,
        _ => 0,
    };

    /// <summary>Checks the width and height allowed in a custom picture header.</summary>
    /// <param name="width">The visible width.</param>
    /// <param name="height">The visible height.</param>
    /// <returns>Whether both dimensions can be represented in the format.</returns>
    internal static bool IsValidSize(int width, int height) =>
        width is >= CustomUnit and <= MaximumWidth && height is >= CustomUnit and <= MaximumHeight
        && ((width | height) & (CustomUnit - 1)) == 0;

    /// <summary>Calculates the group layout for a custom picture.</summary>
    /// <param name="width">The visible width.</param>
    /// <param name="height">The visible height.</param>
    /// <returns>The custom picture format.</returns>
    internal static H263Format FromCustomSize(int width, int height)
    {
        const int SingleRowLimit = 400;
        const int DoubleRowLimit = 800;
        const int DoubleRows = 2;
        const int QuadrupleRows = 4;
        return new(width, height, height switch
        {
            <= SingleRowLimit => 1,
            <= DoubleRowLimit => DoubleRows,
            _ => QuadrupleRows,
        });
    }

    /// <summary>Rounds a visible dimension up to a complete macroblock.</summary>
    /// <param name="dimension">The visible width or height.</param>
    /// <returns>The coded dimension.</returns>
    private static int AlignToMacroblock(int dimension) => (dimension + MacroblockSide - 1) & -MacroblockSide;
}
