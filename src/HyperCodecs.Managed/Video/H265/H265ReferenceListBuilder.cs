// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H265;

/// <summary>Builds the reference picture lists of a slice from the reference picture set (8.3.4).</summary>
internal static class H265ReferenceListBuilder
{
    /// <summary>Builds both lists and records them in the slice context and in the picture.</summary>
    /// <param name="context">The slice context, whose header is set.</param>
    /// <param name="set">The reference picture set of the picture.</param>
    /// <exception cref="InvalidDataException">A P or B slice has no reference picture to refer to.</exception>
    internal static void Build(H265SliceContext context, H265ReferencePictureSet set)
    {
        var header = context.Header;
        context.ReferenceList0.Clear();
        context.ReferenceList1.Clear();
        if (header.SliceType != H265SliceType.I)
        {
            var total = set.ShortTermCurrentBefore.Count + set.ShortTermCurrentAfter.Count + set.LongTermCurrent.Count;
            if (total == 0)
            {
                throw new InvalidDataException("An H.265 inter slice has no reference pictures.");
            }

            BuildList(
                context,
                context.ReferenceList0,
                new(header.References.NumberReferenceIndexL0, header.References.ModificationL0),
                set.ShortTermCurrentBefore,
                set.ShortTermCurrentAfter,
                set.LongTermCurrent);
            if (header.SliceType == H265SliceType.B)
            {
                BuildList(
                    context,
                    context.ReferenceList1,
                    new(header.References.NumberReferenceIndexL1, header.References.ModificationL1),
                    set.ShortTermCurrentAfter,
                    set.ShortTermCurrentBefore,
                    set.LongTermCurrent);
            }
        }

        context.NoBackwardPrediction = IsNoBackward(context);
        context.Picture.NextSliceReferences().Set(context.ReferenceList0, context.ReferenceList1);
    }

    /// <summary>Tells whether every reference picture of the slice comes before the current picture or at the same time in output order.</summary>
    /// <param name="context">The slice context.</param>
    /// <returns>The NoBackwardPredFlag.</returns>
    private static bool IsNoBackward(H265SliceContext context)
    {
        var pictureOrderCount = context.Picture.PictureOrderCount;
        foreach (var picture in context.ReferenceList0)
        {
            if (picture.PictureOrderCount > pictureOrderCount)
            {
                return false;
            }
        }

        foreach (var picture in context.ReferenceList1)
        {
            if (picture.PictureOrderCount > pictureOrderCount)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>Builds one list (8-8 and 8-10): the three groups in turn, repeated to fill the list, then optionally reordered.</summary>
    /// <param name="context">The slice context, whose work area holds the initial list.</param>
    /// <param name="list">Receives the list, which must be empty.</param>
    /// <param name="shape">The length of the list and its reordering.</param>
    /// <param name="first">The group that comes first.</param>
    /// <param name="second">The group that comes second.</param>
    /// <param name="longTerm">The long-term group.</param>
    private static void BuildList(H265SliceContext context, List<H265Picture> list, H265ListShape shape, List<H265Picture> first, List<H265Picture> second, List<H265Picture> longTerm)
    {
        var length = Math.Max(shape.Count, first.Count + second.Count + longTerm.Count);
        var initial = context.ReferenceInitial;
        initial.Clear();
        while (initial.Count < length)
        {
            Append(initial, length, first);
            Append(initial, length, second);
            Append(initial, length, longTerm);
        }

        for (var index = 0; index < shape.Count; index++)
        {
            list.Add(shape.Modification is null ? initial[index] : initial[shape.Modification[index]]);
        }
    }

    /// <summary>Appends a group to the initial list, stopping when the list is full.</summary>
    /// <param name="target">The initial list.</param>
    /// <param name="length">The length the initial list grows to.</param>
    /// <param name="group">The group.</param>
    private static void Append(List<H265Picture> target, int length, List<H265Picture> group)
    {
        for (var index = 0; index < group.Count && target.Count < length; index++)
        {
            target.Add(group[index]);
        }
    }
}
