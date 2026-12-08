// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H265;

/// <summary>Works out a predicted short-term reference picture set from the set it refers to (equations 7-61 and 7-62).</summary>
internal readonly ref struct H265ReferencePictureSetPrediction
{
    /// <summary>The set that is predicted from.</summary>
    private readonly H265ShortTermReferencePictureSet _source;

    /// <summary>The offset added to every distance of the source.</summary>
    private readonly int _deltaReferencePictureSet;

    /// <summary>The used_by_curr_pic_flag of each source entry, then of the offset itself.</summary>
    private readonly ReadOnlySpan<bool> _used;

    /// <summary>The use_delta_flag of each source entry, then of the offset itself.</summary>
    private readonly ReadOnlySpan<bool> _useDelta;

    /// <summary>Initializes a new instance of the <see cref="H265ReferencePictureSetPrediction"/> struct.</summary>
    /// <param name="source">The set that is predicted from.</param>
    /// <param name="deltaReferencePictureSet">The offset added to every distance of the source.</param>
    /// <param name="used">The used_by_curr_pic_flag of each source entry, then of the offset itself.</param>
    /// <param name="useDelta">The use_delta_flag of each source entry, then of the offset itself.</param>
    internal H265ReferencePictureSetPrediction(H265ShortTermReferencePictureSet source, int deltaReferencePictureSet, ReadOnlySpan<bool> used, ReadOnlySpan<bool> useDelta)
    {
        _source = source;
        _deltaReferencePictureSet = deltaReferencePictureSet;
        _used = used;
        _useDelta = useDelta;
    }

    /// <summary>Builds the predicted set.</summary>
    /// <param name="target">Receives the set; what it held is replaced.</param>
    /// <exception cref="InvalidDataException">The set is larger than a decoded picture buffer.</exception>
    internal void Derive(H265ShortTermReferencePictureSet target)
    {
        target.Clear();
        var earlier = _source.EarlierCount;
        var later = _source.LaterCount;
        var self = earlier + later;

        for (var innerIndex = later - 1; innerIndex >= 0; innerIndex--)
        {
            AddEarlier(_source.DeltaPictureOrderCountS1[innerIndex] + _deltaReferencePictureSet, earlier + innerIndex, target);
        }

        AddEarlier(_deltaReferencePictureSet, self, target);
        for (var secondIndex = 0; secondIndex < earlier; secondIndex++)
        {
            AddEarlier(_source.DeltaPictureOrderCountS0[secondIndex] + _deltaReferencePictureSet, secondIndex, target);
        }

        for (var nestedIndex = earlier - 1; nestedIndex >= 0; nestedIndex--)
        {
            AddLater(_source.DeltaPictureOrderCountS0[nestedIndex] + _deltaReferencePictureSet, nestedIndex, target);
        }

        AddLater(_deltaReferencePictureSet, self, target);
        for (var innerIndex = 0; innerIndex < later; innerIndex++)
        {
            AddLater(_source.DeltaPictureOrderCountS1[innerIndex] + _deltaReferencePictureSet, earlier + innerIndex, target);
        }
    }

    /// <summary>Adds an entry to the earlier pictures when it is before the current picture and is kept.</summary>
    /// <param name="distance">The entry's distance after the offset.</param>
    /// <param name="flagIndex">The index of the entry's flags.</param>
    /// <param name="target">The set being built.</param>
    private void AddEarlier(int distance, int flagIndex, H265ShortTermReferencePictureSet target)
    {
        if (_useDelta[flagIndex] && distance < 0)
        {
            target.AddEarlier(distance, _used[flagIndex]);
        }
    }

    /// <summary>Adds an entry to the later pictures when it is after the current picture and is kept.</summary>
    /// <param name="distance">The entry's distance after the offset.</param>
    /// <param name="flagIndex">The index of the entry's flags.</param>
    /// <param name="target">The set being built.</param>
    private void AddLater(int distance, int flagIndex, H265ShortTermReferencePictureSet target)
    {
        if (_useDelta[flagIndex] && distance > 0)
        {
            target.AddLater(distance, _used[flagIndex]);
        }
    }
}
