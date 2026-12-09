// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Names a fault a test puts into an Opus identification header.</summary>
public enum HeadFault
{
    /// <summary>The header is good.</summary>
    None = 0,

    /// <summary>The channel count is zero.</summary>
    NoChannels = 1,

    /// <summary>The version has a major part this reader does not know.</summary>
    WrongMajorVersion = 2,

    /// <summary>The header names the plain mapping family with more than two channels.</summary>
    PlainSurround = 3,

    /// <summary>The channel mapping table is shorter than the channel count.</summary>
    MappingTableCutShort = 4,

    /// <summary>The header has no streams.</summary>
    NoStreams = 5,

    /// <summary>The header has more coupled streams than streams.</summary>
    MoreCoupledThanStreams = 6,

    /// <summary>The mapping table names a channel no stream decodes to.</summary>
    MappingToAMissingChannel = 7,
}
