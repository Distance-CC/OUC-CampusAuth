using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;

namespace OucCampusGuard
{
	public sealed class GuardRunner
	{
		private readonly Func<NetworkSnapshot> snapshot;

		private readonly Func<IPortalClient> createPortal;

		private readonly Func<NetworkSnapshot> wiredSnapshot;

		private readonly Func<string, CancellationToken, string> probe;

		private readonly WifiReconnectManager reconnect;

		public GuardRunner()
			: this(WindowsNetwork.Snapshot, () => new PortalClient(), ProbeInternet, new WifiReconnectManager())
		{
			wiredSnapshot = WindowsNetwork.WiredSnapshot;
		}

		public GuardRunner(Func<NetworkSnapshot> getSnapshot, Func<IPortalClient> portalFactory, Func<string, CancellationToken, string> internetProbe)
			: this(getSnapshot, portalFactory, internetProbe, null)
		{
		}

		public GuardRunner(Func<NetworkSnapshot> getSnapshot, Func<IPortalClient> portalFactory, Func<string, CancellationToken, string> internetProbe, WifiReconnectManager reconnectManager)
		{
			snapshot = getSnapshot;
			createPortal = portalFactory;
			probe = internetProbe;
			reconnect = reconnectManager;
		}

		private NetworkSnapshot ReadSnapshot(GuardSettings settings)
		{
			if (!settings.UseEthernet || wiredSnapshot == null)
			{
				return snapshot();
			}
			return wiredSnapshot();
		}

		public static GuardInput Input(GuardSettings settings, NetworkSnapshot network, PortalStatus status)
		{
			NetworkConnection networkConnection = SelectedConnection(settings, network);
			WifiConnection wifiConnection = networkConnection as WifiConnection;
			GuardInput guardInput = new GuardInput();
			guardInput.Enabled = true;
			guardInput.SelectedSsid = settings.Ssid;
			guardInput.ExpectedAccount = settings.Username;
			guardInput.UseEthernet = settings.UseEthernet;
			guardInput.SelectedInterfaceId = settings.EthernetInterfaceId;
			guardInput.ActiveInterfaceId = ((networkConnection == null) ? "" : networkConnection.InterfaceId.ToString());
			guardInput.IsNetworkReliable = (settings.UseEthernet ? network.IsEthernetReliable : network.IsReliable);
			guardInput.ActiveEthernetCount = network.EthernetConnections.Count;
			guardInput.ActiveWifiCount = network.WifiConnections.Count;
			guardInput.ActiveSsid = ((wifiConnection == null) ? "" : wifiConnection.Ssid);
			guardInput.HasWifiIpv4 = networkConnection != null && networkConnection.HasUsableIpv4;
			guardInput.AuthState = (AuthenticationState)((status != null) ? status.State : PortalLoginState.Unknown);
			guardInput.CurrentAccount = ((status == null) ? "" : status.Username);
			return guardInput;
		}

		private static NetworkConnection SelectedConnection(GuardSettings settings, NetworkSnapshot network)
		{
			if (!settings.UseEthernet)
			{
				if (network.WifiConnections.Count != 1)
				{
					return null;
				}
				return network.WifiConnections[0];
			}
			Guid id;
			if (!Guid.TryParse(settings.EthernetInterfaceId, out id))
			{
				return null;
			}
			EthernetConnection[] array = network.EthernetAdapters.Where((EthernetConnection a) => a.InterfaceId == id).ToArray();
			if (array.Length != 1)
			{
				return null;
			}
			return array[0];
		}

		private static bool Allowed(GuardSettings settings, NetworkSnapshot network, NetworkConnection original, out string reason)
		{
			GuardInput guardInput = Input(settings, network, null);
			guardInput.AuthState = AuthenticationState.LoggedOut;
			GuardDecision guardDecision = GuardPolicy.Evaluate(guardInput);
			if (guardDecision.Action == GuardAction.Skip)
			{
				reason = guardDecision.Reason;
				EthernetConnection ethernetConnection = SelectedConnection(settings, network) as EthernetConnection;
				if (ethernetConnection != null && !ethernetConnection.HasUsableIpv4 && !string.IsNullOrEmpty(ethernetConnection.AddressStatus))
				{
					string text = reason;
					reason = text + " " + ethernetConnection.InterfaceName + "：" + ethernetConnection.AddressStatus + "。请在 Windows 网卡详细信息中核对 IPv4；软路由下可使用该网卡自己的地址，无需与其他电脑相同。";
				}
				return false;
			}
			NetworkConnection networkConnection = SelectedConnection(settings, network);
			if (original != null && (networkConnection.InterfaceId != original.InterfaceId || networkConnection.IPv4 != original.IPv4))
			{
				reason = "检测过程中网卡或 IP 已改变，等待下一次检测。";
				return false;
			}
			reason = "";
			return true;
		}

