using FileManager;
using System.Threading.Tasks;

namespace AaxDecrypter;

public class UnencryptedAudiobookDownloader : AudiobookDownloadBase
{
	protected override long InputFilePosition => InputFileStream.WritePosition;

	public UnencryptedAudiobookDownloader(string outDirectory, string cacheDirectory, IDownloadOptions dlLic)
		: base(outDirectory, cacheDirectory, dlLic)
	{
		AsyncSteps.Name = "Download Unencrypted Audiobook";
		AddStep("Step 1: Download Audiobook", Step_DownloadAndDecryptAudiobookAsync);
		AddStep("Step 2: Create Cue", Step_CreateCueAsync);
	}

	protected override async Task<bool> Step_DownloadAndDecryptAudiobookAsync()
	{
		await (InputFileStream.DownloadTask ?? Task.CompletedTask);

		//The download loop logs and swallows its errors, so a download that stopped early still completes normally.
		if (IsCanceled || InputFileStream.WritePosition < InputFileStream.Length)
			return false;
		else
		{
			FinalizeDownload();
			var tempFile = GetNewTempFilePath(DownloadOptions.OutputFormat.ToString());
			FileUtility.SaferMove(InputFileStream.SaveFilePath, tempFile.FilePath);
			applyPodcastId3Tags(tempFile.FilePath);
			OnTempFileCreated(tempFile);
			return true;
		}
	}

	/// <summary>
	/// Podcast episodes delivered as plain MP3 files are copied without re-encoding, so their ID3 tags
	/// are Audible's originals. Rewrite them here when the podcast tag options are enabled (issue #1275).
	/// </summary>
	private void applyPodcastId3Tags(string mp3Path)
	{
		if (DownloadOptions.PodcastId3Tags is not { } podcastId3Tags)
			return;

		try
		{
			if (Mp3Id3TagWriter.ApplyPodcastTags(mp3Path, podcastId3Tags))
				Serilog.Log.Information("Updated podcast ID3 tags in {File}", mp3Path);
		}
		catch (Exception ex)
		{
			// The downloaded audio is intact. A failed tag update shouldn't fail the download.
			Serilog.Log.Error(ex, "Failed to update podcast ID3 tags in {File}", mp3Path);
		}
	}
}
