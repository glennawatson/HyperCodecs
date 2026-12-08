// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>Decodes the macroblocks of a slice (clause 7.3.4 of ITU-T H.264).</summary>
internal sealed class H264FullSliceDecoder
{
    /// <summary>The count two: a double weight, a doubling step, or a shift or distance of two.</summary>
    private const int Twice = 2;

    /// <summary>The bits that mark all four 8x8 quarters of a macroblock.</summary>
    private const int AllQuarters = 0xF;

    /// <summary>The slice group map of macroblocks to slice groups.</summary>
    private int[] _map = [];

    /// <summary>Scratch memory for the map of map units.</summary>
    private int[] _mapUnits = [];

    /// <summary>The number of macroblocks of the slice group map.</summary>
    private int _mapCount;

    /// <summary>Whether the skip flag of the bottom macroblock of the current pair was already read while looking ahead.</summary>
    private bool _bottomKnown;

    /// <summary>The skip flag the look ahead read for the bottom macroblock of the current pair.</summary>
    private bool _bottomSkipped;

    /// <summary>Gets the reader of variable length coded slice data.</summary>
    internal H264FullContextAdaptiveVariableLengthCoding ContextAdaptiveVariableLengthCoding { get; } = new();

    /// <summary>Gets the reader of arithmetic coded slice data.</summary>
    internal H264FullContextAdaptiveBinaryArithmeticCoding ContextAdaptiveBinaryArithmeticCoding { get; } = new();

    /// <summary>Decodes the macroblocks of a slice into the frame.</summary>
    /// <param name="slice">The slice, started with the entropy decoder that matches its picture parameter set.</param>
    /// <param name="data">The slice data.</param>
    /// <exception cref="InvalidDataException">The slice data is not valid.</exception>
    internal void Decode(H264FullSlice slice, H264FullSliceData data)
    {
        var groups = slice.PictureParameterSet.SliceGroups;
        _mapCount = 0;
        if (groups is not null)
        {
            _mapCount = H264FullSliceGroupMap.Build(
                slice.SequenceParameterSet,
                groups,
                slice.Header.Tail.SliceGroupChangeCycle,
                slice.FieldPicture,
                slice.MacroblockAdaptiveFrameField,
                ref _mapUnits,
                ref _map);
        }

        var first = slice.Header.FirstMacroblock * (slice.MacroblockAdaptiveFrameField ? Twice : 1);
        if (first >= slice.Picture.Count)
        {
            throw new InvalidDataException("An H.264 slice starts beyond the picture.");
        }

        if (slice.PictureParameterSet.ContextAdaptiveBinaryArithmeticCoding)
        {
            ContextAdaptiveBinaryArithmeticCoding.Begin(slice, data.RawByteSequencePayload, data.Length, data.DataBit);
            RunContextAdaptiveBinaryArithmeticCoding(slice, first);
            return;
        }

        ContextAdaptiveVariableLengthCoding.Bits.Start(data.RawByteSequencePayload, data.Length, data.DataBit);
        if (data.IsPartitioned)
        {
            ContextAdaptiveVariableLengthCoding.SetPartitions(data.PartitionB, data.PartitionC);
        }
        else
        {
            ContextAdaptiveVariableLengthCoding.ClearPartitions();
        }

        RunContextAdaptiveVariableLengthCoding(slice, first);
    }

    /// <summary>Gets a macroblock ready to read: its place, its neighbours and its field flag.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="address">The address of the macroblock.</param>
    /// <param name="field">Whether the macroblock is a field macroblock.</param>
    private static void Prepare(H264FullSlice slice, int address, bool field)
    {
        slice.Macroblock.Field = field;
        H264FullNeighbours.Start(slice, address);
    }

    /// <summary>Infers the field flag of a macroblock pair from the pairs next to it (clause 7.4.4).</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="address">The address of the top macroblock of the pair.</param>
    /// <returns>The inferred flag.</returns>
    private static bool InferField(H264FullSlice slice, int address)
    {
        var picture = slice.Picture;
        var width = slice.WidthMacroblocks;
        var pair = address >> 1;
        if (pair % width > 0 && picture.SliceNumber[(pair - 1) << 1] == slice.Number)
        {
            return picture.FieldMacroblock[(pair - 1) << 1];
        }

        if (pair >= width && picture.SliceNumber[(pair - width) << 1] == slice.Number)
        {
            return picture.FieldMacroblock[(pair - width) << 1];
        }

        return false;
    }

    /// <summary>Decodes and reconstructs one macroblock.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="address">The address of the macroblock.</param>
    /// <param name="field">Whether the macroblock is a field macroblock.</param>
    /// <param name="skipped">Whether the macroblock is skipped.</param>
    private static void DecodeMacroblock(H264FullSlice slice, int address, bool field, bool skipped)
    {
        var picture = slice.Picture;
        Prepare(slice, address, field);
        picture.SliceNumber[address] = slice.Number;
        picture.FieldMacroblock[address] = field;
        if (skipped)
        {
            ParseSkip(slice);
        }
        else
        {
            H264FullParser.Parse(slice);
        }

        H264FullReconstruct.Run(slice);
        picture.Decoded++;
    }

