// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>
/// Builds the VP6 pictures of the clips written into the built fixtures. Every clip is a key picture followed by inter pictures
/// that between them use every coding mode, the short and long vector forms, four-vector macroblocks, golden picture updates and
/// the loop filter, with the interpolation filter and coefficient coding each clip names.
/// </summary>
internal static class Vp6BuiltClips
{
    /// <summary>The filter mode value that picks the filter per block.</summary>
    private const int Automatic = 2;

    /// <summary>The filter mode value of the bicubic filter.</summary>
    private const int Bicubic = 1;

    /// <summary>The height in macroblocks of the clips two macroblocks high.</summary>
    private const int ShortRows = 2;

    /// <summary>The width in macroblocks of the interlaced clips.</summary>
    private const int NarrowColumns = 2;

    /// <summary>The height in macroblocks of the tall interlaced clip.</summary>
    private const int TallRows = 4;

    /// <summary>The width in macroblocks of the wide clips.</summary>
    private const int WideColumns = 3;

    /// <summary>The width in macroblocks of the Huffman clip.</summary>
    private const int HuffmanColumns = 4;

    /// <summary>The height in macroblocks of the Huffman clip.</summary>
    private const int HuffmanRows = 3;

    /// <summary>The width and height in macroblocks of the simple profile clip.</summary>
    private const int SquareSide = 3;

    /// <summary>The field macroblock probability of the first interlaced pictures.</summary>
    private const int LowFieldProbability = 90;

    /// <summary>The field macroblock probability of the last interlaced picture.</summary>
    private const int HighFieldProbability = 200;

    /// <summary>The coded variance threshold of the automatic filter.</summary>
    private const int Variance = 9;

    /// <summary>The coded vector length limit of the automatic filter.</summary>
    private const int VectorLength = 2;

    /// <summary>The bicubic filter set of the newest version.</summary>
    private const int FilterSet = 5;

    /// <summary>The other bicubic filter set the clips use.</summary>
    private const int OtherFilterSet = 9;

    /// <summary>The seed of the interlaced square clip's levels.</summary>
    private const uint SquareSeed = 0x6A01;

    /// <summary>The seed of the tall interlaced clip's levels.</summary>
    private const uint TallSeed = 0x6A02;

    /// <summary>The seed of the Flash clip's levels.</summary>
    private const uint FlashSeed = 0x6A03;

    /// <summary>The seed of the extreme clip's levels.</summary>
    private const uint ExtremeSeed = 0x6A08;

    /// <summary>The seed of the Huffman clip's levels.</summary>
    private const uint HuffmanSeed = 0x6A04;

    /// <summary>The seed of the alpha clip's colour levels.</summary>
    private const uint ColourSeed = 0x6A05;

    /// <summary>The seed of the alpha clip's alpha levels.</summary>
    private const uint AlphaSeed = 0x6A06;

    /// <summary>The seed of the simple profile clip's levels.</summary>
    private const uint SimpleSeed = 0x6A07;

    /// <summary>The finest quantizer the clips use.</summary>
    private const int LowQuantizer = 1;

    /// <summary>A quantizer in the first third of the range.</summary>
    private const int FineQuantizer = 12;

    /// <summary>A quantizer in the middle of the range.</summary>
    private const int MiddleQuantizer = 30;

    /// <summary>A quantizer in the last third of the range.</summary>
    private const int CoarseQuantizer = 45;

    /// <summary>The coarsest quantizer.</summary>
    private const int HighQuantizer = 63;

    /// <summary>The older encoder version whose variance threshold is scaled and whose filter set is fixed.</summary>
    private const int OlderVersion = 6;

    /// <summary>An encoder version between the oldest and the newest.</summary>
    private const int MiddleVersion = 7;

    /// <summary>The encoder version of the simple profile clips.</summary>
    private const int SimpleVersion = 3;

    /// <summary>The profile whose key pictures carry no filter fields.</summary>
    private const int SimpleProfile = 0;

    /// <summary>A profile whose key pictures carry filter fields.</summary>
    private const int FilteredProfile = 2;

