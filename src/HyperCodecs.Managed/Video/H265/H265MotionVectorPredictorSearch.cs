// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.CompilerServices;

namespace HyperCodecs.H265;

/// <summary>Searches the neighbours of a prediction block for spatial motion vector predictors (8.5.3.2.7).</summary>
internal readonly ref struct H265MotionVectorPredictorSearch
{
    /// <summary>The reference lists of a slice.</summary>
    private const int ListCount = 2;

    /// <summary>The slice context.</summary>
    private readonly H265SliceContext _context;

    /// <summary>The prediction block.</summary>
    private readonly H265PredictionUnitBlock _block;

    /// <summary>The reference list the vector is for.</summary>
    private readonly int _list;

    /// <summary>The picture the vector is for.</summary>
    private readonly H265Picture _target;

    /// <summary>Whether that picture is a long-term picture.</summary>
    private readonly bool _targetLong;

    /// <summary>Initializes a new instance of the <see cref="H265MotionVectorPredictorSearch"/> struct.</summary>
    /// <param name="context">The slice context.</param>
    /// <param name="block">The prediction block.</param>
    /// <param name="list">The reference list.</param>
    /// <param name="referenceIndex">The reference index in that list.</param>
    internal H265MotionVectorPredictorSearch(H265SliceContext context, in H265PredictionUnitBlock block, int list, int referenceIndex)
    {
        _context = context;
        _block = block;
        _list = list;
        _target = (list == 0 ? context.ReferenceList0 : context.ReferenceList1)[referenceIndex];
        _targetLong = context.IsLongTerm(list, referenceIndex);
        var area = block.Area;
        IsScaled = H265PredictionUnitAvailability.IsAvailable(context, block, area.X - 1, area.Y + area.Height)
            || H265PredictionUnitAvailability.IsAvailable(context, block, area.X - 1, area.Y + area.Height - 1);
    }

    /// <summary>Gets a value indicating whether a left neighbour is available, which decides whether the above candidates may use scaling.</summary>
    internal bool IsScaled { get; }

    /// <summary>Finds the left candidate: first a neighbour referring to the same picture, then one whose vector can be scaled.</summary>
    /// <param name="vector">Receives the candidate.</param>
    /// <returns><see langword="true"/> when a candidate was found.</returns>
    internal bool FindLeft(out MotionVector vector)
    {
        var area = _block.Area;
        var x = area.X - 1;
        var below = area.Y + area.Height;
        return TryExact(x, below, out vector)
            || TryExact(x, below - 1, out vector)
            || TryScaled(x, below, out vector)
            || TryScaled(x, below - 1, out vector);
    }

    /// <summary>Finds the above candidate among neighbours that refer to the same picture.</summary>
    /// <param name="vector">Receives the candidate.</param>
    /// <returns><see langword="true"/> when a candidate was found.</returns>
    internal bool FindAbove(out MotionVector vector)
    {
        var area = _block.Area;
        var y = area.Y - 1;
        return TryExact(area.X + area.Width, y, out vector)
            || TryExact(area.X + area.Width - 1, y, out vector)
            || TryExact(area.X - 1, y, out vector);
    }

    /// <summary>Finds the above candidate allowing its vector to be scaled.</summary>
    /// <param name="vector">Receives the candidate.</param>
    /// <returns><see langword="true"/> when a candidate was found.</returns>
    internal bool FindAboveScaled(out MotionVector vector)
    {
        var area = _block.Area;
        var y = area.Y - 1;
        return TryScaled(area.X + area.Width, y, out vector)
            || TryScaled(area.X + area.Width - 1, y, out vector)
            || TryScaled(area.X - 1, y, out vector);
    }

    /// <summary>Tells whether a motion uses a list.</summary>
    /// <param name="motion">The motion.</param>
    /// <param name="list">The list.</param>
    /// <returns><see langword="true"/> when the list is used.</returns>
    private static bool Uses(H265PredictionUnitMotion motion, int list) => list == 0 ? motion.UsesList0 : motion.UsesList1;

    /// <summary>Gets the reference index of a motion for a list.</summary>
    /// <param name="motion">The motion.</param>
    /// <param name="list">The list.</param>
    /// <returns>The index.</returns>
    private static int ReferenceIndexOf(H265PredictionUnitMotion motion, int list) => list == 0 ? motion.ReferenceIndex0 : motion.ReferenceIndex1;

    /// <summary>Gets the vector of a motion for a list.</summary>
    /// <param name="motion">The motion.</param>
    /// <param name="list">The list.</param>
    /// <returns>The vector.</returns>
    private static MotionVector VectorOf(H265PredictionUnitMotion motion, int list) => list == 0 ? motion.Vector0 : motion.Vector1;

    /// <summary>Tries a neighbour whose motion refers to the same picture as the target.</summary>
    /// <param name="x">The neighbour's column.</param>
    /// <param name="y">The neighbour's row.</param>
    /// <param name="vector">Receives the vector.</param>
    /// <returns><see langword="true"/> when the neighbour qualifies.</returns>
    private bool TryExact(int x, int y, out MotionVector vector)
    {
        vector = default;
        if (!H265PredictionUnitAvailability.IsAvailable(_context, _block, x, y))
        {
            return false;
        }

        var motion = _context.Picture.Motion[_context.Picture.GridIndex(x, y)];
        var other = 1 - _list;
        if (Uses(motion, _list) && ReferencePicture(_list, ReferenceIndexOf(motion, _list)).PictureOrderCount == _target.PictureOrderCount)
        {
            vector = VectorOf(motion, _list);
            return true;
        }

        if (Uses(motion, other) && ReferencePicture(other, ReferenceIndexOf(motion, other)).PictureOrderCount == _target.PictureOrderCount)
        {
            vector = VectorOf(motion, other);
            return true;
        }

        return false;
    }

    /// <summary>Tries a neighbour whose motion refers to a picture of the same kind (short or long term) as the target, scaling the vector by distance when the pictures differ.</summary>
    /// <param name="x">The neighbour's column.</param>
    /// <param name="y">The neighbour's row.</param>
    /// <param name="vector">Receives the vector.</param>
    /// <returns><see langword="true"/> when the neighbour qualifies.</returns>
    private bool TryScaled(int x, int y, out MotionVector vector)
    {
        vector = default;
        if (!H265PredictionUnitAvailability.IsAvailable(_context, _block, x, y))
        {
            return false;
        }

        var motion = _context.Picture.Motion[_context.Picture.GridIndex(x, y)];
        var targetLong = _targetLong;
        for (var step = 0; step < ListCount; step++)
        {
            var list = step == 0 ? _list : 1 - _list;
            if (!Uses(motion, list))
            {
                continue;
            }

            var neighbour = ReferencePicture(list, ReferenceIndexOf(motion, list));
            if (_context.IsLongTerm(list, ReferenceIndexOf(motion, list)) != targetLong)
            {
                continue;
            }

            vector = VectorOf(motion, list);
            if (neighbour.PictureOrderCount != _target.PictureOrderCount && !targetLong)
            {
                var current = _context.Picture.PictureOrderCount;
                vector = H265MotionScaling.Scale(vector, current - neighbour.PictureOrderCount, current - _target.PictureOrderCount);
            }

            return true;
        }

        return false;
    }

    /// <summary>Gets a reference picture of the current slice.</summary>
    /// <param name="list">The list.</param>
    /// <param name="referenceIndex">The index.</param>
    /// <returns>The picture.</returns>
    [MethodImpl(MethodImplOptions.AggressiveInlining)]
    private H265Picture ReferencePicture(int list, int referenceIndex) => (list == 0 ? _context.ReferenceList0 : _context.ReferenceList1)[referenceIndex];
}
