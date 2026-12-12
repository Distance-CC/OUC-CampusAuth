using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using OucCampusGuard;

namespace IscsNas
{
	internal sealed class CampusService
	{
		private sealed class MutexLease : IDisposable
		{
			private Mutex mutex;

			public MutexLease(Mutex value)
			{
				mutex = value;
			}

			public void Dispose()
			{
				if (mutex != null)
				{
					mutex.ReleaseMutex();
					mutex.Dispose();
					mutex = null;
				}
			}
		}

		internal const string Lab5G = "ISCS Lab-WIFI_5G";

		internal const string Lab24G = "ISCS Lab-WIFI_2.4G";

		private readonly GuardRunner runner;

		private readonly Func<NetworkSnapshot> readNetwork;

		private readonly Func<NetworkSnapshot> readWired;

		private readonly Func<IDisposable> authenticationLease;

		private readonly WifiReconnectManager wifiReconnect;

		private readonly object operationSync = new object();

		public CampusService()
			: this(new GuardRunner(), WindowsNetwork.Snapshot, AcquireAuthenticationLease, new WifiReconnectManager())
		{
			readWired = WindowsNetwork.WiredSnapshot;
		}

		internal CampusService(GuardRunner guardRunner, Func<NetworkSnapshot> networkReader, Func<IDisposable> acquireLease)
			: this(guardRunner, networkReader, acquireLease, null)
		{
		}

		internal CampusService(GuardRunner guardRunner, Func<NetworkSnapshot> networkReader, Func<IDisposable> acquireLease, WifiReconnectManager reconnectManager)
		{
			if (guardRunner == null || networkReader == null || acquireLease == null)
			{
				throw new ArgumentNullException();
			}
			runner = guardRunner;
			readNetwork = networkReader;
			authenticationLease = acquireLease;
			wifiReconnect = reconnectManager;
		}

		public static bool IsLabSsid(string ssid)
		{
			if (!string.Equals(ssid, "ISCS Lab-WIFI_5G", StringComparison.Ordinal))
			{
				return string.Equals(ssid, "ISCS Lab-WIFI_2.4G", StringComparison.Ordinal);
			}
			return true;
		}

		public static GuardSettings GetCredentials(CampusPreferences preferences)
		{
			CampusPreferences value = ((preferences == null) ? new CampusPreferences() : preferences.Clone());
			value.Normalize();
			GuardSettings guardSettings = new GuardSettings();
			guardSettings.Ssid = value.SelectedSsid;
			guardSettings.UseEthernet = value.UseEthernet;
			guardSettings.EthernetInterfaceId = value.EthernetInterfaceId;
			guardSettings.AutoReconnectWifi = false;
			guardSettings.IntervalSeconds = 60;
			GuardSettings guardSettings2 = guardSettings;
			CampusAccount campusAccount = value.Accounts.Find((CampusAccount a) => string.Equals(a.Id, value.SelectedAccountId, StringComparison.Ordinal));
			if (campusAccount != null)
			{
				guardSettings2.Username = campusAccount.Username;
				guardSettings2.Password = campusAccount.Password;
				guardSettings2.RememberPassword = campusAccount.RememberPassword;
			}
			return guardSettings2;
		}

		public NetworkSnapshot ReadNetwork(bool wired = false)
		{
			try
			{
				return ((wired && readWired != null) ? readWired() : readNetwork()) ?? FailedNetwork();
			}
			catch (Exception ex)
			{
				if (Fatal(ex))
				{
					throw;
				}
				return FailedNetwork();
			}
		}

		private static NetworkSnapshot FailedNetwork()
		{
			NetworkSnapshot networkSnapshot = new NetworkSnapshot();
			networkSnapshot.Errors.Add("暂时无法读取 Windows WiFi 状态，请稍后重试。");
			networkSnapshot.EthernetErrors.Add("暂时无法读取有线网卡状态。");
			return networkSnapshot;
		}