    /// <summary>Builds the 32 by 32 interlaced clip, range coded, in the older encoder version.</summary>
    /// <returns>The pictures.</returns>
    internal static List<byte[]> InterlacedSquare()
    {
        const int Count = NarrowColumns * ShortRows;
        var blocks = new Vp6BuiltMacroblocks(new(SquareSeed), false);
        var writer = new Vp6TestPictureWriter();
        var key = new Vp6TestPictureOptions
        {
            Columns = NarrowColumns,
            Rows = ShortRows,
            IsInterlaced = true,
            Version = OlderVersion,
            FilterMode = Automatic,
            Variance = Variance,
            VectorLength = VectorLength,
            Quantizer = FineQuantizer,
        };
        var inter = new Vp6TestPictureOptions { IsKey = false, UsesLoopFilter = true, Quantizer = MiddleQuantizer, FieldProbability = LowFieldProbability };
        return
        [
            writer.Write(key, blocks.Intra(Count, true)),
            writer.Write(inter, blocks.Inter(Count, true)),
            writer.Write(inter with { RefreshesGolden = true, UsesLoopFilter = false, Quantizer = CoarseQuantizer }, blocks.Inter(Count, true)),
            writer.Write(inter with { Quantizer = LowQuantizer, FieldProbability = HighFieldProbability }, blocks.Inter(Count, true)),
        ];
    }

    /// <summary>Builds the 32 by 64 interlaced clip, Huffman coded, in a middle encoder version with bicubic filtering.</summary>
    /// <returns>The pictures.</returns>
    internal static List<byte[]> InterlacedTall()
    {
        const int Count = NarrowColumns * TallRows;
        var blocks = new Vp6BuiltMacroblocks(new(TallSeed), false);
        var writer = new Vp6TestPictureWriter();
        var key = new Vp6TestPictureOptions
        {
            Columns = NarrowColumns,
            Rows = TallRows,
            IsInterlaced = true,
            IsSeparate = true,
            UsesHuffman = true,
            Version = MiddleVersion,
            Profile = FilteredProfile,
            FilterMode = Bicubic,
            Quantizer = MiddleQuantizer,
        };
        var inter = new Vp6TestPictureOptions { IsKey = false, IsSeparate = true, UsesHuffman = true, UsesLoopFilter = true, Quantizer = FineQuantizer };
        return
        [
            writer.Write(key, Vp6BuiltMacroblocks.WithZeroBlockCounts(blocks.Intra(Count, true))),
            writer.Write(inter, Vp6BuiltMacroblocks.WithZeroBlockCounts(blocks.Inter(Count, true))),
            writer.Write(inter with { RefreshesGolden = true, UsesLoopFilter = false }, Vp6BuiltMacroblocks.WithZeroBlockCounts(blocks.Inter(Count, true))),
            writer.Write(inter with { Quantizer = CoarseQuantizer }, blocks.Inter(Count, true)),
        ];
    }

    /// <summary>Builds the Flash clip: 48 by 32 coded, range coded, in the newest encoder version with every interpolation filter and model update.</summary>
    /// <returns>The pictures.</returns>
    internal static List<byte[]> Flash() => WidePictures(new(new(FlashSeed), false), new());

    /// <summary>Builds the extreme clip: the Flash clip's layout with levels up to the largest the token categories can code.</summary>
    /// <returns>The pictures.</returns>
    internal static List<byte[]> Extreme() => WidePictures(new(new(ExtremeSeed), true), new());

    /// <summary>Builds the Huffman Flash clip: 64 by 48 coded, with the simple profile, two partitions and runs of empty blocks.</summary>
    /// <returns>The pictures.</returns>
    internal static List<byte[]> Huffman()
    {
        const int Count = HuffmanColumns * HuffmanRows;
        var blocks = new Vp6BuiltMacroblocks(new(HuffmanSeed), false);
        var writer = new Vp6TestPictureWriter();
        var key = new Vp6TestPictureOptions
        {
            Columns = HuffmanColumns,
            Rows = HuffmanRows,
            IsSeparate = true,
            UsesHuffman = true,
            Version = SimpleVersion,
            Profile = SimpleProfile,
            Quantizer = FineQuantizer,
        };
        var inter = new Vp6TestPictureOptions { IsKey = false, IsSeparate = true, UsesHuffman = true, Quantizer = MiddleQuantizer };
        return
        [
            writer.Write(key, Vp6BuiltMacroblocks.WithZeroBlockCounts(blocks.Intra(Count, false))),
            writer.Write(inter, Vp6BuiltMacroblocks.WithZeroBlockCounts(blocks.Inter(Count, false))),
            writer.Write(inter with { RefreshesGolden = true }, Vp6BuiltMacroblocks.WithZeroBlockCounts(blocks.Inter(Count, false))),
            writer.Write(inter with { Quantizer = CoarseQuantizer }, Vp6BuiltMacroblocks.WithZeroBlockCounts(blocks.Inter(Count, false))),
        ];
    }

