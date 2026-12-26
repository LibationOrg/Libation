using AaxDecrypter;
using AudibleApi.Common;
using DataLayer;
using LibationFileManager;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.IO;
using System.Linq;

namespace FileLiberator.Tests;

[TestClass]
[DoNotParallelize]
public class MaximumFileSizeTests
{
	private string root = string.Empty;

	// 64 kbps = 8192 bytes/second, so a 1 MB limit is exactly 128 seconds.
	private static readonly DownloadOptions.SourceAudioFormat Source64kbps = new(AverageBitrateBps: 65_536, SampleRate: 44_100, AudioChannels: 1);

	[TestInitialize]
	public void Initialize()
	{
		root = Directory.CreateTempSubdirectory(nameof(MaximumFileSizeTests)).FullName;
		File.WriteAllText(Path.Combine(root, "AccountsSettings.json"), """{"Accounts":[]}""");
		Environment.SetEnvironmentVariable(LibationFiles.LIBATION_FILES_DIR, root);

		var config = Configuration.CreateMockInstance();
		config.SplitFilesByChapter = true;
		config.MaximumFileSize = 1;
	}

	[TestCleanup]
	public void Cleanup()
	{
		Configuration.RestoreSingletonInstance();
		Environment.SetEnvironmentVariable(LibationFiles.LIBATION_FILES_DIR, null);
		Directory.Delete(root, recursive: true);
	}

	/// <summary>The options for a book whose chapters have these lengths, in seconds.</summary>
	private static DownloadOptions OptionsFor(params int[] chapterSeconds)
	{
		var chapters = chapterSeconds
			.Select((seconds, i) => new Chapter
			{
				Title = $"Chapter {i + 1}",
				StartOffsetMs = chapterSeconds.Take(i).Sum() * 1000L,
				StartOffsetSec = chapterSeconds.Take(i).Sum(),
				LengthMs = seconds * 1000L
			})
			.ToArray();

		var license = DownloadOptions.LicenseInfo.Create(new ContentLicense
		{
			DrmType = DrmType.Adrm,
			ContentMetadata = new ContentMetadata
			{
				ContentReference = new ContentReference { Acr = "", Asin = "", Codec = "", ContentFormat = "", Marketplace = "", Sku = "", Tempo = "", Version = "" },
				ContentUrl = new ContentUrl { OfflineUrl = "https://example.com/book.aaxc" },
				ChapterInfo = new ChapterInfo { Chapters = chapters, RuntimeLengthMs = chapterSeconds.Sum() * 1000L }
			}
		});

		var book = new Book(new AudibleProductId("B0MAXSIZE1"), "Title", "", "", 1, DataLayer.ContentType.Product, [new Contributor("Author")], [new Contributor("Narrator")], "us");
		return DownloadOptions.BuildDownloadOptions(new LibraryBook(book, DateTime.Now, "account"), Configuration.Instance, license);
	}

	private static void Fit(DownloadOptions options, double audioSeconds, DownloadOptions.SourceAudioFormat source)
		=> DownloadDecryptBook.FitChaptersToAudio(options, TimeSpan.FromSeconds(audioSeconds), options.SplitIntoFiles, source);

	private static (string Title, double Start, double Duration)[] Chapters(DownloadOptions options)
		=> options.ChapterInfo.Select(c => (c.Title, c.StartOffset.TotalSeconds, c.Duration.TotalSeconds)).ToArray();

	[TestMethod]
	public void chapters_are_packed_into_the_fewest_files_that_fit_the_size_limit()
	{
		var options = OptionsFor(60, 60, 60, 5);

		Assert.AreEqual(OutputFormat.M4b, options.OutputFormat);
		Assert.AreEqual(65_536, options.GetEstimatedOutputBitrate(Source64kbps));

		Fit(options, 185, Source64kbps);

		CollectionAssert.AreEqual(
			new[]
			{
				("Chapter 1 - Chapter 2", 0d, 120d),
				("Chapter 3 - Chapter 4", 120d, 65d)
			},
			Chapters(options));
	}

