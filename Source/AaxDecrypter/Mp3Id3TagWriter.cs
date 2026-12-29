using System;
using System.IO;
using System.Linq;
using System.Text;

namespace AaxDecrypter;

/// <summary>
/// Rewrites the ID3 Album and/or Track tag inside an existing MP3 file. Podcast episodes which Audible
/// delivers as plain MP3 files are copied without re-encoding, so this is how the optional podcast tag
/// overrides (issue #1275) are applied to them. Only the target text frames are rebuilt; every other
/// tag frame (cover art, comments, Audible ids, etc.) and the audio data are copied unchanged.
/// </summary>
public static class Mp3Id3TagWriter
{
	/// <summary>
	/// Sets the ID3 Album and/or Track tag in the MP3 file at <paramref name="mp3Path"/>.
	/// A file without an ID3v2 tag gets a new ID3v2.3 tag prepended.
	/// </summary>
	/// <returns>
	/// <see langword="true"/> if the file was updated. <see langword="false"/> if no tag needed changing,
	/// or the existing ID3v2 tag is one this writer cannot safely edit (a warning is logged then).
	/// </returns>
	public static bool ApplyPodcastTags(string mp3Path, PodcastId3Tags tags)
	{
		ArgumentNullException.ThrowIfNull(mp3Path);
		ArgumentNullException.ThrowIfNull(tags);
		if (string.IsNullOrWhiteSpace(tags.Album) && string.IsNullOrWhiteSpace(tags.Track))
			return false;

		byte[] newTag;
		long audioStart;

		using (var reader = File.OpenRead(mp3Path))
		{
			var header = ReadId3Header(reader, out string? unsupportedReason);
			if (header is null)
			{
				if (unsupportedReason is not null)
				{
					Serilog.Log.Warning("Skipped podcast ID3 tag update for {File}: {Reason}", mp3Path, unsupportedReason);
					return false;
				}

				// No ID3v2 tag: prepend one so the podcast overrides are still written.
				newTag = BuildNewTag(tags);
				audioStart = 0;
			}
			else
			{
				if (reader.Length - reader.Position < header.BodySize)
				{
					Serilog.Log.Warning("Skipped podcast ID3 tag update for {File}: the ID3v2 tag is truncated", mp3Path);
					return false;
				}

				byte[] body = new byte[header.BodySize];
				reader.ReadExactly(body, 0, body.Length);

				if (RebuildTag(header, body, tags, out string? invalidReason) is not byte[] rebuiltTag)
				{
					if (invalidReason is not null)
						Serilog.Log.Warning("Skipped podcast ID3 tag update for {File}: {Reason}", mp3Path, invalidReason);
					return false;
				}

				newTag = rebuiltTag;
				audioStart = 10 + header.BodySize;
			}
		}

		string tempPath = $"{mp3Path}.{Guid.NewGuid():N}.tmp";
		try
		{
			using (var output = File.Create(tempPath))
			{
				output.Write(newTag, 0, newTag.Length);
				using var audio = File.OpenRead(mp3Path);
				audio.Position = audioStart;
				audio.CopyTo(output);
			}

			File.Move(tempPath, mp3Path, overwrite: true);
			return true;
		}
		finally
		{
			if (File.Exists(tempPath))
				File.Delete(tempPath);
		}
	}

	private sealed record Id3Header(byte Major, byte Minor, byte Flags, int BodySize);

	/// <summary>
	/// Returns the ID3v2 header when the file starts with a tag this writer can edit.
	/// Returns null with <paramref name="unsupportedReason"/> null when there is no ID3v2 tag,
	/// or with a reason when there is a tag this writer cannot safely edit.
	/// </summary>
	private static Id3Header? ReadId3Header(Stream stream, out string? unsupportedReason)
	{
		unsupportedReason = null;
		Span<byte> header = stackalloc byte[10];
		int read = stream.ReadAtLeast(header, header.Length, throwOnEndOfStream: false);
		if (read < 3 || header[0] != 'I' || header[1] != 'D' || header[2] != '3')
			return null; // no ID3v2 tag

		if (read < header.Length)
		{
			unsupportedReason = "the ID3v2 header is truncated";
			return null;
		}

		byte major = header[3];
		byte flags = header[5];
		if (major is not (3 or 4))
		{
			unsupportedReason = $"ID3v2.{major} tags are not supported";
			return null;
		}
		// 0x80 = unsynchronisation, 0x40 = extended header, 0x10 = footer
		if ((flags & 0xD0) != 0)
		{
			unsupportedReason = "tags with unsynchronisation, an extended header or a footer are not supported";
			return null;
		}

		int bodySize = ReadSyncSafe(header, 6);
		return new Id3Header(major, header[4], flags, bodySize);
	}

	private static byte[] BuildNewTag(PodcastId3Tags tags)
	{
		using var frames = new MemoryStream();
		if (!string.IsNullOrWhiteSpace(tags.Album))
			WriteTextFrame(frames, "TALB", tags.Album!, major: 3);
		if (!string.IsNullOrWhiteSpace(tags.Track))
			WriteTextFrame(frames, "TRCK", tags.Track!, major: 3);
		return WrapTag(new Id3Header(3, 0, 0, 0), frames.ToArray());
	}

