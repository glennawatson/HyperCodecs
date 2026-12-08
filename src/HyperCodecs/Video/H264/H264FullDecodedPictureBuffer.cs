// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using System.Runtime.CompilerServices;

namespace HyperCodecs.H264;

/// <summary>Keeps the frames that later pictures may refer to, and builds the reference lists of slices (clauses 8.2.4 and 8.2.5 of ITU-T H.264).</summary>
[DebuggerDisplay("H264FullDecodedPictureBuffer: {Frames.Count} frames")]
internal sealed class H264FullDecodedPictureBuffer
{
    /// <summary>The memory management operation that marks a short-term picture as unused.</summary>
    private const int ShortToUnused = 1;

    /// <summary>The memory management operation that marks a long-term picture as unused.</summary>
    private const int LongToUnused = 2;

    /// <summary>The memory management operation that turns a short-term picture into a long-term one.</summary>
    private const int ShortToLong = 3;

    /// <summary>The memory management operation that sets the largest long-term frame index.</summary>
    private const int SetMaxLongTerm = 4;

    /// <summary>The memory management operation that unmarks every reference picture.</summary>
    private const int UnmarkAll = 5;

    /// <summary>The list modification that steps the picture number down.</summary>
    private const int StepDown = 0;

    /// <summary>The list modification that steps the picture number up.</summary>
    private const int StepUp = 1;

    /// <summary>The room a list needs: the longest list plus the entry the modification process inserts.</summary>
    private const int ListRoom = H264FullSlice.MaximumReferences + 2;

    /// <summary>The frames to sort, with the values to sort them by.</summary>
    private readonly List<H264FullFrame> _candidates = [];

    /// <summary>The frames ahead of the current picture in output order.</summary>
    private readonly List<H264FullFrame> _before = [];

    /// <summary>The frames after the current picture in output order.</summary>
    private readonly List<H264FullFrame> _after = [];

    /// <summary>The sort values of <see cref="_candidates"/>.</summary>
    private readonly List<int> _keys = [];

    /// <summary>The reference lists as they are initialised, one extra entry long.</summary>
    private readonly H264FullReferenceListEntry[][] _initial = [CreateReferences(), CreateReferences()];

    /// <summary>The number of entries of each initial list.</summary>
    private readonly int[] _initialCounts = new int[H264FullSlice.ListCount];

    /// <summary>The frames sorted for the long-term part of a field list.</summary>
    private readonly List<H264FullFrame> _longFrames = [];

    /// <summary>Gets the frames kept: the frames used as references, those waiting to be output and the one being decoded.</summary>
    internal List<H264FullFrame> Frames { get; } = [];

    /// <summary>Gets or sets the largest long-term frame index in use, or -1 when no long-term frame indices are allowed.</summary>
    internal int MaxLongTermFrameIndex { get; set; } = -1;

    /// <summary>Gets the number of frames with at least one field marked as a reference.</summary>
    internal int ReferenceFrameCount
    {
        get
        {
            var count = 0;
            foreach (var frame in Frames)
            {
                if (frame.IsReference)
                {
                    count++;
                }
            }

            return count;
        }
    }

    /// <summary>Forgets every frame.</summary>
    internal void Clear()
    {
        Frames.Clear();
        MaxLongTermFrameIndex = -1;
    }

    /// <summary>Marks every frame as unused for reference.</summary>
    internal void UnmarkEveryFrame()
    {
        foreach (var frame in Frames)
        {
            frame.Mark(H264FullStructure.Frame, H264FullReference.Unused);
        }

        MaxLongTermFrameIndex = -1;
    }

    /// <summary>Works out the frame number wrap of every short-term frame.</summary>
    /// <param name="frameNumber">The frame number of the current picture.</param>
    /// <param name="maxFrameNumber">The range of frame numbers.</param>
    internal void ComputeWraps(int frameNumber, int maxFrameNumber)
    {
        foreach (var frame in Frames)
        {
            frame.FrameNumberWrap = frame.FrameNumber > frameNumber ? frame.FrameNumber - maxFrameNumber : frame.FrameNumber;
        }
    }

