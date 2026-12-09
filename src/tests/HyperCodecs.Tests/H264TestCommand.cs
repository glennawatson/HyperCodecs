// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>A reference picture marking operation or a reference list modification command a test writes into a slice header.</summary>
/// <param name="Operation">The memory management control operation, or the modification_of_pic_nums_idc.</param>
/// <param name="First">The first argument, when the operation has one.</param>
/// <param name="Second">The second argument, when the operation has one.</param>
internal readonly record struct H264TestCommand(int Operation, int First = 0, int Second = 0)
{
    /// <summary>The modification that subtracts from the picture number.</summary>
    private const int SubtractOperation = 0;

    /// <summary>The modification that adds to the picture number.</summary>
    private const int AddOperation = 1;

    /// <summary>The modification that names a long-term picture.</summary>
    private const int LongTermOperation = 2;

    /// <summary>The marking operation that unmarks a short-term picture.</summary>
    private const int UnmarkShortOperation = 1;

    /// <summary>The marking operation that unmarks a long-term picture.</summary>
    private const int UnmarkLongOperation = 2;

    /// <summary>The marking operation that turns a short-term picture into a long-term one.</summary>
    private const int ShortToLongOperation = 3;

    /// <summary>The marking operation that sets the highest long-term index.</summary>
    private const int MaxLongIndexOperation = 4;

    /// <summary>The marking operation that unmarks everything and resets the picture order.</summary>
    private const int ClearOperation = 5;

    /// <summary>The marking operation that makes the current picture a long-term one.</summary>
    private const int CurrentToLongOperation = 6;

    /// <summary>Gets a value indicating whether a marking operation writes its first argument.</summary>
    internal bool HasMarkingArgument => Operation != ClearOperation;

    /// <summary>Gets a value indicating whether a marking operation writes a second argument.</summary>
    internal bool HasSecondMarkingArgument => Operation == ShortToLongOperation;

    /// <summary>Makes a modification that subtracts from the picture number of the current picture.</summary>
    /// <param name="differenceMinusOne">The coded difference, one less than the distance.</param>
    /// <returns>The command.</returns>
    internal static H264TestCommand SubtractShortTerm(int differenceMinusOne) => new(SubtractOperation, differenceMinusOne);

    /// <summary>Makes a modification that adds to the picture number of the current picture.</summary>
    /// <param name="differenceMinusOne">The coded difference, one less than the distance.</param>
    /// <returns>The command.</returns>
    internal static H264TestCommand AddShortTerm(int differenceMinusOne) => new(AddOperation, differenceMinusOne);

    /// <summary>Makes a modification that names a long-term picture.</summary>
    /// <param name="number">The long-term picture number.</param>
    /// <returns>The command.</returns>
    internal static H264TestCommand ByLongTermNumber(int number) => new(LongTermOperation, number);

    /// <summary>Makes an operation that unmarks a short-term picture.</summary>
    /// <param name="differenceMinusOne">The coded difference to the picture, one less than the distance.</param>
    /// <returns>The command.</returns>
    internal static H264TestCommand UnmarkShortTerm(int differenceMinusOne) => new(UnmarkShortOperation, differenceMinusOne);

    /// <summary>Makes an operation that unmarks a long-term picture.</summary>
    /// <param name="number">The long-term picture number.</param>
    /// <returns>The command.</returns>
    internal static H264TestCommand UnmarkLongTerm(int number) => new(UnmarkLongOperation, number);

    /// <summary>Makes an operation that turns a short-term picture into a long-term one.</summary>
    /// <param name="differenceMinusOne">The coded difference to the picture, one less than the distance.</param>
    /// <param name="index">The long-term frame index to give it.</param>
    /// <returns>The command.</returns>
    internal static H264TestCommand ShortToLongTerm(int differenceMinusOne, int index) => new(ShortToLongOperation, differenceMinusOne, index);

    /// <summary>Makes an operation that sets how many long-term indexes there are.</summary>
    /// <param name="indexCount">The highest index plus one.</param>
    /// <returns>The command.</returns>
    internal static H264TestCommand SetLongTermIndexCount(int indexCount) => new(MaxLongIndexOperation, indexCount);

    /// <summary>Makes an operation that unmarks every picture.</summary>
    /// <returns>The command.</returns>
    internal static H264TestCommand ClearAll() => new(ClearOperation);

    /// <summary>Makes an operation that turns the current picture into a long-term one.</summary>
    /// <param name="index">The long-term frame index to give it.</param>
    /// <returns>The command.</returns>
    internal static H264TestCommand CurrentToLongTerm(int index) => new(CurrentToLongOperation, index);
}
