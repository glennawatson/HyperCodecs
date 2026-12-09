// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

namespace HyperCodecs.Tests;

/// <summary>Describes one track of a test file: its sample entry and its sample tables.</summary>
/// <param name="Handler">The four character handler type, such as soun or vide.</param>
/// <param name="SampleEntry">The first sample entry box of the sample description.</param>
internal sealed record Mp4TestTrack(string Handler, byte[] SampleEntry)
{
    /// <summary>Gets the track id.</summary>
    internal int Identifier { get; init; } = 1;

    /// <summary>Gets the ticks of the media in a second.</summary>
    internal int MediaScale { get; init; } = 1000;

    /// <summary>Gets the size of each sample.</summary>
    internal int[] Sizes { get; init; } = [4, 4, 4];

    /// <summary>Gets the samples in each chunk; 0 puts every sample in one chunk.</summary>
    internal int SamplesPerChunk { get; init; }

    /// <summary>Gets a value indicating whether the chunk offsets have 64 bits.</summary>
    internal bool WideOffsets { get; init; }

    /// <summary>Gets the runs of the decoding time to sample box; null gives every sample a duration of 1000.</summary>
    internal Mp4TestTimeRun[]? TimeRuns { get; init; }

    /// <summary>Gets the numbers, from 1, of the sync samples; null leaves out the sync sample box.</summary>
    internal int[]? SyncSamples { get; init; }

    /// <summary>Gets the composition offset of each sample; null leaves out the composition offset box.</summary>
    internal int[]? CompositionOffsets { get; init; }

    /// <summary>Gets the edit list entries.</summary>
    internal Mp4TestEdit[] Edits { get; init; } = [];

    /// <summary>Gets a value indicating whether the edit list has 64 bit numbers.</summary>
    internal bool WideEdits { get; init; }

    /// <summary>Gets the edit box to write in place of the one built from the edit list.</summary>
    internal byte[]? EditsOverride { get; init; }

    /// <summary>Gets the types of the sample table boxes that are left out.</summary>
    internal string[] OmittedBoxes { get; init; } = [];

    /// <summary>Gets boxes added to the sample table, which a test uses to replace one it left out.</summary>
    internal byte[][] ExtraBoxes { get; init; } = [];

    /// <summary>Gets the track header to write in place of the usual one.</summary>
    internal byte[]? TrackHeader { get; init; }

    /// <summary>Gets the version of the media and track headers.</summary>
    internal int HeaderVersion { get; init; }
}