    /// <summary>Applies the sliding window: unmarks the oldest short-term frame while the frames kept as references fill the sequence's allowance.</summary>
    /// <param name="maxReferenceFrames">The most reference frames the sequence allows.</param>
    internal void SlideWindow(int maxReferenceFrames)
    {
        var limit = Math.Max(maxReferenceFrames, 1);
        while (ReferenceFrameCount >= limit)
        {
            H264FullFrame? oldest = null;
            foreach (var frame in Frames)
            {
                if (HasShortTerm(frame) && (oldest is null || frame.FrameNumberWrap < oldest.FrameNumberWrap))
                {
                    oldest = frame;
                }
            }

            if (oldest is null)
            {
                return;
            }

            oldest.Mark(H264FullStructure.Frame, H264FullReference.Unused);
        }
    }

    /// <summary>Marks the current picture in an IDR picture as a reference, after unmarking every other.</summary>
    /// <param name="frame">The frame of the picture.</param>
    /// <param name="structure">The structure of the picture.</param>
    /// <param name="longTerm">Whether the picture is marked as long-term.</param>
    internal void MarkInstantaneousDecodingRefresh(H264FullFrame frame, H264FullStructure structure, bool longTerm)
    {
        foreach (var other in Frames)
        {
            if (!ReferenceEquals(other, frame))
            {
                other.Mark(H264FullStructure.Frame, H264FullReference.Unused);
            }
        }

        frame.Mark(structure, longTerm ? H264FullReference.LongTerm : H264FullReference.ShortTerm);
        frame.LongTermFrameIndex = 0;
        MaxLongTermFrameIndex = longTerm ? 0 : -1;
    }

    /// <summary>Runs the adaptive memory control operations of a picture.</summary>
    /// <param name="frame">The frame of the current picture.</param>
    /// <param name="structure">The structure of the current picture.</param>
    /// <param name="header">The header of the picture's first slice.</param>
    /// <param name="hadReset">Receives whether an operation unmarked everything and reset the picture order counts.</param>
    /// <returns>Whether the current picture was marked as long-term by an operation.</returns>
    /// <exception cref="InvalidDataException">An operation names a picture that is not there.</exception>
    internal bool Adapt(H264FullFrame frame, H264FullStructure structure, H264SliceHeader header, out bool hadReset)
    {
        hadReset = false;
        var currentLong = false;
        var current = structure == H264FullStructure.Frame ? header.Picture.FrameNumber : (header.Picture.FrameNumber << 1) | 1;
        foreach (var operation in header.Marking.Operations)
        {
            switch (operation.Operation)
            {
                case ShortToUnused:
                    {
                        Unmark(FindShort(current - (operation.Difference + 1), structure, out var shortStructure), shortStructure);
                        break;
                    }

                case LongToUnused:
                    {
                        Unmark(FindLong(operation.LongTermPictureNumber, structure, out var longStructure), longStructure);
                        break;
                    }

                case ShortToLong:
                    {
                        AssignLong(FindShort(current - (operation.Difference + 1), structure, out var assigned), assigned, operation.LongTermFrameIndex);
                        break;
                    }

                case SetMaxLongTerm:
                    {
                        LimitLongTerm(operation.LongTermFrameIndex);
                        break;
                    }

                case UnmarkAll:
                    {
                        UnmarkEveryFrame();
                        hadReset = true;
                        break;
                    }

                // The slice header reader admits operations 1 to 6 only, so this is operation 6, which makes the current picture long-term.
                default:
                    {
                        FreeLongIndex(operation.LongTermFrameIndex, frame);
                        frame.Mark(structure, H264FullReference.LongTerm);
                        frame.LongTermFrameIndex = operation.LongTermFrameIndex;
                        currentLong = true;
                        break;
                    }
            }
        }

        return currentLong;
    }

