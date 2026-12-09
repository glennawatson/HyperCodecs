// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.H264;

/// <summary>The reference frames kept for inter prediction: their marking (clause 8.2.5) and the reference lists built from them (clause 8.2.4). Frames only.</summary>
[DebuggerDisplay("H264DecodedPictureBuffer: {_frames.Count} reference frames")]
internal sealed class H264DecodedPictureBuffer
{
    /// <summary>The memory management operation that marks every frame unused.</summary>
    internal const int MemoryManagementControlOperationClear = 5;

    /// <summary>The modification command that moves a picture number down.</summary>
    private const int SubtractShortTerm = 0;

    /// <summary>The modification command that picks a long-term picture.</summary>
    private const int PickLongTerm = 2;

    /// <summary>The memory management operation that marks a short-term frame unused.</summary>
    private const int MemoryManagementControlOperationShortToUnused = 1;

    /// <summary>The memory management operation that marks a long-term frame unused.</summary>
    private const int MemoryManagementControlOperationLongToUnused = 2;

    /// <summary>The memory management operation that turns a short-term frame into a long-term one.</summary>
    private const int MemoryManagementControlOperationShortToLong = 3;

    /// <summary>The memory management operation that sets the largest long-term index.</summary>
    private const int MemoryManagementControlOperationMaxLongTerm = 4;

    /// <summary>The list lengths that have cached arrays: a list holds up to 32 pictures and its working array one more.</summary>
    private const int CachedLengths = 34;

    /// <summary>The frames marked as used for reference, short-term and long-term.</summary>
    private readonly List<H264ReferencePicture> _frames = [];

    /// <summary>The short-term frames before the current picture, kept between slices so building a list allocates nothing.</summary>
    private readonly List<H264ReferencePicture> _before = [];

    /// <summary>The short-term frames after the current picture.</summary>
    private readonly List<H264ReferencePicture> _after = [];

    /// <summary>The long-term frames.</summary>
    private readonly List<H264ReferencePicture> _longTerm = [];

    /// <summary>The initial list 0.</summary>
    private readonly List<H264ReferencePicture> _initial0 = [];

    /// <summary>The initial list 1.</summary>
    private readonly List<H264ReferencePicture> _initial1 = [];

    /// <summary>The working arrays of list 0, by length, so a slice with a list of a length seen before makes none.</summary>
    private readonly H264ReferencePicture?[]?[] _work0 = new H264ReferencePicture?[]?[CachedLengths];

    /// <summary>The working arrays of list 1, by length.</summary>
    private readonly H264ReferencePicture?[]?[] _work1 = new H264ReferencePicture?[]?[CachedLengths];

    /// <summary>The finished lists 0, by length.</summary>
    private readonly H264ReferencePicture[]?[] _result0 = new H264ReferencePicture[]?[CachedLengths];

    /// <summary>The finished lists 1, by length.</summary>
    private readonly H264ReferencePicture[]?[] _result1 = new H264ReferencePicture[]?[CachedLengths];

    /// <summary>The largest long-term frame index, or -1 when there are no long-term indices.</summary>
    private int _maxLongTermFrameIndex = -1;

    /// <summary>Gets the frames marked as used for reference, short-term and long-term.</summary>
    internal IReadOnlyList<H264ReferencePicture> Frames => _frames;

    /// <summary>Gets the array of a length kept from earlier slices, making it the first time that length is asked for.</summary>
    /// <typeparam name="T">The element type.</typeparam>
    /// <param name="cache">The arrays kept so far, by length.</param>
    /// <param name="length">The length.</param>
    /// <returns>The array.</returns>
    internal static T[] Cached<T>(T[]?[] cache, int length) => length < cache.Length ? cache[length] ??= new T[length] : new T[length];