    /// <summary>Builds the packets of the alpha clip: each joins a colour picture to an alpha picture of the same size.</summary>
    /// <returns>The packets.</returns>
    internal static List<byte[]> Alpha()
    {
        var colour = WidePictures(new(new(ColourSeed), false), new());
        var alpha = AlphaPlanePictures();
        List<byte[]> packets = [];
        for (var index = 0; index < colour.Count; index++)
        {
            packets.Add(Vp6TestAlphaPictures.Join(colour[index], alpha[index]));
        }

        return packets;
    }

    /// <summary>Builds the simple profile clip: 48 by 48, range coded, with no filter fields, so every picture carries a partition offset that points at nothing.</summary>
    /// <returns>The pictures.</returns>
    internal static List<byte[]> Simple()
    {
        const int Count = SquareSide * SquareSide;
        var blocks = new Vp6BuiltMacroblocks(new(SimpleSeed), false);
        var writer = new Vp6TestPictureWriter();
        var key = new Vp6TestPictureOptions { Columns = SquareSide, Rows = SquareSide, Version = SimpleVersion, Profile = SimpleProfile, Quantizer = FineQuantizer };
        var inter = new Vp6TestPictureOptions { IsKey = false, Quantizer = MiddleQuantizer };
        return
        [
            writer.Write(key, blocks.Intra(Count, false)),
            writer.Write(inter, blocks.Inter(Count, false)),
            writer.Write(inter with { RefreshesGolden = true, Quantizer = HighQuantizer }, blocks.Inter(Count, false)),
            writer.Write(inter, blocks.Inter(Count, false)),
        ];
    }

    /// <summary>Builds the pictures of the 48 by 32 clip with every interpolation filter and model update.</summary>
    /// <param name="blocks">The source of the macroblocks.</param>
    /// <param name="writer">The writer.</param>
    /// <returns>The pictures.</returns>
    private static List<byte[]> WidePictures(Vp6BuiltMacroblocks blocks, Vp6TestPictureWriter writer)
    {
        const int Count = WideColumns * ShortRows;
        var key = new Vp6TestPictureOptions
        {
            Columns = WideColumns,
            Rows = ShortRows,
            FilterMode = Automatic,
            Variance = Variance,
            VectorLength = VectorLength,
            FilterSet = FilterSet,
            Quantizer = FineQuantizer,
            CoefficientUpdates = Vp6TestModelUpdates.AllCoefficients,
        };
        var inter = new Vp6TestPictureOptions { IsKey = false, UsesLoopFilter = true, Quantizer = MiddleQuantizer };
        var bicubic = new Vp6TestPictureOptions
        {
            IsKey = false,
            RefreshesGolden = true,
            UpdatesFilter = true,
            FilterMode = Bicubic,
            FilterSet = OtherFilterSet,
            Quantizer = CoarseQuantizer,
            CoefficientUpdates = Vp6TestModelUpdates.AlternateCoefficients,
        };
        return
        [
            writer.Write(key, blocks.Intra(Count, false)),
            writer.Write(inter with { ModeUpdates = Vp6TestModelUpdates.PredefinedAndChangedModes, VectorUpdates = Vp6TestModelUpdates.AllVectors }, blocks.Inter(Count, false)),
            writer.Write(bicubic, blocks.Inter(Count, false)),
            writer.Write(inter with { UpdatesFilter = true, FilterMode = 0, Quantizer = HighQuantizer }, blocks.Inter(Count, false)),
            writer.Write(inter with { UsesLoopFilter = false, Quantizer = LowQuantizer }, blocks.Inter(Count, false)),
            writer.Write(inter with { Quantizer = FineQuantizer }, blocks.Inter(Count, false)),
        ];
    }

    /// <summary>Builds the alpha pictures of the alpha clip, which have their own models and golden picture.</summary>
    /// <returns>The pictures.</returns>
    private static List<byte[]> AlphaPlanePictures()
    {
        const int Count = WideColumns * ShortRows;
        var blocks = new Vp6BuiltMacroblocks(new(AlphaSeed), false);
        var writer = new Vp6TestPictureWriter(true);
        var key = new Vp6TestPictureOptions { Columns = WideColumns, Rows = ShortRows, Quantizer = MiddleQuantizer };
        var inter = new Vp6TestPictureOptions { IsKey = false, Quantizer = FineQuantizer };
        return
        [
            writer.Write(key, blocks.Intra(Count, false)),
            writer.Write(inter, blocks.Inter(Count, false)),
            writer.Write(inter with { RefreshesGolden = true, UsesLoopFilter = true }, blocks.Inter(Count, false)),
            writer.Write(inter, blocks.Inter(Count, false)),
            writer.Write(inter with { UsesLoopFilter = true, Quantizer = CoarseQuantizer }, blocks.Inter(Count, false)),
            writer.Write(inter, blocks.Inter(Count, false)),
        ];
    }
}
