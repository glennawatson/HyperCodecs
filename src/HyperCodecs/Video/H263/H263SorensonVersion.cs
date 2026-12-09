// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Video.H263;

/// <summary>Which picture syntax a packet uses: H.263, or one of the two Sorenson Spark versions in the SWF specification.</summary>
internal enum H263SorensonVersion
{
    /// <summary>An ITU-T H.263 picture.</summary>
    None = 0,

    /// <summary>Sorenson Spark version 0, whose transform coefficients use the H.263 escape.</summary>
    Version0 = 1,

    /// <summary>Sorenson Spark version 1, whose escapes carry a 7-bit or 11-bit level.</summary>
    Version1 = 2,
}