    /// <summary>Builds the reference lists of a slice.</summary>
    /// <param name="slice">The slice, whose lists are filled.</param>
    /// <param name="current">The frame being decoded.</param>
    /// <param name="currentOrder">The picture order count of the current picture.</param>
    /// <param name="skipNonExisting">Whether frames that were invented for gaps in frame numbers are left out of lists of B slices.</param>
    /// <exception cref="InvalidDataException">No picture can be referred to.</exception>
    internal void BuildLists(H264FullSlice slice, H264FullFrame current, int currentOrder, bool skipNonExisting)
    {
        var header = slice.Header;
        var structure = slice.Structure;
        var maxFrameNumber = 1 << slice.SequenceParameterSet.Log2MaxFrameNumber;
        ComputeWraps(header.Picture.FrameNumber, maxFrameNumber);
        if (header.IsBidirectional)
        {
            InitialiseB(structure, currentOrder, skipNonExisting);
        }
        else
        {
            InitialiseP(structure);
        }

        var lists = header.IsBidirectional ? H264FullSlice.ListCount : 1;
        for (var list = 0; list < lists; list++)
        {
            var active = list == 0 ? header.References.NumberReferenceIndexList0 : header.References.NumberReferenceIndexList1;
            var modifications = list == 0 ? header.References.ModificationsList0 : header.References.ModificationsList1;
            Modify(list, active, modifications, header.Picture.FrameNumber, maxFrameNumber, structure);
            Finish(slice, list, active, current);
        }

        slice.ListSizes[1] = header.IsBidirectional ? header.References.NumberReferenceIndexList1 : 0;
        slice.ListSizes[0] = header.References.NumberReferenceIndexList0;
    }

    /// <summary>Checks whether a frame has a field marked as a short-term reference.</summary>
    /// <param name="frame">The frame.</param>
    /// <returns>Whether it has.</returns>
    private static bool HasShortTerm(H264FullFrame frame) => frame.TopReference == H264FullReference.ShortTerm || frame.BottomReference == H264FullReference.ShortTerm;

    /// <summary>Checks whether a frame has a field marked as a long-term reference.</summary>
    /// <param name="frame">The frame.</param>
    /// <returns>Whether it has.</returns>
    private static bool HasLongTerm(H264FullFrame frame) => frame.TopReference == H264FullReference.LongTerm || frame.BottomReference == H264FullReference.LongTerm;

    /// <summary>Makes a set of reference entries for a list.</summary>
    /// <returns>The entries.</returns>
    private static H264FullReferenceListEntry[] CreateReferences()
    {
        var entries = new H264FullReferenceListEntry[ListRoom];
        for (var index = 0; index < entries.Length; index++)
        {
            entries[index] = new();
        }

        return entries;
    }

    /// <summary>Gets the opposite of a field structure.</summary>
    /// <param name="structure">The structure, top or bottom.</param>
    /// <returns>The other field's structure.</returns>
    private static H264FullStructure Opposite(H264FullStructure structure) => structure == H264FullStructure.Top ? H264FullStructure.Bottom : H264FullStructure.Top;

    /// <summary>Checks whether the marking of a field matches what a list wants.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="structure">The field.</param>
    /// <param name="longTerm">Whether long-term fields are wanted, otherwise short-term fields.</param>
    /// <returns>Whether the field is marked that way.</returns>
    private static bool IsMarked(H264FullFrame frame, H264FullStructure structure, bool longTerm) =>
        frame.ReferenceOf(structure) == (longTerm ? H264FullReference.LongTerm : H264FullReference.ShortTerm);

    /// <summary>Checks whether a frame can be referred to by a coded frame as a short-term or long-term reference.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="longTerm">Whether long-term references are wanted.</param>
    /// <returns>Whether both fields are marked that way.</returns>
    private static bool IsWholeFrameMarked(H264FullFrame frame, bool longTerm) =>
        frame.TopReference == frame.BottomReference && frame.TopReference == (longTerm ? H264FullReference.LongTerm : H264FullReference.ShortTerm);

