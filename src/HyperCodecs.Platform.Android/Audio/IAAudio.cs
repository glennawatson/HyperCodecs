// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;

namespace HyperCodecs.Platform.Audio.AndroidMedia;

/// <summary>Android audio operations used during a session.</summary>
internal interface IAAudio
{
    /// <summary>Checks whether the operating system supports the requested Android API.</summary>
    /// <param name="version">Minimum API level.</param>
    /// <returns>Whether the API is supported.</returns>
    static abstract bool Supports(int version);

    /// <summary>Creates a playback builder.</summary>
    /// <param name="builder">Stream builder.</param>
    /// <returns>Zero on success.</returns>
    static abstract int Create(out nint builder);

    /// <summary>Releases the builder.</summary>
    /// <param name="builder">Stream builder.</param>
    /// <returns>Zero on success.</returns>
    static abstract int Delete(nint builder);

    /// <summary>Selects the PCM format.</summary>
    /// <param name="builder">Stream builder.</param>
    /// <param name="encoding">PCM representation.</param>
    static abstract void SetFormat(nint builder, int encoding);

    /// <summary>Sets the requested rate.</summary>
    /// <param name="builder">Stream builder.</param>
    /// <param name="rate">Samples per second.</param>
    static abstract void SetRate(nint builder, int rate);

    /// <summary>Selects the channel count.</summary>
    /// <param name="builder">Stream builder.</param>
    /// <param name="channels">Channels per frame.</param>
    static abstract void SetChannels(nint builder, int channels);

    /// <summary>Requests a buffer capacity.</summary>
    /// <param name="builder">Stream builder.</param>
    /// <param name="frames">Number of audio frames.</param>
    static abstract void SetCapacity(nint builder, int frames);

    /// <summary>Opens an output stream.</summary>
    /// <param name="builder">Stream builder.</param>
    /// <param name="stream">Audio stream.</param>
    /// <returns>Zero on success.</returns>
    static abstract int Open(nint builder, out nint stream);

    /// <summary>Schedules playback.</summary>
    /// <param name="stream">Audio stream.</param>
    /// <returns>Zero on success.</returns>
    static abstract int Start(nint stream);

    /// <summary>Closes the stream.</summary>
    /// <param name="stream">Audio stream.</param>
    /// <returns>Zero on success.</returns>
    static abstract int Close(nint stream);

    /// <summary>Writes interleaved float samples.</summary>
    /// <param name="stream">Audio stream.</param>
    /// <param name="buffer">Pinned data.</param>
    /// <param name="frames">Number of audio frames.</param>
    /// <param name="nanoseconds">Maximum wait in nanoseconds.</param>
    /// <returns>Frames written or a negative error.</returns>
    static abstract int Write(SafeHandle stream, ReadOnlySpan<float> buffer, int frames, long nanoseconds);

    /// <summary>Reads the playback position.</summary>
    /// <param name="stream">Audio stream.</param>
    /// <returns>Consumed frames.</returns>
    static abstract long ReadFrames(SafeHandle stream);

    /// <summary>Reads the submission position.</summary>
    /// <param name="stream">Audio stream.</param>
    /// <returns>Submitted frames.</returns>
    static abstract long WrittenFrames(SafeHandle stream);
}
