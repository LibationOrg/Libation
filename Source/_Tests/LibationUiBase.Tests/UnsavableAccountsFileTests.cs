using AudibleApi;
using AudibleApi.Authorization;
using AudibleApi.Cryptography;
using AudibleUtilities;
using Dinah.Core.Security;
using LibationFileManager;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Threading.Tasks;

namespace LibationUiBase.Tests;

/// <summary>
/// Windows denied every save of AccountsSettings.json, and Libation answered by asking for a login. Reported in
/// issue #2358.
/// </summary>
[TestClass]
[DoNotParallelize]
public class UnsavableAccountsFileTests
{
	private string directory = null!;
	private string accountsFile = null!;
	private string? previousDirectory;

	[TestInitialize]
	public void Initialize()
	{
		directory = Directory.CreateTempSubdirectory("libation-unsavable-").FullName;
		previousDirectory = Environment.GetEnvironmentVariable(LibationFiles.LIBATION_FILES_DIR);
		Environment.SetEnvironmentVariable(LibationFiles.LIBATION_FILES_DIR, directory);
		Configuration.CreateMockInstance();
		accountsFile = AudibleApiStorage.AccountsSettingsFile;

		// The tokens are valid, but the account has no LastAmazonAccountId, so the first sign-in saves one
		store(new Account("jade@example.com") { AccountName = "Jade", LibraryScan = true, IdentityTokens = validTokens() });
	}

	[TestCleanup]
	public void Cleanup()
	{
		setSavable(true);
		Configuration.RestoreSingletonInstance();
		Environment.SetEnvironmentVariable(LibationFiles.LIBATION_FILES_DIR, previousDirectory);
		Directory.Delete(directory, recursive: true);
	}

	[TestMethod]
	public async Task auto_scan_blames_the_file_and_does_not_ask_for_a_login()
	{
		setSavable(false);
		var timerPaused = false;
		var prompts = new List<(string Body, string Caption)>();
		var runner = new AutoScanRunner(
			isAutoScanEnabled: () => true,
			pauseTimer: () => timerPaused = true,
			resumeTimer: () => { },
			notifyPaused: (body, caption) => { prompts.Add((body, caption)); return Task.CompletedTask; });

		await runner.RunAsync();

		Assert.IsTrue(timerPaused);
		Assert.HasCount(1, prompts);
		StringAssert.Contains(prompts[0].Body, Path.Combine(directory, "AccountsSettings.json"));
		Assert.DoesNotContain("log in", prompts[0].Body);
		Assert.DoesNotContain("login required", prompts[0].Caption);
	}

	/// <summary>The new login could not be kept, so asking for one would waste it.</summary>
	[TestMethod]
	[DataRow(false, DisplayName = "never signed in")]
	[DataRow(true, DisplayName = "needs a new registration")]
	public async Task manual_scan_blames_the_file_before_opening_a_login(bool requiresReRegistration)
	{
		var account = new Account("jade@example.com") { IdentityTokens = new Identity(Localization.Get("us")), RequiresReRegistration = requiresReRegistration };
		store(account);
		setSavable(false);
		var loginsOpened = 0;
		var previousFactory = ApiExtended.LoginChoiceFactory;
		ApiExtended.LoginChoiceFactory = _ => { loginsOpened++; throw new OperationCanceledException(); };
		try
		{
			await Assert.ThrowsExactlyAsync<AccountsFileException>(() => ApiExtended.CreateAsync(account));

			Assert.AreEqual(0, loginsOpened);
		}
		finally
		{
			ApiExtended.LoginChoiceFactory = previousFactory;
		}
	}

	private void store(Account account)
	{
		var settings = new AccountsSettings();
		settings.Add(account);
		using (new AccountsSettingsPersister(settings, accountsFile)) { }
	}

	/// <summary>Saving replaces the file, which needs a writable file on Windows and a writable folder elsewhere.</summary>
	private void setSavable(bool savable)
	{
		if (OperatingSystem.IsWindows())
			File.SetAttributes(accountsFile, savable ? FileAttributes.Normal : FileAttributes.ReadOnly);
		else
			File.SetUnixFileMode(directory, UnixFileMode.UserRead | UnixFileMode.UserExecute | (savable ? UnixFileMode.UserWrite : 0));
	}

	private static Identity validTokens()
	{
		var identity = new Identity(Localization.Get("us"));
		identity.Update(
			new PrivateKey(RSA.Create(2048).ExportRSAPrivateKeyPem()),
			new AdpToken("{enc:abcdefg}{key:1234}{iv:56789}{name:QURQVG9rZW5FbmNyeXB0aW9uS2V5}{serial:Mg==}"),
			new AccessToken("Atna|_CHAR_ACCESS_", new DateTime(2200, 1, 1, 12, 0, 0, DateTimeKind.Utc)),
			new RefreshToken("Atnr|_CHAR_REFRESH_"),
			new List<KeyValuePair<string, SecretString>> { new("session-id", "cookie-value") },
			deviceSerialNumber: "device-serial",
			deviceType: "device-type",
			amazonAccountId: "amzn-account",
			deviceName: "device-name",
			storeAuthenticationCookie: "store-auth-cookie");
		return identity;
	}
}