    /// <summary>Sorts frames by picture order count.</summary>
    /// <param name="frames">The frames.</param>
    /// <param name="descending">Whether the largest comes first.</param>
    /// <param name="byLongTermIndex">Whether to sort by long-term frame index instead.</param>
    private static void SortList(List<H264FullFrame> frames, bool descending, bool byLongTermIndex = false)
    {
        for (var index = 1; index < frames.Count; index++)
        {
            var frame = frames[index];
            var key = byLongTermIndex ? frame.LongTermFrameIndex : frame.Order;
            var position = index - 1;
            while (position >= 0 && (descending ? Key(frames[position], byLongTermIndex) < key : Key(frames[position], byLongTermIndex) > key))
            {
                frames[position + 1] = frames[position];
                position--;
            }

            frames[position + 1] = frame;
        }
    }

    /// <summary>Gets the key to sort a frame by.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="byLongTermIndex">Whether the key is the long-term frame index, otherwise the picture order count.</param>
    /// <returns>The key.</returns>
    private static int Key(H264FullFrame frame, bool byLongTermIndex) => byLongTermIndex ? frame.LongTermFrameIndex : frame.Order;

    /// <summary>Takes the next frame that has a field of a parity marked the wanted way.</summary>
    /// <param name="entries">The entries of the list.</param>
    /// <param name="frames">The ordered frames.</param>
    /// <param name="index">The position in the frames to continue from, which moves past the frame taken.</param>
    /// <param name="structure">The parity wanted.</param>
    /// <param name="longTerm">Whether long-term fields are wanted.</param>
    /// <param name="count">The number of entries in the list so far.</param>
    /// <returns>The number of entries after the call.</returns>
    private static int TakeField(H264FullReferenceListEntry[] entries, List<H264FullFrame> frames, ref int index, H264FullStructure structure, bool longTerm, int count)
    {
        while (index < frames.Count)
        {
            var frame = frames[index];
            index++;
            if (!IsMarked(frame, structure, longTerm))
            {
                continue;
            }

            if (count < H264FullSlice.MaximumReferences)
            {
                entries[count].Set(frame, structure, longTerm);
                count++;
            }

            break;
        }

        return count;
    }

    /// <summary>Gets the picture number of a short-term picture.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="structure">The picture's structure.</param>
    /// <param name="current">The structure of the current picture.</param>
    /// <returns>The picture number.</returns>
    private static int PictureNumber(H264FullFrame frame, H264FullStructure structure, H264FullStructure current) =>
        current == H264FullStructure.Frame ? frame.FrameNumberWrap : (frame.FrameNumberWrap << 1) + (structure == current ? 1 : 0);

    /// <summary>Gets the long-term picture number of a long-term picture.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="structure">The picture's structure.</param>
    /// <param name="current">The structure of the current picture.</param>
    /// <returns>The picture number.</returns>
    private static int LongPictureNumber(H264FullFrame frame, H264FullStructure structure, H264FullStructure current) =>
        current == H264FullStructure.Frame ? frame.LongTermFrameIndex : (frame.LongTermFrameIndex << 1) + (structure == current ? 1 : 0);

    /// <summary>Marks a picture as unused for reference.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="structure">The picture's structure.</param>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private static void Unmark(H264FullFrame frame, H264FullStructure structure) => frame.Mark(structure, H264FullReference.Unused);

    /// <summary>Checks whether a picture is marked as a short-term or long-term reference now.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="structure">The picture's structure.</param>
    /// <param name="longTerm">Whether long-term is asked.</param>
    /// <returns>Whether the marking matches.</returns>
    private static bool IsMarkedNow(H264FullFrame frame, H264FullStructure structure, bool longTerm) =>
        structure == H264FullStructure.Frame ? IsWholeFrameMarked(frame, longTerm) : IsMarked(frame, structure, longTerm);

    /// <summary>Fills the lists a macroblock pair of fields uses: each frame gives its two fields, the one of the macroblock's parity first.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="list">The list.</param>
    /// <param name="active">The number of frames in the list.</param>
    private static void FillFieldLists(H264FullSlice slice, int list, int active)
    {
        for (var parity = 0; parity < H264FullSlice.ListCount; parity++)
        {
            var same = parity == 0 ? H264FullStructure.Top : H264FullStructure.Bottom;
            var target = slice.FieldLists[parity][list];
            for (var index = 0; index < active && (index << 1) + 1 < target.Length; index++)
            {
                var entry = slice.Lists[list][index];
                target[index << 1].Set(entry.Frame, same, entry.LongTerm);
                target[(index << 1) + 1].Set(entry.Frame, Opposite(same), entry.LongTerm);
            }
        }
    }