		public ReconnectReport RecoverWifi(CancellationToken token, Action<string> log)
		{
			lock (operationSync)
			{
				token.ThrowIfCancellationRequested();
				NetworkSnapshot networkSnapshot = ReadNetwork();
				if (!networkSnapshot.IsEthernetReliable)
				{
					ReconnectReport reconnectReport = new ReconnectReport();
					reconnectReport.Snapshot = networkSnapshot;
					reconnectReport.Message = "有线状态未确认，保持当前网络；如需连接 WiFi，请使用顶部手动按钮。";
					return reconnectReport;
				}
				if (networkSnapshot.IsEthernetReliable && networkSnapshot.EthernetAdapters.Any((EthernetConnection e) => e.HasUsableIpv4 && !string.IsNullOrEmpty(e.IPv4)))
				{
					ReconnectReport reconnectReport2 = new ReconnectReport();
					reconnectReport2.Snapshot = networkSnapshot;
					reconnectReport2.Message = "有线网卡已就绪，保持当前连接；如需使用 WiFi，请通过顶部按钮手动连接。";
					return reconnectReport2;
				}
				if (!networkSnapshot.IsReliable || networkSnapshot.WifiConnections.Count != 0)
				{
					ReconnectReport reconnectReport3 = new ReconnectReport();
					reconnectReport3.Snapshot = networkSnapshot;
					reconnectReport3.Message = "当前 WiFi 未确认断开，保持现有网络。";
					return reconnectReport3;
				}
				if (wifiReconnect == null)
				{
					ReconnectReport reconnectReport4 = new ReconnectReport();
					reconnectReport4.Snapshot = networkSnapshot;
					reconnectReport4.Message = "自动连接组件尚未就绪，请使用顶部 WiFi 按钮。";
					return reconnectReport4;
				}
				try
				{
					using (IDisposable disposable = authenticationLease())
					{
						if (disposable == null)
						{
							ReconnectReport reconnectReport5 = new ReconnectReport();
							reconnectReport5.Snapshot = networkSnapshot;
							reconnectReport5.Message = "请先退出独立运行的旧版校园网自动认证程序，再使用办公助手自动连接。";
							return reconnectReport5;
						}
						token.ThrowIfCancellationRequested();
						return wifiReconnect.Recover(networkSnapshot, token, delegate(string message)
						{
							if (log != null)
							{
								log(Redact(message, null));
							}
						});
					}
				}
				catch (OperationCanceledException)
				{
					throw;
				}
				catch (Exception ex2)
				{
					if (Fatal(ex2))
					{
						throw;
					}
					ReconnectReport reconnectReport6 = new ReconnectReport();
					reconnectReport6.Snapshot = ReadNetwork();
					reconnectReport6.Message = "本次自动连接未完成，请检查 Windows WiFi 状态后重试。";
					return reconnectReport6;
				}
			}
		}

		public GuardReport Query(CampusPreferences preferences, CancellationToken token)
		{
			return Query(preferences, token, false);
		}

		public GuardReport Query(CampusPreferences preferences, CancellationToken token, bool observeCurrentWifi)
		{
			CampusPreferences campusPreferences = ((preferences == null) ? new CampusPreferences() : preferences.Clone());
			campusPreferences.Normalize();
			lock (operationSync)
			{
				token.ThrowIfCancellationRequested();
				try
				{
					GuardReport guardReport = runner.QueryOnly(GetCredentials(campusPreferences), token, delegate
					{
					}, observeCurrentWifi);
					GuardSettings credentials = GetCredentials(campusPreferences);
					string text = ((guardReport.ObservationOnly && guardReport.Title.StartsWith("有线网络 ", StringComparison.Ordinal)) ? "有线网络" : (campusPreferences.UseEthernet ? "有线网络" : "WiFi"));
					guardReport.Healthy = guardReport.Title == text + " 已认证" && (guardReport.ObservationOnly || credentials.Username.Length == 0 || string.Equals((guardReport.Account ?? "").Trim(), credentials.Username, StringComparison.Ordinal));
					if (guardReport.Title == text + " 已认证" && !guardReport.Healthy)
					{
						guardReport.Title = text + " 已认证其他账号";
						guardReport.Detail = "当前账号与所选账号不同。点击“立即认证”可切换，或启用自动认证。";
					}
					return Sanitize(guardReport, campusPreferences);
				}
				catch (OperationCanceledException)
				{
					throw;
				}
				catch (Exception ex2)
				{
					if (Fatal(ex2))
					{
						throw;
					}
					return Failure("认证状态无法确认", "查询未完成，请确认校园 WiFi 连接后重试。");
				}
			}
		}

