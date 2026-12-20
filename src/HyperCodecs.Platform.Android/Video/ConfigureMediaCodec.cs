// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;

namespace HyperCodecs.Platform.Video.AndroidMedia;

/// <summary>Opens and configures an Android video decoder for byte buffer output.</summary>
internal static class ConfigureMediaCodec
{
    /// <summary>Opens the default decoder and starts it with the track's parameter sets.</summary>
    /// <typeparam name="TApi">Android system calls.</typeparam>
    /// <param name="track">Video track.</param>
    /// <param name="sets">Annex B parameter sets.</param>
    /// <param name="failure">Reason the decoder could not start.</param>
    /// <returns>Started decoder handle or zero.</returns>
    internal static nint Open<TApi>(MediaTrack track, ReadOnlySpan<byte> sets, out DecoderFailure failure)
        where TApi : IMediaCodec
    {
        try
        {
            return StartDecoder<TApi>(track, sets, out failure);
        }
        catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException)
        {
            failure = new("Android MediaCodec is unavailable", exception.HResult);
            return 0;
        }
    }

    /// <summary>Transfers the decoder to the caller only once it has started.</summary>
    /// <typeparam name="TApi">Android system calls.</typeparam>
    /// <param name="track">Video track.</param>
    /// <param name="sets">Annex B parameter sets.</param>
    /// <param name="failure">Reason the decoder could not start.</param>
    /// <returns>Started decoder handle or zero.</returns>
    private static nint StartDecoder<TApi>(MediaTrack track, ReadOnlySpan<byte> sets, out DecoderFailure failure)
        where TApi : IMediaCodec
    {
        var mime = track.Codec == MediaCodec.H264 ? "video/avc"u8 : "video/hevc"u8;
        var codec = TApi.Create(mime);
        if (codec == 0)
        {
            failure = new("MediaCodec could not be opened", 0);
            return 0;
        }

        var started = false;
        try
        {
            if (!IsHardware<TApi>(codec))
            {
                failure = new("Android has no hardware decoder for the coding", 0);
                return 0;
            }

            var status = Configure<TApi>(codec, track, mime, sets);
            if (status == 0)
            {
                status = TApi.Start(codec);
            }

            started = status == 0;
            failure = started ? default : new("MediaCodec could not start", status);
            return started ? codec : 0;
        }
        finally
        {
            if (!started)
            {
                _ = TApi.Delete(codec);
            }
        }
    }

    /// <summary>Rejects the built-in Android software components on devices without a hardware decoder.</summary>
    /// <typeparam name="TApi">Android system calls.</typeparam>
    /// <param name="codec">Open decoder.</param>
    /// <returns>Whether the component has a vendor name.</returns>
    private static bool IsHardware<TApi>(nint codec)
        where TApi : IMediaCodec
    {
        if (TApi.GetName(codec, out var name) != 0 || name == 0)
        {
            return false;
        }

        try
        {
            var component = Marshal.PtrToStringUTF8(name);
            return !string.IsNullOrEmpty(component)
                && !component.StartsWith("c2.android.", StringComparison.Ordinal)
                && !component.StartsWith("c2.google.", StringComparison.Ordinal)
                && !component.StartsWith("OMX.google.", StringComparison.Ordinal);
        }
        finally
        {
            TApi.ReleaseName(codec, name);
        }
    }

    /// <summary>Sets the initial video format before any packets enter the queue.</summary>
    /// <typeparam name="TApi">Android system calls.</typeparam>
    /// <param name="codec">Open decoder.</param>
    /// <param name="track">Video track.</param>
    /// <param name="mime">Codec MIME type.</param>
    /// <param name="sets">Annex B configuration.</param>
    /// <returns>The NDK status code.</returns>
    private static int Configure<TApi>(nint codec, MediaTrack track, ReadOnlySpan<byte> mime, ReadOnlySpan<byte> sets)
        where TApi : IMediaCodec
    {
        var format = TApi.NewFormat();
        if (format == 0)
        {
            return -1;
        }

        try
        {
            TApi.SetString(format, "mime"u8, mime);
            TApi.SetInt(format, "width"u8, track.Width);
            TApi.SetInt(format, "height"u8, track.Height);
            TApi.SetInt(format, "color-format"u8, CopyMediaPicture.Planar);
            TApi.SetBuffer(format, "csd-0"u8, sets, (nuint)sets.Length);
            return TApi.Configure(codec, format, 0, 0, 0);
        }
        finally
        {
            _ = TApi.DeleteFormat(format);
        }
    }
}