    /// <summary>Unmarks a field of a frame when it is a long-term reference.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="structure">The parity of the field.</param>
    private static void UnmarkLongTerm(H264FullFrame frame, H264FullStructure structure)
    {
        if (IsMarked(frame, structure, true))
        {
            frame.Mark(structure, H264FullReference.Unused);
        }
    }

    /// <summary>Works out the picture number a step command points at, wrapped into the range of picture numbers.</summary>
    /// <param name="command">The command.</param>
    /// <param name="prediction">The picture number the previous command pointed at.</param>
    /// <param name="maxPictureNumber">The range of picture numbers.</param>
    /// <returns>The picture number before it is related to the current picture.</returns>
    private static int NextPictureNumber(H264ReferenceModification command, int prediction, int maxPictureNumber)
    {
        var step = command.Value + 1;
        var next = (command.Indicator == StepDown ? prediction - step : prediction + step) % maxPictureNumber;
        return next < 0 ? next + maxPictureNumber : next;
    }

    /// <summary>Checks whether a list entry is the picture a command put into the list.</summary>
    /// <param name="entry">The entry.</param>
    /// <param name="target">The picture of the command.</param>
    /// <param name="current">The structure of the current picture.</param>
    /// <returns>Whether the entry holds the same picture.</returns>
    private static bool IsSameEntry(H264FullReferenceListEntry entry, H264FullListEntry target, H264FullStructure current)
    {
        if (entry.Frame is not { } other || entry.LongTerm != target.LongTerm || !IsMarkedNow(other, entry.Structure, target.LongTerm))
        {
            return false;
        }

        var number = target.LongTerm ? LongPictureNumber(other, entry.Structure, current) : PictureNumber(other, entry.Structure, current);
        return number == target.Number;
    }

    /// <summary>Puts a picture into a list at a position and removes its later copy.</summary>
    /// <param name="entries">The entries of the list.</param>
    /// <param name="active">The number of entries the slice uses.</param>
    /// <param name="position">The position.</param>
    /// <param name="target">The picture and its number.</param>
    /// <param name="current">The structure of the current picture.</param>
    private static void Insert(H264FullReferenceListEntry[] entries, int active, int position, H264FullListEntry target, H264FullStructure current)
    {
        for (var index = active; index > position; index--)
        {
            entries[index].CopyFrom(entries[index - 1]);
        }

        entries[position].Set(target.Frame, target.Structure, target.LongTerm);
        var next = position + 1;
        for (var index = next; index <= active; index++)
        {
            var entry = entries[index];
            if (IsSameEntry(entry, target, current))
            {
                continue;
            }

            entries[next].CopyFrom(entry);
            next++;
        }
    }

    /// <summary>Initialises the lists of a P slice.</summary>
    /// <param name="structure">The structure of the current picture.</param>
    private void InitialiseP(H264FullStructure structure)
    {
        _initialCounts[0] = 0;
        var isFrame = structure == H264FullStructure.Frame;
        GatherShort(isFrame, false, false);
        SortByKey();
        var count = AppendFrames(0, _candidates, isFrame, structure, false, 0);
        GatherLong(isFrame);
        _initialCounts[0] = AppendFrames(0, _longFrames, isFrame, structure, true, count);
    }

