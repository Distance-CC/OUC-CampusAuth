using System;

namespace IscsNas
{
	internal sealed class InternetProbeDependencies
	{
		internal Func<string> Fingerprint;

		internal Func<Uri, int, IInternetProbeRequest> CreateRequest;

		internal int TimeoutMilliseconds = 8000;

		internal int CountryTimeoutMilliseconds = 3000;

		internal InternetCountryCache CountryCache;

		internal Func<DateTime> UtcNow = () => DateTime.UtcNow;

		internal string OperationKey = "";
	}
}
