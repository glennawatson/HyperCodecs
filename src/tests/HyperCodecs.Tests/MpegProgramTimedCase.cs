// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>A case of the access unit timing test: the time each access unit's packet gave and the time each access unit gets.</summary>
/// <param name="Stamps">The presentation time of the packet each access unit starts in, or <see langword="null"/> for none.</param>
/// <param name="Expected">The time each access unit gets.</param>
public sealed record MpegProgramTimedCase(long?[] Stamps, long?[] Expected);