    /// <summary>Moves the predicted picture number by a modification command.</summary>
    /// <param name="predicted">The predicted picture number.</param>
    /// <param name="command">The command: subtract, or add when it is not a subtract (the header reader allows no other short-term command).</param>
    /// <param name="maxFrameNumber">The range of picture numbers.</param>
    /// <returns>The new prediction, wrapped into range.</returns>
    internal static int StepPictureNumber(int predicted, H264ReferenceModification command, int maxFrameNumber)
    {
        var difference = command.Value + 1;
        if (command.Indicator == SubtractShortTerm)
        {
            return predicted < difference ? predicted - difference + maxFrameNumber : predicted - difference;
        }

        return predicted + difference >= maxFrameNumber ? predicted + difference - maxFrameNumber : predicted + difference;
    }

    /// <summary>Finds whether a picture is still kept for reference.</summary>
    /// <param name="picture">The picture.</param>
    /// <returns><see langword="true"/> when a later picture may refer to it.</returns>
    internal bool Holds(H264Picture picture)
    {
        foreach (var frame in _frames)
        {
            if (ReferenceEquals(frame.Picture, picture))
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Forgets every frame.</summary>
    internal void Clear()
    {
        _frames.Clear();
        _maxLongTermFrameIndex = -1;
    }

    /// <summary>Builds reference list 0 of a P slice.</summary>
    /// <param name="header">The slice header.</param>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <returns>The list, as long as the slice says; empty places repeat the first frame.</returns>
    /// <exception cref="InvalidDataException">The slice refers to frames that are not there.</exception>
    internal H264ReferencePicture[] BuildList0(H264SliceHeader header, H264SequenceParameterSet sequenceParameterSet)
    {
        var maxFrameNumber = 1 << sequenceParameterSet.Log2MaxFrameNumber;
        var currentFrameNumber = header.Picture.FrameNumber;
        UpdateWraps(currentFrameNumber, maxFrameNumber);
        var count = header.References.NumberReferenceIndexList0;
        var initial = _initial0;
        initial.Clear();
        foreach (var frame in _frames)
        {
            if (!frame.IsLongTerm)
            {
                initial.Add(frame);
            }
        }

        initial.Sort(static (a, b) => b.FrameNumberWrap.CompareTo(a.FrameNumberWrap));
        var longTerm = _longTerm;
        longTerm.Clear();
        foreach (var frame in _frames)
        {
            if (frame.IsLongTerm)
            {
                longTerm.Add(frame);
            }
        }

        longTerm.Sort(static (a, b) => a.LongTermFrameIndex.CompareTo(b.LongTermFrameIndex));
        initial.AddRange(longTerm);
        var list = FillList(_work0, initial, count);
        Modify(list, header.References.ModificationsList0, count, currentFrameNumber, maxFrameNumber);
        return Complete(_result0, list, count);
    }

    /// <summary>Builds both reference lists of a B slice from picture order counts (clause 8.2.4.2.3).</summary>
    /// <param name="header">The slice header.</param>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    /// <param name="currentPictureOrderCount">The picture order count of the picture being decoded.</param>
    /// <returns>The two lists, as long as the slice says.</returns>
    /// <exception cref="InvalidDataException">The slice refers to frames that are not there.</exception>
    internal H264ReferenceLists BuildListsB(H264SliceHeader header, H264SequenceParameterSet sequenceParameterSet, int currentPictureOrderCount)
    {
        var maxFrameNumber = 1 << sequenceParameterSet.Log2MaxFrameNumber;
        var currentFrameNumber = header.Picture.FrameNumber;
        UpdateWraps(currentFrameNumber, maxFrameNumber);
        var before = _before;
        var after = _after;
        var longTerm = _longTerm;
        before.Clear();
        after.Clear();
        longTerm.Clear();
        foreach (var frame in _frames)
        {
            if (frame.IsLongTerm)
            {
                longTerm.Add(frame);
            }
            else if (frame.PictureOrderCount < currentPictureOrderCount)
            {
                before.Add(frame);
            }
            else
            {
                after.Add(frame);
            }
        }

        before.Sort(static (a, b) => b.PictureOrderCount.CompareTo(a.PictureOrderCount));
        after.Sort(static (a, b) => a.PictureOrderCount.CompareTo(b.PictureOrderCount));
        longTerm.Sort(static (a, b) => a.LongTermFrameIndex.CompareTo(b.LongTermFrameIndex));
        var initial0 = _initial0;
        var initial1 = _initial1;
        initial0.Clear();
        initial1.Clear();
        initial0.AddRange(before);
        initial0.AddRange(after);
        initial0.AddRange(longTerm);
        initial1.AddRange(after);
        initial1.AddRange(before);
        initial1.AddRange(longTerm);
        if (initial1.Count > 1 && SameOrder(initial0, initial1))
        {
            var first = initial1[0];
            initial1[0] = initial1[1];
            initial1[1] = first;
        }

        var count0 = header.References.NumberReferenceIndexList0;
        var count1 = header.References.NumberReferenceIndexList1;
        var list0 = FillList(_work0, initial0, count0);
        var list1 = FillList(_work1, initial1, count1);
        Modify(list0, header.References.ModificationsList0, count0, currentFrameNumber, maxFrameNumber);
        Modify(list1, header.References.ModificationsList1, count1, currentFrameNumber, maxFrameNumber);
        return new(Complete(_result0, list0, count0), Complete(_result1, list1, count1));
    }

    /// <summary>Marks the frame just decoded and adds it to the reference frames when it is a reference (clause 8.2.5).</summary>
    /// <param name="current">The frame just decoded.</param>
    /// <param name="header">The header of its slices.</param>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    internal void Mark(H264ReferencePicture current, H264SliceHeader header, H264SequenceParameterSet sequenceParameterSet)
    {
        if (header.NetworkAbstractionLayerReferenceIndicator == 0)
        {
            return;
        }

        if (header.IsInstantaneousDecodingRefresh)
        {
            Clear();
            if (header.Marking.LongTermReference)
            {
                current.IsLongTerm = true;
                current.LongTermFrameIndex = 0;
                _maxLongTermFrameIndex = 0;
            }

            _frames.Add(current);
            return;
        }

        UpdateWraps(header.Picture.FrameNumber, 1 << sequenceParameterSet.Log2MaxFrameNumber);
        if (header.Marking.Adaptive)
        {
            ApplyOperations(current, header.Marking.Operations, header.Picture.FrameNumber);
        }
        else
        {
            SlideWindow(sequenceParameterSet);
        }

        _frames.Add(current);
    }

    /// <summary>Copies the start of an initial list into a list one place longer than the slice says.</summary>
    /// <param name="cache">The arrays kept from earlier slices, by length, one of which is used again when it is the right length.</param>
    /// <param name="initial">The initial list.</param>
    /// <param name="count">The length the slice asks for.</param>
    /// <returns>The list, with a spare place at the end for the modification commands.</returns>
    private static H264ReferencePicture?[] FillList(H264ReferencePicture?[]?[] cache, List<H264ReferencePicture> initial, int count)
    {
        var list = Cached(cache, count + 1);
        Array.Clear(list);
        for (var index = 0; index < Math.Min(count, initial.Count); index++)
        {
            list[index] = initial[index];
        }

        return list;
    }

    /// <summary>Tells whether two lists hold the same frames in the same order.</summary>
    /// <param name="first">One list.</param>
    /// <param name="second">The other list.</param>
    /// <returns><see langword="true"/> when they do.</returns>
    private static bool SameOrder(List<H264ReferencePicture> first, List<H264ReferencePicture> second)
    {
        for (var index = 0; index < first.Count; index++)
        {
            if (!ReferenceEquals(first[index], second[index]))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Puts a frame at a place in the list, moving the rest down and dropping the frame's earlier copy.</summary>
    /// <param name="list">The list, one place longer than <paramref name="count"/>.</param>
    /// <param name="count">The length of the list.</param>
    /// <param name="index">The place.</param>
    /// <param name="target">The frame.</param>
    private static void Insert(H264ReferencePicture?[] list, int count, int index, H264ReferencePicture target)
    {
        for (var place = count; place > index; place--)
        {
            list[place] = list[place - 1];
        }

        list[index] = target;
        var next = index + 1;
        for (var place = index + 1; place <= count; place++)
        {
            if (ReferenceEquals(list[place], target))
            {
                continue;
            }

            list[next] = list[place];
            next++;
        }
    }

    /// <summary>Takes the finished list, filling places that no frame reaches.</summary>
    /// <param name="cache">The arrays kept from earlier slices, by length. The slice decoder only holds the result while it decodes the slice.</param>
    /// <param name="list">The list, one place longer than <paramref name="count"/>.</param>
    /// <param name="count">The length of the list.</param>
    /// <returns>The list.</returns>
    /// <exception cref="InvalidDataException">There is no frame at all to refer to.</exception>
    private static H264ReferencePicture[] Complete(H264ReferencePicture[]?[] cache, H264ReferencePicture?[] list, int count)
    {
        var first = list[0] ?? throw new InvalidDataException("An H.264 inter slice has no reference frame.");
        var result = Cached(cache, count);
        for (var index = 0; index < count; index++)
        {
            result[index] = list[index] ?? first;
        }

        return result;
    }

    /// <summary>Works out the frame number of every short-term frame relative to the frame being decoded.</summary>
    /// <param name="currentFrameNumber">The frame_num of the frame being decoded.</param>
    /// <param name="maxFrameNumber">The range of frame numbers.</param>
    private void UpdateWraps(int currentFrameNumber, int maxFrameNumber)
    {
        foreach (var frame in _frames)
        {
            frame.FrameNumberWrap = frame.FrameNumber > currentFrameNumber ? frame.FrameNumber - maxFrameNumber : frame.FrameNumber;
        }
    }

    /// <summary>Removes the oldest short-term frame when the reference frames are full (clause 8.2.5.3).</summary>
    /// <param name="sequenceParameterSet">The sequence parameter set.</param>
    private void SlideWindow(H264SequenceParameterSet sequenceParameterSet)
    {
        if (_frames.Count < Math.Max(sequenceParameterSet.MaxReferenceFrames, 1))
        {
            return;
        }

        H264ReferencePicture? oldest = null;
        foreach (var frame in _frames)
        {
            if (!frame.IsLongTerm && (oldest is null || frame.FrameNumberWrap < oldest.FrameNumberWrap))
            {
                oldest = frame;
            }
        }

        if (oldest is not null)
        {
            _ = _frames.Remove(oldest);
        }
    }

    /// <summary>Applies the memory management control operations of a slice header (clause 8.2.5.4).</summary>
    /// <param name="current">The frame just decoded.</param>
    /// <param name="operations">The operations.</param>
    /// <param name="currentFrameNumber">The frame_num of the frame just decoded.</param>
    private void ApplyOperations(H264ReferencePicture current, ReadOnlySpan<H264MemoryManagementControlOperation> operations, int currentFrameNumber)
    {
        foreach (var operation in operations)
        {
            switch (operation.Operation)
            {
                case MemoryManagementControlOperationShortToUnused:
                {
                    _ = _frames.Remove(FindShortTerm(currentFrameNumber - (operation.Difference + 1)));
                    break;
                }

                case MemoryManagementControlOperationLongToUnused:
                {
                    RemoveLongTerm(operation.LongTermPictureNumber, null);
                    break;
                }

                case MemoryManagementControlOperationShortToLong:
                {
                    var target = FindShortTerm(currentFrameNumber - (operation.Difference + 1));
                    AssignLongTerm(target, operation.LongTermFrameIndex);
                    break;
                }

                case MemoryManagementControlOperationMaxLongTerm:
                {
                    _maxLongTermFrameIndex = operation.LongTermFrameIndex - 1;
                    RemoveLongTermAbove(_maxLongTermFrameIndex);
                    break;
                }

                case MemoryManagementControlOperationClear:
                {
                    Clear();
                    current.PictureOrderCount = 0;
                    current.FrameNumber = 0;
                    current.FrameNumberWrap = 0;
                    break;
                }

                default:
                {
                    // The last operation: the header reader allows nothing beyond 6, which makes the current frame a long-term one.
                    AssignLongTerm(current, operation.LongTermFrameIndex);
                    break;
                }
            }
        }
    }

    /// <summary>Finds the short-term frame that has a picture number.</summary>
    /// <param name="pictureNumber">The picture number, which counts up through frame number wraps.</param>
    /// <returns>The frame.</returns>
    /// <exception cref="InvalidDataException">No such frame is marked.</exception>
    private H264ReferencePicture FindShortTerm(int pictureNumber)
    {
        foreach (var frame in _frames)
        {
            if (!frame.IsLongTerm && frame.FrameNumberWrap == pictureNumber)
            {
                return frame;
            }
        }

        throw new InvalidDataException("An H.264 slice refers to a reference frame that is not there.");
    }

    /// <summary>Makes a frame a long-term reference with an index, freeing any other frame that has the index.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="index">The long-term frame index.</param>
    private void AssignLongTerm(H264ReferencePicture frame, int index)
    {
        RemoveLongTerm(index, frame);
        frame.IsLongTerm = true;
        frame.LongTermFrameIndex = index;
    }

    /// <summary>Forgets the long-term frames that have an index.</summary>
    /// <param name="index">The long-term frame index.</param>
    /// <param name="keep">A frame to keep even if it has the index, or <see langword="null"/>.</param>
    private void RemoveLongTerm(int index, H264ReferencePicture? keep)
    {
        for (var place = _frames.Count - 1; place >= 0; place--)
        {
            var frame = _frames[place];
            if (frame.IsLongTerm && frame.LongTermFrameIndex == index && !ReferenceEquals(frame, keep))
            {
                _frames.RemoveAt(place);
            }
        }
    }

    /// <summary>Forgets the long-term frames whose index is above a limit.</summary>
    /// <param name="limit">The largest long-term frame index that stays.</param>
    private void RemoveLongTermAbove(int limit)
    {
        for (var place = _frames.Count - 1; place >= 0; place--)
        {
            if (_frames[place].IsLongTerm && _frames[place].LongTermFrameIndex > limit)
            {
                _frames.RemoveAt(place);
            }
        }
    }

    /// <summary>Applies the reference list modification commands of a slice (clause 8.2.4.3).</summary>
    /// <param name="list">The list, one place longer than the slice says.</param>
    /// <param name="commands">The commands.</param>
    /// <param name="count">The length of the list.</param>
    /// <param name="currentFrameNumber">The frame_num of the frame being decoded.</param>
    /// <param name="maxFrameNumber">The range of frame numbers.</param>
    /// <exception cref="InvalidDataException">A command names a frame that is not there.</exception>
    private void Modify(H264ReferencePicture?[] list, ReadOnlySpan<H264ReferenceModification> commands, int count, int currentFrameNumber, int maxFrameNumber)
    {
        var predicted = currentFrameNumber;
        var index = 0;
        foreach (var command in commands)
        {
            if (index >= count)
            {
                break;
            }

            H264ReferencePicture target;
            if (command.Indicator == PickLongTerm)
            {
                target = FindLongTerm(command.Value);
            }
            else
            {
                predicted = StepPictureNumber(predicted, command, maxFrameNumber);
                var pictureNumber = predicted > currentFrameNumber ? predicted - maxFrameNumber : predicted;
                target = FindShortTerm(pictureNumber);
            }

            Insert(list, count, index, target);
            index++;
        }
    }

    /// <summary>Finds a long-term frame by its long-term picture number.</summary>
    /// <param name="longTermPictureNumber">The number.</param>
    /// <returns>The frame.</returns>
    /// <exception cref="InvalidDataException">No such frame is marked.</exception>
    private H264ReferencePicture FindLongTerm(int longTermPictureNumber)
    {
        foreach (var frame in _frames)
        {
            if (frame.IsLongTerm && frame.LongTermFrameIndex == longTermPictureNumber)
            {
                return frame;
            }
        }

        throw new InvalidDataException("An H.264 slice refers to a long-term frame that is not there.");
    }
}
