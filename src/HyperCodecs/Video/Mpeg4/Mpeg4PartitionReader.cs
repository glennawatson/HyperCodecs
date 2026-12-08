// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;
using HyperCodecs.Video.H263;

namespace HyperCodecs.Video.Mpeg4;

/// <summary>
/// Reads a video packet that splits its macroblock data into partitions (ISO/IEC 14496-2 section 6.3.5.2): the headers and
/// constant coefficients or motion first, then the rest of the macroblock syntax, then the coefficients of every block.
/// </summary>
internal sealed class Mpeg4PartitionReader
{
    /// <summary>The marker that ends the first partition of an intra picture.</summary>
    private const int ConstantMarker = 0x6B001;

    /// <summary>The number of bits of <see cref="ConstantMarker"/>.</summary>
    private const int ConstantMarkerBits = 19;

    /// <summary>The marker that ends the first partition of a predicted picture.</summary>
    private const int MotionMarker = 0x1F001;

    /// <summary>The number of bits of <see cref="MotionMarker"/>.</summary>
    private const int MotionMarkerBits = 17;

    /// <summary>The number of bits of the stuffing code in an intra picture's first partition.</summary>
    private const int IntraStuffingBits = 9;

    /// <summary>The number of bits of the stuffing code in a predicted picture's first partition.</summary>
    private const int PredictedStuffingBits = 10;

    /// <summary>The bit of the macroblock flags that says the macroblock is intra coded.</summary>
    private const byte IntraFlag = 1;

    /// <summary>The bit of the macroblock flags that says the macroblock predicts its coefficients.</summary>
    private const byte PredictsFlag = 2;

    /// <summary>The bit of the macroblock flags that says the macroblock was skipped.</summary>
    private const byte SkippedFlag = 4;

    /// <summary>The bit of the macroblock flags that says the macroblock has a quantiser change.</summary>
    private const byte QuantiserFlag = 8;

    /// <summary>The bit of the macroblock flags that says the macroblock has four vectors.</summary>
    private const byte FourVectorsFlag = 16;

    /// <summary>The bit of the macroblock flags that says the macroblock uses global motion.</summary>
    private const byte GlobalFlag = 32;

    /// <summary>The symbol of the macroblock type code that stuffs the bitstream.</summary>
    private const int IntraStuffing = 8;

    /// <summary>The first symbol of the intra picture macroblock type code that has a quantiser change.</summary>
    private const int FirstIntraWithQuantiser = 4;

    /// <summary>The symbol of the predicted macroblock type code that stuffs the bitstream.</summary>
    private const int PredictedStuffing = 20;

    /// <summary>The group of the macroblock types that have a quantiser change but no intra coding.</summary>
    private const int InterWithQuantiserGroup = 1;

    /// <summary>The group of the macroblock type with a vector for each luminance block.</summary>
    private const int FourVectorsGroup = 2;

    /// <summary>The group of the first intra macroblock type.</summary>
    private const int IntraGroup = 3;

    /// <summary>The group of the intra macroblock type with a quantiser change.</summary>
    private const int IntraWithQuantiserGroup = 4;

    /// <summary>The number of bits a macroblock type symbol uses for its chroma pattern.</summary>
    private const int GroupShift = 2;

    /// <summary>The kind of each macroblock of the packet.</summary>
    private readonly byte[] _flags;

    /// <summary>The coded block pattern of each macroblock of the packet.</summary>
    private readonly byte[] _patterns;

    /// <summary>The quantiser of each macroblock of the packet.</summary>
    private readonly byte[] _quantisers;

    /// <summary>The prediction direction of the constant coefficient of each block, six bits for each macroblock.</summary>
    private readonly byte[] _directions;

    /// <summary>Initializes a new instance of the <see cref="Mpeg4PartitionReader"/> class.</summary>
    /// <param name="macroblockCount">The number of macroblocks of a picture.</param>
    internal Mpeg4PartitionReader(int macroblockCount)
    {
        _flags = new byte[macroblockCount];
        _patterns = new byte[macroblockCount];
        _quantisers = new byte[macroblockCount];
        _directions = new byte[macroblockCount];
    }

