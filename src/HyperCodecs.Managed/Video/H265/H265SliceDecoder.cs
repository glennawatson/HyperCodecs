// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H265;

/// <summary>Decodes the coding tree units of one slice segment (7.3.8.1), handling tiles, wavefront rows and the CABAC state that carries between them (9.3.1 and 9.3.2).</summary>
internal static class H265SliceDecoder
{
    /// <summary>The bits in a byte.</summary>
    private const int ByteBits = 8;

    /// <summary>The distance back to the unit that, when it is in another tile, shows a unit is the second of its row in its tile.</summary>
    private const int TwoBack = 2;

    /// <summary>Decodes a slice segment into the picture of the context.</summary>
    /// <param name="rawByteSequencePayload">The payload of the slice segment NAL unit, without its header and emulation prevention bytes.</param>
    /// <param name="context">The slice context, with its header and reference lists set.</param>
    /// <exception cref="InvalidDataException">The slice data is damaged or cut short.</exception>
    internal static void Decode(ReadOnlySpan<byte> rawByteSequencePayload, H265SliceContext context)
    {
        var header = context.Header;
        var segment = header.Segment;
        var layout = context.Layout;
        var initializationType = H265CabacContexts.InitializationTypeOf(header.SliceType, header.References.CabacInitialization);
        BeginSegment(context);
        var engine = new CabacEngine(rawByteSequencePayload, (long)segment.DataOffset * ByteBits, context.Contexts);
        var tileScanAddress = layout.RasterScanToTileScan[segment.Address];
        var atSegmentStart = true;
        while (true)
        {
            var rasterAddress = layout.TileScanToRasterScan[tileScanAddress];
            context.Picture.SliceOfCodingTreeBlock[rasterAddress] = context.SliceAddressRasterScan;
            context.Picture.HeaderOfCodingTreeBlock[rasterAddress] = header;
            context.Picture.ReferencesIndexOfCodingTreeBlock[rasterAddress] = context.SliceIndex;
            PrepareContexts(context, tileScanAddress, rasterAddress, atSegmentStart, initializationType);
            atSegmentStart = false;
            DecodeCodingTreeUnit(ref engine, context, rasterAddress);
            if (engine.IsOverrun)
            {
                throw new InvalidDataException("An H.265 slice is cut short.");
            }

            H265LoopFilter.CodingTreeBlockDecoded(context, rasterAddress);
            StoreWavefront(context, tileScanAddress, rasterAddress);
            var end = engine.DecodeTerminate() == 1;
            tileScanAddress++;
            if (end || tileScanAddress >= layout.CodingTreeBlockCount)
            {
                break;
            }

            if (!StartsSubset(context, tileScanAddress, layout.TileScanToRasterScan[tileScanAddress]))
            {
                continue;
            }

            _ = engine.DecodeTerminate();
            engine.Restart((engine.BitPosition + ByteBits - 1) & ~(long)(ByteBits - 1));
        }

        StoreDependent(context);
    }

    /// <summary>Saves the context variables at the end of a slice segment for a dependent segment to continue from.</summary>
    /// <param name="context">The slice context.</param>
    private static void StoreDependent(H265SliceContext context)
    {
        if (!context.PictureParameterSet.Flags.DependentSlices)
        {
            return;
        }

        context.Contexts.CopyTo(context.DependentContexts, 0);
        context.StatisticCoefficient.CopyTo(context.DependentStatisticCoefficient, 0);
    }

    /// <summary>Sets up the state a new slice segment starts from.</summary>
    /// <param name="context">The slice context.</param>
    private static void BeginSegment(H265SliceContext context)
    {
        var segment = context.Header.Segment;
        if (segment.Dependent)
        {
            return;
        }

        context.SliceAddressRasterScan = segment.Address;
        context.CodingUnitQuantiserOffsetChromaBlue = 0;
        context.CodingUnitQuantiserOffsetChromaRed = 0;
        context.PredictedQuantiserLuma = context.Header.Quantization.SliceQuantiser;
        context.QuantiserLuma = context.Header.Quantization.SliceQuantiser;
        context.CodingUnitQuantiserDeltaValue = 0;
        context.LastQuantiserLuma = context.Header.Quantization.SliceQuantiser;
    }

    /// <summary>Reads one coding tree unit: its sample adaptive offset parameters, then its coding quadtree.</summary>
    /// <param name="engine">The arithmetic decoder.</param>
    /// <param name="context">The slice context.</param>
    /// <param name="rasterAddress">The raster scan address of the unit.</param>
    private static void DecodeCodingTreeUnit(ref CabacEngine engine, H265SliceContext context, int rasterAddress)
    {
        var layout = context.Layout;
        var header = context.Header;
        if (header.SampleAdaptiveOffsetLuma || header.SampleAdaptiveOffsetChroma)
        {
            H265SampleAdaptiveOffsetReader.Read(ref engine, context, rasterAddress);
        }
        else
        {
            H265SampleAdaptiveOffsetReader.Clear(context, rasterAddress);
        }

        var x = (rasterAddress % layout.WidthInCodingTreeBlocks) << layout.CodingTreeBlockLog2;
        var y = (rasterAddress / layout.WidthInCodingTreeBlocks) << layout.CodingTreeBlockLog2;
        H265CodingTree.Decode(ref engine, context, x, y, layout.CodingTreeBlockLog2, 0);
    }