		public GuardReport Authenticate(CampusPreferences preferences, CancellationToken token, Action<string> log)
		{
			CampusPreferences snapshot = ((preferences == null) ? new CampusPreferences() : preferences.Clone());
			snapshot.Normalize();
			GuardSettings credentials = GetCredentials(snapshot);
			lock (operationSync)
			{
				token.ThrowIfCancellationRequested();
				if (credentials.UseEthernet ? string.IsNullOrEmpty(credentials.EthernetInterfaceId) : string.IsNullOrEmpty(credentials.Ssid))
				{
					return Failure("请选择认证网络", "选择已连接的 WiFi 或有线网卡后重试。");
				}
				if (string.IsNullOrWhiteSpace(credentials.Username) || string.IsNullOrEmpty(credentials.Password))
				{
					GuardReport guardReport = new GuardReport();
					guardReport.Title = "请完善校园网账号";
					guardReport.Detail = "请填写账号密码后再认证。";
					guardReport.PauseRequested = true;
					return guardReport;
				}
				try
				{
					using (IDisposable disposable = authenticationLease())
					{
						if (disposable == null)
						{
							GuardReport guardReport2 = new GuardReport();
							guardReport2.Title = "认证通道正在使用";
							guardReport2.Detail = "请稍后重试。如有旧版校园网自动认证程序正在运行，请先退出该程序。";
							guardReport2.WaitingForWifi = true;
							return guardReport2;
						}
						token.ThrowIfCancellationRequested();
						GuardReport guardReport3 = runner.Run(credentials, token, delegate(string message)
						{
							if (log != null)
							{
								log(Redact(message, snapshot));
							}
						});
						if (guardReport3.Title == "账号正确，保持连接" && guardReport3.Internet == "尚未探测" && string.Equals((guardReport3.Account ?? "").Trim(), credentials.Username, StringComparison.Ordinal))
						{
							guardReport3.Healthy = true;
						}
						return Sanitize(guardReport3, snapshot);
					}
				}
				catch (OperationCanceledException)
				{
					throw;
				}
				catch (Exception ex2)
				{
					if (Fatal(ex2))
					{
						throw;
					}
					GuardReport guardReport4 = new GuardReport();
					guardReport4.Title = "认证未完成";
					guardReport4.Detail = "本次认证未能完成，请查询当前状态后重试。自动认证已暂停。";
					guardReport4.PauseRequested = true;
					return guardReport4;
				}
			}
		}

		public static string Redact(string value, CampusPreferences preferences)
		{
			string text = value ?? "";
			HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
			if (preferences != null && preferences.Accounts != null)
			{
				foreach (CampusAccount account in preferences.Accounts)
				{
					if (account != null && !string.IsNullOrEmpty(account.Password))
					{
						hashSet.Add(account.Password);
					}
				}
			}
			foreach (string item in hashSet)
			{
				text = text.Replace(item, "***");
				string text2 = Uri.EscapeDataString(item);
				if (!string.Equals(text2, item, StringComparison.Ordinal))
				{
					text = text.Replace(text2, "***");
				}
			}
			return Regex.Replace(text, "(?i)(user_password|password|密码)\\s*[=:：]\\s*[^\\s&;,，]+", "$1=***");
		}

		private static GuardReport Sanitize(GuardReport value, CampusPreferences preferences)
		{
			if (value == null)
			{
				return Failure("认证状态无法确认", "没有取得有效的认证结果。");
			}
			value.Title = Redact(value.Title, preferences);
			value.Detail = Redact(value.Detail, preferences);
			value.Account = Redact(value.Account, preferences);
			value.Network = Redact(value.Network, preferences);
			value.Internet = Redact(value.Internet, preferences);
			return value;
		}

		private static GuardReport Failure(string title, string detail)
		{
			GuardReport guardReport = new GuardReport();
			guardReport.Title = title;
			guardReport.Detail = detail;
			return guardReport;
		}

		private static bool Fatal(Exception ex)
		{
			if (!(ex is OutOfMemoryException) && !(ex is StackOverflowException))
			{
				return ex is AccessViolationException;
			}
			return true;
		}

		private static IDisposable AcquireAuthenticationLease()
		{
			Mutex mutex = new Mutex(false, "Local\\OUC-CampusGuard-" + Environment.UserName);
			bool flag = false;
			try
			{
				try
				{
					flag = mutex.WaitOne(0);
				}
				catch (AbandonedMutexException)
				{
					flag = true;
				}
				if (!flag)
				{
					mutex.Dispose();
					return null;
				}
				return new MutexLease(mutex);
			}
			catch
			{
				if (flag)
				{
					mutex.ReleaseMutex();
				}
				mutex.Dispose();
				throw;
			}
		}
	}
}