    /// <summary>Works out the motion of a skipped macroblock.</summary>
    /// <param name="slice">The slice.</param>
    private static void ParseSkip(H264FullSlice slice)
    {
        var macroblock = slice.Macroblock;
        var picture = slice.Picture;
        macroblock.Reset();
        macroblock.Kind = H264FullKind.Skip;
        macroblock.Quantiser = slice.Quantiser;
        picture.Kind[macroblock.Address] = H264FullKind.Skip;
        picture.Skipped[macroblock.Address] = true;
        picture.Quantiser[macroblock.Address] = (sbyte)slice.Quantiser;
        slice.PreviousQuantiserChanged = false;
        if (slice.IsBidirectional)
        {
            picture.DirectBlocks[macroblock.Address] = AllQuarters;
            H264FullDirect.Derive(slice, AllQuarters);
            return;
        }

        var vector = H264FullMotion.SkipVector(slice);
        for (var quarter = 0; quarter < H264FullPicture.QuartersPerMacroblock; quarter++)
        {
            H264FullMotion.StoreReference(slice, 0, quarter, 0);
        }

        H264FullMotion.Store(slice, 0, new(0, 0, H264FullTables.MacroblockSize, H264FullTables.MacroblockSize), vector, default);
    }

    /// <summary>Checks that a macroblock address lies inside the picture.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="address">The address.</param>
    /// <exception cref="InvalidDataException">The address is beyond the picture.</exception>
    private static void CheckAddress(H264FullSlice slice, int address)
    {
        if (address >= slice.Picture.Count)
        {
            throw new InvalidDataException("An H.264 slice has more macroblocks than the picture.");
        }
    }

    /// <summary>Checks that the slice data has not run out.</summary>
    /// <param name="slice">The slice.</param>
    /// <exception cref="InvalidDataException">The data has run out.</exception>
    private static void CheckOverrun(H264FullSlice slice)
    {
        if (slice.Entropy.IsOverrun)
        {
            throw new InvalidDataException("An H.264 slice is cut short.");
        }
    }

    /// <summary>Decodes the slice data coded with variable length codes.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="first">The address of the first macroblock.</param>
    /// <exception cref="InvalidDataException">The data is not valid.</exception>
    private void RunContextAdaptiveVariableLengthCoding(H264FullSlice slice, int first)
    {
        var bits = ContextAdaptiveVariableLengthCoding.Bits;
        var address = first;
        var more = true;
        var count = slice.Picture.Count;
        var previousSkipped = false;
        while (more)
        {
            if (!slice.IsIntraSlice)
            {
                var run = (int)bits.ReadUnsignedExponentialGolomb();
                if (run < 0 || run > count - address)
                {
                    throw new InvalidDataException("An H.264 skip run is not valid.");
                }

                previousSkipped = run > 0;
                address = SkipRun(slice, address, run);
                if (run > 0)
                {
                    more = bits.MoreData();
                }
            }

            if (more)
            {
                CheckAddress(slice, address);
                ContextAdaptiveVariableLengthCodingMacroblock(slice, address, previousSkipped);
                address = NextAddress(address);
                more = bits.MoreData();
            }

            CheckOverrun(slice);
        }
    }

    /// <summary>Decodes a run of skipped macroblocks.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="address">The address of the first skipped macroblock.</param>
    /// <param name="run">The number of skipped macroblocks.</param>
    /// <returns>The address of the macroblock after the run.</returns>
    private int SkipRun(H264FullSlice slice, int address, int run)
    {
        var bits = ContextAdaptiveVariableLengthCoding.Bits;
        for (var index = 0; index < run; index++)
        {
            CheckAddress(slice, address);
            var field = false;
            if (slice.MacroblockAdaptiveFrameField)
            {
                field = (address & 1) != 0 ? slice.Picture.FieldMacroblock[address - 1] : InferField(slice, address);
                if ((address & 1) == 0 && index == run - 1 && bits.MoreData())
                {
                    var saved = bits.Position;
                    field = bits.ReadBit() != 0;
                    bits.Position = saved;
                }
            }

            DecodeMacroblock(slice, address, field, true);
            address = NextAddress(address);
        }

        return address;
    }

    /// <summary>Decodes one macroblock that is not skipped from variable length coded data.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="address">The address of the macroblock.</param>
    /// <param name="previousSkipped">Whether the macroblock before was skipped.</param>
    private void ContextAdaptiveVariableLengthCodingMacroblock(H264FullSlice slice, int address, bool previousSkipped)
    {
        if (!slice.MacroblockAdaptiveFrameField)
        {
            DecodeMacroblock(slice, address, false, false);
            return;
        }

        var field = (address & 1) == 0 || previousSkipped ?ContextAdaptiveVariableLengthCoding.Bits.ReadBit() != 0 : slice.Picture.FieldMacroblock[address - 1];
        DecodeMacroblock(slice, address, field, false);
    }