    /// <summary>Reads the first two partitions of the packet that starts at the context's position.</summary>
    /// <param name="bits">The reader at the start of the first partition.</param>
    /// <param name="context">The picture state; its position is where the packet starts and is left at the last macroblock read.</param>
    /// <returns>The number of macroblocks in the packet.</returns>
    /// <exception cref="InvalidDataException">The partitions are not valid.</exception>
    internal int ReadHeaders(scoped ref MostSignificantBitReader bits, Mpeg4PictureContext context)
    {
        var layer = context.Layer;
        var first = (context.Packet.Row * layer.MacroblockColumns) + context.Packet.Column;
        var count = ReadFirstPartition(ref bits, context);
        if (count <= 0 || first + count > layer.MacroblockColumns * layer.MacroblockRows)
        {
            throw new InvalidDataException("An MPEG-4 partitioned video packet has no valid macroblock count.");
        }

        SkipMarker(ref bits, context.Header.Type == Mpeg4PictureType.Intra);
        context.Column = context.Packet.Column;
        context.Row = context.Packet.Row;
        ReadSecondPartition(ref bits, context, count);
        return count;
    }

    /// <summary>Reads the coefficients of the macroblock at the context's position and forms its samples.</summary>
    /// <param name="bits">The reader.</param>
    /// <param name="context">The picture state, positioned at the macroblock.</param>
    /// <exception cref="InvalidDataException">A block is not valid.</exception>
    internal void ReadMacroblock(scoped ref MostSignificantBitReader bits, Mpeg4PictureContext context)
    {
        var index = (context.Row * context.Layer.MacroblockColumns) + context.Column;
        var macroblock = context.Macroblock;
        macroblock.Reset();
        context.SetQuantiser(_quantisers[index]);
        Describe(context, index);
        var pattern = _patterns[index];
        for (var block = 0; block < Mpeg4Constants.BlocksPerMacroblock; block++)
        {
            var coded = (pattern & (1 << (Mpeg4Constants.BlocksPerMacroblock - 1 - block))) != 0;
            if (macroblock.IsIntra)
            {
                Mpeg4MacroblockTexture.ReadIntraBlock(ref bits, context, block, coded, true, true);
            }
            else if (coded && !macroblock.IsSkipped)
            {
                Mpeg4MacroblockTexture.ReadInterBlock(ref bits, context, block);
            }
        }

        Mpeg4MacroblockOutput.Complete(context);
    }

    /// <summary>Reads the two bytes of stuffing codes and the marker that end the first partition.</summary>
    /// <param name="bits">The reader.</param>
    /// <param name="intra">Whether the picture is an intra picture.</param>
    /// <exception cref="InvalidDataException">The marker is missing.</exception>
    private static void SkipMarker(scoped ref MostSignificantBitReader bits, bool intra)
    {
        var stuffing = intra ? IntraStuffingBits : PredictedStuffingBits;
        while (bits.Peek(stuffing) == 1)
        {
            bits.Skip(stuffing);
        }

        var marker = intra ? ConstantMarker : MotionMarker;
        if (bits.Read(intra ? ConstantMarkerBits : MotionMarkerBits) != marker)
        {
            throw new InvalidDataException("An MPEG-4 partitioned video packet is missing the marker after its first partition.");
        }
    }

    /// <summary>Reads the constant coefficient of a block and returns the direction it predicted from.</summary>
    /// <param name="bits">The reader.</param>
    /// <param name="context">The picture state.</param>
    /// <param name="block">The block number.</param>
    /// <returns><see langword="true"/> when the constant coefficient was predicted from the block above.</returns>
    private static bool ReadConstant(scoped ref MostSignificantBitReader bits, Mpeg4PictureContext context, int block)
    {
        var difference = Mpeg4BlockReader.ReadConstantDifference(ref bits, block < Mpeg4Constants.LuminanceBlocks);
        var predicted = Mpeg4IntraPrediction.PredictConstant(context, block, out var fromAbove);
        _ = Mpeg4IntraPrediction.ApplyConstant(context, block, predicted, difference);
        return fromAbove;
    }

