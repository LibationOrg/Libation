using AaxDecrypter;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Mpeg4Lib.ID3;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace FileLiberator.Tests;

/// <summary>
/// Issue #1275: podcast episodes which Audible delivers as native MP3 files are copied without
/// re-encoding, so their ID3 tags are rewritten in place.
/// </summary>
[TestClass]
public class Mp3Id3TagWriterTests
{
	private static readonly byte[] commentPayload = [0x03, (byte)'e', (byte)'n', (byte)'g', 0, (byte)'h', (byte)'i'];

	private string root = string.Empty;

	[TestInitialize]
	public void CreateRoot() => root = Directory.CreateTempSubdirectory("Mp3Id3TagWriterTests").FullName;

	[TestCleanup]
	public void DeleteRoot() => Directory.Delete(root, true);

	private string WriteMp3(byte[] bytes)
	{
		var path = Path.Combine(root, $"{Guid.NewGuid():N}.mp3");
		File.WriteAllBytes(path, bytes);
		return path;
	}

	/// <summary>Reads the written file back with the same ID3 reader Libation uses to scan MP3 files.</summary>
	private static (Dictionary<string, List<string>> textFrames, Id3Tag tag, byte[] audio) ReadMp3(string mp3Path)
	{
		using var stream = File.OpenRead(mp3Path);
		var tag = Id3Tag.Create(stream);
		Assert.IsNotNull(tag);

		var textFrames = tag.Children.OfType<TEXTFrame>()
			.GroupBy(f => f.Header.Identifier)
			.ToDictionary(g => g.Key, g => g.Select(f => (f.Text ?? string.Empty).Trim('\uFEFF')).ToList());

		using var audio = new MemoryStream();
		stream.CopyTo(audio);
		return (textFrames, tag, audio.ToArray());
	}

	[TestMethod]
	public void album_and_track_are_updated_and_every_other_tag_and_the_audio_are_kept()
	{
		var original = TestMp3.Build(3,
		[
			TestMp3.Text("TIT2", "Family"),
			TestMp3.Text("TALB", "Family"),
			TestMp3.Text("TRCK", "1/1"),
			TestMp3.Text("TPE1", "Sesame Workshop"),
			TestMp3.Raw("COMM", commentPayload),
		]);
		var path = WriteMp3(original);

		Assert.IsTrue(Mp3Id3TagWriter.ApplyPodcastTags(path, new PodcastId3Tags("The Sesame Street Podcast", "3")));

		var (textFrames, tag, audio) = ReadMp3(path);
		Assert.AreEqual(768, tag.Version);
		Assert.AreEqual("The Sesame Street Podcast", textFrames["TALB"].Single());
		Assert.AreEqual("3", textFrames["TRCK"].Single());
		Assert.AreEqual("Family", textFrames["TIT2"].Single());
		Assert.AreEqual("Sesame Workshop", textFrames["TPE1"].Single());
		Assert.IsTrue(audio.SequenceEqual(TestMp3.AudioData));

		var comment = tag.Children.Single(f => f.Header.Identifier == "COMM");
		CollectionAssert.AreEqual(commentPayload, ((UnknownFrame)comment).Blob);
	}

	[TestMethod]
	public void only_the_selected_tag_is_updated()
	{
		var original = TestMp3.Build(3, [TestMp3.Text("TALB", "Family"), TestMp3.Text("TRCK", "1/1")]);

		var trackOnly = WriteMp3(original);
		Assert.IsTrue(Mp3Id3TagWriter.ApplyPodcastTags(trackOnly, new PodcastId3Tags(Track: "7")));
		var (trackFrames, _, _) = ReadMp3(trackOnly);
		Assert.AreEqual("Family", trackFrames["TALB"].Single());
		Assert.AreEqual("7", trackFrames["TRCK"].Single());

		var albumOnly = WriteMp3(original);
		Assert.IsTrue(Mp3Id3TagWriter.ApplyPodcastTags(albumOnly, new PodcastId3Tags(Album: "Podcast Series")));
		var (albumFrames, _, _) = ReadMp3(albumOnly);
		Assert.AreEqual("Podcast Series", albumFrames["TALB"].Single());
		Assert.AreEqual("1/1", albumFrames["TRCK"].Single());
	}