	[TestMethod]
	public void a_chapter_larger_than_the_limit_is_saved_as_its_own_file()
	{
		var options = OptionsFor(60, 200, 60);

		Fit(options, 320, Source64kbps);

		CollectionAssert.AreEqual(
			new[]
			{
				("Chapter 1", 0d, 60d),
				("Chapter 2", 60d, 200d),
				("Chapter 3", 260d, 60d)
			},
			Chapters(options));
	}

	[TestMethod]
	[DataRow(64, 64, 1)]
	[DataRow(64, 65, 2)]
	public void chapters_are_combined_only_while_they_fit_the_size_limit(int first, int second, int expectedFiles)
	{
		var options = OptionsFor(first, second);

		Fit(options, first + second, Source64kbps);

		Assert.AreEqual(expectedFiles, options.ChapterInfo.Count);
		Assert.AreEqual(TimeSpan.FromSeconds(first + second), options.ChapterInfo.EndOffset);
	}

	[TestMethod]
	public void the_duration_and_size_limits_both_apply_when_both_are_set()
	{
		Configuration.Instance.MaximumFileDuration = 100;
		var options = OptionsFor(40, 40, 40, 250);

		// The size limit alone would combine the first three chapters (120s < 128s), but the
		// 100s duration limit separates the third. The 250s chapter splits into three ~83.3s parts.
		Fit(options, 370, Source64kbps);

		CollectionAssert.AreEqual(
			new[]
			{
				"Chapter 1 - Chapter 2",
				"Chapter 3",
				"Chapter 4 (Part 1 of 3)",
				"Chapter 4 (Part 2 of 3)",
				"Chapter 4 (Part 3 of 3)"
			},
			options.ChapterInfo.Select(c => c.Title).ToArray());
		Assert.IsTrue(options.ChapterInfo.All(c => c.Duration <= TimeSpan.FromSeconds(100)));
		Assert.AreEqual(TimeSpan.FromSeconds(370), options.ChapterInfo.EndOffset);
	}

	[TestMethod]
	public void chapters_are_not_combined_when_maximum_file_size_is_zero()
	{
		Configuration.Instance.MaximumFileSize = 0;
		var options = OptionsFor(60, 60, 60);

		Fit(options, 180, Source64kbps);

		CollectionAssert.AreEqual(
			new[] { "Chapter 1", "Chapter 2", "Chapter 3" },
			options.ChapterInfo.Select(c => c.Title).ToArray());
	}

	[TestMethod]
	public void a_book_with_one_chapter_is_not_split_by_the_size_limit()
	{
		var options = OptionsFor(200);

		Assert.IsFalse(options.SplitIntoFiles);

		Fit(options, 200, Source64kbps);

		Assert.AreEqual(1, options.ChapterInfo.Count);
		Assert.AreEqual(TimeSpan.FromSeconds(200), options.ChapterInfo.First().Duration);
	}

	[TestMethod]
	public void chapters_are_left_separate_when_the_audio_bitrate_is_unknown()
	{
		var options = OptionsFor(60, 60, 60);

		Fit(options, 180, new DownloadOptions.SourceAudioFormat(AverageBitrateBps: 0, SampleRate: 44_100, AudioChannels: 1));

		CollectionAssert.AreEqual(
			new[] { "Chapter 1", "Chapter 2", "Chapter 3" },
			options.ChapterInfo.Select(c => c.Title).ToArray());
	}

	[TestMethod]
	public void mp3_constant_bitrate_uses_the_configured_bitrate()
	{
		var config = Configuration.Instance;
		config.DecryptToLossy = true;
		config.LameTargetBitrate = true;
		config.LameConstantBitrate = true;
		config.LameMatchSourceBR = false;
		config.LameBitrate = 128;

		var source = new DownloadOptions.SourceAudioFormat(AverageBitrateBps: 64_000, SampleRate: 44_100, AudioChannels: 1);
		var options = OptionsFor(30, 30, 30);

		Assert.AreEqual(OutputFormat.Mp3, options.OutputFormat);
		Assert.AreEqual(128_000, options.GetEstimatedOutputBitrate(source));

		// 1 MB at 128 kbps is 65.536 seconds, so the third chapter starts a second file.
		Fit(options, 90, source);

		CollectionAssert.AreEqual(
			new[]
			{
				("Chapter 1 - Chapter 2", 0d, 60d),
				("Chapter 3", 60d, 30d)
			},
			Chapters(options));
	}