    /// <summary>Reads the vectors of an inter macroblock into the picture's tables.</summary>
    /// <param name="bits">The reader.</param>
    /// <param name="context">The picture state.</param>
    /// <param name="hasFour">Whether the macroblock has a vector for each luminance block.</param>
    /// <param name="usesGlobal">Whether the macroblock follows the global motion.</param>
    private static void ReadVectors(scoped ref MostSignificantBitReader bits, Mpeg4PictureContext context, bool hasFour, bool usesGlobal)
    {
        var code = context.Header.ForwardCode;
        if (!hasFour)
        {
            var predicted = Mpeg4MotionVectors.Predict(context.Current, context.Column, context.Row, 0, context.Packet);
            var vector = usesGlobal
                ? Mpeg4SpriteVectors.Compute(context.Global.Sprite, context.Column, context.Row, code, context.Layer.QuarterPixel)
                : new(Mpeg4MotionVectors.ReadComponent(ref bits, predicted.X, code), Mpeg4MotionVectors.ReadComponent(ref bits, predicted.Y, code));
            for (var block = 0; block < Mpeg4Constants.LuminanceBlocks; block++)
            {
                Mpeg4MacroblockOutput.StoreBlock(context, block, vector);
            }

            return;
        }

        for (var block = 0; block < Mpeg4Constants.LuminanceBlocks; block++)
        {
            var predicted = Mpeg4MotionVectors.Predict(context.Current, context.Column, context.Row, block, context.Packet);
            var x = Mpeg4MotionVectors.ReadComponent(ref bits, predicted.X, code);
            var y = Mpeg4MotionVectors.ReadComponent(ref bits, predicted.Y, code);
            Mpeg4MacroblockOutput.StoreBlock(context, block, new(x, y));
        }
    }

    /// <summary>Reads the six constant coefficients of an intra macroblock.</summary>
    /// <param name="bits">The reader.</param>
    /// <param name="context">The picture state.</param>
    /// <returns>A bit for each block, first block in bit 5, that says whether it predicted from above.</returns>
    private static int ReadConstants(scoped ref MostSignificantBitReader bits, Mpeg4PictureContext context)
    {
        var directions = 0;
        for (var block = 0; block < Mpeg4Constants.BlocksPerMacroblock; block++)
        {
            directions = (directions << 1) | (ReadConstant(ref bits, context, block) ? 1 : 0);
        }

        return directions;
    }

    /// <summary>Fills the macroblock with what the first two partitions held.</summary>
    /// <param name="context">The picture state.</param>
    /// <param name="index">The macroblock number in the picture.</param>
    private void Describe(Mpeg4PictureContext context, int index)
    {
        var macroblock = context.Macroblock;
        var flags = _flags[index];
        macroblock.CodedBlocks = _patterns[index];
        if ((flags & IntraFlag) != 0)
        {
            macroblock.IsIntra = true;
            macroblock.PredictsCoefficients = (flags & PredictsFlag) != 0;
            macroblock.PredictionDirections = _directions[index];
            return;
        }

        macroblock.UsesForward = true;
        macroblock.IsSkipped = (flags & SkippedFlag) != 0;
        macroblock.PredictionType = (flags & FourVectorsFlag) != 0 ? Mpeg4PredictionType.FourVectors : Mpeg4PredictionType.Frame;
        macroblock.PredictionType = (flags & GlobalFlag) != 0 ? Mpeg4PredictionType.GlobalMotion : macroblock.PredictionType;
        var picture = context.Current;
        var blocks = macroblock.PredictionType == Mpeg4PredictionType.FourVectors ? Mpeg4Constants.LuminanceBlocks : 1;
        for (var block = 0; block < blocks; block++)
        {
            var tableIndex = picture.BlockIndex((context.Column * Mpeg4Constants.LuminanceBlocksAcross) + (block & 1), (context.Row * Mpeg4Constants.LuminanceBlocksAcross) + (block >> 1));
            macroblock.Vectors[block] = new(picture.VectorX[tableIndex], picture.VectorY[tableIndex]);
        }
    }

    /// <summary>Reads the first partition: the macroblock types, and the constant coefficients or the motion.</summary>
    /// <param name="bits">The reader.</param>
    /// <param name="context">The picture state, positioned at the first macroblock of the packet.</param>
    /// <returns>The number of macroblocks read.</returns>
    /// <exception cref="InvalidDataException">The partition is not valid.</exception>
    private int ReadFirstPartition(scoped ref MostSignificantBitReader bits, Mpeg4PictureContext context)
    {
        var layer = context.Layer;
        var intra = context.Header.Type == Mpeg4PictureType.Intra;
        var count = 0;
        for (; context.Row < layer.MacroblockRows; context.Row++)
        {
            for (; context.Column < layer.MacroblockColumns; context.Column++)
            {
                context.UpdatePacketRow();
                var index = (context.Row * layer.MacroblockColumns) + context.Column;
                count++;
                var finished = intra ? !ReadIntraHeader(ref bits, context, index) : !ReadPredictedHeader(ref bits, context, index);
                if (finished)
                {
                    return count - 1;
                }
            }

            context.Column = 0;
        }

        return count;
    }