		public GuardReport QueryOnly(string selectedSsid, CancellationToken token, Action<string> log)
		{
			return QueryOnly(new GuardSettings
			{
				Ssid = selectedSsid,
				Username = "read-only"
			}, token, log);
		}

		public GuardReport QueryOnly(GuardSettings settings, CancellationToken token, Action<string> log)
		{
			return QueryOnly(settings, token, log, false);
		}

		public GuardReport QueryOnly(GuardSettings settings, CancellationToken token, Action<string> log, bool observeCurrentWifi)
		{
			GuardReport guardReport = new GuardReport();
			token.ThrowIfCancellationRequested();
			NetworkSnapshot networkSnapshot = ReadSnapshot(settings);
			token.ThrowIfCancellationRequested();
			guardReport.Network = Describe(networkSnapshot);
			GuardSettings guardSettings = new GuardSettings();
			guardSettings.Ssid = settings.Ssid;
			guardSettings.UseEthernet = settings.UseEthernet;
			guardSettings.EthernetInterfaceId = settings.EthernetInterfaceId;
			guardSettings.Username = "read-only";
			settings = guardSettings;
			if (observeCurrentWifi && !settings.UseEthernet && (!networkSnapshot.IsReliable || networkSnapshot.WifiConnections.Count == 0))
			{
				NetworkSnapshot networkSnapshot2 = ((wiredSnapshot == null) ? networkSnapshot : wiredSnapshot());
				EthernetConnection[] array = networkSnapshot2.EthernetAdapters.Where((EthernetConnection e) => e.HasUsableIpv4 && !string.IsNullOrEmpty(e.IPv4)).ToArray();
				if (networkSnapshot2.IsEthernetReliable && array.Length == 1)
				{
					networkSnapshot = networkSnapshot2;
					settings.UseEthernet = true;
					settings.EthernetInterfaceId = array[0].InterfaceId.ToString();
					guardReport.ObservationOnly = true;
					guardReport.Network = Describe(networkSnapshot);
				}
				else if (networkSnapshot2.IsEthernetReliable && array.Length > 1)
				{
					guardReport.Title = "请选择有线网卡";
					guardReport.Detail = "当前有多张已就绪的物理有线网卡。请点击“有线认证”并选择网卡后检测；未查询其他账号，也未登录或注销。";
					guardReport.ObservationOnly = true;
					return guardReport;
				}
			}
			if (observeCurrentWifi && !settings.UseEthernet && networkSnapshot.IsReliable && networkSnapshot.WifiConnections.Count == 1 && !string.Equals(settings.Ssid, networkSnapshot.WifiConnections[0].Ssid, StringComparison.Ordinal))
			{
				settings.Ssid = networkSnapshot.WifiConnections[0].Ssid;
				guardReport.ObservationOnly = true;
			}
			string reason;
			if (!Allowed(settings, networkSnapshot, null, out reason))
			{
				guardReport.Title = (settings.UseEthernet ? "等待有线网卡就绪" : "等待 WiFi 就绪");
				guardReport.Detail = reason + NetworkErrors(settings, networkSnapshot);
				return guardReport;
			}
			log("仅通过所选网卡查询认证状态。");
			token.ThrowIfCancellationRequested();
			PortalStatus portalStatus = createPortal().QueryStatus(SelectedConnection(settings, networkSnapshot).IPv4);
			token.ThrowIfCancellationRequested();
			NetworkSnapshot networkSnapshot3 = ReadSnapshot(settings);
			token.ThrowIfCancellationRequested();
			if (!Allowed(settings, networkSnapshot3, SelectedConnection(settings, networkSnapshot), out reason))
			{
				guardReport.Title = (settings.UseEthernet ? "等待有线网卡就绪" : "等待 WiFi 就绪");
				guardReport.Detail = "查询期间网络已变化，等待下一次检测。" + reason;
				guardReport.Network = Describe(networkSnapshot3);
				guardReport.WaitingForWifi = true;
				return guardReport;
			}
			guardReport.Account = AccountText(portalStatus);
			guardReport.Title = ((portalStatus.State == PortalLoginState.LoggedIn) ? "WiFi 已认证" : ((portalStatus.State == PortalLoginState.LoggedOut) ? "WiFi 尚未认证" : "WiFi 认证状态无法确认"));
			guardReport.Detail = portalStatus.Message + "。本次仅查询状态。";
			if (guardReport.ObservationOnly)
			{
				guardReport.Detail += (settings.UseEthernet ? " 当前仅查询唯一已就绪的有线网卡，未改变认证目标；需要登录请点击“有线认证”并选择网卡。" : (" 当前检测实际连接的 WiFi“" + settings.Ssid + "”，与所选认证目标不同；不会在此网络自动登录或注销。"));
			}
			if (settings.UseEthernet)
			{
				guardReport.Title = guardReport.Title.Replace("WiFi", "有线网络");
			}
			return guardReport;
		}

