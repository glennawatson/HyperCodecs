// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Images.Jpeg2000;

/// <summary>The Part 1 code-block style bits in T.800 Table A.19.</summary>
[Flags]
public enum Jpeg2000BlockStyle
{
    /// <summary>Continuous arithmetic coding with ordinary context formation.</summary>
    None = 0,

    /// <summary>Codes lower significance-propagation and refinement passes as raw bits.</summary>
    Bypass = 1 << 0,

    /// <summary>Resets the MQ contexts after each pass.</summary>
    ResetContexts = 1 << 1,

    /// <summary>Terminates the codeword after every coding pass.</summary>
    TerminateEachPass = 1 << 2,

    /// <summary>Ignores neighbors from the next four-row stripe.</summary>
    VerticalCausal = 1 << 3,

    /// <summary>Uses predictable termination to permit extra error detection.</summary>
    PredictableTermination = 1 << 4,

    /// <summary>Includes a segmentation symbol after each cleanup pass.</summary>
    SegmentationSymbols = 1 << 5,

    /// <summary>All code-block style bits defined by Part 1.</summary>
    All = Bypass | ResetContexts | TerminateEachPass | VerticalCausal | PredictableTermination | SegmentationSymbols,
}
