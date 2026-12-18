// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Diagnostics;

namespace HyperCodecs.H264;

/// <summary>The motion of every macroblock of a picture for one reference list: vectors per 4x4 block, references per 8x8 group.</summary>
[DebuggerDisplay("H264MotionField: {RefIdx.Length} groups")]
internal sealed class H264MotionField
{
    /// <summary>Initializes a new instance of the <see cref="H264MotionField"/> class.</summary>
    /// <param name="macroblocks">The macroblocks in the picture.</param>
    internal H264MotionField(int macroblocks)
    {
        MotionVectorX = new short[macroblocks * H264Picture.BlocksPerMacroblock];
        MotionVectorY = new short[macroblocks * H264Picture.BlocksPerMacroblock];
        MotionVectorDifferenceX = new byte[macroblocks * H264Picture.BlocksPerMacroblock];
        MotionVectorDifferenceY = new byte[macroblocks * H264Picture.BlocksPerMacroblock];
        ReferenceIndex = new sbyte[macroblocks * H264Picture.GroupsPerMacroblock];
        ReferenceUniqueIdentifier = new int[macroblocks * H264Picture.GroupsPerMacroblock];
        Array.Fill(ReferenceIndex, H264Picture.NoReference);
        Array.Fill(ReferenceUniqueIdentifier, H264Picture.NoReference);
    }

    /// <summary>Gets the horizontal motion vector of each 4x4 block of each macroblock, in quarter samples, by raster position in the macroblock.</summary>
    internal short[] MotionVectorX { get; }

    /// <summary>Gets the vertical motion vector of each 4x4 block of each macroblock, in quarter samples.</summary>
    internal short[] MotionVectorY { get; }

    /// <summary>Gets the size of the horizontal motion vector difference of each 4x4 block, limited to 255, which CABAC contexts need.</summary>
    internal byte[] MotionVectorDifferenceX { get; }

    /// <summary>Gets the size of the vertical motion vector difference of each 4x4 block, limited to 255.</summary>
    internal byte[] MotionVectorDifferenceY { get; }

    /// <summary>Gets the reference index of each 8x8 group of each macroblock, or -1 when the group does not use this list.</summary>
    internal sbyte[] ReferenceIndex { get; }

    /// <summary>Gets the identity of the frame each 8x8 group refers to, or -1 when it does not use this list.</summary>
    internal int[] ReferenceUniqueIdentifier { get; }

    /// <summary>Returns the field to the state a new one has.</summary>
    internal void Recycle()
    {
        Array.Clear(MotionVectorX);
        Array.Clear(MotionVectorY);
        Array.Clear(MotionVectorDifferenceX);
        Array.Clear(MotionVectorDifferenceY);
        Array.Fill(ReferenceIndex, H264Picture.NoReference);
        Array.Fill(ReferenceUniqueIdentifier, H264Picture.NoReference);
    }

    /// <summary>Marks a macroblock as using nothing from this list.</summary>
    /// <param name="address">The macroblock's address.</param>
    internal void Clear(int address)
    {
        Array.Fill(ReferenceIndex, H264Picture.NoReference, address * H264Picture.GroupsPerMacroblock, H264Picture.GroupsPerMacroblock);
        Array.Fill(ReferenceUniqueIdentifier, H264Picture.NoReference, address * H264Picture.GroupsPerMacroblock, H264Picture.GroupsPerMacroblock);
        Array.Clear(MotionVectorX, address * H264Picture.BlocksPerMacroblock, H264Picture.BlocksPerMacroblock);
        Array.Clear(MotionVectorY, address * H264Picture.BlocksPerMacroblock, H264Picture.BlocksPerMacroblock);
        Array.Clear(MotionVectorDifferenceX, address * H264Picture.BlocksPerMacroblock, H264Picture.BlocksPerMacroblock);
        Array.Clear(MotionVectorDifferenceY, address * H264Picture.BlocksPerMacroblock, H264Picture.BlocksPerMacroblock);
    }
}