    /// <summary>Initialises the lists of a B slice.</summary>
    /// <param name="structure">The structure of the current picture.</param>
    /// <param name="currentOrder">The picture order count of the current picture.</param>
    /// <param name="skipNonExisting">Whether frames invented for gaps are left out.</param>
    private void InitialiseB(H264FullStructure structure, int currentOrder, bool skipNonExisting)
    {
        var isFrame = structure == H264FullStructure.Frame;
        GatherShort(isFrame, true, skipNonExisting);
        _before.Clear();
        _after.Clear();
        for (var index = 0; index < _candidates.Count; index++)
        {
            var before = isFrame ? _keys[index] < currentOrder : _keys[index] <= currentOrder;
            (before ? _before : _after).Add(_candidates[index]);
        }

        SortList(_before, true);
        SortList(_after, false);
        GatherLong(isFrame);
        for (var list = 0; list < H264FullSlice.ListCount; list++)
        {
            var first = list == 0 ? _before : _after;
            var second = list == 0 ? _after : _before;
            var count = AppendFrames(list, first, isFrame, structure, false, 0);
            count = AppendFrames(list, second, isFrame, structure, false, count);
            _initialCounts[list] = AppendFrames(list, _longFrames, isFrame, structure, true, count);
        }

        SwapIfIdentical();
    }

    /// <summary>Swaps the first two entries of list 1 when it has several entries and is the same as list 0.</summary>
    private void SwapIfIdentical()
    {
        if (_initialCounts[1] <= 1 || _initialCounts[0] != _initialCounts[1])
        {
            return;
        }

        for (var index = 0; index < _initialCounts[0]; index++)
        {
            if (_initial[0][index].Identifier != _initial[1][index].Identifier)
            {
                return;
            }
        }

        var first = _initial[1][0];
        var second = _initial[1][1];
        var frame = first.Frame;
        var structure = first.Structure;
        var longTerm = first.LongTerm;
        first.CopyFrom(second);
        second.Set(frame, structure, longTerm);
    }

    /// <summary>Gathers the frames that can serve as short-term references into <see cref="_candidates"/> with their sort keys.</summary>
    /// <param name="isFrame">Whether the current picture is a frame.</param>
    /// <param name="byOrder">Whether the sort key is the picture order count, otherwise the frame number wrap.</param>
    /// <param name="skipNonExisting">Whether invented frames are left out.</param>
    private void GatherShort(bool isFrame, bool byOrder, bool skipNonExisting)
    {
        _candidates.Clear();
        _keys.Clear();
        foreach (var frame in Frames)
        {
            var usable = isFrame ? IsWholeFrameMarked(frame, false) : HasShortTerm(frame);
            if (!usable || (skipNonExisting && frame.NonExisting))
            {
                continue;
            }

            _candidates.Add(frame);
            _keys.Add(byOrder ? frame.Order : frame.FrameNumberWrap);
        }
    }

    /// <summary>Gathers the frames that can serve as long-term references into <see cref="_longFrames"/> sorted by long-term frame index.</summary>
    /// <param name="isFrame">Whether the current picture is a frame.</param>
    private void GatherLong(bool isFrame)
    {
        _longFrames.Clear();
        foreach (var frame in Frames)
        {
            if (isFrame ? IsWholeFrameMarked(frame, true) : HasLongTerm(frame))
            {
                _longFrames.Add(frame);
            }
        }

        SortList(_longFrames, false, true);
    }

    /// <summary>Sorts <see cref="_candidates"/> by their keys, the largest first.</summary>
    private void SortByKey()
    {
        for (var index = 1; index < _candidates.Count; index++)
        {
            var frame = _candidates[index];
            var key = _keys[index];
            var position = index - 1;
            while (position >= 0 && _keys[position] < key)
            {
                _candidates[position + 1] = _candidates[position];
                _keys[position + 1] = _keys[position];
                position--;
            }

            _candidates[position + 1] = frame;
            _keys[position + 1] = key;
        }
    }

    /// <summary>Appends the entries a list of frames gives to an initial list.</summary>
    /// <param name="list">The list.</param>
    /// <param name="frames">The ordered frames.</param>
    /// <param name="isFrame">Whether the current picture is a frame, so each entry is a whole frame.</param>
    /// <param name="structure">The structure of the current picture.</param>
    /// <param name="longTerm">Whether the frames are long-term references.</param>
    /// <param name="count">The number of entries in the list so far.</param>
    /// <returns>The number of entries after the append.</returns>
    private int AppendFrames(int list, List<H264FullFrame> frames, bool isFrame, H264FullStructure structure, bool longTerm, int count)
    {
        var entries = _initial[list];
        if (isFrame)
        {
            foreach (var frame in frames)
            {
                entries[count].Set(frame, H264FullStructure.Frame, longTerm);
                count++;
            }

            return count;
        }

        var same = structure;
        var other = Opposite(structure);
        var sameIndex = 0;
        var otherIndex = 0;
        while (sameIndex < frames.Count || otherIndex < frames.Count)
        {
            count = TakeField(entries, frames, ref sameIndex, same, longTerm, count);
            count = TakeField(entries, frames, ref otherIndex, other, longTerm, count);
        }

        return count;
    }