	[TestMethod]
	public void missing_album_and_track_frames_are_added()
	{
		var original = TestMp3.Build(3, [TestMp3.Text("TIT2", "Family")]);
		var path = WriteMp3(original);

		Assert.IsTrue(Mp3Id3TagWriter.ApplyPodcastTags(path, new PodcastId3Tags("Podcast Series", "7")));

		var (textFrames, _, audio) = ReadMp3(path);
		Assert.AreEqual("Podcast Series", textFrames["TALB"].Single());
		Assert.AreEqual("7", textFrames["TRCK"].Single());
		Assert.AreEqual("Family", textFrames["TIT2"].Single());
		Assert.IsTrue(audio.SequenceEqual(TestMp3.AudioData));
	}

	[TestMethod]
	public void file_is_not_changed_when_the_tags_already_match_or_no_override_is_given()
	{
		var original = TestMp3.Build(3, [TestMp3.Text("TALB", "Podcast Series"), TestMp3.Text("TRCK", "7")]);

		var alreadyApplied = WriteMp3(original);
		Assert.IsFalse(Mp3Id3TagWriter.ApplyPodcastTags(alreadyApplied, new PodcastId3Tags("Podcast Series", "7")));
		CollectionAssert.AreEqual(original, File.ReadAllBytes(alreadyApplied));

		var noOverrides = WriteMp3(original);
		Assert.IsFalse(Mp3Id3TagWriter.ApplyPodcastTags(noOverrides, new PodcastId3Tags()));
		CollectionAssert.AreEqual(original, File.ReadAllBytes(noOverrides));
	}

	[TestMethod]
	public void id3v24_tag_is_updated_keeping_its_version()
	{
		var original = TestMp3.Build(4,
		[
			TestMp3.Text("TIT2", "Family"),
			TestMp3.Text("TALB", "Family"),
			TestMp3.Text("TRCK", "1/1"),
		], padding: 16);
		var path = WriteMp3(original);

		Assert.IsTrue(Mp3Id3TagWriter.ApplyPodcastTags(path, new PodcastId3Tags("Podcast Series", "7")));

		var (textFrames, tag, audio) = ReadMp3(path);
		Assert.AreEqual(1024, tag.Version);
		Assert.AreEqual("Podcast Series", textFrames["TALB"].Single());
		Assert.AreEqual("7", textFrames["TRCK"].Single());
		Assert.AreEqual("Family", textFrames["TIT2"].Single());
		Assert.IsTrue(audio.SequenceEqual(TestMp3.AudioData));
	}

	[TestMethod]
	public void padded_tag_keeps_the_audio_and_its_other_frames()
	{
		var original = TestMp3.Build(3, [TestMp3.Text("TIT2", "Family"), TestMp3.Text("TALB", "Family")], padding: 64);
		var path = WriteMp3(original);

		Assert.IsTrue(Mp3Id3TagWriter.ApplyPodcastTags(path, new PodcastId3Tags(Album: "Podcast Series")));

		var (textFrames, _, audio) = ReadMp3(path);
		Assert.AreEqual("Podcast Series", textFrames["TALB"].Single());
		Assert.AreEqual("Family", textFrames["TIT2"].Single());
		Assert.IsTrue(audio.SequenceEqual(TestMp3.AudioData));
	}

	[TestMethod]
	public void unicode_series_name_is_written_and_read_back()
	{
		const string seriesName = "Émissions — 播客";
		var original = TestMp3.Build(3, [TestMp3.Text("TALB", "Family"), TestMp3.Text("TRCK", "1/1")]);
		var path = WriteMp3(original);

		Assert.IsTrue(Mp3Id3TagWriter.ApplyPodcastTags(path, new PodcastId3Tags(Album: seriesName, Track: "7")));
		var (textFrames, _, audio) = ReadMp3(path);
		Assert.AreEqual(seriesName, textFrames["TALB"].Single());
		Assert.AreEqual("7", textFrames["TRCK"].Single());
		Assert.IsTrue(audio.SequenceEqual(TestMp3.AudioData));

		// applying the same values again is a no-op
		var rewritten = File.ReadAllBytes(path);
		Assert.IsFalse(Mp3Id3TagWriter.ApplyPodcastTags(path, new PodcastId3Tags(Album: seriesName, Track: "7")));
		CollectionAssert.AreEqual(rewritten, File.ReadAllBytes(path));
	}

	[TestMethod]
	public void mp3_without_an_id3_tag_gets_a_new_id3v23_tag_and_keeps_the_audio()
	{
		var path = WriteMp3(TestMp3.AudioData);

		Assert.IsTrue(Mp3Id3TagWriter.ApplyPodcastTags(path, new PodcastId3Tags("Podcast Series", "7")));

		var (textFrames, tag, audio) = ReadMp3(path);
		Assert.AreEqual(768, tag.Version);
		Assert.AreEqual("Podcast Series", textFrames["TALB"].Single());
		Assert.AreEqual("7", textFrames["TRCK"].Single());
		Assert.IsTrue(audio.SequenceEqual(TestMp3.AudioData));
	}