		public GuardReport Run(GuardSettings settings, CancellationToken token, Action<string> log)
		{
			GuardReport guardReport = new GuardReport();
			token.ThrowIfCancellationRequested();
			NetworkSnapshot networkSnapshot = ReadSnapshot(settings);
			token.ThrowIfCancellationRequested();
			bool flag = !settings.UseEthernet && settings.AutoReconnectWifi && WifiReconnectManager.IsRecoverySsid(settings.Ssid);
			if (flag && reconnect != null && networkSnapshot.IsReliable && networkSnapshot.WifiConnections.Count == 0)
			{
				ReconnectReport reconnectReport = reconnect.Recover(networkSnapshot, token, log);
				token.ThrowIfCancellationRequested();
				networkSnapshot = ReadSnapshot(settings);
				token.ThrowIfCancellationRequested();
				if (!networkSnapshot.IsReliable || networkSnapshot.WifiConnections.Count != 1 || !networkSnapshot.WifiConnections[0].HasUsableIpv4)
				{
					guardReport.Network = Describe(networkSnapshot);
					guardReport.Title = "等待 WiFi 自动重连";
					guardReport.WaitingForWifi = true;
					guardReport.Detail = reconnectReport.Message;
					return guardReport;
				}
			}
			if (flag && networkSnapshot.IsReliable && networkSnapshot.WifiConnections.Count == 1 && WifiReconnectManager.IsRecoverySsid(networkSnapshot.WifiConnections[0].Ssid))
			{
				settings = settings.WithSsid(networkSnapshot.WifiConnections[0].Ssid);
			}
			guardReport.Network = Describe(networkSnapshot);
			string reason;
			if (!Allowed(settings, networkSnapshot, null, out reason))
			{
				guardReport.Title = "等待网络条件满足";
				guardReport.WaitingForWifi = flag && (networkSnapshot.WifiConnections.Count == 0 || (networkSnapshot.WifiConnections.Count == 1 && WifiReconnectManager.IsRecoverySsid(networkSnapshot.WifiConnections[0].Ssid) && !networkSnapshot.WifiConnections[0].HasUsableIpv4));
				guardReport.Detail = reason + NetworkErrors(settings, networkSnapshot);
				return guardReport;
			}
			NetworkConnection networkConnection = SelectedConnection(settings, networkSnapshot);
			token.ThrowIfCancellationRequested();
			IPortalClient portalClient = createPortal();
			log("网络条件满足，查询认证状态。");
			token.ThrowIfCancellationRequested();
			PortalStatus portalStatus = portalClient.QueryStatus(networkConnection.IPv4);
			token.ThrowIfCancellationRequested();
			string expected = portalStatus.GatewayIPv4 ?? "";
			guardReport.Account = AccountText(portalStatus);
			GuardDecision guardDecision = GuardPolicy.Evaluate(Input(settings, networkSnapshot, portalStatus));
			if (guardDecision.Action == GuardAction.Skip)
			{
				guardReport.Title = "认证状态无法确认";
				guardReport.Detail = portalStatus.Message;
				return guardReport;
			}
			if (guardDecision.Action == GuardAction.Keep)
			{
				guardReport.Title = "账号正确，保持连接";
				guardReport.Detail = "当前账号与预设一致，没有执行登录或注销。";
				guardReport.Internet = probe(networkConnection.IPv4, token);
				guardReport.Healthy = guardReport.Internet == "外网探测通过";
				return guardReport;
			}
			token.ThrowIfCancellationRequested();
			NetworkSnapshot networkSnapshot2 = ReadSnapshot(settings);
			token.ThrowIfCancellationRequested();
			if (!Allowed(settings, networkSnapshot2, networkConnection, out reason))
			{
				guardReport.Title = "网络已变化，本次停止";
				guardReport.Detail = reason;
				guardReport.Network = Describe(networkSnapshot2);
				return guardReport;
			}
			portalStatus = portalClient.QueryStatus(networkConnection.IPv4);
			token.ThrowIfCancellationRequested();
			if (!CheckGateway(portalStatus, ref expected, guardReport, false))
			{
				return guardReport;
			}
			guardDecision = GuardPolicy.Evaluate(Input(settings, networkSnapshot2, portalStatus));
			guardReport.Account = AccountText(portalStatus);
			if (guardDecision.Action == GuardAction.Keep)
			{
				guardReport.Title = "账号正确，保持连接";
				guardReport.Detail = "复查时已是预设账号，没有更改认证。";
				return guardReport;
			}
			if (guardDecision.Action == GuardAction.Skip)
			{
				guardReport.Title = "认证状态无法确认";
				guardReport.Detail = portalStatus.Message;
				return guardReport;
			}
			if (guardDecision.Action == GuardAction.SwitchAccount)
			{
				networkSnapshot2 = ReadSnapshot(settings);
				token.ThrowIfCancellationRequested();
				if (!Allowed(settings, networkSnapshot2, networkConnection, out reason))
				{
					guardReport.Title = "网络已变化，本次停止";
					guardReport.Detail = reason;
					return guardReport;
				}
				token.ThrowIfCancellationRequested();
				log("当前账号与预设不一致，注销当前认证。");
				token.ThrowIfCancellationRequested();
				PortalActionResult portalActionResult = portalClient.Logout(portalStatus, networkConnection.IPv4);
				token.ThrowIfCancellationRequested();
				portalStatus = portalClient.QueryStatus(networkConnection.IPv4);
				token.ThrowIfCancellationRequested();
				guardReport.Account = AccountText(portalStatus);
				if (!CheckGateway(portalStatus, ref expected, guardReport, false))
				{
					return guardReport;
				}
				if (!portalActionResult.Accepted)
				{
					guardReport.Title = "注销请求未成功";
					guardReport.Detail = "本次没有继续登录。" + portalActionResult.Message;
					return guardReport;
				}
				if (portalStatus.State != PortalLoginState.LoggedOut)
				{
					guardReport.Title = "注销后状态未确认";
					guardReport.Detail = "没有继续登录。" + portalActionResult.Message + " " + portalStatus.Message;
					return guardReport;
				}
			}
			networkSnapshot2 = ReadSnapshot(settings);
			token.ThrowIfCancellationRequested();
			if (!Allowed(settings, networkSnapshot2, networkConnection, out reason))
			{
				guardReport.Title = "网络已变化，本次停止";
				guardReport.Detail = reason;
				return guardReport;
			}
			token.ThrowIfCancellationRequested();
			portalStatus = portalClient.QueryStatus(networkConnection.IPv4);
			token.ThrowIfCancellationRequested();
			if (!CheckGateway(portalStatus, ref expected, guardReport, false))
			{
				return guardReport;
			}
			guardReport.Account = AccountText(portalStatus);
			if (portalStatus.State != PortalLoginState.LoggedOut)
			{
				guardReport.Title = "认证状态发生变化";
				guardReport.Detail = "本次没有发送登录请求，将在下次检测重新判断。";
				return guardReport;
			}
			networkSnapshot2 = ReadSnapshot(settings);
			token.ThrowIfCancellationRequested();
			if (!Allowed(settings, networkSnapshot2, networkConnection, out reason))
			{
				guardReport.Title = "网络已变化，本次停止";
				guardReport.Detail = reason;
				return guardReport;
			}
			token.ThrowIfCancellationRequested();
			log("已确认未登录，使用预设账号认证。");
			token.ThrowIfCancellationRequested();
			PortalActionResult portalActionResult2 = portalClient.Login(settings.Username, settings.Password, networkConnection.IPv4);
			token.ThrowIfCancellationRequested();
			portalStatus = portalClient.QueryStatus(networkConnection.IPv4);
			token.ThrowIfCancellationRequested();
			guardReport.Account = AccountText(portalStatus);
			if (!CheckGateway(portalStatus, ref expected, guardReport, true))
			{
				return guardReport;
			}
			if (portalStatus.State == PortalLoginState.LoggedIn && string.Equals(portalStatus.Username.Trim(), settings.Username.Trim(), StringComparison.Ordinal))
			{
				guardReport.Title = "已登录预设账号";
				guardReport.Detail = "认证后已再次查询并确认账号一致。";
				guardReport.Internet = probe(networkConnection.IPv4, token);
				guardReport.Healthy = guardReport.Internet == "外网探测通过";
			}
			else
			{
				guardReport.Title = "登录尚未确认";
				guardReport.Detail = portalActionResult2.Message + " " + portalStatus.Message;
				guardReport.PauseRequested = true;
				guardReport.Detail += " 自动认证已暂停，请检查账号密码后重新开启。";
			}
			return guardReport;
		}

