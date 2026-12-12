using System;
using System.Threading;

namespace OucCampusGuard
{
	public interface IWifiConnector
	{
		WifiConnectResult TryConnect(string ssid, CancellationToken token, Action<string> log);
	}
}