	[TestMethod]
	public void mp3_matching_the_source_bitrate_accounts_for_sample_rate_and_downsampling()
	{
		var config = Configuration.Instance;
		config.DecryptToLossy = true;
		config.LameTargetBitrate = true;
		config.LameMatchSourceBR = true;
		config.LameConstantBitrate = true;
		config.MaxSampleRate = AAXClean.SampleRate.Hz_22050;
		config.LameDownsampleMono = true;

		// 128 kbps stereo at 44.1 kHz, downsampled to 22.05 kHz mono: 31 kbps.
		var source = new DownloadOptions.SourceAudioFormat(AverageBitrateBps: 128_000, SampleRate: 44_100, AudioChannels: 2);
		var options = OptionsFor(100, 100, 100);

		Assert.AreEqual(31_000, options.GetEstimatedOutputBitrate(source));

		// 1 MB at 31 kbps is ~270.6 seconds, so the first two chapters fit in one file.
		Fit(options, 300, source);

		CollectionAssert.AreEqual(
			new[]
			{
				("Chapter 1 - Chapter 2", 0d, 200d),
				("Chapter 3", 200d, 100d)
			},
			Chapters(options));
	}

	[TestMethod]
	public void mp3_vbr_quality_estimates_the_bitrate_from_the_quality_level()
	{
		var config = Configuration.Instance;
		config.DecryptToLossy = true;
		config.LameTargetBitrate = false;
		config.LameVBRQuality = 2;
		config.MaxSampleRate = AAXClean.SampleRate.Hz_44100;

		var options = OptionsFor(40, 40);
		var stereoSource = new DownloadOptions.SourceAudioFormat(AverageBitrateBps: 64_000, SampleRate: 44_100, AudioChannels: 2);
		var monoSource = new DownloadOptions.SourceAudioFormat(AverageBitrateBps: 64_000, SampleRate: 44_100, AudioChannels: 1);
		var lowRateSource = new DownloadOptions.SourceAudioFormat(AverageBitrateBps: 64_000, SampleRate: 22_050, AudioChannels: 1);

		// LAME V2 at 44.1 kHz is about 190 kbps stereo and 95 kbps mono.
		config.LameDownsampleMono = false;
		Assert.AreEqual(190_000, options.GetEstimatedOutputBitrate(stereoSource));

		config.LameDownsampleMono = true;
		Assert.AreEqual(95_000, options.GetEstimatedOutputBitrate(stereoSource));
		Assert.AreEqual(95_000, options.GetEstimatedOutputBitrate(monoSource));
		Assert.AreEqual(47_500, options.GetEstimatedOutputBitrate(lowRateSource));
	}

	[TestMethod]
	public void mp3_vbr_quality_packs_chapters_using_the_bitrate_estimate()
	{
		var config = Configuration.Instance;
		config.DecryptToLossy = true;
		config.LameTargetBitrate = false;
		config.LameVBRQuality = 2;
		config.LameDownsampleMono = true;
		config.MaxSampleRate = AAXClean.SampleRate.Hz_44100;

		var source = new DownloadOptions.SourceAudioFormat(AverageBitrateBps: 64_000, SampleRate: 44_100, AudioChannels: 1);

		// 1 MB at the estimated 95 kbps is ~88.3 seconds.
		var combined = OptionsFor(40, 40);
		Fit(combined, 80, source);
		Assert.AreEqual(1, combined.ChapterInfo.Count);
		Assert.AreEqual("Chapter 1 - Chapter 2", combined.ChapterInfo.First().Title);

		var split = OptionsFor(50, 50);
		Fit(split, 100, source);
		Assert.AreEqual(2, split.ChapterInfo.Count);
	}
}