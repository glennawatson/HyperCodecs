// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.H264;

/// <summary>How the decoded reference picture marking process marks a field.</summary>
internal enum H264FullReference
{
    /// <summary>The field is not used for reference.</summary>
    Unused = 0,

    /// <summary>The field is a short-term reference.</summary>
    ShortTerm = 1,

    /// <summary>The field is a long-term reference.</summary>
    LongTerm = 2,
}