    /// <summary>Finds the short-term picture that has a picture number.</summary>
    /// <param name="pictureNumber">The picture number.</param>
    /// <param name="current">The structure of the current picture.</param>
    /// <param name="found">Receives the structure of the picture found.</param>
    /// <returns>The frame.</returns>
    /// <exception cref="InvalidDataException">No picture has the number.</exception>
    private H264FullFrame FindShort(int pictureNumber, H264FullStructure current, out H264FullStructure found)
    {
        foreach (var frame in Frames)
        {
            if (current == H264FullStructure.Frame)
            {
                if (IsWholeFrameMarked(frame, false) && frame.FrameNumberWrap == pictureNumber)
                {
                    found = H264FullStructure.Frame;
                    return frame;
                }

                continue;
            }

            for (var parity = H264FullStructure.Top; parity <= H264FullStructure.Bottom; parity++)
            {
                if (!IsMarked(frame, parity, false) || PictureNumber(frame, parity, current) != pictureNumber)
                {
                    continue;
                }

                found = parity;
                return frame;
            }
        }

        throw new InvalidDataException("An H.264 slice names a short-term picture that is not there.");
    }

    /// <summary>Finds the long-term picture that has a long-term picture number.</summary>
    /// <param name="pictureNumber">The long-term picture number.</param>
    /// <param name="current">The structure of the current picture.</param>
    /// <param name="found">Receives the structure of the picture found.</param>
    /// <returns>The frame.</returns>
    /// <exception cref="InvalidDataException">No picture has the number.</exception>
    private H264FullFrame FindLong(int pictureNumber, H264FullStructure current, out H264FullStructure found)
    {
        foreach (var frame in Frames)
        {
            if (current == H264FullStructure.Frame)
            {
                if (IsWholeFrameMarked(frame, true) && frame.LongTermFrameIndex == pictureNumber)
                {
                    found = H264FullStructure.Frame;
                    return frame;
                }

                continue;
            }

            for (var parity = H264FullStructure.Top; parity <= H264FullStructure.Bottom; parity++)
            {
                if (!IsMarked(frame, parity, true) || LongPictureNumber(frame, parity, current) != pictureNumber)
                {
                    continue;
                }

                found = parity;
                return frame;
            }
        }

        throw new InvalidDataException("An H.264 slice names a long-term picture that is not there.");
    }

    /// <summary>Gives a short-term picture a long-term frame index.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="structure">The picture's structure.</param>
    /// <param name="index">The long-term frame index.</param>
    private void AssignLong(H264FullFrame frame, H264FullStructure structure, int index)
    {
        FreeLongIndex(index, frame);
        frame.Mark(structure, H264FullReference.LongTerm);
        frame.LongTermFrameIndex = index;
    }

    /// <summary>Unmarks the long-term pictures that hold a long-term frame index, except those of one frame.</summary>
    /// <param name="index">The long-term frame index.</param>
    /// <param name="keep">The frame whose pictures stay.</param>
    private void FreeLongIndex(int index, H264FullFrame keep)
    {
        foreach (var frame in Frames)
        {
            if (!ReferenceEquals(frame, keep) && HasLongTerm(frame) && frame.LongTermFrameIndex == index)
            {
                frame.Mark(H264FullStructure.Frame, H264FullReference.Unused);
            }
        }
    }