    /// <summary>Decodes the slice data coded with CABAC.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="first">The address of the first macroblock.</param>
    private void RunContextAdaptiveBinaryArithmeticCoding(H264FullSlice slice, int first)
    {
        var address = first;
        var previousSkipped = false;
        var more = true;
        _bottomKnown = false;
        while (more)
        {
            CheckAddress(slice, address);
            previousSkipped = DecodeContextAdaptiveBinaryArithmeticCodingMacroblock(slice, address, previousSkipped);
            more = (slice.MacroblockAdaptiveFrameField && (address & 1) == 0) || !ContextAdaptiveBinaryArithmeticCoding.ReadEndOfSlice();
            address = NextAddress(address);
            CheckOverrun(slice);
        }
    }

    /// <summary>Reads and reconstructs one macroblock of CABAC coded slice data.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="address">The address of the macroblock.</param>
    /// <param name="previousSkipped">Whether the macroblock before was skipped.</param>
    /// <returns>Whether the macroblock is skipped.</returns>
    private bool DecodeContextAdaptiveBinaryArithmeticCodingMacroblock(H264FullSlice slice, int address, bool previousSkipped)
    {
        var macroblockAdaptiveFrameField = slice.MacroblockAdaptiveFrameField;
        var top = (address & 1) == 0;
        var field = macroblockAdaptiveFrameField && (top ? InferField(slice, address) : slice.Picture.FieldMacroblock[address - 1]);
        var skipped = false;
        var flagRead = false;
        if (!slice.IsIntraSlice)
        {
            skipped = ReadContextAdaptiveBinaryArithmeticCodingSkip(slice, address, ref field, out flagRead);
        }

        if (!skipped && macroblockAdaptiveFrameField && !flagRead && (top || previousSkipped))
        {
            Prepare(slice, address, field);
            field = ContextAdaptiveBinaryArithmeticCoding.ReadFieldDecodingFlag(slice);
        }

        DecodeMacroblock(slice, address, field, skipped);
        return skipped;
    }

    /// <summary>Reads the skip flag of a macroblock, or takes it from the look ahead done for the top macroblock of its pair.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="address">The address of the macroblock.</param>
    /// <param name="field">The inferred field flag, which the look ahead may replace.</param>
    /// <param name="flagRead">Receives whether the field flag was already read.</param>
    /// <returns>Whether the macroblock is skipped.</returns>
    private bool ReadContextAdaptiveBinaryArithmeticCodingSkip(H264FullSlice slice, int address, ref bool field, out bool flagRead)
    {
        var top = (address & 1) == 0;
        flagRead = false;
        bool skipped;
        if (slice.MacroblockAdaptiveFrameField && !top && _bottomKnown)
        {
            skipped = _bottomSkipped;
            field = slice.Picture.FieldMacroblock[address - 1];
            _bottomKnown = false;
            flagRead = true;
        }
        else
        {
            Prepare(slice, address, field);
            skipped = ContextAdaptiveBinaryArithmeticCoding.ReadSkipFlag(slice);
        }

        if (skipped && slice.MacroblockAdaptiveFrameField && top)
        {
            field = PeekBottom(slice, address, field, out _bottomSkipped);
            _bottomKnown = true;
        }

        return skipped;
    }

    /// <summary>Reads the skip flag of the bottom macroblock of a pair whose top macroblock is skipped, and the field flag when the bottom macroblock is not skipped.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="address">The address of the top macroblock.</param>
    /// <param name="field">The field flag inferred for the pair.</param>
    /// <param name="bottomSkipped">Receives whether the bottom macroblock is skipped.</param>
    /// <returns>The field flag of the pair.</returns>
    private bool PeekBottom(H264FullSlice slice, int address, bool field, out bool bottomSkipped)
    {
        var picture = slice.Picture;
        picture.SliceNumber[address] = slice.Number;
        picture.FieldMacroblock[address] = field;
        picture.Kind[address] = H264FullKind.Skip;
        picture.Skipped[address] = true;
        Prepare(slice, address + 1, field);
        bottomSkipped = ContextAdaptiveBinaryArithmeticCoding.ReadSkipFlag(slice);
        return bottomSkipped ? field : ContextAdaptiveBinaryArithmeticCoding.ReadFieldDecodingFlag(slice);
    }

    /// <summary>Gets the address of the next macroblock of the slice.</summary>
    /// <param name="address">The address of the current macroblock.</param>
    /// <returns>The address, which is the picture size or more when the slice group has no more macroblocks.</returns>
    private int NextAddress(int address)
    {
        if (_mapCount == 0)
        {
            return address + 1;
        }

        var next = address + 1;
        while (next < _mapCount && _map[next] != _map[address])
        {
            next++;
        }

        return next;
    }
}