    /// <summary>Reads the first partition entry of a macroblock of an intra picture.</summary>
    /// <param name="bits">The reader.</param>
    /// <param name="context">The picture state.</param>
    /// <param name="index">The macroblock number in the picture.</param>
    /// <returns><see langword="false"/> when the marker that ends the partition was found instead of a macroblock.</returns>
    /// <exception cref="InvalidDataException">The entry is not valid.</exception>
    private bool ReadIntraHeader(scoped ref MostSignificantBitReader bits, Mpeg4PictureContext context, int index)
    {
        int type;
        do
        {
            if (bits.Peek(ConstantMarkerBits) == ConstantMarker)
            {
                return false;
            }

            type = H263PictureCodes.IntraBlocks.Decode(ref bits);
            if (type < 0)
            {
                throw new InvalidDataException("An MPEG-4 partitioned intra macroblock has an invalid type code.");
            }
        }
        while (type == IntraStuffing);

        _patterns[index] = (byte)(type & H263PictureCodes.ChromaMask);
        _flags[index] = IntraFlag;
        if (type >= FirstIntraWithQuantiser)
        {
            Mpeg4IntraReader.ChangeQuantiser(ref bits, context);
        }

        _quantisers[index] = (byte)context.Quantiser;
        _directions[index] = (byte)ReadConstants(ref bits, context);
        context.Current.Flags[context.Current.MacroblockIndex(context.Column, context.Row)] = (byte)Mpeg4MacroblockFlags.Intra;
        return true;
    }

    /// <summary>Reads the first partition entry of a macroblock of a predicted picture.</summary>
    /// <param name="bits">The reader.</param>
    /// <param name="context">The picture state.</param>
    /// <param name="index">The macroblock number in the picture.</param>
    /// <returns><see langword="false"/> when the marker that ends the partition was found instead of a macroblock.</returns>
    /// <exception cref="InvalidDataException">The entry is not valid.</exception>
    private bool ReadPredictedHeader(scoped ref MostSignificantBitReader bits, Mpeg4PictureContext context, int index)
    {
        while (true)
        {
            var prefix = bits.Peek(MotionMarkerBits);
            if (prefix == MotionMarker)
            {
                return false;
            }

            bits.Skip(1);
            if ((prefix & (1 << (MotionMarkerBits - 1))) != 0)
            {
                ReadSkippedEntry(context, index);
                return true;
            }

            var type = H263PictureCodes.PredictedBlocks.Decode(ref bits);
            if (type is < 0 or > PredictedStuffing)
            {
                throw new InvalidDataException("An MPEG-4 partitioned predicted macroblock has an invalid type code.");
            }

            if (type == PredictedStuffing)
            {
                continue;
            }

            ReadPredictedEntry(ref bits, context, index, type);
            return true;
        }
    }

    /// <summary>Records a macroblock that is not coded.</summary>
    /// <param name="context">The picture state.</param>
    /// <param name="index">The macroblock number in the picture.</param>
    private void ReadSkippedEntry(Mpeg4PictureContext context, int index)
    {
        var usesGlobal = context.UsesGlobalMotion;
        _flags[index] = (byte)(SkippedFlag | (usesGlobal ? GlobalFlag : 0));
        _patterns[index] = 0;
        var vector = usesGlobal ? Mpeg4SpriteVectors.Compute(context.Global.Sprite, context.Column, context.Row, context.Header.ForwardCode, context.Layer.QuarterPixel) : default;
        for (var block = 0; block < Mpeg4Constants.LuminanceBlocks; block++)
        {
            Mpeg4MacroblockOutput.StoreBlock(context, block, vector);
        }

        context.Intra.ClearMacroblock(context.Column, context.Row);
        context.Current.Flags[context.Current.MacroblockIndex(context.Column, context.Row)] = (byte)(usesGlobal ? Mpeg4MacroblockFlags.None : Mpeg4MacroblockFlags.Skipped);
    }

