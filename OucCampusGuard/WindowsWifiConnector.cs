using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Xml;

namespace OucCampusGuard
{
	public sealed class WindowsWifiConnector : IWifiConnector
	{
		private sealed class SavedCandidate
		{
			public Guid InterfaceId;

			public string ProfileName;
		}

		private sealed class SavedProfile
		{
			public bool Infrastructure;

			public string[] Ssids;
		}

		[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
		private struct WlanInterfaceInfo
		{
			public Guid InterfaceId;

			[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
			public string Description;

			public int State;
		}

		[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
		private struct WlanProfileInfo
		{
			[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
			public string ProfileName;

			public uint Flags;
		}

		private struct Dot11Ssid
		{
			public uint Length;

			[MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)]
			public byte[] Bytes;
		}

		[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
		private struct WlanConnectionParameters
		{
			public uint ConnectionMode;

			[MarshalAs(UnmanagedType.LPWStr)]
			public string Profile;

			public IntPtr Ssid;

			public IntPtr DesiredBssidList;

			public uint BssType;

			public uint Flags;
		}

		private struct WlanAssociationAttributes
		{
			public Dot11Ssid Ssid;

			public uint BssType;

			[MarshalAs(UnmanagedType.ByValArray, SizeConst = 6)]
			public byte[] Bssid;

			public uint PhyType;

			public uint PhyIndex;

			public uint SignalQuality;

			public uint RxRate;

			public uint TxRate;
		}

		private struct WlanSecurityAttributes
		{
			public int SecurityEnabled;

			public int OneXEnabled;

			public uint AuthAlgorithm;

			public uint CipherAlgorithm;
		}

		[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
		private struct WlanConnectionAttributes
		{
			public int State;

			public uint ConnectionMode;

			[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
			public string ProfileName;

			public WlanAssociationAttributes Association;

			public WlanSecurityAttributes Security;
		}

		public const string PreferredSsid = "ISCS Lab-WIFI_5G";

		public const string FallbackSsid = "ISCS Lab-WIFI_2.4G";

		private const int Disconnected = 4;

		private const int Connected = 1;

		private const int MaximumItems = 4096;

		private const int ConnectionTimeoutMilliseconds = 12000;

		private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);

		private static int connecting;

		public static string[] RecoverySsids
		{
			get
			{
				return new string[2] { "ISCS Lab-WIFI_5G", "ISCS Lab-WIFI_2.4G" };
			}
		}

		public static bool IsRecoverySsid(string ssid)
		{
			if (!string.Equals(ssid, "ISCS Lab-WIFI_5G", StringComparison.Ordinal))
			{
				return string.Equals(ssid, "ISCS Lab-WIFI_2.4G", StringComparison.Ordinal);
			}
			return true;
		}

		public WifiConnectResult TryConnect(string ssid, CancellationToken token, Action<string> log)
		{
			WifiConnectResult wifiConnectResult = new WifiConnectResult();
			wifiConnectResult.Ssid = ssid ?? string.Empty;
			wifiConnectResult.Message = string.Empty;
			WifiConnectResult wifiConnectResult2 = wifiConnectResult;
			if (!IsRecoverySsid(ssid))
			{
				wifiConnectResult2.Message = "此 WiFi 不在允许自动重连的两个实验室网络中。";
				return wifiConnectResult2;
			}
			if (token.IsCancellationRequested)
			{
				return Cancelled(wifiConnectResult2);
			}
			if (Interlocked.CompareExchange(ref connecting, 1, 0) != 0)
			{
				wifiConnectResult2.StateUncertain = true;
				wifiConnectResult2.Message = "已有 WiFi 连接操作进行中，本次不重复提交。";
				return wifiConnectResult2;
			}
			IntPtr handle = IntPtr.Zero;
			try
			{
				token.ThrowIfCancellationRequested();
				uint negotiatedVersion;
				Check(WlanOpenHandle(2u, IntPtr.Zero, out negotiatedVersion, out handle), "连接 Windows WLAN 服务");
				List<WlanInterfaceInfo> list = ReadInterfaces(handle);
				string reason;
				if (!AllDisconnected(list, out reason))
				{
					wifiConnectResult2.StateUncertain = true;
					wifiConnectResult2.Message = reason;
					return wifiConnectResult2;
				}
				if (list.Count == 0)
				{
					wifiConnectResult2.Message = "Windows 没有可用的 WiFi 网卡。";
					return wifiConnectResult2;
				}
				SavedCandidate savedCandidate = FindSavedCandidate(handle, list, ssid, token);
				if (savedCandidate == null)
				{
					wifiConnectResult2.Message = "尚未保存“" + ssid + "”的无线配置，请先在 Windows 中手动连接一次并保存 WiFi 密码。";
					return wifiConnectResult2;
				}
				token.ThrowIfCancellationRequested();
				SavedProfile savedProfile = ReadProfile(handle, savedCandidate.InterfaceId, savedCandidate.ProfileName);
				if (!savedProfile.Infrastructure || !ContainsExact(savedProfile.Ssids, ssid))
				{
					wifiConnectResult2.Message = "已保存的 WiFi 配置发生变化，本次未提交连接。";
					return wifiConnectResult2;
				}
				Dot11Ssid structure = EncodeSsid(ssid);
				IntPtr intPtr = Marshal.AllocHGlobal(Marshal.SizeOf(typeof(Dot11Ssid)));
				try
				{
					Marshal.StructureToPtr(structure, intPtr, false);
					WlanConnectionParameters parameters = new WlanConnectionParameters
					{
						ConnectionMode = 0u,
						Profile = savedCandidate.ProfileName,
						Ssid = intPtr,
						DesiredBssidList = IntPtr.Zero,
						BssType = 1u,
						Flags = 0u
					};
					List<WlanInterfaceInfo> interfaces = ReadInterfaces(handle);
					if (!AllDisconnected(interfaces, out reason) || !ContainsInterface(interfaces, savedCandidate.InterfaceId))
					{
						wifiConnectResult2.StateUncertain = true;
						wifiConnectResult2.Message = (string.IsNullOrEmpty(reason) ? "目标 WiFi 网卡已移除，本次未提交连接。" : reason);
						return wifiConnectResult2;
					}
					token.ThrowIfCancellationRequested();
					Guid id = savedCandidate.InterfaceId;
					wifiConnectResult2.Attempted = true;
					uint num = WlanConnect(handle, ref id, ref parameters, IntPtr.Zero);
					if (num != 0)
					{
						wifiConnectResult2.Message = NativeError("连接“" + ssid + "”", num);
						wifiConnectResult2.StateUncertain = !AllDisconnected(ReadInterfaces(handle), out reason);
						return wifiConnectResult2;
					}
				}
				finally
				{
					Marshal.FreeHGlobal(intPtr);
				}
				SafeLog(log, "已请求连接已保存的 WiFi“" + ssid + "”，等待无线连接及 IPv4 就绪。");
				return AwaitConnection(handle, savedCandidate.InterfaceId, ssid, token, wifiConnectResult2);
			}
			catch (OperationCanceledException)
			{
				return Cancelled(wifiConnectResult2);
			}
			catch (Exception ex2)
			{
				wifiConnectResult2.StateUncertain = true;
				Win32Exception ex3 = ex2 as Win32Exception;
				wifiConnectResult2.Message = ((ex3 == null) ? ("无法可靠确认 WiFi 状态或已保存配置，本次停止（" + ex2.GetType().Name + "）。") : ex3.Message);
				return wifiConnectResult2;
			}
			finally
			{
				if (handle != IntPtr.Zero)
				{
					WlanCloseHandle(handle, IntPtr.Zero);
				}
				Interlocked.Exchange(ref connecting, 0);
			}
		}

		public static string[] GetSavedRecoverySsids()
		{
			IntPtr handle = IntPtr.Zero;
			try
			{
				uint negotiatedVersion;
				Check(WlanOpenHandle(2u, IntPtr.Zero, out negotiatedVersion, out handle), "读取 Windows WLAN 服务");
				List<WlanInterfaceInfo> interfaces = ReadInterfaces(handle);
				List<string> list = new List<string>();
				string[] recoverySsids = RecoverySsids;
				foreach (string text in recoverySsids)
				{
					if (FindSavedCandidate(handle, interfaces, text, CancellationToken.None) != null)
					{
						list.Add(text);
					}
				}
				return list.ToArray();
			}
			finally
			{
				if (handle != IntPtr.Zero)
				{
					WlanCloseHandle(handle, IntPtr.Zero);
				}
			}
		}

		private static WifiConnectResult AwaitConnection(IntPtr client, Guid interfaceId, string ssid, CancellationToken token, WifiConnectResult result)
		{
			Stopwatch stopwatch = Stopwatch.StartNew();
			List<WlanInterfaceInfo> list;
			bool flag;
			while (true)
			{
				token.ThrowIfCancellationRequested();
				list = ReadInterfaces(client);
				flag = false;
				bool flag2 = false;
				foreach (WlanInterfaceInfo item in list)
				{
					if (item.State == 1)
					{
						string a = CurrentSsid(client, item.InterfaceId);
						if (item.InterfaceId != interfaceId || !string.Equals(a, ssid, StringComparison.Ordinal))
						{
							result.StateUncertain = true;
							result.Message = "检测到其他 WiFi 已连接，保持现有连接，不再尝试切换。";
							return result;
						}
						flag = true;
					}
					else if (item.State != 4 && item.InterfaceId != interfaceId)
					{
						flag2 = true;
					}
					else if (item.InterfaceId == interfaceId && item.State != 4 && item.State != 5 && item.State != 6 && item.State != 7)
					{
						flag2 = true;
					}
				}
				if (flag2 || !ContainsInterface(list, interfaceId))
				{
					result.StateUncertain = true;
					result.Message = "其他无线接口正在变化或目标网卡不可用，本次停止等待，不再提交连接。";
					return result;
				}
				token.ThrowIfCancellationRequested();
				if (flag && HasUsableIpv4(interfaceId))
				{
					token.ThrowIfCancellationRequested();
					result.Success = true;
					result.Message = "已连接“" + ssid + "”，WiFi IPv4 已就绪。";
					return result;
				}
				long num = 12000 - stopwatch.ElapsedMilliseconds;
				if (num <= 0)
				{
					break;
				}
				if (token.WaitHandle.WaitOne((int)Math.Min(250L, num)))
				{
					token.ThrowIfCancellationRequested();
				}
			}
			string reason;
			result.StateUncertain = !AllDisconnected(list, out reason);
			result.Message = (flag ? ("已连上“" + ssid + "”，正在等待 DHCP 分配 IPv4；保持该连接，不切换网络。") : (result.StateUncertain ? ("连接“" + ssid + "”尚未结束；停止追加连接请求，等待下一次检测。") : ("连接“" + ssid + "”未成功，所有 WiFi 当前均未连接。")));
			return result;
		}

		private static WifiConnectResult Cancelled(WifiConnectResult result)
		{
			result.Cancelled = true;
			result.StateUncertain = result.Attempted;
			result.Message = (result.Attempted ? "已停止后续 WiFi 重连；已交给 Windows 的连接请求可能仍会完成，程序不会为回滚而断开 WiFi。" : "已取消 WiFi 重连，没有提交新的连接请求。");
			return result;
		}

		private static bool AllDisconnected(List<WlanInterfaceInfo> interfaces, out string reason)
		{
			foreach (WlanInterfaceInfo @interface in interfaces)
			{
				if (@interface.State != 4)
				{
					reason = ((@interface.State == 1) ? "检测到 WiFi 已连接，保持现有连接，不提交重连请求。" : "WiFi 网卡正在连接、切换或状态未就绪，本次不抢占已有操作。");
					return false;
				}
			}
			reason = string.Empty;
			return true;
		}

		private static bool ContainsInterface(List<WlanInterfaceInfo> interfaces, Guid id)
		{
			foreach (WlanInterfaceInfo @interface in interfaces)
			{
				if (@interface.InterfaceId == id)
				{
					return true;
				}
			}
			return false;
		}

		private static List<WlanInterfaceInfo> ReadInterfaces(IntPtr client)
		{
			IntPtr interfaces = IntPtr.Zero;
			try
			{
				Check(WlanEnumInterfaces(client, IntPtr.Zero, out interfaces), "读取全部 WiFi 网卡状态");
				int num = Count(interfaces);
				int num2 = Marshal.SizeOf(typeof(WlanInterfaceInfo));
				List<WlanInterfaceInfo> list = new List<WlanInterfaceInfo>();
				HashSet<Guid> hashSet = new HashSet<Guid>();
				for (int i = 0; i < num; i++)
				{
					WlanInterfaceInfo item = (WlanInterfaceInfo)Marshal.PtrToStructure(IntPtr.Add(interfaces, checked(8 + i * num2)), typeof(WlanInterfaceInfo));
					if (item.InterfaceId == Guid.Empty || !hashSet.Add(item.InterfaceId))
					{
						throw new InvalidOperationException("WiFi 接口 GUID 无效或重复。");
					}
					list.Add(item);
				}
				return list;
			}
			finally
			{
				if (interfaces != IntPtr.Zero)
				{
					WlanFreeMemory(interfaces);
				}
			}
		}

		private static SavedCandidate FindSavedCandidate(IntPtr client, List<WlanInterfaceInfo> interfaces, string ssid, CancellationToken token)
		{
			foreach (WlanInterfaceInfo @interface in interfaces)
			{
				token.ThrowIfCancellationRequested();
				IntPtr profiles = IntPtr.Zero;
				try
				{
					Guid id = @interface.InterfaceId;
					Check(WlanGetProfileList(client, ref id, IntPtr.Zero, out profiles), "枚举已保存 WiFi 配置");
					int num = Count(profiles);
					int num2 = Marshal.SizeOf(typeof(WlanProfileInfo));
					for (int i = 0; i < num; i++)
					{
						token.ThrowIfCancellationRequested();
						WlanProfileInfo wlanProfileInfo = (WlanProfileInfo)Marshal.PtrToStructure(IntPtr.Add(profiles, checked(8 + i * num2)), typeof(WlanProfileInfo));
						if (string.IsNullOrEmpty(wlanProfileInfo.ProfileName) || wlanProfileInfo.ProfileName.Length > 255)
						{
							throw new InvalidOperationException("已保存 WiFi 配置名称无效。");
						}
						SavedProfile savedProfile = ReadProfile(client, id, wlanProfileInfo.ProfileName);
						if (savedProfile.Infrastructure && ContainsExact(savedProfile.Ssids, ssid))
						{
							SavedCandidate savedCandidate = new SavedCandidate();
							savedCandidate.InterfaceId = id;
							savedCandidate.ProfileName = wlanProfileInfo.ProfileName;
							return savedCandidate;
						}
					}
				}
				finally
				{
					if (profiles != IntPtr.Zero)
					{
						WlanFreeMemory(profiles);
					}
				}
			}
			return null;
		}

		private static SavedProfile ReadProfile(IntPtr client, Guid id, string name)
		{
			IntPtr xml = IntPtr.Zero;
			try
			{
				uint flags = 0u;
				uint grantedAccess;
				Check(WlanGetProfile(client, ref id, name, IntPtr.Zero, out xml, ref flags, out grantedAccess), "读取已保存 WiFi 的 SSID");
				if (xml == IntPtr.Zero)
				{
					throw new InvalidOperationException("WiFi 配置返回空指针。");
				}
				return ParseProfileXml(Marshal.PtrToStringUni(xml));
			}
			finally
			{
				if (xml != IntPtr.Zero)
				{
					WlanFreeMemory(xml);
				}
			}
		}

		private static SavedProfile ParseProfileXml(string xml)
		{
			if (string.IsNullOrEmpty(xml))
			{
				throw new FormatException("WiFi 配置为空。");
			}
			XmlDocument xmlDocument = new XmlDocument();
			xmlDocument.XmlResolver = null;
			XmlReaderSettings xmlReaderSettings = new XmlReaderSettings();
			xmlReaderSettings.DtdProcessing = DtdProcessing.Prohibit;
			xmlReaderSettings.XmlResolver = null;
			xmlReaderSettings.MaxCharactersInDocument = 1048576L;
			XmlReaderSettings settings = xmlReaderSettings;
			using (StringReader input = new StringReader(xml))
			{
				using (XmlReader reader = XmlReader.Create(input, settings))
				{
					xmlDocument.Load(reader);
				}
			}
			XmlNode xmlNode = xmlDocument.SelectSingleNode("/*[local-name()='WLANProfile']");
			if (xmlNode == null)
			{
				throw new FormatException("WiFi 配置根元素无效。");
			}
			XmlNode xmlNode2 = xmlNode.SelectSingleNode("*[local-name()='connectionType']");
			SavedProfile savedProfile = new SavedProfile();
			savedProfile.Infrastructure = xmlNode2 != null && string.Equals(xmlNode2.InnerText, "ESS", StringComparison.Ordinal);
			SavedProfile savedProfile2 = savedProfile;
			HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
			foreach (XmlNode item in xmlNode.SelectNodes("*[local-name()='SSIDConfig']/*[local-name()='SSID']"))
			{
				XmlNode xmlNode4 = item.SelectSingleNode("*[local-name()='hex']");
				XmlNode xmlNode5 = item.SelectSingleNode("*[local-name()='name']");
				try
				{
					string text = ((xmlNode4 != null) ? DecodeSsidHex(xmlNode4.InnerText) : ((xmlNode5 == null) ? string.Empty : xmlNode5.InnerText));
					if (text.Length != 0)
					{
						EncodeSsid(text);
						hashSet.Add(text);
					}
				}
				catch (ArgumentException)
				{
				}
			}
			savedProfile2.Ssids = new string[hashSet.Count];
			hashSet.CopyTo(savedProfile2.Ssids);
			return savedProfile2;
		}

		private static string DecodeSsidHex(string hex)
		{
			if (string.IsNullOrEmpty(hex) || hex.Length % 2 != 0 || hex.Length > 64)
			{
				throw new ArgumentException("SSID 十六进制长度无效。");
			}
			byte[] array = new byte[hex.Length / 2];
			for (int i = 0; i < array.Length; i++)
			{
				if (!byte.TryParse(hex.Substring(i * 2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out array[i]))
				{
					throw new ArgumentException("SSID 十六进制无效。");
				}
			}
			return StrictUtf8.GetString(array);
		}

		private static Dot11Ssid EncodeSsid(string ssid)
		{
			if (string.IsNullOrEmpty(ssid))
			{
				throw new ArgumentException("SSID 为空。");
			}
			foreach (char c in ssid)
			{
				if (char.IsControl(c))
				{
					throw new ArgumentException("SSID 含控制字符。");
				}
			}
			byte[] bytes = StrictUtf8.GetBytes(ssid);
			if (bytes.Length > 32)
			{
				throw new ArgumentException("SSID 超过 32 字节。");
			}
			Dot11Ssid result = new Dot11Ssid
			{
				Length = (uint)bytes.Length,
				Bytes = new byte[32]
			};
			Buffer.BlockCopy(bytes, 0, result.Bytes, 0, bytes.Length);
			return result;
		}

		private static bool ContainsExact(string[] values, string expected)
		{
			foreach (string a in values)
			{
				if (string.Equals(a, expected, StringComparison.Ordinal))
				{
					return true;
				}
			}
			return false;
		}

		private static string CurrentSsid(IntPtr client, Guid id)
		{
			IntPtr data = IntPtr.Zero;
			try
			{
				uint size;
				int opcodeType;
				Check(WlanQueryInterface(client, ref id, 7u, IntPtr.Zero, out size, out data, out opcodeType), "复查当前 WiFi SSID");
				if (data == IntPtr.Zero || size < Marshal.SizeOf(typeof(WlanConnectionAttributes)))
				{
					throw new InvalidOperationException("当前 WiFi 连接数据长度无效。");
				}
				WlanConnectionAttributes wlanConnectionAttributes = (WlanConnectionAttributes)Marshal.PtrToStructure(data, typeof(WlanConnectionAttributes));
				if (wlanConnectionAttributes.State != 1)
				{
					throw new InvalidOperationException("读取期间 WiFi 连接状态发生变化。");
				}
				Dot11Ssid ssid = wlanConnectionAttributes.Association.Ssid;
				if (ssid.Length == 0 || ssid.Length > 32 || ssid.Bytes == null || ssid.Length > ssid.Bytes.Length)
				{
					throw new InvalidOperationException("当前 WiFi SSID 数据无效。");
				}
				string text = StrictUtf8.GetString(ssid.Bytes, 0, (int)ssid.Length);
				EncodeSsid(text);
				return text;
			}
			finally
			{
				if (data != IntPtr.Zero)
				{
					WlanFreeMemory(data);
				}
			}
		}

		private static bool HasUsableIpv4(Guid id)
		{
			NetworkInterface[] allNetworkInterfaces = NetworkInterface.GetAllNetworkInterfaces();
			foreach (NetworkInterface networkInterface in allNetworkInterfaces)
			{
				Guid result;
				if (!Guid.TryParse(networkInterface.Id, out result) || result != id)
				{
					continue;
				}
				if (networkInterface.NetworkInterfaceType != NetworkInterfaceType.Wireless80211 || networkInterface.OperationalStatus != OperationalStatus.Up)
				{
					return false;
				}
				foreach (UnicastIPAddressInformation unicastAddress in networkInterface.GetIPProperties().UnicastAddresses)
				{
					if (unicastAddress.Address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(unicastAddress.Address))
					{
						byte[] addressBytes = unicastAddress.Address.GetAddressBytes();
						if (addressBytes[0] != 0 && addressBytes[0] < 224 && (addressBytes[0] != 169 || addressBytes[1] != 254) && unicastAddress.DuplicateAddressDetectionState != DuplicateAddressDetectionState.Invalid && unicastAddress.DuplicateAddressDetectionState != DuplicateAddressDetectionState.Tentative && unicastAddress.DuplicateAddressDetectionState != DuplicateAddressDetectionState.Duplicate)
						{
							return true;
						}
					}
				}
				return false;
			}
			return false;
		}

		private static int Count(IntPtr pointer)
		{
			if (pointer == IntPtr.Zero)
			{
				throw new InvalidOperationException("WLAN 列表返回空指针。");
			}
			uint num = (uint)Marshal.ReadInt32(pointer);
			if (num > 4096)
			{
				throw new InvalidOperationException("WLAN 列表数量无效。");
			}
			return (int)num;
		}

		private static void Check(uint error, string action)
		{
			if (error != 0)
			{
				throw new Win32Exception((int)error, NativeError(action, error));
			}
		}

		private static string NativeError(string action, uint error)
		{
			return action + "失败（" + error.ToString(CultureInfo.InvariantCulture) + "）：" + new Win32Exception((int)error).Message;
		}

		private static void SafeLog(Action<string> log, string message)
		{
			if (log == null)
			{
				return;
			}
			try
			{
				log(message);
			}
			catch
			{
			}
		}

		[DllImport("wlanapi.dll")]
		private static extern uint WlanOpenHandle(uint version, IntPtr reserved, out uint negotiatedVersion, out IntPtr handle);

		[DllImport("wlanapi.dll")]
		private static extern uint WlanCloseHandle(IntPtr handle, IntPtr reserved);

		[DllImport("wlanapi.dll")]
		private static extern uint WlanEnumInterfaces(IntPtr handle, IntPtr reserved, out IntPtr interfaces);

		[DllImport("wlanapi.dll")]
		private static extern uint WlanGetProfileList(IntPtr handle, ref Guid id, IntPtr reserved, out IntPtr profiles);

		[DllImport("wlanapi.dll", CharSet = CharSet.Unicode)]
		private static extern uint WlanGetProfile(IntPtr handle, ref Guid id, string profileName, IntPtr reserved, out IntPtr xml, ref uint flags, out uint grantedAccess);

		[DllImport("wlanapi.dll", CharSet = CharSet.Unicode)]
		private static extern uint WlanConnect(IntPtr handle, ref Guid id, ref WlanConnectionParameters parameters, IntPtr reserved);

		[DllImport("wlanapi.dll")]
		private static extern uint WlanQueryInterface(IntPtr handle, ref Guid id, uint opcode, IntPtr reserved, out uint size, out IntPtr data, out int opcodeType);

		[DllImport("wlanapi.dll")]
		private static extern void WlanFreeMemory(IntPtr memory);
	}
}
