using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using System.Xml;
using Microsoft.Win32;

namespace OucCampusGuard
{
	public static class WindowsNetwork
	{
		private struct Dot11Ssid
		{
			public uint Length;

			[MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)]
			public byte[] Bytes;
		}

		[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
		private struct WlanInterfaceInfo
		{
			public Guid InterfaceGuid;

			[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
			public string Description;

			public int InterfaceState;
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
			public int InterfaceState;

			public uint ConnectionMode;

			[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
			public string ProfileName;

			public WlanAssociationAttributes Association;

			public WlanSecurityAttributes Security;
		}

		[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
		private struct WlanAvailableNetwork
		{
			[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
			public string ProfileName;

			public Dot11Ssid Ssid;

			public uint BssType;

			public uint NumberOfBssids;

			public int NetworkConnectable;

			public uint NotConnectableReason;

			public uint NumberOfPhyTypes;

			[MarshalAs(UnmanagedType.ByValArray, SizeConst = 8)]
			public uint[] PhyTypes;

			public int MorePhyTypes;

			public uint SignalQuality;

			public int SecurityEnabled;

			public uint DefaultAuthAlgorithm;

			public uint DefaultCipherAlgorithm;

			public uint Flags;

			public uint Reserved;
		}

		[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
		private struct WlanProfileInfo
		{
			[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
			public string ProfileName;

			public uint Flags;
		}

		[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
		private struct MibIfTable2
		{
			public uint NumberOfEntries;

			public MibIfRow2 FirstRow;
		}

		private struct MibUnicastTable
		{
			public uint Count;

			public MibUnicastRow FirstRow;
		}

		[StructLayout(LayoutKind.Explicit, Size = 80)]
		private struct MibUnicastRow
		{
			[FieldOffset(0)]
			public ushort Family;

			[FieldOffset(4)]
			public uint Address;

			[FieldOffset(32)]
			public ulong InterfaceLuid;

			[FieldOffset(40)]
			public uint InterfaceIndex;

			[FieldOffset(52)]
			public uint ValidLifetime;

			[FieldOffset(61)]
			public byte SkipAsSource;

			[FieldOffset(64)]
			public uint DadState;
		}

		[StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
		private struct MibIfRow2
		{
			public ulong InterfaceLuid;

			public uint InterfaceIndex;

			public Guid InterfaceGuid;

			[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 257)]
			public string Alias;

			[MarshalAs(UnmanagedType.ByValTStr, SizeConst = 257)]
			public string Description;

			public uint PhysicalAddressLength;

			[MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)]
			public byte[] PhysicalAddress;

			[MarshalAs(UnmanagedType.ByValArray, SizeConst = 32)]
			public byte[] PermanentPhysicalAddress;

			public uint Mtu;

			public uint Type;

			public uint TunnelType;

			public uint MediaType;

			public uint PhysicalMediumType;

			public uint AccessType;

			public uint DirectionType;

			public byte InterfaceAndOperStatusFlags;

			public int OperStatus;

			public uint AdminStatus;

			public uint MediaConnectState;

			public Guid NetworkGuid;

			public uint ConnectionType;

			public ulong TransmitLinkSpeed;

			public ulong ReceiveLinkSpeed;

			public ulong InOctets;

			public ulong InUcastPkts;

			public ulong InNUcastPkts;

			public ulong InDiscards;

			public ulong InErrors;

			public ulong InUnknownProtos;

			public ulong InUcastOctets;

			public ulong InMulticastOctets;

			public ulong InBroadcastOctets;

			public ulong OutOctets;

			public ulong OutUcastPkts;

			public ulong OutNUcastPkts;

			public ulong OutDiscards;

			public ulong OutErrors;

			public ulong OutUcastOctets;

			public ulong OutMulticastOctets;

			public ulong OutBroadcastOctets;

			public ulong OutQLen;
		}

		private const uint Success = 0u;

		private const uint CurrentConnectionOpcode = 7u;

		private const int ConnectedState = 1;

		private const int DisconnectedState = 4;

		private const int NotReadyState = 0;

		private const int UpState = 1;

		private const int MaximumNativeListItems = 65536;

		private static readonly UTF8Encoding StrictUtf8 = new UTF8Encoding(false, true);

		public static NetworkSnapshot Snapshot()
		{
			return Scan(false);
		}

		public static NetworkSnapshot WiredSnapshot()
		{
			NetworkSnapshot networkSnapshot = new NetworkSnapshot();
			networkSnapshot.WirelessInventoryNotRequested = true;
			NetworkSnapshot networkSnapshot2 = networkSnapshot;
			Dictionary<Guid, NetworkInterface> adapters = ReadAdapters(networkSnapshot2);
			ReadWiredInventory(networkSnapshot2, adapters);
			return networkSnapshot2;
		}

		public static NetworkSnapshot Scan(bool requestScan)
		{
			NetworkSnapshot networkSnapshot = new NetworkSnapshot();
			Dictionary<Guid, NetworkInterface> dictionary = ReadAdapters(networkSnapshot);
			ReadWiredInventory(networkSnapshot, dictionary);
			IntPtr clientHandle = IntPtr.Zero;
			IntPtr interfaceList = IntPtr.Zero;
			HashSet<Guid> hashSet = new HashSet<Guid>();
			HashSet<string> hashSet2 = new HashSet<string>(StringComparer.Ordinal);
			try
			{
				uint negotiatedVersion;
				uint num = WlanOpenHandle(2u, IntPtr.Zero, out negotiatedVersion, out clientHandle);
				if (num != 0)
				{
					networkSnapshot.Errors.Add(NativeError("打开 Windows WLAN 服务", num));
					return networkSnapshot;
				}
				num = WlanEnumInterfaces(clientHandle, IntPtr.Zero, out interfaceList);
				if (num != 0)
				{
					networkSnapshot.Errors.Add(NativeError("枚举 Wi-Fi 网卡", num));
					return networkSnapshot;
				}
				int num2 = ReadListCount(interfaceList, "Wi-Fi 网卡列表");
				int num3 = Marshal.SizeOf(typeof(WlanInterfaceInfo));
				for (int i = 0; i < num2; i++)
				{
					IntPtr ptr = IntPtr.Add(interfaceList, checked(8 + i * num3));
					WlanInterfaceInfo info = (WlanInterfaceInfo)Marshal.PtrToStructure(ptr, typeof(WlanInterfaceInfo));
					hashSet.Add(info.InterfaceGuid);
					NetworkInterface value;
					dictionary.TryGetValue(info.InterfaceGuid, out value);
					if (info.InterfaceState == 1)
					{
						ReadCurrentConnection(clientHandle, info, value, networkSnapshot, hashSet2);
					}
					else if (info.InterfaceState != 4 && info.InterfaceState != 0)
					{
						networkSnapshot.Errors.Add("Wi-Fi 网卡“" + info.Description + "”正在切换连接，暂停认证操作。");
					}
					else if (value != null && value.OperationalStatus == OperationalStatus.Up)
					{
						networkSnapshot.Errors.Add("Wi-Fi 网卡“" + value.Name + "”的系统状态与 WLAN 状态不一致，请稍后刷新。");
					}
					if (requestScan)
					{
						Guid interfaceGuid = info.InterfaceGuid;
						num = WlanScan(clientHandle, ref interfaceGuid, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
						if (num != 0)
						{
							networkSnapshot.Warnings.Add(NativeError("请求扫描 Wi-Fi（" + info.Description + "）", num));
						}
					}
					ReadAvailableSsids(clientHandle, info.InterfaceGuid, networkSnapshot, hashSet2);
					ReadSavedSsids(clientHandle, info.InterfaceGuid, networkSnapshot, hashSet2);
				}
				foreach (KeyValuePair<Guid, NetworkInterface> item in dictionary)
				{
					if (item.Value.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 && item.Value.OperationalStatus == OperationalStatus.Up && !hashSet.Contains(item.Key))
					{
						networkSnapshot.Errors.Add("活动 Wi-Fi 网卡“" + item.Value.Name + "”未出现在 WLAN 列表中，无法安全确认连接。");
					}
				}
			}
			catch (Exception ex)
			{
				networkSnapshot.Errors.Add("读取 Wi-Fi 状态失败：" + ex.Message);
			}
			finally
			{
				if (interfaceList != IntPtr.Zero)
				{
					WlanFreeMemory(interfaceList);
				}
				if (clientHandle != IntPtr.Zero)
				{
					WlanCloseHandle(clientHandle, IntPtr.Zero);
				}
				foreach (string item2 in hashSet2)
				{
					networkSnapshot.AvailableSsids.Add(item2);
				}
				networkSnapshot.AvailableSsids.Sort(StringComparer.OrdinalIgnoreCase);
			}
			return networkSnapshot;
		}

		private static void ReadWiredInventory(NetworkSnapshot snapshot, Dictionary<Guid, NetworkInterface> adapters)
		{
			NetworkSnapshot networkSnapshot = new NetworkSnapshot();
			ReadPhysicalEthernet(networkSnapshot);
			snapshot.EthernetConnections.AddRange(networkSnapshot.EthernetConnections);
			snapshot.EthernetErrors.AddRange(networkSnapshot.Errors);
			bool flag = ReadWiredAddresses(networkSnapshot);
			foreach (EthernetConnection ethernetAdapter in networkSnapshot.EthernetAdapters)
			{
				NetworkInterface adapter;
				if (!flag && adapters.TryGetValue(ethernetAdapter.InterfaceId, out adapter))
				{
					ReadManagedWiredAddress(ethernetAdapter, () => FindUsableIpv4(adapter), snapshot);
				}
				snapshot.EthernetAdapters.Add(ethernetAdapter);
			}
			snapshot.Warnings.AddRange(networkSnapshot.Errors);
			snapshot.Warnings.AddRange(networkSnapshot.Warnings);
		}

		internal static void ReadManagedWiredAddress(EthernetConnection connection, Func<string> reader, NetworkSnapshot snapshot)
		{
			try
			{
				string text = reader();
				connection.IPv4 = text ?? "";
				connection.HasUsableIpv4 = !string.IsNullOrEmpty(text);
				if (connection.HasUsableIpv4)
				{
					connection.AddressStatus = "";
				}
			}
			catch
			{
				connection.IPv4 = "";
				connection.HasUsableIpv4 = false;
				connection.AddressStatus = "IPv4 读取失败，请刷新";
				snapshot.Warnings.Add("读取有线网卡地址失败：" + connection.InterfaceName);
			}
		}

		private static bool ReadWiredAddresses(NetworkSnapshot snapshot)
		{
			IntPtr table = IntPtr.Zero;
			try
			{
				uint unicastIpAddressTable = GetUnicastIpAddressTable(2, out table);
				switch (unicastIpAddressTable)
				{
				case 1168u:
					foreach (EthernetConnection ethernetAdapter in snapshot.EthernetAdapters)
					{
						ethernetAdapter.AddressStatus = "未分配可用 IPv4";
					}
					return true;
				default:
					throw new Win32Exception((int)unicastIpAddressTable);
				case 0u:
					ApplyWiredAddressTable(table, snapshot);
					return true;
				}
			}
			catch (Exception ex)
			{
				foreach (EthernetConnection ethernetAdapter2 in snapshot.EthernetAdapters)
				{
					ethernetAdapter2.IPv4 = "";
					ethernetAdapter2.HasUsableIpv4 = false;
					ethernetAdapter2.AddressStatus = "IPv4 状态未确认，请刷新";
				}
				snapshot.Warnings.Add("Windows 有线地址表未能读取：" + ex.Message);
				return false;
			}
			finally
			{
				if (table != IntPtr.Zero)
				{
					FreeMibTable(table);
				}
			}
		}

		private static void ApplyWiredAddressTable(IntPtr table, NetworkSnapshot snapshot)
		{
			int num = ReadListCount(table, "Windows IPv4 地址表");
			int num2 = Marshal.OffsetOf(typeof(MibUnicastTable), "FirstRow").ToInt32();
			int num3 = Marshal.SizeOf(typeof(MibUnicastRow));
			foreach (EthernetConnection ethernetAdapter in snapshot.EthernetAdapters)
			{
				ethernetAdapter.IPv4 = "";
				ethernetAdapter.HasUsableIpv4 = false;
				ethernetAdapter.AddressStatus = "未分配可用 IPv4";
				for (int i = 0; i < num; i++)
				{
					MibUnicastRow mibUnicastRow = (MibUnicastRow)Marshal.PtrToStructure(IntPtr.Add(table, checked(num2 + i * num3)), typeof(MibUnicastRow));
					if (mibUnicastRow.Family != 2 || ethernetAdapter.InterfaceLuid == 0 || mibUnicastRow.InterfaceLuid != ethernetAdapter.InterfaceLuid || mibUnicastRow.InterfaceIndex != ethernetAdapter.InterfaceIndex)
					{
						continue;
					}
					IPAddress iPAddress = new IPAddress(BitConverter.GetBytes(mibUnicastRow.Address));
					if (iPAddress.ToString().StartsWith("169.254.", StringComparison.Ordinal))
					{
						ethernetAdapter.AddressStatus = "仅有 169.254 本地地址，请检查 DHCP／网线";
					}
					else if (WifiNetworkRoute.IsUnicastIPv4(iPAddress) && !IPAddress.IsLoopback(iPAddress) && mibUnicastRow.SkipAsSource == 0 && mibUnicastRow.ValidLifetime != 0)
					{
						if (mibUnicastRow.DadState == 3 || mibUnicastRow.DadState == 4)
						{
							ethernetAdapter.IPv4 = iPAddress.ToString();
							ethernetAdapter.HasUsableIpv4 = true;
							ethernetAdapter.AddressStatus = "";
							break;
						}
						ethernetAdapter.AddressStatus = ((mibUnicastRow.DadState == 2) ? "IPv4 地址冲突" : "IPv4 尚未就绪");
					}
				}
			}
		}

		private static Dictionary<Guid, NetworkInterface> ReadAdapters(NetworkSnapshot snapshot)
		{
			Dictionary<Guid, NetworkInterface> dictionary = new Dictionary<Guid, NetworkInterface>();
			try
			{
				NetworkInterface[] allNetworkInterfaces = NetworkInterface.GetAllNetworkInterfaces();
				foreach (NetworkInterface networkInterface in allNetworkInterfaces)
				{
					Guid result;
					if (!Guid.TryParse(networkInterface.Id, out result))
					{
						if (networkInterface.NetworkInterfaceType == NetworkInterfaceType.Wireless80211 && networkInterface.OperationalStatus == OperationalStatus.Up)
						{
							snapshot.Errors.Add("无法识别活动网卡“" + networkInterface.Name + "”的 GUID。");
						}
					}
					else
					{
						dictionary[result] = networkInterface;
					}
				}
			}
			catch (Exception ex)
			{
				snapshot.Errors.Add("枚举 Windows 网卡失败：" + ex.Message);
				snapshot.Warnings.Add("Framework 网卡列表未完成；有线网卡仍通过 Windows 原生表独立读取。");
			}
			return dictionary;
		}

		private static void ReadPhysicalEthernet(NetworkSnapshot snapshot)
		{
			IntPtr table = IntPtr.Zero;
			try
			{
				uint ifTable = GetIfTable2(out table);
				if (ifTable != 0)
				{
					snapshot.Errors.Add(NativeError("枚举全部物理以太网接口", ifTable));
					return;
				}
				ReadPhysicalEthernetTable(table, snapshot);
				for (int num = snapshot.EthernetAdapters.Count - 1; num >= 0; num--)
				{
					EthernetConnection ethernetConnection = snapshot.EthernetAdapters[num];
					if (!IsPhysicalEthernetEvidence(ethernetConnection.NativeFlags, ReadAdapterCharacteristics(ethernetConnection.InterfaceId)))
					{
						snapshot.Warnings.Add("未作为物理有线网卡使用：" + ethernetConnection.InterfaceName);
						snapshot.EthernetAdapters.RemoveAt(num);
					}
				}
				snapshot.EthernetConnections.Clear();
				foreach (EthernetConnection ethernetAdapter in snapshot.EthernetAdapters)
				{
					if (!snapshot.EthernetConnections.Contains(ethernetAdapter.InterfaceName))
					{
						snapshot.EthernetConnections.Add(ethernetAdapter.InterfaceName);
					}
				}
			}
			catch (Exception ex)
			{
				snapshot.Errors.Add("读取全部物理以太网状态失败：" + ex.Message);
			}
			finally
			{
				if (table != IntPtr.Zero)
				{
					FreeMibTable(table);
				}
			}
		}

		internal static bool IsConnectedPhysicalEthernet(Guid id)
		{
			NetworkSnapshot networkSnapshot = new NetworkSnapshot();
			ReadPhysicalEthernet(networkSnapshot);
			if (networkSnapshot.Errors.Count == 0)
			{
				return networkSnapshot.EthernetAdapters.Exists((EthernetConnection a) => a.InterfaceId == id);
			}
			return false;
		}

		internal static bool IsPhysicalEthernetEvidence(byte flags, int characteristics)
		{
			if ((flags & 0x82) != 0)
			{
				return false;
			}
			if (characteristics >= 0 && (characteristics & 0x403) != 0)
			{
				return false;
			}
			if ((flags & 1) == 0)
			{
				if (characteristics >= 0)
				{
					return (characteristics & 4) != 0;
				}
				return false;
			}
			return true;
		}

		private static int ReadAdapterCharacteristics(Guid id)
		{
			try
			{
				using (RegistryKey registryKey = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\Network\\{4D36E972-E325-11CE-BFC1-08002BE10318}\\" + id.ToString("B") + "\\Connection", false))
				{
					string text = ((registryKey == null) ? null : (registryKey.GetValue("PnpInstanceID") as string));
					if (string.IsNullOrEmpty(text))
					{
						return -1;
					}
					using (RegistryKey registryKey2 = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Enum\\" + text, false))
					{
						string text2 = ((registryKey2 == null) ? null : (registryKey2.GetValue("Driver") as string));
						if (string.IsNullOrEmpty(text2))
						{
							return -1;
						}
						using (RegistryKey registryKey3 = Registry.LocalMachine.OpenSubKey("SYSTEM\\CurrentControlSet\\Control\\Class\\" + text2, false))
						{
							Guid result;
							if (registryKey3 == null || !Guid.TryParse(registryKey3.GetValue("NetCfgInstanceId") as string, out result) || result != id)
							{
								return -1;
							}
							object value = registryKey3.GetValue("Characteristics");
							return (value is int) ? ((int)value) : (-1);
						}
					}
				}
			}
			catch
			{
				return -1;
			}
		}

		private static void ReadPhysicalEthernetTable(IntPtr table, NetworkSnapshot snapshot)
		{
			int num = ReadListCount(table, "原生网络接口表");
			int num2 = Marshal.OffsetOf(typeof(MibIfTable2), "FirstRow").ToInt32();
			int num3 = Marshal.SizeOf(typeof(MibIfRow2));
			HashSet<string> hashSet = new HashSet<string>(snapshot.EthernetConnections, StringComparer.Ordinal);
			for (int i = 0; i < num; i++)
			{
				MibIfRow2 mibIfRow = (MibIfRow2)Marshal.PtrToStructure(IntPtr.Add(table, checked(num2 + i * num3)), typeof(MibIfRow2));
				if (!IsEthernetType(mibIfRow.Type) || (mibIfRow.InterfaceAndOperStatusFlags & 5) == 0)
				{
					continue;
				}
				string text = mibIfRow.Alias;
				if (string.IsNullOrEmpty(text))
				{
					text = mibIfRow.Description;
				}
				if (string.IsNullOrEmpty(text))
				{
					text = mibIfRow.InterfaceGuid.ToString("B");
				}
				if (mibIfRow.OperStatus == 1)
				{
					if (hashSet.Add(text))
					{
						snapshot.EthernetConnections.Add(text);
					}
					snapshot.EthernetAdapters.Add(new EthernetConnection
					{
						InterfaceId = mibIfRow.InterfaceGuid,
						InterfaceName = text,
						InterfaceIndex = mibIfRow.InterfaceIndex,
						InterfaceLuid = mibIfRow.InterfaceLuid,
						NativeFlags = mibIfRow.InterfaceAndOperStatusFlags,
						IPv4 = ""
					});
				}
				else if (mibIfRow.OperStatus != 2 && mibIfRow.OperStatus != 5 && mibIfRow.OperStatus != 6 && mibIfRow.OperStatus != 7)
				{
					snapshot.Errors.Add("物理以太网网卡“" + text + "”的连接状态未知。");
				}
			}
		}

		internal static bool IsEthernetType(uint type)
		{
			if (type != 6 && type != 26 && type != 62 && type != 69)
			{
				return type == 117;
			}
			return true;
		}

		private static void ReadCurrentConnection(IntPtr client, WlanInterfaceInfo info, NetworkInterface adapter, NetworkSnapshot snapshot, HashSet<string> ssids)
		{
			IntPtr data = IntPtr.Zero;
			try
			{
				Guid interfaceGuid = info.InterfaceGuid;
				uint dataSize;
				int opcodeValueType;
				uint num = WlanQueryInterface(client, ref interfaceGuid, 7u, IntPtr.Zero, out dataSize, out data, out opcodeValueType);
				if (num != 0)
				{
					snapshot.Errors.Add(NativeError("读取当前 Wi-Fi（" + info.Description + "）", num));
					return;
				}
				if (data == IntPtr.Zero || dataSize < Marshal.SizeOf(typeof(WlanConnectionAttributes)))
				{
					throw new InvalidOperationException("WLAN 返回的连接数据长度无效。");
				}
				WlanConnectionAttributes wlanConnectionAttributes = (WlanConnectionAttributes)Marshal.PtrToStructure(data, typeof(WlanConnectionAttributes));
				if (wlanConnectionAttributes.InterfaceState != 1)
				{
					throw new InvalidOperationException("查询过程中 Wi-Fi 连接状态发生变化，请稍后重试。");
				}
				string text = DecodeSsid(wlanConnectionAttributes.Association.Ssid);
				if (string.IsNullOrEmpty(text))
				{
					throw new InvalidOperationException("当前 Wi-Fi 的 SSID 为空或无法安全识别。");
				}
				WifiConnection wifiConnection = new WifiConnection();
				wifiConnection.Ssid = text;
				wifiConnection.InterfaceId = info.InterfaceGuid;
				wifiConnection.InterfaceName = ((adapter == null) ? info.Description : adapter.Name);
				wifiConnection.IPv4 = string.Empty;
				WifiConnection wifiConnection2 = wifiConnection;
				ssids.Add(text);
				snapshot.WifiConnections.Add(wifiConnection2);
				if (adapter == null)
				{
					snapshot.Errors.Add("无法将当前 Wi-Fi“" + text + "”匹配到 Windows 网卡。");
					return;
				}
				if (adapter.OperationalStatus != OperationalStatus.Up)
				{
					snapshot.Errors.Add("当前 Wi-Fi“" + text + "”的网卡状态尚未就绪。");
				}
				wifiConnection2.IPv4 = FindUsableIpv4(adapter);
				wifiConnection2.HasUsableIpv4 = !string.IsNullOrEmpty(wifiConnection2.IPv4);
			}
			catch (Exception ex)
			{
				snapshot.Errors.Add("读取当前 Wi-Fi（" + info.Description + "）失败：" + ex.Message);
			}
			finally
			{
				if (data != IntPtr.Zero)
				{
					WlanFreeMemory(data);
				}
			}
		}

		private static string FindUsableIpv4(NetworkInterface adapter)
		{
			IPInterfaceProperties iPProperties = adapter.GetIPProperties();
			foreach (UnicastIPAddressInformation unicastAddress in iPProperties.UnicastAddresses)
			{
				IPAddress address = unicastAddress.Address;
				if (address.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(address))
				{
					byte[] addressBytes = address.GetAddressBytes();
					if (addressBytes[0] != 0 && addressBytes[0] < 224 && (addressBytes[0] != 169 || addressBytes[1] != 254) && unicastAddress.DuplicateAddressDetectionState != DuplicateAddressDetectionState.Invalid && unicastAddress.DuplicateAddressDetectionState != DuplicateAddressDetectionState.Tentative && unicastAddress.DuplicateAddressDetectionState != DuplicateAddressDetectionState.Duplicate)
					{
						return address.ToString();
					}
				}
			}
			return string.Empty;
		}

		private static void ReadAvailableSsids(IntPtr client, Guid interfaceGuid, NetworkSnapshot snapshot, HashSet<string> ssids)
		{
			IntPtr availableNetworkList = IntPtr.Zero;
			try
			{
				uint num = WlanGetAvailableNetworkList(client, ref interfaceGuid, 3u, IntPtr.Zero, out availableNetworkList);
				if (num != 0)
				{
					snapshot.Warnings.Add(NativeError("读取可用 Wi-Fi 列表", num));
					return;
				}
				int num2 = ReadListCount(availableNetworkList, "可用 Wi-Fi 列表");
				int num3 = Marshal.SizeOf(typeof(WlanAvailableNetwork));
				for (int i = 0; i < num2; i++)
				{
					AddSelectableSsid(((WlanAvailableNetwork)Marshal.PtrToStructure(IntPtr.Add(availableNetworkList, checked(8 + i * num3)), typeof(WlanAvailableNetwork))).Ssid, ssids);
				}
			}
			catch (Exception ex)
			{
				snapshot.Warnings.Add("读取可用 Wi-Fi 列表失败：" + ex.Message);
			}
			finally
			{
				if (availableNetworkList != IntPtr.Zero)
				{
					WlanFreeMemory(availableNetworkList);
				}
			}
		}

		private static void ReadSavedSsids(IntPtr client, Guid interfaceGuid, NetworkSnapshot snapshot, HashSet<string> ssids)
		{
			IntPtr profileList = IntPtr.Zero;
			try
			{
				uint num = WlanGetProfileList(client, ref interfaceGuid, IntPtr.Zero, out profileList);
				if (num != 0)
				{
					snapshot.Warnings.Add(NativeError("读取已保存的 Wi-Fi 配置列表", num));
					return;
				}
				int num2 = ReadListCount(profileList, "已保存 Wi-Fi 配置列表");
				int num3 = Marshal.SizeOf(typeof(WlanProfileInfo));
				for (int i = 0; i < num2; i++)
				{
					WlanProfileInfo wlanProfileInfo = (WlanProfileInfo)Marshal.PtrToStructure(IntPtr.Add(profileList, checked(8 + i * num3)), typeof(WlanProfileInfo));
					ReadSavedProfileSsid(client, interfaceGuid, wlanProfileInfo.ProfileName, snapshot, ssids);
				}
			}
			catch (Exception ex)
			{
				snapshot.Warnings.Add("读取已保存 Wi-Fi 配置失败：" + ex.Message);
			}
			finally
			{
				if (profileList != IntPtr.Zero)
				{
					WlanFreeMemory(profileList);
				}
			}
		}

		private static void ReadSavedProfileSsid(IntPtr client, Guid interfaceGuid, string profileName, NetworkSnapshot snapshot, HashSet<string> ssids)
		{
			IntPtr profileXml = IntPtr.Zero;
			try
			{
				uint flags = 0u;
				uint grantedAccess;
				uint num = WlanGetProfile(client, ref interfaceGuid, profileName, IntPtr.Zero, out profileXml, ref flags, out grantedAccess);
				if (num != 0)
				{
					snapshot.Warnings.Add(NativeError("读取已保存 Wi-Fi 的 SSID", num));
					return;
				}
				string text = Marshal.PtrToStringUni(profileXml);
				XmlDocument xmlDocument = new XmlDocument();
				xmlDocument.XmlResolver = null;
				XmlReaderSettings xmlReaderSettings = new XmlReaderSettings();
				xmlReaderSettings.DtdProcessing = DtdProcessing.Prohibit;
				xmlReaderSettings.XmlResolver = null;
				xmlReaderSettings.MaxCharactersInDocument = 1048576L;
				XmlReaderSettings settings = xmlReaderSettings;
				using (StringReader input = new StringReader(text ?? string.Empty))
				{
					using (XmlReader reader = XmlReader.Create(input, settings))
					{
						xmlDocument.Load(reader);
					}
				}
				XmlNodeList xmlNodeList = xmlDocument.SelectNodes("/*[local-name()='WLANProfile']/*[local-name()='SSIDConfig']/*[local-name()='SSID']");
				foreach (XmlNode item in xmlNodeList)
				{
					XmlNode xmlNode2 = item.SelectSingleNode("*[local-name()='hex']");
					if (xmlNode2 != null)
					{
						byte[] array = ParseSsidHex(xmlNode2.InnerText);
						if (array != null)
						{
							Dot11Ssid native = new Dot11Ssid
							{
								Length = (uint)array.Length,
								Bytes = array
							};
							AddSelectableSsid(native, ssids);
						}
					}
					else
					{
						XmlNode xmlNode3 = item.SelectSingleNode("*[local-name()='name']");
						if (xmlNode3 != null && !string.IsNullOrEmpty(xmlNode3.InnerText))
						{
							ssids.Add(xmlNode3.InnerText);
						}
					}
				}
			}
			catch (Exception ex)
			{
				snapshot.Warnings.Add("读取已保存 Wi-Fi 的 SSID 失败：" + ex.Message);
			}
			finally
			{
				if (profileXml != IntPtr.Zero)
				{
					WlanFreeMemory(profileXml);
				}
			}
		}

		private static byte[] ParseSsidHex(string hex)
		{
			if (string.IsNullOrEmpty(hex) || hex.Length % 2 != 0 || hex.Length > 64)
			{
				return null;
			}
			byte[] array = new byte[hex.Length / 2];
			for (int i = 0; i < array.Length; i++)
			{
				if (!byte.TryParse(hex.Substring(i * 2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out array[i]))
				{
					return null;
				}
			}
			return array;
		}

		private static void AddSelectableSsid(Dot11Ssid native, HashSet<string> ssids)
		{
			try
			{
				string text = DecodeSsid(native);
				if (!string.IsNullOrEmpty(text))
				{
					ssids.Add(text);
				}
			}
			catch (ArgumentException)
			{
			}
		}

		private static string DecodeSsid(Dot11Ssid native)
		{
			if (native.Length > 32 || native.Bytes == null || native.Length > native.Bytes.Length)
			{
				throw new ArgumentException("SSID 字节长度无效。");
			}
			string text = StrictUtf8.GetString(native.Bytes, 0, (int)native.Length);
			string text2 = text;
			foreach (char c in text2)
			{
				if (char.IsControl(c))
				{
					throw new ArgumentException("SSID 包含无法选择的控制字符。");
				}
			}
			return text;
		}

		private static int ReadListCount(IntPtr list, string description)
		{
			if (list == IntPtr.Zero)
			{
				throw new InvalidOperationException(description + "为空指针。");
			}
			uint num = (uint)Marshal.ReadInt32(list);
			if (num > 65536)
			{
				throw new InvalidOperationException(description + "数量无效。");
			}
			return (int)num;
		}

		private static string NativeError(string action, uint code)
		{
			string text = action + "失败（" + code.ToString(CultureInfo.InvariantCulture) + "）：" + new Win32Exception((int)code).Message;
			if (code == 5)
			{
				text += "。Windows 可能要求开启“隐私和安全性 → 位置”及桌面应用位置访问权限；请在系统设置中检查。";
			}
			return text;
		}

		[DllImport("wlanapi.dll")]
		private static extern uint WlanOpenHandle(uint clientVersion, IntPtr reserved, out uint negotiatedVersion, out IntPtr clientHandle);

		[DllImport("wlanapi.dll")]
		private static extern uint WlanCloseHandle(IntPtr clientHandle, IntPtr reserved);

		[DllImport("wlanapi.dll")]
		private static extern uint WlanEnumInterfaces(IntPtr clientHandle, IntPtr reserved, out IntPtr interfaceList);

		[DllImport("wlanapi.dll")]
		private static extern uint WlanQueryInterface(IntPtr clientHandle, ref Guid interfaceGuid, uint opcode, IntPtr reserved, out uint dataSize, out IntPtr data, out int opcodeValueType);

		[DllImport("wlanapi.dll")]
		private static extern uint WlanGetAvailableNetworkList(IntPtr clientHandle, ref Guid interfaceGuid, uint flags, IntPtr reserved, out IntPtr availableNetworkList);

		[DllImport("wlanapi.dll")]
		private static extern uint WlanScan(IntPtr clientHandle, ref Guid interfaceGuid, IntPtr ssid, IntPtr informationElements, IntPtr reserved);

		[DllImport("wlanapi.dll")]
		private static extern uint WlanGetProfileList(IntPtr clientHandle, ref Guid interfaceGuid, IntPtr reserved, out IntPtr profileList);

		[DllImport("wlanapi.dll", CharSet = CharSet.Unicode)]
		private static extern uint WlanGetProfile(IntPtr clientHandle, ref Guid interfaceGuid, string profileName, IntPtr reserved, out IntPtr profileXml, ref uint flags, out uint grantedAccess);

		[DllImport("wlanapi.dll")]
		private static extern void WlanFreeMemory(IntPtr memory);

		[DllImport("iphlpapi.dll")]
		private static extern uint GetIfTable2(out IntPtr table);

		[DllImport("iphlpapi.dll")]
		private static extern uint GetUnicastIpAddressTable(ushort family, out IntPtr table);

		[DllImport("iphlpapi.dll")]
		private static extern void FreeMibTable(IntPtr memory);
	}
}