	/// <summary>
	/// Builds the replacement ID3 tag, or returns null when nothing needs changing
	/// (<paramref name="invalidReason"/> is null) or the tag is malformed.
	/// </summary>
	private static byte[]? RebuildTag(Id3Header header, byte[] body, PodcastId3Tags tags, out string? invalidReason)
	{
		invalidReason = null;
		bool wantAlbum = !string.IsNullOrWhiteSpace(tags.Album);
		bool wantTrack = !string.IsNullOrWhiteSpace(tags.Track);
		bool albumFound = false, trackFound = false, changed = false;

		using var frames = new MemoryStream();

		int pos = 0;
		while (pos + 10 <= body.Length)
		{
			string id = Encoding.ASCII.GetString(body, pos, 4);
			if (id[0] == '\0')
				break; // the rest of the tag is padding, checked below

			int payloadSize = header.Major >= 4 ? ReadSyncSafe(body, pos + 4) : (int)ReadUInt32BE(body, pos + 4);
			if (payloadSize < 0 || pos + 10L + payloadSize > body.Length)
			{
				invalidReason = "a frame extends past the end of the tag";
				return null;
			}

			bool isAlbumFrame = id == "TALB" && wantAlbum;
			bool isTrackFrame = id == "TRCK" && wantTrack;

			if (isAlbumFrame || isTrackFrame)
			{
				string value = isAlbumFrame ? tags.Album! : tags.Track!;
				if (DecodeTextFrame(body, pos + 10, payloadSize) == value)
					frames.Write(body, pos, 10 + payloadSize);
				else
				{
					WriteTextFrame(frames, id, value, header.Major);
					changed = true;
				}
				albumFound |= isAlbumFrame;
				trackFound |= isTrackFrame;
			}
			else
			{
				// copy every other frame as-is so tags this writer doesn't understand can't be damaged
				frames.Write(body, pos, 10 + payloadSize);
			}

			pos += 10 + payloadSize;
		}

		// A zero byte is padding only if every remaining byte is zero too. Some taggers write
		// ID3v2.4 frame sizes as plain integers instead of syncsafe ones, which can land the frame
		// parser in the middle of a frame (for example an embedded picture).
		for (int i = pos; i < body.Length; i++)
		{
			if (body[i] != 0)
			{
				invalidReason = "frame data after a zero byte is not padding";
				return null;
			}
		}

		if (wantAlbum && !albumFound)
		{
			WriteTextFrame(frames, "TALB", tags.Album!, header.Major);
			changed = true;
		}
		if (wantTrack && !trackFound)
		{
			WriteTextFrame(frames, "TRCK", tags.Track!, header.Major);
			changed = true;
		}

		if (!changed)
			return null;

		return WrapTag(header, frames.ToArray());
	}

	private static byte[] WrapTag(Id3Header header, byte[] framesBytes)
	{
		byte[] tag = new byte[10 + framesBytes.Length];
		Encoding.ASCII.GetBytes("ID3").CopyTo(tag, 0);
		tag[3] = header.Major;
		tag[4] = header.Minor;
		tag[5] = header.Flags;
		WriteSyncSafe(tag.AsSpan(6), framesBytes.Length);
		framesBytes.CopyTo(tag, 10);
		return tag;
	}

	/// <summary>ID3 text frames which are pure ASCII are written as ISO-8859-1; all others as UTF-16 with BOM.</summary>
	private static void WriteTextFrame(Stream output, string id, string text, byte major)
	{
		byte[] payload = text.All(c => c < 0x80)
			? [0, .. Encoding.ASCII.GetBytes(text)]
			: [1, 0xFF, 0xFE, .. Encoding.Unicode.GetBytes(text)];

		Span<byte> frameHeader = stackalloc byte[10];
		Encoding.ASCII.GetBytes(id, frameHeader);
		if (major >= 4)
			WriteSyncSafe(frameHeader[4..], payload.Length);
		else
			WriteUInt32BE(frameHeader[4..], payload.Length);
		// frame flag bytes (8 and 9) stay zero

		output.Write(frameHeader);
		output.Write(payload);
	}

	private static string DecodeTextFrame(byte[] body, int offset, int size)
	{
		if (size <= 0)
			return string.Empty;

		byte encoding = body[offset];
		int length = size - 1;
		try
		{
			string text = encoding switch
			{
				0 => Encoding.Latin1.GetString(body, offset + 1, length),
				1 => Encoding.Unicode.GetString(body, offset + 1, length),
				2 => Encoding.BigEndianUnicode.GetString(body, offset + 1, length),
				3 => Encoding.UTF8.GetString(body, offset + 1, length),
				_ => string.Empty
			};
			return text.Trim('\0', '\uFEFF');
		}
		catch (ArgumentException)
		{
			return string.Empty;
		}
	}

	private static int ReadSyncSafe(ReadOnlySpan<byte> data, int offset)
		=> ((data[offset] & 0x7F) << 21) | ((data[offset + 1] & 0x7F) << 14) | ((data[offset + 2] & 0x7F) << 7) | (data[offset + 3] & 0x7F);

	private static void WriteSyncSafe(Span<byte> destination, int value)
	{
		destination[0] = (byte)((value >> 21) & 0x7F);
		destination[1] = (byte)((value >> 14) & 0x7F);
		destination[2] = (byte)((value >> 7) & 0x7F);
		destination[3] = (byte)(value & 0x7F);
	}

	private static uint ReadUInt32BE(byte[] data, int offset)
		=> (uint)((data[offset] << 24) | (data[offset + 1] << 16) | (data[offset + 2] << 8) | data[offset + 3]);

	private static void WriteUInt32BE(Span<byte> destination, int value)
	{
		destination[0] = (byte)(value >> 24);
		destination[1] = (byte)(value >> 16);
		destination[2] = (byte)(value >> 8);
		destination[3] = (byte)value;
	}
}