    /// <summary>Reads the rest of the first partition entry of a coded macroblock of a predicted picture.</summary>
    /// <param name="bits">The reader after the macroblock type.</param>
    /// <param name="context">The picture state.</param>
    /// <param name="index">The macroblock number in the picture.</param>
    /// <param name="type">The macroblock type symbol.</param>
    private void ReadPredictedEntry(scoped ref MostSignificantBitReader bits, Mpeg4PictureContext context, int index, int type)
    {
        var group = type >> GroupShift;
        var quantiser = group is InterWithQuantiserGroup or IntraWithQuantiserGroup ? QuantiserFlag : 0;
        _patterns[index] = (byte)(type & H263PictureCodes.ChromaMask);
        if (group >= IntraGroup)
        {
            _flags[index] = (byte)(IntraFlag | quantiser);
            for (var block = 0; block < Mpeg4Constants.LuminanceBlocks; block++)
            {
                Mpeg4MacroblockOutput.StoreBlock(context, block, default);
            }

            context.Current.Flags[context.Current.MacroblockIndex(context.Column, context.Row)] = (byte)Mpeg4MacroblockFlags.Intra;
            return;
        }

        context.Intra.ClearMacroblock(context.Column, context.Row);
        var hasFour = group == FourVectorsGroup;
        var usesGlobal = !hasFour && context.UsesGlobalMotion && bits.ReadBit();
        _flags[index] = (byte)(quantiser | (hasFour ? FourVectorsFlag : 0) | (usesGlobal ? GlobalFlag : 0));
        ReadVectors(ref bits, context, hasFour, usesGlobal);
        context.Current.Flags[context.Current.MacroblockIndex(context.Column, context.Row)] = (byte)(hasFour ? Mpeg4MacroblockFlags.FourVectors : Mpeg4MacroblockFlags.None);
    }

    /// <summary>Reads the second partition: the intra prediction flags, the block patterns and quantiser changes.</summary>
    /// <param name="bits">The reader.</param>
    /// <param name="context">The picture state, positioned at the first macroblock of the packet.</param>
    /// <param name="count">The number of macroblocks in the packet.</param>
    /// <exception cref="InvalidDataException">The partition is not valid.</exception>
    private void ReadSecondPartition(scoped ref MostSignificantBitReader bits, Mpeg4PictureContext context, int count)
    {
        var layer = context.Layer;
        var done = 0;
        for (; done < count; context.Row++)
        {
            for (; done < count && context.Column < layer.MacroblockColumns; context.Column++)
            {
                done++;
                context.UpdatePacketRow();
                ReadSecondEntry(ref bits, context, (context.Row * layer.MacroblockColumns) + context.Column);
            }

            context.Column = done < count ? 0 : context.Column;
        }
    }

    /// <summary>Reads the second partition entry of one macroblock.</summary>
    /// <param name="bits">The reader.</param>
    /// <param name="context">The picture state.</param>
    /// <param name="index">The macroblock number in the picture.</param>
    /// <exception cref="InvalidDataException">The entry is not valid.</exception>
    private void ReadSecondEntry(scoped ref MostSignificantBitReader bits, Mpeg4PictureContext context, int index)
    {
        var flags = _flags[index];
        if ((flags & SkippedFlag) != 0)
        {
            _quantisers[index] = (byte)context.Quantiser;
            _patterns[index] = 0;
            return;
        }

        var intra = (flags & IntraFlag) != 0;
        var predicts = intra && bits.ReadBit();
        var luma = H263PictureCodes.LumaPatterns.Decode(ref bits);
        if (luma < 0)
        {
            throw new InvalidDataException("An MPEG-4 partitioned macroblock has an invalid block pattern.");
        }

        if (context.Header.Type != Mpeg4PictureType.Intra)
        {
            ReadPredictedSecondEntry(ref bits, context, index, flags);
        }

        var pattern = intra ? luma : H263PictureCodes.LumaMask - luma;
        _patterns[index] = (byte)((pattern << H263PictureCodes.ChromaBlocks) | _patterns[index]);
        _flags[index] = (byte)(flags | (predicts ? PredictsFlag : 0));
    }

    /// <summary>Reads the parts of a second partition entry that only predicted pictures have.</summary>
    /// <param name="bits">The reader.</param>
    /// <param name="context">The picture state.</param>
    /// <param name="index">The macroblock number in the picture.</param>
    /// <param name="flags">The flags the first partition stored for the macroblock.</param>
    private void ReadPredictedSecondEntry(scoped ref MostSignificantBitReader bits, Mpeg4PictureContext context, int index, byte flags)
    {
        if ((flags & QuantiserFlag) != 0)
        {
            Mpeg4IntraReader.ChangeQuantiser(ref bits, context);
        }

        _quantisers[index] = (byte)context.Quantiser;
        if ((flags & IntraFlag) != 0)
        {
            _directions[index] = (byte)ReadConstants(ref bits, context);
        }
    }
}
