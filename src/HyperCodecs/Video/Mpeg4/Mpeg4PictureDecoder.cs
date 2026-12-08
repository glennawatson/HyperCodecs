// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using HyperCodecs.Bits;

namespace HyperCodecs.Video.Mpeg4;

/// <summary>Decodes the macroblocks of one picture, video packet by video packet.</summary>
internal sealed class Mpeg4PictureDecoder
{
    /// <summary>The distance in the per macroblock tables from the last macroblock of a row to the first of the next, which the tables separate with a spare column.</summary>
    private const int NextRowStep = 2;

    /// <summary>The reader of partitioned video packets, created when a picture first needs it.</summary>
    private Mpeg4PartitionReader? _partitions;

    /// <summary>Decodes the macroblocks of a picture.</summary>
    /// <param name="bits">The reader after the picture header.</param>
    /// <param name="context">The picture state, with its header and pictures set.</param>
    /// <param name="cancellationToken">The token that cancels the decode.</param>
    /// <exception cref="InvalidDataException">The picture is not valid.</exception>
    /// <exception cref="NotSupportedException">The picture combines partitioning with interlacing.</exception>
    internal void Decode(scoped ref MostSignificantBitReader bits, Mpeg4PictureContext context, CancellationToken cancellationToken)
    {
        var layer = context.Layer;
        if (context.IsPartitioned && !layer.IsProgressive)
        {
            throw new NotSupportedException("Data partitioning of interlaced MPEG-4 pictures is not supported.");
        }

        context.Column = 0;
        context.Row = 0;
        context.Intra.Reset();
        context.SetQuantiser(context.Header.Quantiser);
        ReadSlice(ref bits, context, cancellationToken);
        while (context.Row < layer.MacroblockRows)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Mpeg4VideoPacket.ReadHeader(ref bits, context);
            context.Intra.ClearBefore(context.Column, context.Row);
            context.Macroblock.LastVectors[0] = default;
            context.Macroblock.LastVectors[Mpeg4Constants.Fields] = default;
            ReadSlice(ref bits, context, cancellationToken);
        }
    }

    /// <summary>Reads one macroblock and forms its samples.</summary>
    /// <param name="bits">The reader.</param>
    /// <param name="context">The picture state, positioned at the macroblock.</param>
    /// <exception cref="InvalidDataException">The macroblock is not valid.</exception>
    private static void ReadMacroblock(scoped ref MostSignificantBitReader bits, Mpeg4PictureContext context)
    {
        context.Macroblock.Reset();
        var type = context.Header.Type;
        if (type == Mpeg4PictureType.Intra)
        {
            Mpeg4IntraReader.Read(ref bits, context);
        }
        else if (type == Mpeg4PictureType.Bidirectional)
        {
            Mpeg4BidirectionalReader.Read(ref bits, context);
        }
        else
        {
            Mpeg4PredictedReader.Read(ref bits, context);
        }

        if (bits.IsOverrun)
        {
            throw new InvalidDataException("An MPEG-4 macroblock is truncated.");
        }

        Mpeg4MacroblockOutput.Complete(context);
    }

    /// <summary>Tells whether the macroblock that was read is the last of its video packet.</summary>
    /// <param name="bits">The reader after the macroblock.</param>
    /// <param name="context">The picture state.</param>
    /// <returns><see langword="true"/> when a resynchronisation marker follows.</returns>
    private static bool EndsPacket(scoped ref MostSignificantBitReader bits, Mpeg4PictureContext context)
    {
        var next = Mpeg4VideoPacket.Find(ref bits, context);
        if (next == 0)
        {
            return false;
        }

        var layer = context.Layer;
        if ((context.Row * layer.MacroblockColumns) + context.Column + 1 >= next || !context.IsBidirectional)
        {
            return true;
        }

        // A marker before a macroblock that the next anchor skipped could also belong after that macroblock.
        var anchor = context.RequiredNext;
        var step = context.Column + 1 == layer.MacroblockColumns ? NextRowStep : 1;
        return ((Mpeg4MacroblockFlags)anchor.Flags[anchor.MacroblockIndex(context.Column, context.Row) + step] & Mpeg4MacroblockFlags.Skipped) == 0;
    }

    /// <summary>Moves the position to the next macroblock.</summary>
    /// <param name="context">The picture state.</param>
    private static void Advance(Mpeg4PictureContext context)
    {
        context.Column++;
        if (context.Column < context.Layer.MacroblockColumns)
        {
            return;
        }

        context.Column = 0;
        context.Row++;
    }

    /// <summary>Reads the macroblocks of one video packet.</summary>
    /// <param name="bits">The reader at the start of the packet's data.</param>
    /// <param name="context">The picture state, positioned at the packet's first macroblock.</param>
    /// <param name="cancellationToken">The token that cancels the decode.</param>
    private void ReadSlice(scoped ref MostSignificantBitReader bits, Mpeg4PictureContext context, CancellationToken cancellationToken)
    {
        context.Packet = new(context.Column, context.Row, true);
        if (context.IsPartitioned)
        {
            ReadPartitionedSlice(ref bits, context, cancellationToken);
            return;
        }

        var layer = context.Layer;
        for (; context.Row < layer.MacroblockRows; context.Row++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            for (; context.Column < layer.MacroblockColumns; context.Column++)
            {
                context.UpdatePacketRow();
                ReadMacroblock(ref bits, context);
                if (!EndsPacket(ref bits, context))
                {
                    continue;
                }

                Advance(context);
                return;
            }

            context.Column = 0;
        }
    }

    /// <summary>Reads the macroblocks of one video packet that has its data in partitions.</summary>
    /// <param name="bits">The reader at the start of the first partition.</param>
    /// <param name="context">The picture state, positioned at the packet's first macroblock.</param>
    /// <param name="cancellationToken">The token that cancels the decode.</param>
    /// <exception cref="InvalidDataException">The packet is not valid.</exception>
    private void ReadPartitionedSlice(scoped ref MostSignificantBitReader bits, Mpeg4PictureContext context, CancellationToken cancellationToken)
    {
        var layer = context.Layer;
        var partitions = _partitions ??= new(layer.MacroblockColumns * layer.MacroblockRows);
        var start = context.Packet;
        var quantiser = context.Quantiser;
        var count = partitions.ReadHeaders(ref bits, context);
        context.Column = start.Column;
        context.Row = start.Row;
        context.SetQuantiser(quantiser);
        context.Packet = start;
        for (var index = 0; index < count; index++)
        {
            cancellationToken.ThrowIfCancellationRequested();
            context.UpdatePacketRow();
            partitions.ReadMacroblock(ref bits, context);
            if (bits.IsOverrun)
            {
                throw new InvalidDataException("An MPEG-4 partitioned video packet is truncated.");
            }

            Advance(context);
        }

        if (context.Row >= layer.MacroblockRows || Mpeg4VideoPacket.Find(ref bits, context) != 0)
        {
            return;
        }

        throw new InvalidDataException("An MPEG-4 partitioned video packet does not end at a resynchronisation marker.");
    }
}
