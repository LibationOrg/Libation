namespace AudibleUtilities;

public static class AuthenticationExceptionHelper
{
	public static bool IsAuthenticationFailure(Exception ex)
	{
		if (ex is AggregateException aggregate)
		{
			return aggregate.InnerExceptions.Any(IsAuthenticationFailure)
				|| (aggregate.InnerException is not null && IsAuthenticationFailure(aggregate.InnerException));
		}

		for (var current = ex; current is not null; current = current.InnerException)
		{
			if (current is AuthenticationRequiredException)
				return true;

			if (current is AudibleApi.NotAuthenticatedException)
				return true;

			if (current is InvalidOperationException { Message: var message }
				&& message.Contains("ADP token is null", StringComparison.Ordinal))
				return true;
		}

		return false;
	}

	/// <summary>
	/// Finds the <see cref="AuthenticationRequiredException"/> in <paramref name="ex"/> or its inner chain, which is
	/// the one that knows which account needs a login.
	/// </summary>
	public static AuthenticationRequiredException? FindAuthenticationRequired(Exception ex)
		=> FindInTree<AuthenticationRequiredException>(ex);

	/// <summary>
	/// Finds an <see cref="AmazonAccountMismatchException"/> in <paramref name="ex"/> or its inner chain.
	/// </summary>
	public static AmazonAccountMismatchException? FindAmazonAccountMismatch(Exception ex)
		=> FindInTree<AmazonAccountMismatchException>(ex);

	/// <summary>
	/// Finds an <see cref="AccountsFileException"/> in <paramref name="ex"/> or its inner chain.
	/// </summary>
	public static AccountsFileException? FindAccountsFileError(Exception ex)
		=> FindInTree<AccountsFileException>(ex);

	private static TException? FindInTree<TException>(Exception ex) where TException : Exception
	{
		for (var current = ex; current is not null; current = current.InnerException)
		{
			if (current is TException match)
				return match;
		}

		if (ex is AggregateException aggregate)
		{
			foreach (var inner in aggregate.InnerExceptions)
			{
				if (FindInTree<TException>(inner) is { } found)
					return found;
			}
		}

		return null;
	}
}
