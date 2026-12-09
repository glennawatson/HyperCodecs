// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H265;

/// <summary>Checks that a stream uses only the coding tools this decoder implements.</summary>
internal static class H265Support
{
    /// <summary>Checks a sequence parameter set.</summary>
    /// <param name="sequenceParameterSet">The set.</param>
    /// <exception cref="NotSupportedException">The set uses a tool that is not implemented.</exception>
    internal static void Check(H265SequenceParameterSet sequenceParameterSet)
    {
        if (sequenceParameterSet.Range.ExtendedPrecision || sequenceParameterSet.Range.CabacBypassAlignment)
        {
            throw new NotSupportedException("H.265 extended precision processing and bypass alignment are not supported.");
        }

        if (sequenceParameterSet.SeparatePlanes)
        {
            throw new NotSupportedException("H.265 with separate colour planes is not supported.");
        }
    }

    /// <summary>Checks a picture parameter set.</summary>
    /// <param name="pictureParameterSet">The set.</param>
    /// <exception cref="NotSupportedException">The set uses a tool that is not implemented.</exception>
    internal static void Check(H265PictureParameterSet pictureParameterSet)
    {
        if (pictureParameterSet.Range.CrossComponentPrediction)
        {
            throw new NotSupportedException("H.265 cross-component prediction is not supported.");
        }
    }
}
