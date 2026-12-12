using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Threading;
using System.Threading.Tasks;
using OucCampusGuard;

namespace IscsNas
{
	internal static class PerInterfaceInternetProbe
	{
		private sealed class BoundRequest : IInternetProbeRequest, IDisposable
		{
			private readonly Uri endpoint;

			private readonly string local;

			private readonly Guid id;

			private readonly int timeout;

			private readonly CancellationTokenSource cancellation = new CancellationTokenSource();

			internal BoundRequest(Uri uri, string source, Guid interfaceId, int milliseconds)
			{
				endpoint = uri;
				local = source;
				id = interfaceId;
				timeout = milliseconds;
			}

			public InternetProbeResponse Read()
			{
				WifiHttpResponse wifiHttpResponse = WifiHttpTransport.Get(endpoint, local, timeout, 131072, cancellation.Token, id);
				InternetProbeResponse internetProbeResponse = new InternetProbeResponse();
				internetProbeResponse.StatusCode = 200;
				internetProbeResponse.Body = wifiHttpResponse.Body;
				return internetProbeResponse;
			}

			public void Abort()
			{
				try
				{
					cancellation.Cancel();
				}
				catch (ObjectDisposedException)
				{
				}
			}

			public void Dispose()
			{
				cancellation.Dispose();
			}
		}

		private static readonly object SnapshotGate = new object();

		private static Task<NetworkSnapshot> pendingWifi;

		private static Task<NetworkSnapshot> pendingWired;

		private static readonly InternetCountryCache CountryCache = new InternetCountryCache();

		internal static NetworkInternetReport Check(CancellationToken token)
		{
			return Check(token, () => Snapshot(false), () => Snapshot(true), Probe);
		}

		private static NetworkSnapshot Snapshot(bool wired)
		{
			Task<NetworkSnapshot> task;
			lock (SnapshotGate)
			{
				if (wired)
				{
					if (pendingWired == null || pendingWired.IsCompleted)
					{
						pendingWired = Task.Run(() => WindowsNetwork.WiredSnapshot());
					}
					task = pendingWired;
				}
				else
				{
					if (pendingWifi == null || pendingWifi.IsCompleted)
					{
						pendingWifi = Task.Run(() => WindowsNetwork.Snapshot());
					}
					task = pendingWifi;
				}
			}
			try
			{
				return task.Wait(1500) ? task.Result : null;
			}
			catch
			{
				return null;
			}
		}