    /// <summary>Sets the largest long-term frame index and unmarks the long-term pictures above it.</summary>
    /// <param name="indexPlusOne">The largest index plus one; 0 allows no long-term frames.</param>
    private void LimitLongTerm(int indexPlusOne)
    {
        MaxLongTermFrameIndex = indexPlusOne - 1;
        foreach (var frame in Frames)
        {
            if (!HasLongTerm(frame) || frame.LongTermFrameIndex <= MaxLongTermFrameIndex)
            {
                continue;
            }

            UnmarkLongTerm(frame, H264FullStructure.Top);
            UnmarkLongTerm(frame, H264FullStructure.Bottom);
        }
    }

    /// <summary>Applies the list modification commands to an initial list.</summary>
    /// <param name="list">The list.</param>
    /// <param name="active">The number of entries the slice uses.</param>
    /// <param name="modifications">The commands.</param>
    /// <param name="frameNumber">The frame number of the current picture.</param>
    /// <param name="maxFrameNumber">The range of frame numbers.</param>
    /// <param name="structure">The structure of the current picture.</param>
    /// <exception cref="InvalidDataException">A command names a picture that is not there.</exception>
    private void Modify(int list, int active, ReadOnlySpan<H264ReferenceModification> modifications, int frameNumber, int maxFrameNumber, H264FullStructure structure)
    {
        var entries = _initial[list];
        for (var index = _initialCounts[list]; index < ListRoom; index++)
        {
            entries[index].Set(null, H264FullStructure.Frame, false);
        }

        var isFrame = structure == H264FullStructure.Frame;
        var maxPictureNumber = isFrame ? maxFrameNumber : maxFrameNumber << 1;
        var currentPictureNumber = isFrame ? frameNumber : (frameNumber << 1) + 1;
        var prediction = currentPictureNumber;
        var position = 0;
        foreach (var command in modifications)
        {
            if (position >= active)
            {
                break;
            }

            H264FullListEntry target;
            if (command.Indicator is StepDown or StepUp)
            {
                prediction = NextPictureNumber(command, prediction, maxPictureNumber);
                var number = prediction > currentPictureNumber ? prediction - maxPictureNumber : prediction;
                var shortFrame = FindShort(number, structure, out var shortStructure);
                target = new(shortFrame, shortStructure, false, number);
            }
            else
            {
                var longFrame = FindLong(command.Value, structure, out var longStructure);
                target = new(longFrame, longStructure, true, command.Value);
            }

            Insert(entries, active, position, target, structure);
            position++;
        }
    }

    /// <summary>Fills a slice's list from the initial list, replacing missing entries.</summary>
    /// <param name="slice">The slice.</param>
    /// <param name="list">The list.</param>
    /// <param name="active">The number of entries.</param>
    /// <param name="current">The frame being decoded.</param>
    /// <exception cref="InvalidDataException">There is no picture to stand in for a missing entry.</exception>
    private void Finish(H264FullSlice slice, int list, int active, H264FullFrame current)
    {
        var entries = _initial[list];
        var target = slice.Lists[list];
        var substitute = entries[0].Frame is null ? FindAny(slice.Structure, current) : entries[0];
        for (var index = 0; index < active; index++)
        {
            var entry = (entries[index].Frame is null ? substitute : entries[index]) ?? throw new InvalidDataException("An H.264 slice has no picture to refer to.");
            target[index].CopyFrom(entry);
        }

        if (slice.MacroblockAdaptiveFrameField)
        {
            FillFieldLists(slice, list, active);
        }
    }

    /// <summary>Finds a picture to stand in for a missing list entry.</summary>
    /// <param name="structure">The structure of the current picture.</param>
    /// <param name="current">The frame being decoded.</param>
    /// <returns>An entry that holds the picture, or <see langword="null"/> when there is none.</returns>
    private H264FullReferenceListEntry? FindAny(H264FullStructure structure, H264FullFrame current)
    {
        var holder = _initial[0][ListRoom - 1];
        for (var index = Frames.Count - 1; index >= 0; index--)
        {
            var frame = Frames[index];
            if (ReferenceEquals(frame, current) || !frame.HasTop || !frame.HasBottom)
            {
                continue;
            }

            holder.Set(frame, structure, false);
            return holder;
        }

        return null;
    }
}
