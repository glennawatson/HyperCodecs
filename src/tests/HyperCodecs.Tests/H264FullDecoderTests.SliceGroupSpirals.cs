// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Checks the slice groups that grow in a spiral and the slice groups of frames that are coded in field macroblock rows.</summary>
public sealed partial class H264FullDecoderTests
{
    /// <summary>The number of macroblock rows of a frame coded as fields in this test.</summary>
    private const int FieldRows = 4;

    /// <summary>The number of macroblocks in a row in this test.</summary>
    private const int FieldColumns = 2;

    /// <summary>The number of map units the first slice group takes in this test.</summary>
    private const int FieldGroupUnits = 2;

    /// <summary>Checks the box-out map against the spiral that clause 8.2.2.4 describes, for both directions and every size of the first group.</summary>
    /// <param name="width">The width in macroblocks.</param>
    /// <param name="height">The height in map units.</param>
    /// <param name="reversed">Whether the direction flag is set.</param>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    [Arguments(4, 4, false)]
    [Arguments(4, 4, true)]
    [Arguments(5, 3, false)]
    [Arguments(5, 3, true)]
    [Arguments(3, 5, false)]
    [Arguments(3, 5, true)]
    [Arguments(1, 3, false)]
    [Arguments(1, 3, true)]
    [Arguments(3, 1, false)]
    [Arguments(3, 1, true)]
    public async Task SliceGroups_BoxOut_FollowTheSpiralOfTheStandard(int width, int height, bool reversed)
    {
        var pictureParameterSet = new H264TestPictureParameterSet { SliceGroupCount = TwoGroups, SliceGroupMapType = BoxOutMap, ChangeDirection = reversed };
        var sequenceParameterSet = ExtendedSequenceParameterSet();
        sequenceParameterSet.WidthMacroblocks = width;
        sequenceParameterSet.HeightMapUnits = height;
        for (var cycle = 0; cycle <= width * height; cycle++)
        {
            await AssertGroupedFrame(sequenceParameterSet, pictureParameterSet, BoxOutLayout(width, height, reversed, cycle), cycle, false);
        }
    }

    /// <summary>Checks that a frame coded as pairs of field macroblock rows, without adaptive pairs, takes each map unit for two rows of macroblocks.</summary>
    /// <returns>A task representing the asynchronous test.</returns>
    [Test]
    public async Task SliceGroups_FrameOfFieldRows_TakeAMapUnitForTwoRows()
    {
        var sequenceParameterSet = ExtendedSequenceParameterSet();
        sequenceParameterSet.FrameMacroblocksOnly = false;
        var pictureParameterSet = new H264TestPictureParameterSet { SliceGroupCount = TwoGroups, SliceGroupMapType = RasterMap };
        var layout = new string('A', FieldGroupUnits * FieldColumns) + new string('B', (FieldRows - FieldGroupUnits) * FieldColumns);
        await AssertGroupedFrame(sequenceParameterSet, pictureParameterSet, layout, FieldGroupUnits, false);
    }

    /// <summary>Works out the slice groups of a box-out map the way the standard writes it down.</summary>
    /// <param name="width">The width in map units.</param>
    /// <param name="height">The height in map units.</param>
    /// <param name="reversed">The slice group change direction flag.</param>
    /// <param name="inGroupZero">The number of map units in the first slice group.</param>
    /// <returns>One letter for each map unit: A for the first slice group and B for the second.</returns>
    private static string BoxOutLayout(int width, int height, bool reversed, int inGroupZero)
    {
        var units = new char[width * height];
        Array.Fill(units, 'B');
        var walk = new SpiralWalk(width, height, reversed ? 1 : 0);
        for (var filled = 0; filled < inGroupZero;)
        {
            var at = (walk.Y * width) + walk.X;
            filled += units[at] == 'B' ? 1 : 0;
            units[at] = 'A';
            walk.Advance();
        }

        return new(units);
    }

    /// <summary>The position and bounds of the walk that clause 8.2.2.4 makes from the middle of the picture outwards.</summary>
    private sealed class SpiralWalk
    {
        /// <summary>The width in map units.</summary>
        private readonly int _width;

        /// <summary>The height in map units.</summary>
        private readonly int _height;

        /// <summary>The slice group change direction flag, 0 or 1.</summary>
        private readonly int _flag;

        /// <summary>The leftmost column reached so far.</summary>
        private int _left;

        /// <summary>The top row reached so far.</summary>
        private int _top;

        /// <summary>The rightmost column reached so far.</summary>
        private int _right;

        /// <summary>The bottom row reached so far.</summary>
        private int _bottom;

        /// <summary>The step along the columns.</summary>
        private int _directionX;

        /// <summary>The step along the rows.</summary>
        private int _directionY;

        /// <summary>Initializes a new instance of the <see cref="SpiralWalk"/> class.</summary>
        /// <param name="width">The width in map units.</param>
        /// <param name="height">The height in map units.</param>
        /// <param name="flag">The slice group change direction flag.</param>
        internal SpiralWalk(int width, int height, int flag)
        {
            _width = width;
            _height = height;
            _flag = flag;
            X = (width - flag) / PairSize;
            Y = (height - flag) / PairSize;
            _left = X;
            _top = Y;
            _right = X;
            _bottom = Y;
            _directionX = flag - 1;
            _directionY = flag;
        }

        /// <summary>Gets the column of the walk.</summary>
        internal int X { get; private set; }

        /// <summary>Gets the row of the walk.</summary>
        internal int Y { get; private set; }

        /// <summary>Moves to the next map unit, widening the box when the walk reaches its edge.</summary>
        internal void Advance()
        {
            if (_directionX == -1 && X == _left)
            {
                _left = Math.Max(_left - 1, 0);
                Turn(_left, true, 0, (PairSize * _flag) - 1);
            }
            else if (_directionX == 1 && X == _right)
            {
                _right = Math.Min(_right + 1, _width - 1);
                Turn(_right, true, 0, 1 - (PairSize * _flag));
            }
            else if (_directionY == -1 && Y == _top)
            {
                _top = Math.Max(_top - 1, 0);
                Turn(_top, false, 1 - (PairSize * _flag), 0);
            }
            else if (_directionY == 1 && Y == _bottom)
            {
                _bottom = Math.Min(_bottom + 1, _height - 1);
                Turn(_bottom, false, (PairSize * _flag) - 1, 0);
            }
            else
            {
                X += _directionX;
                Y += _directionY;
            }
        }

        /// <summary>Moves onto a new edge of the box and sets the next direction.</summary>
        /// <param name="edge">The column or row of the edge.</param>
        /// <param name="isColumn">Whether the edge is a column.</param>
        /// <param name="directionX">The new step along the columns.</param>
        /// <param name="directionY">The new step along the rows.</param>
        private void Turn(int edge, bool isColumn, int directionX, int directionY)
        {
            if (isColumn)
            {
                X = edge;
            }
            else
            {
                Y = edge;
            }

            _directionX = directionX;
            _directionY = directionY;
        }
    }
}
