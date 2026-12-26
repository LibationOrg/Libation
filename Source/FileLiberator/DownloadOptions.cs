using AaxDecrypter;
using DataLayer;
using Dinah.Core;
using LibationFileManager;
using LibationFileManager.Templates;
using System;
using System.IO;
using System.Linq;

namespace FileLiberator;

public partial class DownloadOptions : IDownloadOptions, IDisposable
{
	public event EventHandler<long>? DownloadSpeedChanged;
	public LibraryBook LibraryBook { get; }
	public LibraryBookDto LibraryBookDto { get; }
	public string DownloadUrl { get; }
	public KeyData[]? DecryptionKeys { get; }
	public required TimeSpan RuntimeLength { get; init; }
	public OutputFormat OutputFormat { get; }
	public required Mpeg4Lib.ChapterInfo ChapterInfo { get; set; }
	public string Title => LibraryBook.Book.Title;
	public string Subtitle => LibraryBook.Book.Subtitle;
	public string? Publisher => LibraryBook.Book.Publisher;
	public string? Language => LibraryBook.Book.Language;
	public string AudibleProductId => LibraryBookDto.AudibleProductId;
	public string? SeriesName => LibraryBookDto.FirstSeries?.Name;
	public string? SeriesNumber => LibraryBookDto.FirstSeries?.Order?.ToString();
	public NAudio.Lame.LameConfig? LameConfig { get; }
	public string UserAgent => AudibleApi.Resources.Download_User_Agent;
	public bool StripUnabridged => Config.AllowLibationFixup && Config.StripUnabridged;
	public bool CreateCueSheet => Config.CreateCueSheet;
	public long DownloadSpeedBps => Config.DownloadSpeedLimit;
	public bool FixupFile => Config.AllowLibationFixup;
	public bool Downsample => Config.AllowLibationFixup && Config.LameDownsampleMono;
	public bool MatchSourceBitrate => Config.AllowLibationFixup && Config.LameMatchSourceBR && Config.LameTargetBitrate;
	public bool MoveMoovToBeginning => Config.MoveMoovToBeginning;
	public AAXClean.FileType? InputType { get; }
	public AudibleApi.Common.DrmType DrmType { get; }
	public AudibleApi.Common.ContentMetadata ContentMetadata { get; }

	private TimeSpan? MaxFileDuration => Config.MaximumFileDuration > 0 ? TimeSpan.FromSeconds(Config.MaximumFileDuration) : null;
	private long? MaxFileSizeBytes => Config.MaximumFileSize > 0 ? Config.MaximumFileSize * 1024L * 1024L : null;

	/// <summary>
	/// Whether an encrypted audiobook is saved as several files. Unencrypted ones never are. This is decided before
	/// the audio's length is known, so a single chapter that turns out to be over the limit stays one file.
	/// </summary>
	public bool SplitIntoFiles
		=> Config.SplitFilesByChapter && (ChapterInfo.Count > 1 || ChapterInfo.Any(c => c.Duration > MaxFileDuration));

	/// <summary>Splits the chapters that are over the maximum file duration.</summary>
	public void SplitLongChapters()
	{
		if (MaxFileDuration is TimeSpan maxDuration)
			ChapterInfo = splitLongChapters(ChapterInfo, maxDuration);
	}

	/// <summary>A source aax/aaxc file's audio properties, used to estimate the size of encoded output files.</summary>
	internal readonly record struct SourceAudioFormat(int AverageBitrateBps, int SampleRate, int AudioChannels);

	/// <summary>
	/// Combines consecutive chapters into as few files as possible so that each file's estimated encoded size is no
	/// larger than the maximum file size. Does nothing when no maximum file size is set or the output bitrate is unknown.
	/// </summary>
	internal void SplitChaptersBySize(SourceAudioFormat sourceAudio)
	{
		if (MaxFileSizeBytes is not long maxFileSizeBytes)
			return;

		var bitrate = GetEstimatedOutputBitrate(sourceAudio);
		if (bitrate <= 0)
		{
			Serilog.Log.Logger.Warning("Cannot estimate the output file size for {Book} because its audio bitrate is unknown", Title);
			return;
		}

		ChapterInfo = splitChaptersBySize(ChapterInfo, MaxFileDuration, bitrate, maxFileSizeBytes);
	}

