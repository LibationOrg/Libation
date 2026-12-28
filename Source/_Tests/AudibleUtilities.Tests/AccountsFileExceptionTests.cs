using AudibleApi.Authorization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using System;
using System.Collections.Generic;
using System.IO;
using System.Net.Http;
using System.Net.Sockets;

namespace AudibleUtilities.Tests;

[TestClass]
public class AccountsFileExceptionTests
{
	// AudibleApi wraps everything that goes wrong during a token refresh, the save included
	private static AccountsFileException? DuringRefresh(Exception cause)
		=> AccountsFileException.From(new RegistrationException("Error ensuring valid state", cause), "AccountsSettings.json");

	private static IEnumerable<object[]> FileErrors =>
	[
		[new UnauthorizedAccessException("Access to the path is denied.")],
		[new IOException("The process cannot access the file because it is being used by another process.")],
	];

	private static IEnumerable<object[]> OtherErrors =>
	[
		[new HttpRequestException("Dropped", new IOException("Unable to read data from the transport connection."))],
		[new IOException("Unable to read data from the transport connection.", new SocketException())],
		[new HttpIOException(HttpRequestError.ResponseEnded)],
		[new FileNotFoundException()],
		[new InvalidOperationException()],
	];

	[TestMethod]
	[DynamicData(nameof(FileErrors))]
	public void a_file_error_is_recognized_and_explained(Exception cause)
		=> StringAssert.Contains(DuringRefresh(cause)?.Message, cause.Message);

	[TestMethod]
	[DynamicData(nameof(OtherErrors))]
	public void any_other_error_still_leads_to_a_login(Exception cause)
		=> Assert.IsNull(DuringRefresh(cause));
}