		internal static NetworkInternetReport Check(CancellationToken token, Func<NetworkSnapshot> wifiReader, Func<NetworkSnapshot> wiredReader, Func<NetworkConnection, bool, CancellationToken, InternetConnectivityResult> probe)
		{
			NetworkInternetReport networkInternetReport = new NetworkInternetReport();
			token.ThrowIfCancellationRequested();
			Task<NetworkSnapshot> task = Task.Run(wifiReader);
			Task<NetworkSnapshot> task2 = Task.Run(wiredReader);
			NetworkSnapshot networkSnapshot = SafeSnapshot(task);
			NetworkSnapshot networkSnapshot2 = SafeSnapshot(task2);
			networkInternetReport.WifiNote = ((networkSnapshot == null || !networkSnapshot.IsReliable) ? "WiFi 状态未确认" : "WiFi 未连接");
			networkInternetReport.EthernetNote = ((networkSnapshot2 == null || !networkSnapshot2.IsEthernetReliable) ? "有线网卡状态未确认" : "有线网络未连接");
			List<Tuple<NetworkConnection, bool>> list = new List<Tuple<NetworkConnection, bool>>();
			if (networkSnapshot != null && networkSnapshot.IsReliable)
			{
				foreach (WifiConnection item in networkSnapshot.WifiConnections.Take(4))
				{
					list.Add(Tuple.Create((NetworkConnection)item, false));
				}
			}
			if (networkSnapshot2 != null && networkSnapshot2.IsEthernetReliable)
			{
				foreach (EthernetConnection item2 in networkSnapshot2.EthernetAdapters.Take(4))
				{
					list.Add(Tuple.Create((NetworkConnection)item2, true));
				}
			}
			if (list.Any((Tuple<NetworkConnection, bool> t) => !t.Item2))
			{
				networkInternetReport.WifiNote = "WiFi 已连接";
			}
			if (list.Any((Tuple<NetworkConnection, bool> t) => t.Item2))
			{
				networkInternetReport.EthernetNote = "有线网络已连接";
			}
			List<Task<InterfaceInternetResult>> list2 = new List<Task<InterfaceInternetResult>>();
			foreach (Tuple<NetworkConnection, bool> item3 in list)
			{
				NetworkConnection connection = item3.Item1;
				bool isWired = item3.Item2;
				list2.Add(Task.Run(delegate
				{
					InterfaceInternetResult interfaceInternetResult = new InterfaceInternetResult
					{
						Wired = isWired,
						InterfaceId = connection.InterfaceId.ToString(),
						LocalIPv4 = (connection.IPv4 ?? ""),
						Name = (isWired ? connection.InterfaceName : ((WifiConnection)connection).Ssid)
					};
					if (!connection.HasUsableIpv4 || string.IsNullOrEmpty(connection.IPv4))
					{
						EthernetConnection ethernetConnection = connection as EthernetConnection;
						interfaceInternetResult.Result.Detail = "该网卡尚无有效 IPv4，未执行直连检测；可查看当前系统出口。";
						if (ethernetConnection != null && !string.IsNullOrEmpty(ethernetConnection.AddressStatus))
						{
							InternetConnectivityResult result = interfaceInternetResult.Result;
							result.Detail = result.Detail + " " + ethernetConnection.AddressStatus + "。";
						}
						return interfaceInternetResult;
					}
					try
					{
						interfaceInternetResult.Result = probe(connection, isWired, token) ?? new InternetConnectivityResult
						{
							Detail = "未取得检测结果。"
						};
					}
					catch (OperationCanceledException)
					{
						interfaceInternetResult.Result.Detail = "已取消检测。";
					}
					catch
					{
						interfaceInternetResult.Result.Detail = "该网卡外网暂未确认，请检查网络、DNS 或路由。";
					}
					return interfaceInternetResult;
				}));
			}
			foreach (Task<InterfaceInternetResult> item4 in list2)
			{
				networkInternetReport.Interfaces.Add(item4.GetAwaiter().GetResult());
			}
			token.ThrowIfCancellationRequested();
			return networkInternetReport;
		}

		private static NetworkSnapshot SafeSnapshot(Task<NetworkSnapshot> task)
		{
			try
			{
				return task.GetAwaiter().GetResult();
			}
			catch
			{
				return null;
			}
		}

		private static InternetConnectivityResult Probe(NetworkConnection connection, bool wired, CancellationToken token)
		{
			Guid id = connection.InterfaceId;
			string local = connection.IPv4;
			string wifiName = (wired ? "" : ((WifiConnection)connection).Ssid);
			InternetConnectivityResult internetConnectivityResult = InternetConnectivityProbe.Check(token, new InternetProbeDependencies
			{
				OperationKey = "interface:" + id.ToString(),
				CountryCache = CountryCache,
				Fingerprint = delegate
				{
					WifiNetworkRoute wifiNetworkRoute = WifiNetworkRoute.ForLocalIPv4(local);
					if (wifiNetworkRoute.InterfaceId != id)
					{
						return "";
					}
					if (!wired)
					{
						NetworkSnapshot networkSnapshot = Snapshot(false);
						if (networkSnapshot == null || !networkSnapshot.IsReliable || !networkSnapshot.WifiConnections.Any((WifiConnection w) => w.InterfaceId == id && w.IPv4 == local && w.Ssid == wifiName))
						{
							return "";
						}
					}
					return string.Concat(wifiNetworkRoute.InterfaceId.ToString(), "|", wifiNetworkRoute.InterfaceIndex, "|", wifiNetworkRoute.LocalAddress, "|", string.Join(",", wifiNetworkRoute.DnsServers.Select((IPAddress d) => d.ToString())));
				},
				CreateRequest = (Uri uri, int timeout) => new BoundRequest(uri, local, id, timeout)
			});
			internetConnectivityResult.Detail = internetConnectivityResult.Detail.Replace("当前系统出口", "所选网卡") + " 此结果通过该网卡直接检测，不使用 Windows 系统代理；代理／VPN 出口另见当前系统出口。";
			return internetConnectivityResult;
		}
	}
}
