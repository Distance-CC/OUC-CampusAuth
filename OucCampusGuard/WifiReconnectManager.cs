using System;
using System.Threading;

namespace OucCampusGuard
{
	public sealed class WifiReconnectManager
	{
		private readonly Func<NetworkSnapshot> snapshot;

		private readonly IWifiConnector connector;

		private readonly Func<DateTime> utcNow;

		private DateTime nextAttemptUtc = DateTime.MinValue;

		private static readonly TimeSpan FailureCooldown = TimeSpan.FromSeconds(60.0);

		public WifiReconnectManager()
			: this(WindowsNetwork.Snapshot, new WindowsWifiConnector(), () => DateTime.UtcNow)
		{
		}

		public WifiReconnectManager(Func<NetworkSnapshot> getSnapshot, IWifiConnector wifiConnector)
			: this(getSnapshot, wifiConnector, () => DateTime.UtcNow)
		{
		}

		public WifiReconnectManager(Func<NetworkSnapshot> getSnapshot, IWifiConnector wifiConnector, Func<DateTime> getUtcNow)
		{
			if (getSnapshot == null)
			{
				throw new ArgumentNullException("getSnapshot");
			}
			if (wifiConnector == null)
			{
				throw new ArgumentNullException("wifiConnector");
			}
			if (getUtcNow == null)
			{
				throw new ArgumentNullException("getUtcNow");
			}
			snapshot = getSnapshot;
			connector = wifiConnector;
			utcNow = getUtcNow;
		}

		public static bool IsRecoverySsid(string ssid)
		{
			if (!string.Equals(ssid, "ISCS Lab-WIFI_5G", StringComparison.Ordinal))
			{
				return string.Equals(ssid, "ISCS Lab-WIFI_2.4G", StringComparison.Ordinal);
			}
			return true;
		}

		public ReconnectReport Recover(NetworkSnapshot observed, CancellationToken token, Action<string> log)
		{
			token.ThrowIfCancellationRequested();
			ReconnectReport reconnectReport = new ReconnectReport();
			reconnectReport.Snapshot = observed ?? InvalidSnapshot("尚未取得可靠的 WiFi 状态。");
			ReconnectReport reconnectReport2 = reconnectReport;
			if (!CanAttempt(reconnectReport2))
			{
				return reconnectReport2;
			}
			DateTime dateTime = utcNow();
			if (dateTime < nextAttemptUtc)
			{
				int num = (int)Math.Ceiling((nextAttemptUtc - dateTime).TotalSeconds);
				reconnectReport2.Message = "两个指定 WiFi 上次均未连接，等待 " + num + " 秒后再尝试。";
				return reconnectReport2;
			}
			string attemptMessage;
			if (!TryOne("ISCS Lab-WIFI_5G", token, log, reconnectReport2, out attemptMessage))
			{
				return reconnectReport2;
			}
			string attemptMessage2;
			if (!TryOne("ISCS Lab-WIFI_2.4G", token, log, reconnectReport2, out attemptMessage2))
			{
				return reconnectReport2;
			}
			token.ThrowIfCancellationRequested();
			nextAttemptUtc = utcNow().Add(FailureCooldown);
			reconnectReport2.Message = "两个指定 WiFi 均未连接，60 秒后再尝试。 " + attemptMessage + " " + attemptMessage2;
			return reconnectReport2;
		}