		private static bool CheckGateway(PortalStatus status, ref string expected, GuardReport report, bool loginWasSent)
		{
			string text = status.GatewayIPv4 ?? "";
			if (text.Length == 0)
			{
				return true;
			}
			if (expected.Length == 0)
			{
				expected = text;
				return true;
			}
			if (string.Equals(expected, text, StringComparison.Ordinal))
			{
				return true;
			}
			report.Account = AccountText(status);
			report.Title = "校园出口地址已变化";
			report.Detail = "连续查询返回不同的校园出口地址，本次已停止后续认证。请保持所选校园网连接稳定。";
			report.PauseRequested = loginWasSent;
			return false;
		}

		public static string Describe(NetworkSnapshot n)
		{
			string text = (n.WirelessInventoryNotRequested ? "WiFi 未查询（有线模式）" : ((n.WifiConnections.Count == 0) ? "WiFi 未连接" : string.Join("、", n.WifiConnections.Select((WifiConnection w) => w.Ssid + "  " + w.IPv4))));
			return text + "  ·  " + ((!n.IsEthernetReliable) ? "以太网状态未确认" : ((n.EthernetConnections.Count == 0) ? "以太网未连接" : ("以太网已连接（保留）：" + string.Join("、", (n.EthernetAdapters.Count == 0) ? n.EthernetConnections : n.EthernetAdapters.Select((EthernetConnection e) => e.ToString())))));
		}

		public static string AccountText(PortalStatus status)
		{
			if (status.State != PortalLoginState.LoggedIn)
			{
				if (status.State != PortalLoginState.LoggedOut)
				{
					return "无法确认";
				}
				return "未登录";
			}
			return status.Username;
		}

		private static string NetworkErrors(GuardSettings settings, NetworkSnapshot network)
		{
			List<string> list = (settings.UseEthernet ? network.EthernetErrors : network.Errors);
			if (list.Count != 0)
			{
				return " " + string.Join("；", list);
			}
			return "";
		}

		private static string ProbeInternet(string localIPv4, CancellationToken token)
		{
			token.ThrowIfCancellationRequested();
			try
			{
				WifiHttpResponse wifiHttpResponse = WifiHttpTransport.Get(new Uri("http://www.msftconnecttest.com/connecttest.txt"), localIPv4, 5000, 128, token);
				return (Encoding.UTF8.GetString(wifiHttpResponse.Body).Trim() == "Microsoft Connect Test") ? "外网探测通过" : "外网探测未通过";
			}
			catch
			{
				token.ThrowIfCancellationRequested();
				return "外网探测未通过";
			}
		}
	}
}