    /// <summary>Sets the context variables for a coding tree unit when it starts a segment, a tile or a wavefront row (9.3.2.1).</summary>
    /// <param name="context">The slice context.</param>
    /// <param name="tileScanAddress">The tile scan address of the unit.</param>
    /// <param name="rasterAddress">The raster scan address of the unit.</param>
    /// <param name="atSegmentStart">Whether the unit is the first of its slice segment.</param>
    /// <param name="initializationType">The initialisation type of the slice.</param>
    private static void PrepareContexts(H265SliceContext context, int tileScanAddress, int rasterAddress, bool atSegmentStart, int initializationType)
    {
        var layout = context.Layout;
        var firstInTile = tileScanAddress == 0 || layout.TileIdentifierByTileScan[tileScanAddress] != layout.TileIdentifierByTileScan[tileScanAddress - 1];
        var rowStart = context.PictureParameterSet.Flags.EntropyCodingSync && StartsRow(layout, rasterAddress);
        var sliceQuantizer = context.Header.Quantization.SliceQuantiser;
        if (firstInTile)
        {
            Initialize(context, initializationType);
            context.LastQuantiserLuma = sliceQuantizer;
        }
        else if (rowStart)
        {
            SynchronizeRow(context, rasterAddress, initializationType);
            context.LastQuantiserLuma = sliceQuantizer;
        }
        else if (atSegmentStart && context.Header.Segment.Dependent)
        {
            context.DependentContexts.CopyTo(context.Contexts, 0);
            context.DependentStatisticCoefficient.CopyTo(context.StatisticCoefficient, 0);
        }
        else if (atSegmentStart)
        {
            Initialize(context, initializationType);
        }
    }

    /// <summary>Initialises the context variables and Rice states from the slice settings.</summary>
    /// <param name="context">The slice context.</param>
    /// <param name="initializationType">The initialisation type.</param>
    private static void Initialize(H265SliceContext context, int initializationType)
    {
        H265CabacContexts.Initialize(context.Contexts, initializationType, context.Header.Quantization.SliceQuantiser);
        Array.Clear(context.StatisticCoefficient);
    }

    /// <summary>Takes the context variables saved after the second unit of the row above, when the unit above and to the right is available, otherwise initialises them.</summary>
    /// <param name="context">The slice context.</param>
    /// <param name="rasterAddress">The raster scan address of the unit.</param>
    /// <param name="initializationType">The initialisation type.</param>
    private static void SynchronizeRow(H265SliceContext context, int rasterAddress, int initializationType)
    {
        var layout = context.Layout;
        var codingTreeBlockSize = 1 << layout.CodingTreeBlockLog2;
        var x = (rasterAddress % layout.WidthInCodingTreeBlocks) << layout.CodingTreeBlockLog2;
        var y = (rasterAddress / layout.WidthInCodingTreeBlocks) << layout.CodingTreeBlockLog2;
        if (H265Availability.IsAvailable(context, x, y, x + codingTreeBlockSize, y - codingTreeBlockSize))
        {
            context.WavefrontParallelProcessingContexts.CopyTo(context.Contexts, 0);
            context.WavefrontParallelProcessingStatisticCoefficient.CopyTo(context.StatisticCoefficient, 0);
        }
        else
        {
            Initialize(context, initializationType);
        }
    }

    /// <summary>Saves the context variables after the second unit of a tile row, for the row below to start from.</summary>
    /// <param name="context">The slice context.</param>
    /// <param name="tileScanAddress">The tile scan address of the unit just read.</param>
    /// <param name="rasterAddress">The raster scan address of the unit just read.</param>
    private static void StoreWavefront(H265SliceContext context, int tileScanAddress, int rasterAddress)
    {
        if (!context.PictureParameterSet.Flags.EntropyCodingSync)
        {
            return;
        }

        var layout = context.Layout;
        var second = (rasterAddress % layout.WidthInCodingTreeBlocks) == 1
            || (rasterAddress > 1 && layout.TileIdentifierByTileScan[tileScanAddress] != layout.TileIdentifierByRasterScan[rasterAddress - TwoBack]);
        if (!second)
        {
            return;
        }

        context.Contexts.CopyTo(context.WavefrontParallelProcessingContexts, 0);
        context.StatisticCoefficient.CopyTo(context.WavefrontParallelProcessingStatisticCoefficient, 0);
    }

    /// <summary>Tells whether a unit is the first of a row of units in its tile.</summary>
    /// <param name="layout">The picture layout.</param>
    /// <param name="rasterAddress">The raster scan address of the unit.</param>
    /// <returns><see langword="true"/> when the unit starts a row.</returns>
    private static bool StartsRow(H265PictureLayout layout, int rasterAddress) =>
        (rasterAddress % layout.WidthInCodingTreeBlocks) == 0 || layout.TileIdentifierByRasterScan[rasterAddress] != layout.TileIdentifierByRasterScan[rasterAddress - 1];

    /// <summary>Tells whether the unit about to be read starts a new subset of slice data, which a bit and byte alignment precede.</summary>
    /// <param name="context">The slice context.</param>
    /// <param name="tileScanAddress">The tile scan address of the next unit.</param>
    /// <param name="rasterAddress">The raster scan address of the next unit.</param>
    /// <returns><see langword="true"/> when a new subset starts.</returns>
    private static bool StartsSubset(H265SliceContext context, int tileScanAddress, int rasterAddress)
    {
        var layout = context.Layout;
        var newTile = context.PictureParameterSet.Tiles.Enabled && layout.TileIdentifierByTileScan[tileScanAddress] != layout.TileIdentifierByTileScan[tileScanAddress - 1];
        var newRow = context.PictureParameterSet.Flags.EntropyCodingSync && StartsRow(layout, rasterAddress);
        return newTile || newRow;
    }
}