	[TestMethod]
	public void non_zero_bytes_after_a_zero_byte_are_not_treated_as_padding()
	{
		var original = TestMp3.Build(4, [TestMp3.Text("TALB", "Family")], padding: 8);
		original[original.Length - TestMp3.AudioData.Length - 1] = 0x55;
		var path = WriteMp3(original);

		Assert.IsFalse(Mp3Id3TagWriter.ApplyPodcastTags(path, new PodcastId3Tags("Podcast Series", "7")));
		CollectionAssert.AreEqual(original, File.ReadAllBytes(path));
	}

	[TestMethod]
	public void id3v22_tag_is_left_unchanged()
	{
		// ID3v2.2 uses 3 character frame ids: "TT2" = title "A"
		byte[] v22 = [.. "ID3"u8, 2, 0, 0, 0, 0, 0, 7, (byte)'T', (byte)'T', (byte)'2', 0, 0, 2, 0, (byte)'A', .. TestMp3.AudioData];
		var path = WriteMp3(v22);

		Assert.IsFalse(Mp3Id3TagWriter.ApplyPodcastTags(path, new PodcastId3Tags("Podcast Series", "7")));
		CollectionAssert.AreEqual(v22, File.ReadAllBytes(path));
	}

	[TestMethod]
	public void tag_with_flags_this_writer_does_not_handle_is_left_unchanged()
	{
		// 0x80 = unsynchronisation, 0x40 = extended header
		foreach (byte flag in new byte[] { 0x80, 0x40 })
		{
			var original = TestMp3.Build(3, [TestMp3.Text("TALB", "Family")]);
			original[5] = flag;
			var path = WriteMp3(original);

			Assert.IsFalse(Mp3Id3TagWriter.ApplyPodcastTags(path, new PodcastId3Tags("Podcast Series", "7")));
			CollectionAssert.AreEqual(original, File.ReadAllBytes(path));
		}
	}
}
[TestClass]
[DoNotParallelize] // replaces the global logger
public class Mp3Id3TagWriterLoggingTests
{
	private static string WriteMp3(string root, byte[] bytes)
	{
		var path = Path.Combine(root, $"{Guid.NewGuid():N}.mp3");
		File.WriteAllBytes(path, bytes);
		return path;
	}

	private class CollectingSink : Serilog.Core.ILogEventSink
	{
		public List<Serilog.Events.LogEvent> Events { get; } = [];
		public void Emit(Serilog.Events.LogEvent logEvent) => Events.Add(logEvent);
	}

	[TestMethod]
	public void unsupported_tags_are_skipped_with_a_log_warning()
	{
		var root = Directory.CreateTempSubdirectory("Mp3Id3TagWriterLoggingTests").FullName;
		try
		{
			// ID3v2.2 uses 3 character frame ids: "TT2" = title "A"
			byte[] v22 = [.. "ID3"u8, 2, 0, 0, 0, 0, 0, 7, (byte)'T', (byte)'T', (byte)'2', 0, 0, 2, 0, (byte)'A', .. TestMp3.AudioData];
			var v22Path = WriteMp3(root, v22);

			var flagged = TestMp3.Build(3, [TestMp3.Text("TALB", "Family")]);
			flagged[5] = 0x80; // unsynchronisation
			var flaggedPath = WriteMp3(root, flagged);

			var sink = new CollectingSink();
			var originalLogger = Serilog.Log.Logger;
			Serilog.Log.Logger = new Serilog.LoggerConfiguration().WriteTo.Sink(sink).CreateLogger();
			try
			{
				Assert.IsFalse(Mp3Id3TagWriter.ApplyPodcastTags(v22Path, new PodcastId3Tags("Podcast Series", "7")));
				Assert.IsFalse(Mp3Id3TagWriter.ApplyPodcastTags(flaggedPath, new PodcastId3Tags("Podcast Series", "7")));
			}
			finally
			{
				Serilog.Log.Logger = originalLogger;
			}

			var messages = sink.Events.Select(e => e.RenderMessage()).ToList();
			Assert.IsTrue(messages.Any(m => m.Contains("ID3v2.2 tags are not supported")), string.Join("\n", messages));
			Assert.IsTrue(messages.Any(m => m.Contains("unsynchronisation")), string.Join("\n", messages));
		}
		finally
		{
			Directory.Delete(root, true);
		}
	}
}