	/// <summary>
	/// Estimates the bitrate (bits/second) of the output audio file from the output format and encoding settings.
	/// </summary>
	internal int GetEstimatedOutputBitrate(SourceAudioFormat sourceAudio)
	{
		if (OutputFormat == OutputFormat.M4b)
		{
			// M4b output remuxes the source AAC frames without re-encoding, so it keeps the source bitrate.
			return sourceAudio.AverageBitrateBps;
		}

		// Mp3 output: mirror MpegUtil.ConfigureLameOptions so the estimate uses the same bitrate adjustments.
		var maxSampleRate = (int)Config.MaxSampleRate;
		double bitrateMultiple = 1;
		if (sourceAudio.SampleRate > maxSampleRate)
			bitrateMultiple *= (double)maxSampleRate / sourceAudio.SampleRate;

		var stereo = sourceAudio.AudioChannels == 2 && !Downsample;
		if (sourceAudio.AudioChannels == 2 && Downsample)
			bitrateMultiple /= 2;

		if (Config.LameTargetBitrate)
		{
			var kbps = MatchSourceBitrate
				? (int)Math.Round(sourceAudio.AverageBitrateBps * bitrateMultiple / 1024)
				: Config.LameBitrate;
			return kbps * 1000;
		}

		// VBR quality mode has no fixed bitrate. Estimate it from LAME's typical bitrate for the quality
		// level, scaled for the output sample rate and channel count.
		var vbrQuality = Math.Clamp(Config.LameVBRQuality, 0, LameVbrQualityBitrates.Length - 1);
		var outputSampleRate = Math.Min(sourceAudio.SampleRate, maxSampleRate);
		var estimatedKbps = LameVbrQualityBitrates[vbrQuality] * (outputSampleRate / 44100.0) * (stereo ? 1.0 : 0.5);
		return (int)Math.Round(estimatedKbps * 1000);
	}

	// Typical LAME average bitrates (kbps) at each VBR quality level 0-9 when encoding 44.1 kHz stereo
	// audio. Actual bitrates depend on the audio content.
	private static readonly double[] LameVbrQualityBitrates = [245, 225, 190, 175, 165, 130, 115, 100, 85, 65];

	public string GetMultipartTitle(MultiConvertFileProperties props)
		=> Templates.ChapterTitle.GetName(LibraryBookDto, props);

	public Configuration Config { get; }
	private readonly IDisposable cancellation;
	public void Dispose()
	{
		cancellation?.Dispose();
		GC.SuppressFinalize(this);
	}

	private DownloadOptions(Configuration config, LibraryBook libraryBook, LicenseInfo licInfo)
	{
		Config = ArgumentValidator.EnsureNotNull(config, nameof(config));
		LibraryBook = ArgumentValidator.EnsureNotNull(libraryBook, nameof(libraryBook));

		ArgumentValidator.EnsureNotNull(licInfo, nameof(licInfo));

		if (licInfo.ContentMetadata is not AudibleApi.Common.ContentMetadata contentMetadata)
			throw new InvalidDataException("Content license doesn't contain content metadata");

		if (contentMetadata.ContentUrl?.OfflineUrl is not string licUrl)
			throw new InvalidDataException("Content license doesn't contain an offline Url");

		DownloadUrl = licUrl;
		DecryptionKeys = licInfo.DecryptionKeys;
		DrmType = licInfo.DrmType;
		ContentMetadata = contentMetadata;
		InputType
		= licInfo.DrmType is AudibleApi.Common.DrmType.Widevine ? AAXClean.FileType.Dash
		: licInfo.DrmType is AudibleApi.Common.DrmType.Adrm && licInfo.DecryptionKeys?.Length == 1 && licInfo.DecryptionKeys[0].KeyPart1.Length == 4 && licInfo.DecryptionKeys[0].KeyPart2 is null ? AAXClean.FileType.Aax
		: licInfo.DrmType is AudibleApi.Common.DrmType.Adrm && licInfo.DecryptionKeys?.Length == 1 && licInfo.DecryptionKeys[0].KeyPart1.Length == 16 && licInfo.DecryptionKeys[0].KeyPart2?.Length == 16 ? AAXClean.FileType.Aaxc
		: null;

		//If DrmType is not Adrm or Widevine, the delivered file is an unencrypted mp3.
		OutputFormat
			= licInfo.DrmType is not AudibleApi.Common.DrmType.Adrm and not AudibleApi.Common.DrmType.Widevine ||
			(config.AllowLibationFixup && config.DecryptToLossy)
			? OutputFormat.Mp3
			: OutputFormat.M4b;

		LameConfig = OutputFormat == OutputFormat.Mp3 ? GetLameOptions(config) : null;

		// no null/empty check for key/iv. unencrypted files do not have them
		LibraryBookDto = LibraryBook.ToDto();

		cancellation =
			config
			.ObservePropertyChanged<long>(
				nameof(Configuration.DownloadSpeedLimit),
				newVal => DownloadSpeedChanged?.Invoke(this, newVal));
	}
}
