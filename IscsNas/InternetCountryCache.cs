using System;
using System.Collections.Generic;

namespace IscsNas
{
	internal sealed class InternetCountryCache
	{
		private sealed class Entry
		{
			internal string Name;

			internal string Code;

			internal DateTime Expires;
		}

		private readonly Dictionary<string, Entry> entries = new Dictionary<string, Entry>(StringComparer.Ordinal);

		private DateTime retryAfterUtc = DateTime.MinValue;

		internal bool TryGet(string ip, DateTime now, out string name, out string code)
		{
			name = (code = "");
			lock (entries)
			{
				Entry value;
				if (entries.TryGetValue(ip, out value))
				{
					if (value.Expires > now)
					{
						name = value.Name;
						code = value.Code;
						return true;
					}
					entries.Remove(ip);
				}
				return retryAfterUtc > now;
			}
		}

		internal void Store(string ip, string name, string code, DateTime expires)
		{
			lock (entries)
			{
				if (!entries.ContainsKey(ip) && entries.Count >= 32)
				{
					string text = null;
					DateTime dateTime = DateTime.MaxValue;
					foreach (KeyValuePair<string, Entry> entry in entries)
					{
						if (entry.Value.Expires < dateTime)
						{
							dateTime = entry.Value.Expires;
							text = entry.Key;
						}
					}
					if (text != null)
					{
						entries.Remove(text);
					}
				}
				entries[ip] = new Entry
				{
					Name = name,
					Code = code,
					Expires = expires
				};
			}
		}

		internal void Backoff(DateTime until)
		{
			lock (entries)
			{
				if (until > retryAfterUtc)
				{
					retryAfterUtc = until;
				}
			}
		}
	}
}