		private bool TryOne(string ssid, CancellationToken token, Action<string> log, ReconnectReport report, out string attemptMessage)
		{
			attemptMessage = "";
			token.ThrowIfCancellationRequested();
			report.Snapshot = ReadSnapshot(token);
			if (!CanAttempt(report))
			{
				return false;
			}
			if (log != null)
			{
				log("WiFi 已断开，尝试连接 " + ssid + "。");
			}
			token.ThrowIfCancellationRequested();
			report.Attempted = true;
			WifiConnectResult wifiConnectResult;
			try
			{
				wifiConnectResult = connector.TryConnect(ssid, token, log ?? ((Action<string>)delegate
				{
				}));
			}
			catch (OperationCanceledException)
			{
				throw;
			}
			catch (Exception ex2)
			{
				WifiConnectResult wifiConnectResult2 = new WifiConnectResult();
				wifiConnectResult2.StateUncertain = true;
				wifiConnectResult2.Message = "WiFi 连接接口异常（" + ex2.GetType().Name + "），等待状态稳定。";
				wifiConnectResult = wifiConnectResult2;
			}
			token.ThrowIfCancellationRequested();
			if (wifiConnectResult != null && wifiConnectResult.Cancelled)
			{
				throw new OperationCanceledException("WiFi 连接已取消。", token);
			}
			report.Snapshot = ReadSnapshot(token);
			if (!CanAttempt(report))
			{
				if (!report.Snapshot.IsReliable || (report.Snapshot.WifiConnections.Count == 1 && string.Equals(report.Snapshot.WifiConnections[0].Ssid, ssid, StringComparison.Ordinal) && !report.Snapshot.WifiConnections[0].HasUsableIpv4))
				{
					report.PendingSsid = ssid;
				}
				return false;
			}
			if (wifiConnectResult == null || wifiConnectResult.StateUncertain)
			{
				report.PendingSsid = ssid;
				report.Message = ((wifiConnectResult == null) ? "WiFi 连接结果未知，等待状态稳定，不尝试另一网络。" : ("WiFi 连接状态尚未确定，不尝试另一网络。 " + wifiConnectResult.Message));
				return false;
			}
			attemptMessage = ssid + "：" + (string.IsNullOrWhiteSpace(wifiConnectResult.Message) ? "未确认连接。" : wifiConnectResult.Message);
			report.Message = attemptMessage;
			return true;
		}

		private bool CanAttempt(ReconnectReport report)
		{
			NetworkSnapshot networkSnapshot = report.Snapshot;
			if (networkSnapshot == null || networkSnapshot.Errors.Count != 0)
			{
				report.Message = "WiFi 状态读取失败或正在切换，等待状态稳定后再连接。";
				return false;
			}
			if (networkSnapshot.WifiConnections.Count == 0 && (!networkSnapshot.IsEthernetReliable || networkSnapshot.EthernetAdapters.Exists((EthernetConnection e) => e.HasUsableIpv4 && !string.IsNullOrEmpty(e.IPv4))))
			{
				report.Message = "有线连接已就绪或状态未确认，保持当前网络；未自动发起 WiFi 连接。";
				return false;
			}
			if (networkSnapshot.WifiConnections.Count == 0)
			{
				return true;
			}
			if (networkSnapshot.WifiConnections.Count == 1)
			{
				WifiConnection wifiConnection = networkSnapshot.WifiConnections[0];
				if (wifiConnection != null && IsRecoverySsid(wifiConnection.Ssid))
				{
					if (wifiConnection.HasUsableIpv4 && !string.IsNullOrEmpty(wifiConnection.IPv4))
					{
						report.ConnectedSsid = wifiConnection.Ssid;
						report.Message = "已确认连接 " + wifiConnection.Ssid + "，WiFi IPv4 已就绪。";
						nextAttemptUtc = DateTime.MinValue;
					}
					else
					{
						report.Message = "已连接 " + wifiConnection.Ssid + "，等待 WiFi 获取有效 IPv4；保持当前连接。";
					}
					return false;
				}
			}
			report.Message = "检测到已有 WiFi 连接，保持当前网络，不自动切换。";
			return false;
		}

		private NetworkSnapshot ReadSnapshot(CancellationToken token)
		{
			token.ThrowIfCancellationRequested();
			NetworkSnapshot networkSnapshot;
			try
			{
				networkSnapshot = snapshot();
			}
			catch (OperationCanceledException)
			{
				throw;
			}
			catch (Exception ex2)
			{
				networkSnapshot = InvalidSnapshot("重新读取 WiFi 状态失败（" + ex2.GetType().Name + "）。");
			}
			token.ThrowIfCancellationRequested();
			return networkSnapshot ?? InvalidSnapshot("重新读取 WiFi 状态返回空结果。");
		}

		private static NetworkSnapshot InvalidSnapshot(string message)
		{
			NetworkSnapshot networkSnapshot = new NetworkSnapshot();
			networkSnapshot.Errors.Add(message);
			return networkSnapshot;
		}
	}
}
