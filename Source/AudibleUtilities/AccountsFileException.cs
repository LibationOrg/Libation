using FileManager;
using System.Net.Http;
using System.Net.Sockets;

namespace AudibleUtilities;

/// <summary>
/// The accounts file could not be read or replaced, so the tokens in it could not be used or refreshed. Signing in
/// again would fail the same way, which is why this is not an <see cref="AuthenticationRequiredException"/>.
/// </summary>
public sealed class AccountsFileException : Exception
{
	public const string Caption = "Could not update the accounts file";

	private AccountsFileException(LongPath accountsFile, Exception fileError, Exception innerException)
		: base($"""
			Libation could not update {accountsFile.PathWithoutPrefix}
			{fileError.Message}

			Signing in again will not help until this is fixed. Check that the file is not read-only, that no other program has it open, and that you are allowed to change it.
			""", innerException) { }

	/// <summary>Returns null if <paramref name="ex"/>, thrown while using stored tokens, has another cause.</summary>
	internal static AccountsFileException? From(Exception ex, string accountsFile)
	{
		Exception? fileError = null;
		for (var current = ex; current is not null; current = current.InnerException)
		{
			// A dropped connection is an IOException too. A missing file means there is no login yet.
			if (current is HttpRequestException or HttpIOException or SocketException or FileNotFoundException or DirectoryNotFoundException)
				return null;
			if (current is IOException or UnauthorizedAccessException)
				fileError ??= current;
		}
		return fileError is null ? null : new(accountsFile, fileError, ex);
	}
}
