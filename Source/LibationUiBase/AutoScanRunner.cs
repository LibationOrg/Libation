using ApplicationServices;
using AudibleUtilities;
using Serilog;
using System;
using System.Linq;
using System.Threading.Tasks;

namespace LibationUiBase;

/// <summary>
/// Runs background library auto-scan without opening login UI.
/// Pauses the timer after a failure only the user can fix, until a manual scan succeeds.
/// </summary>
public sealed class AutoScanRunner
{
	private readonly Func<bool> isAutoScanEnabled;
	private readonly Action pauseTimer;
	private readonly Action resumeTimer;
	private readonly Func<string, string, Task>? notifyPaused;

	private bool pausedForUser;

	public AutoScanRunner(
		Func<bool> isAutoScanEnabled,
		Action pauseTimer,
		Action resumeTimer,
		Func<string, string, Task>? notifyPaused = null)
	{
		this.isAutoScanEnabled = isAutoScanEnabled;
		this.pauseTimer = pauseTimer;
		this.resumeTimer = resumeTimer;
		this.notifyPaused = notifyPaused;
	}

	public void OnManualScanSucceeded()
	{
		if (!pausedForUser)
			return;

		pausedForUser = false;
		if (isAutoScanEnabled())
			resumeTimer();
	}

	public void OnAutoScanSettingChanged()
	{
		if (!isAutoScanEnabled())
			pausedForUser = false;
	}

	public async Task RunAsync()
	{
		if (!isAutoScanEnabled() || pausedForUser)
			return;

		using var persister = AudibleApiStorage.GetAccountsSettingsPersister();
		var accounts = persister.AccountsSettings
			.GetAll()
			.Where(a => a.LibraryScan)
			.ToArray();

		if (accounts.Length == 0)
			return;

		try
		{
			await Task.Run(() => LibraryCommands.ImportAccountAsync(accounts, allowInteractiveLogin: false));
		}
		catch (OperationCanceledException)
		{
			Log.Information("Audible login attempt cancelled by user");
		}
		// Before the login check: a login cannot be saved either, whatever the other accounts need
		catch (Exception ex) when (AuthenticationExceptionHelper.FindAccountsFileError(ex) is { } fileException)
		{
			Log.Warning(ex, "Auto-scan paused: the accounts file could not be updated. Use Import > Scan Library to resume background scans.");
			await pauseAsync(
				$"{fileException.Message}\n\nBackground auto-scan has been paused. Once this is fixed, use Import > Scan Library to resume periodic scans.",
				AccountsFileException.Caption);
		}
		catch (Exception ex) when (AuthenticationExceptionHelper.IsAuthenticationFailure(ex))
		{
			// LoginFailedException and the "ADP token is null" case do not name an account, so fall back to one
			// that at least carries the original failure
			var authException = AuthenticationExceptionHelper.FindAuthenticationRequired(ex)
				?? new AuthenticationRequiredException(account: null, message: ex.Message, innerException: ex);

			// masked, not the label the dialog uses: log files get attached to public issue reports
			Log.Warning(authException,
				"Auto-scan paused: Audible login is required for {Account}. Log in with Import > Scan Library to resume background scans.",
				authException.AccountInfo?.MaskedLogEntry ?? "[unknown account]");
			await pauseAsync(AutoScanAuthPrompt.FormatBody(authException), AutoScanAuthPrompt.Caption);
		}
		catch (Exception ex)
		{
			Log.Error(ex, "Error invoking auto-scan");
		}
	}

	private async Task pauseAsync(string body, string caption)
	{
		if (pausedForUser)
			return;

		pausedForUser = true;
		pauseTimer();

		if (notifyPaused is not null)
			await notifyPaused(body, caption);
	}
}
