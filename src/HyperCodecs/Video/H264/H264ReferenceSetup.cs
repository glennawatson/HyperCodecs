// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;
using System.Runtime.InteropServices;

namespace HyperCodecs.H264;

/// <summary>The part of a slice header that says which pictures the slice refers to and how it weights them. It is filled again for each slice, so its lists keep their storage.</summary>
[DebuggerDisplay("H264ReferenceSetup: {NumberReferenceIndexList0} and {NumberReferenceIndexList1} pictures")]
internal sealed class H264ReferenceSetup
{
    /// <summary>The operations that reorder reference list 0.</summary>
    private readonly List<H264ReferenceModification> _modificationsList0 = [];

    /// <summary>The operations that reorder reference list 1.</summary>
    private readonly List<H264ReferenceModification> _modificationsList1 = [];

    /// <summary>The explicit weights, which count only when <see cref="HasWeights"/> is set.</summary>
    private readonly H264WeightTable _table = new();

    /// <summary>Gets or sets a value indicating whether direct prediction in a B slice works from neighbours in space rather than in time.</summary>
    internal bool DirectSpatialMotionVectorPrediction { get; set; }

    /// <summary>Gets or sets the number of pictures in reference list 0.</summary>
    internal int NumberReferenceIndexList0 { get; set; }

    /// <summary>Gets or sets the number of pictures in reference list 1.</summary>
    internal int NumberReferenceIndexList1 { get; set; }

    /// <summary>Gets or sets a value indicating whether the slice sends explicit weights.</summary>
    internal bool HasWeights { get; set; }

    /// <summary>Gets the operations that reorder reference list 0, which the caller fills.</summary>
    internal List<H264ReferenceModification> ListModificationsList0 => _modificationsList0;

    /// <summary>Gets the operations that reorder reference list 1, which the caller fills.</summary>
    internal List<H264ReferenceModification> ListModificationsList1 => _modificationsList1;

    /// <summary>Gets the operations that reorder reference list 0.</summary>
    internal ReadOnlySpan<H264ReferenceModification> ModificationsList0 => CollectionsMarshal.AsSpan(_modificationsList0);

    /// <summary>Gets the operations that reorder reference list 1.</summary>
    internal ReadOnlySpan<H264ReferenceModification> ModificationsList1 => CollectionsMarshal.AsSpan(_modificationsList1);

    /// <summary>Gets the explicit weights, or <see langword="null"/> when the slice sends none.</summary>
    internal H264WeightTable? Weights => HasWeights ? _table : null;

    /// <summary>Gets the table that holds the weights, which the caller fills after setting <see cref="HasWeights"/>.</summary>
    internal H264WeightTable WeightStorage => _table;

    /// <summary>Makes the setup the same as another.</summary>
    /// <param name="source">The setup to copy.</param>
    internal void CopyFrom(H264ReferenceSetup source)
    {
        DirectSpatialMotionVectorPrediction = source.DirectSpatialMotionVectorPrediction;
        NumberReferenceIndexList0 = source.NumberReferenceIndexList0;
        NumberReferenceIndexList1 = source.NumberReferenceIndexList1;
        HasWeights = source.HasWeights;
        _modificationsList0.Clear();
        _modificationsList0.AddRange(source.ModificationsList0);
        _modificationsList1.Clear();
        _modificationsList1.AddRange(source.ModificationsList1);
        if (source.HasWeights)
        {
            _table.CopyFrom(source._table);
        }
    }

    /// <summary>Empties the setup, ready to be read into.</summary>
    internal void Clear()
    {
        DirectSpatialMotionVectorPrediction = false;
        NumberReferenceIndexList0 = 0;
        NumberReferenceIndexList1 = 0;
        HasWeights = false;
        _modificationsList0.Clear();
        _modificationsList1.Clear();
        _table.Clear();
    }
}
