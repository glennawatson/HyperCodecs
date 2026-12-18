// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.H264;

/// <summary>An entry of a reference picture list: a frame, or one field of a frame, and what the slice needs to know about it.</summary>
[DebuggerDisplay("H264FullReferenceListEntry: {Structure} of frame {Frame?.UniqueIdentifier}, order {Order}")]
internal sealed class H264FullReferenceListEntry
{
    /// <summary>The number of ways a picture of a frame can be referred to, which gives each its own range of identities.</summary>
    internal const int StructureCount = 4;

    /// <summary>Gets the frame the entry refers to, or <see langword="null"/> when the entry names no picture.</summary>
    internal H264FullFrame? Frame { get; private set; }

    /// <summary>Gets which part of the frame the entry refers to.</summary>
    internal H264FullStructure Structure { get; private set; }

    /// <summary>Gets a value indicating whether the picture is a long-term reference.</summary>
    internal bool LongTerm { get; private set; }

    /// <summary>Gets the picture order count of the picture the entry refers to.</summary>
    internal int Order { get; private set; }

    /// <summary>Gets the identity of the picture, which tells fields and frames apart and changes when the frame's memory is reused.</summary>
    internal int Identifier => Frame is null ? -1 : (Frame.UniqueIdentifier * StructureCount) + (int)Structure;

    /// <summary>Gets the picture order count of a frame or of one of its fields.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="structure">Which part of it.</param>
    /// <returns>The count.</returns>
    internal static int OrderOf(H264FullFrame frame, H264FullStructure structure) => structure switch
    {
        H264FullStructure.Top => frame.TopOrder,
        H264FullStructure.Bottom => frame.BottomOrder,
        _ => frame.Order,
    };

    /// <summary>Makes the entry refer to a picture.</summary>
    /// <param name="frame">The frame.</param>
    /// <param name="structure">Which part of it.</param>
    /// <param name="longTerm">Whether the picture is a long-term reference.</param>
    internal void Set(H264FullFrame? frame, H264FullStructure structure, bool longTerm)
    {
        Frame = frame;
        Structure = structure;
        LongTerm = longTerm;
        Order = frame is null ? 0 : OrderOf(frame, structure);
    }

    /// <summary>Copies another entry.</summary>
    /// <param name="other">The entry.</param>
    internal void CopyFrom(H264FullReferenceListEntry other)
    {
        ArgumentNullException.ThrowIfNull(other);
        Frame = other.Frame;
        Structure = other.Structure;
        LongTerm = other.LongTerm;
        Order = other.Order;
    }
}
