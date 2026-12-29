using System;
using System.IO;
using System.Linq;
using System.Text;

namespace FileLiberator.Tests;

/// <summary>Builds small fake MP3 files (an ID3v2 tag followed by fake audio bytes) for ID3 tag tests.</summary>
internal static class TestMp3
{
	/// <summary>Stand-in for the audio data which follows the ID3 tag.</summary>
	public static readonly byte[] AudioData = Enumerable.Range(0, 256).Select(i => (byte)i).ToArray();

	public static (string Id, byte[] Payload) Text(string id, string text) => (id, EncodeText(text));

	public static (string Id, byte[] Payload) Raw(string id, byte[] payload) => (id, payload);

	public static byte[] EncodeText(string text)
		=> text.All(c => c < 0x80)
		? [0, .. Encoding.ASCII.GetBytes(text)]
		: [1, 0xFF, 0xFE, .. Encoding.Unicode.GetBytes(text)];

	/// <summary>
	/// An ID3v2.<paramref name="major"/> tag containing <paramref name="frames"/>, followed by <see cref="AudioData"/>.
	/// </summary>
	public static byte[] Build(byte major, (string Id, byte[] Payload)[] frames, int padding = 0)
	{
		using var body = new MemoryStream();
		foreach (var (id, payload) in frames)
		{
			var header = new byte[10];
			Encoding.ASCII.GetBytes(id).CopyTo(header, 0);
			if (major >= 4)
				WriteSyncSafe(header, 4, payload.Length);
			else
			{
				header[4] = (byte)(payload.Length >> 24);
				header[5] = (byte)(payload.Length >> 16);
				header[6] = (byte)(payload.Length >> 8);
				header[7] = (byte)payload.Length;
			}
			body.Write(header);
			body.Write(payload);
		}
		body.Write(new byte[padding]);

		var bodyBytes = body.ToArray();
		var file = new byte[10 + bodyBytes.Length + AudioData.Length];
		Encoding.ASCII.GetBytes("ID3").CopyTo(file, 0);
		file[3] = major;
		file[5] = 0;
		WriteSyncSafe(file, 6, bodyBytes.Length);
		bodyBytes.CopyTo(file, 10);
		AudioData.CopyTo(file, 10 + bodyBytes.Length);
		return file;
	}

	public static void WriteSyncSafe(byte[] data, int offset, int value)
	{
		data[offset] = (byte)((value >> 21) & 0x7F);
		data[offset + 1] = (byte)((value >> 14) & 0x7F);
		data[offset + 2] = (byte)((value >> 7) & 0x7F);
		data[offset + 3] = (byte)(value & 0x7F);
	}
}