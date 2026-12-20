// Copyright (c) Glenn Watson and Contributors. All rights reserved.
// Glenn Watson and Contributors licenses this file to you under the MIT license.
// See LICENSE.md in the project root for full license information.

using System.Runtime.InteropServices;

namespace HyperCodecs.Platform.Video.AndroidMedia;

/// <summary>Opens and configures an Android video decoder for byte buffer output.</summary>
internal static class ConfigureMediaCodec
{
    /// <summary>Opens the default decoder and starts it with the track's parameter sets.</summary>
    /// <param name="track">Video track.</param>
    /// <param name="sets">Annex B parameter sets.</param>
    /// <param name="failure">Reason the decoder could not start.</param>
    /// <returns>Started decoder handle or zero.</returns>
    internal static nint Open(MediaTrack track, ReadOnlySpan<byte> sets, out DecoderFailure failure)
    {
        try
        {
            return StartDecoder(track, sets, out failure);
        }
        catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException)
        {
            failure = new("Android MediaCodec is unavailable", exception.HResult);
            return 0;
        }
    }

    /// <summary>Transfers the decoder to the caller only once it has started.</summary>
    /// <param name="track">Video track.</param>
    /// <param name="sets">Annex B parameter sets.</param>
    /// <param name="failure">Reason the decoder could not start.</param>
    /// <returns>Started decoder handle or zero.</returns>
    private static nint StartDecoder(MediaTrack track, ReadOnlySpan<byte> sets, out DecoderFailure failure)
    {
        var mime = track.Codec == MediaCodec.H264 ? "video/avc"u8 : "video/hevc"u8;
        var codec = NativeMethods.Create(mime);
        if (codec == 0)
        {
            failure = new("MediaCodec could not be opened", 0);
            return 0;
        }

        var started = false;
        try
        {
            if (!IsHardware(codec))
            {
                failure = new("Android has no hardware decoder for the coding", 0);
                return 0;
            }

            var status = Configure(codec, track, mime, sets);
            if (status == 0)
            {
                status = NativeMethods.Start(codec);
            }

            started = status == 0;
            failure = started ? default : new("MediaCodec could not start", status);
            return started ? codec : 0;
        }
        finally
        {
            if (!started)
            {
                _ = NativeMethods.Delete(codec);
            }
        }
    }

    /// <summary>Rejects the built-in Android software components on devices without a hardware decoder.</summary>
    /// <param name="codec">Open decoder.</param>
    /// <returns>Whether the component has a vendor name.</returns>
    private static bool IsHardware(nint codec)
    {
        if (NativeMethods.GetName(codec, out var name) != 0 || name == 0)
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
            NativeMethods.ReleaseName(codec, name);
        }
    }

    /// <summary>Sets the initial video format before any packets enter the queue.</summary>
    /// <param name="codec">Open decoder.</param>
    /// <param name="track">Video track.</param>
    /// <param name="mime">Codec MIME type.</param>
    /// <param name="sets">Annex B configuration.</param>
    /// <returns>The NDK status code.</returns>
    private static int Configure(nint codec, MediaTrack track, ReadOnlySpan<byte> mime, ReadOnlySpan<byte> sets)
    {
        var format = NativeMethods.NewFormat();
        if (format == 0)
        {
            return -1;
        }

        try
        {
            NativeMethods.SetString(format, "mime"u8, mime);
            NativeMethods.SetInt(format, "width"u8, track.Width);
            NativeMethods.SetInt(format, "height"u8, track.Height);
            NativeMethods.SetInt(format, "color-format"u8, CopyMediaPicture.Planar);
            NativeMethods.SetBuffer(format, "csd-0"u8, sets, (nuint)sets.Length);
            return NativeMethods.Configure(codec, format, 0, 0, 0);
        }
        finally
        {
            _ = NativeMethods.DeleteFormat(format);
        }
    }
}
