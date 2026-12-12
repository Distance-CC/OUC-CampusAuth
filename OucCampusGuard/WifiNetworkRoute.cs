using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Threading;

namespace OucCampusGuard
{
	public sealed class WifiNetworkRoute
	{
		private sealed class TimeBudget
		{
			private readonly Stopwatch clock = Stopwatch.StartNew();

			private readonly int timeout;

			public TimeBudget(int milliseconds)
			{
				timeout = milliseconds;
			}

			public int Remaining(CancellationToken token)
			{
				token.ThrowIfCancellationRequested();
				long num = timeout - clock.ElapsedMilliseconds;
				if (num <= 0)
				{
					throw new TimeoutException("WiFi DNS 查询总时限已到。");
				}
				return (int)num;
			}
		}

		private sealed class DnsReply
		{
			public bool Truncated;

			public string CanonicalName;

			public IPAddress[] Addresses = new IPAddress[0];
		}

		private readonly IPAddress localAddress;

		private readonly IPAddress[] dnsServers;

		public int InterfaceIndex { get; private set; }

		public Guid InterfaceId { get; private set; }

		public string InterfaceName { get; private set; }

		public IPAddress LocalAddress
		{
			get
			{
				return Copy(localAddress);
			}
		}

		public IPAddress[] DnsServers
		{
			get
			{
				IPAddress[] array = new IPAddress[dnsServers.Length];
				for (int i = 0; i < array.Length; i++)
				{
					array[i] = Copy(dnsServers[i]);
				}
				return array;
			}
		}

		private WifiNetworkRoute(IPAddress local, int index, Guid id, string name, IPAddress[] servers)
		{
			localAddress = Copy(local);
			InterfaceIndex = index;
			InterfaceId = id;
			InterfaceName = name;
			dnsServers = servers;
		}

		public static WifiNetworkRoute ForLocalIPv4(string localIPv4)
		{
			IPAddress address;
			if (!TryStrictIPv4(localIPv4, out address) || !IsUnicastIPv4(address))
			{
				throw new InvalidOperationException("指定网卡的 IPv4 地址无效。");
			}
			WifiNetworkRoute wifiNetworkRoute = null;
			NetworkInterface[] array;
			try
			{
				array = NetworkInterface.GetAllNetworkInterfaces();
			}
			catch
			{
				array = new NetworkInterface[0];
			}
			NetworkSnapshot networkSnapshot = WindowsNetwork.WiredSnapshot();
			if (networkSnapshot.IsEthernetReliable)
			{
				foreach (EthernetConnection ethernetAdapter in networkSnapshot.EthernetAdapters)
				{
					if (!ethernetAdapter.HasUsableIpv4 || ethernetAdapter.IPv4 != address.ToString())
					{
						continue;
					}
					if (ethernetAdapter.InterfaceIndex == 0 || ethernetAdapter.InterfaceIndex > 16777215 || ethernetAdapter.InterfaceId == Guid.Empty)
					{
						throw new InvalidOperationException("无法确认有线网卡的原生接口身份。");
					}
					if (wifiNetworkRoute != null)
					{
						throw new InvalidOperationException("同一 IPv4 出现在多个活动网卡上，无法唯一确定接口。");
					}
					List<IPAddress> list = new List<IPAddress>();
					NetworkInterface[] array2 = array;
					foreach (NetworkInterface networkInterface in array2)
					{
						Guid result;
						if (!Guid.TryParse(networkInterface.Id, out result) || result != ethernetAdapter.InterfaceId)
						{
							continue;
						}
						try
						{
							foreach (IPAddress dnsAddress in networkInterface.GetIPProperties().DnsAddresses)
							{
								if (IsUnicastIPv4(dnsAddress) && !list.Contains(dnsAddress))
								{
									list.Add(Copy(dnsAddress));
								}
							}
						}
						catch
						{
						}
					}
					wifiNetworkRoute = new WifiNetworkRoute(address, (int)ethernetAdapter.InterfaceIndex, ethernetAdapter.InterfaceId, ethernetAdapter.InterfaceName, list.ToArray());
				}
			}
			NetworkInterface[] array3 = array;
			foreach (NetworkInterface networkInterface2 in array3)
			{
				if (networkInterface2.NetworkInterfaceType != NetworkInterfaceType.Wireless80211 || networkInterface2.OperationalStatus != OperationalStatus.Up)
				{
					continue;
				}
				IPInterfaceProperties iPProperties;
				try
				{
					iPProperties = networkInterface2.GetIPProperties();
				}
				catch
				{
					continue;
				}
				bool flag = false;
				foreach (UnicastIPAddressInformation unicastAddress in iPProperties.UnicastAddresses)
				{
					if (address.Equals(unicastAddress.Address) && unicastAddress.DuplicateAddressDetectionState != DuplicateAddressDetectionState.Invalid && unicastAddress.DuplicateAddressDetectionState != DuplicateAddressDetectionState.Tentative && unicastAddress.DuplicateAddressDetectionState != DuplicateAddressDetectionState.Duplicate)
					{
						flag = true;
						break;
					}
				}
				if (!flag)
				{
					continue;
				}
				if (wifiNetworkRoute != null)
				{
					throw new InvalidOperationException("同一 IPv4 出现在多个活动网卡上，无法唯一确定接口。");
				}
				IPv4InterfaceProperties iPv4Properties = iPProperties.GetIPv4Properties();
				Guid result2;
				if (!Guid.TryParse(networkInterface2.Id, out result2) || iPv4Properties == null || iPv4Properties.Index <= 0 || iPv4Properties.Index > 16777215)
				{
					throw new InvalidOperationException("无法可靠取得指定网卡的接口 GUID 或 IPv4 接口索引。");
				}
				List<IPAddress> list2 = new List<IPAddress>();
				foreach (IPAddress dnsAddress2 in iPProperties.DnsAddresses)
				{
					if (IsUnicastIPv4(dnsAddress2) && !list2.Contains(dnsAddress2))
					{
						list2.Add(Copy(dnsAddress2));
					}
				}
				wifiNetworkRoute = new WifiNetworkRoute(address, iPv4Properties.Index, result2, networkInterface2.Name, list2.ToArray());
			}
			if (wifiNetworkRoute == null)
			{
				throw new InvalidOperationException("指定 IPv4 不属于当前已连接的无线或物理有线网卡；不会改用其他接口。");
			}
			return wifiNetworkRoute;
		}

		public IPAddress[] ResolveIPv4(string hostname, int timeoutMilliseconds, CancellationToken token)
		{
			if (timeoutMilliseconds <= 0)
			{
				throw new TimeoutException("WiFi DNS 查询总时限已到。");
			}
			TimeBudget timeBudget = new TimeBudget(timeoutMilliseconds);
			token.ThrowIfCancellationRequested();
			IPAddress literal;
			string host = NormalizeHost(hostname, out literal);
			VerifyCurrent();
			timeBudget.Remaining(token);
			if (literal != null)
			{
				return new IPAddress[1] { literal };
			}
			if (dnsServers.Length == 0)
			{
				throw new InvalidOperationException("指定网卡 没有可用的 IPv4 DNS 服务器；不会使用其他接口或系统 DNS。");
			}
			Exception ex = null;
			for (int i = 0; i < dnsServers.Length; i++)
			{
				token.ThrowIfCancellationRequested();
				int num = timeBudget.Remaining(token);
				TimeBudget budget = new TimeBudget(Math.Max(1, num / (dnsServers.Length - i)));
				try
				{
					IPAddress[] result = ResolveThroughServer(host, dnsServers[i], budget, token);
					timeBudget.Remaining(token);
					VerifyCurrent();
					timeBudget.Remaining(token);
					return result;
				}
				catch (Exception ex2)
				{
					token.ThrowIfCancellationRequested();
					if (!(ex2 is SocketException) && !(ex2 is IOException) && !(ex2 is TimeoutException) && !(ex2 is FormatException))
					{
						throw;
					}
					ex = ex2;
				}
			}
			if (ex is TimeoutException)
			{
				throw new TimeoutException("指定网卡的 DNS 查询超时；不会改用其他接口。");
			}
			throw new IOException("指定网卡的 DNS 查询失败；不会使用其他接口或系统 DNS。", ex);
		}

		private void VerifyCurrent()
		{
			WifiNetworkRoute wifiNetworkRoute = ForLocalIPv4(localAddress.ToString());
			if (wifiNetworkRoute.InterfaceId != InterfaceId || wifiNetworkRoute.InterfaceIndex != InterfaceIndex)
			{
				throw new InvalidOperationException("WiFi 接口或 IPv4 归属已改变，本次请求停止。");
			}
		}

		private IPAddress[] ResolveThroughServer(string host, IPAddress server, TimeBudget budget, CancellationToken token)
		{
			HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			string text = host;
			for (int i = 0; i < 16; i++)
			{
				budget.Remaining(token);
				if (!hashSet.Add(text))
				{
					throw new FormatException("DNS CNAME 链存在循环。");
				}
				ushort id = RandomId();
				byte[] query = BuildDnsQuery(text, id);
				byte[] bytes = QueryUdp(server, query, budget, token);
				DnsReply dnsReply = ParseDnsResponse(bytes, id, text);
				if (dnsReply.Truncated)
				{
					bytes = QueryTcp(server, query, budget, token);
					dnsReply = ParseDnsResponse(bytes, id, text);
					if (dnsReply.Truncated)
					{
						throw new FormatException("TCP DNS 响应仍被截断。");
					}
				}
				if (dnsReply.Addresses.Length != 0)
				{
					return dnsReply.Addresses;
				}
				if (string.Equals(text, dnsReply.CanonicalName, StringComparison.OrdinalIgnoreCase))
				{
					throw new IOException("指定网卡的 DNS 没有返回目标域名的有效 IPv4 记录。");
				}
				text = dnsReply.CanonicalName;
			}
			throw new FormatException("DNS CNAME 跳转次数过多。");
		}

		private Socket CreatePinnedSocket(SocketType type, ProtocolType protocol)
		{
			VerifyCurrent();
			Socket socket = new Socket(AddressFamily.InterNetwork, type, protocol);
			try
			{
				socket.SetSocketOption(SocketOptionLevel.IP, (SocketOptionName)31, InterfaceIndexOption(InterfaceIndex));
				int num = (int)socket.GetSocketOption(SocketOptionLevel.IP, (SocketOptionName)31);
				if (num != InterfaceIndex)
				{
					throw new InvalidOperationException("无法确认 DNS socket 已锁定指定网卡 接口。");
				}
				socket.Bind(new IPEndPoint(localAddress, 0));
				socket.Blocking = false;
				return socket;
			}
			catch
			{
				socket.Close();
				throw;
			}
		}

		private byte[] QueryUdp(IPAddress server, byte[] query, TimeBudget budget, CancellationToken token)
		{
			using (Socket socket = CreatePinnedSocket(SocketType.Dgram, ProtocolType.Udp))
			{
				budget.Remaining(token);
				socket.Connect(new IPEndPoint(server, 53));
				while (true)
				{
					WaitFor(socket, SelectMode.SelectWrite, budget, token);
					try
					{
						if (socket.Send(query) != query.Length)
						{
							throw new IOException("DNS UDP 查询未完整发送。");
						}
					}
					catch (SocketException ex)
					{
						if (!WouldBlock(ex))
						{
							throw;
						}
						continue;
					}
					break;
				}
				byte[] array = new byte[65535];
				while (true)
				{
					WaitFor(socket, SelectMode.SelectRead, budget, token);
					try
					{
						int num = socket.Receive(array);
						byte[] array2 = new byte[num];
						Buffer.BlockCopy(array, 0, array2, 0, num);
						return array2;
					}
					catch (SocketException ex2)
					{
						if (!WouldBlock(ex2))
						{
							throw;
						}
					}
				}
			}
		}

		private byte[] QueryTcp(IPAddress server, byte[] query, TimeBudget budget, CancellationToken token)
		{
			using (Socket socket = CreatePinnedSocket(SocketType.Stream, ProtocolType.Tcp))
			{
				budget.Remaining(token);
				try
				{
					socket.Connect(new IPEndPoint(server, 53));
				}
				catch (SocketException ex)
				{
					if (!WouldBlock(ex))
					{
						throw;
					}
				}
				WaitFor(socket, SelectMode.SelectWrite, budget, token);
				int num = (int)socket.GetSocketOption(SocketOptionLevel.Socket, SocketOptionName.Error);
				if (num != 0)
				{
					throw new SocketException(num);
				}
				byte[] array = new byte[query.Length + 2];
				WriteUInt16(array, 0, (ushort)query.Length);
				Buffer.BlockCopy(query, 0, array, 2, query.Length);
				SendAll(socket, array, budget, token);
				byte[] bytes = ReceiveExactly(socket, 2, budget, token);
				int num2 = ReadUInt16(bytes, 0);
				if (num2 < 12)
				{
					throw new FormatException("TCP DNS 响应长度无效。");
				}
				return ReceiveExactly(socket, num2, budget, token);
			}
		}

		private static void SendAll(Socket socket, byte[] bytes, TimeBudget budget, CancellationToken token)
		{
			int num = 0;
			while (num < bytes.Length)
			{
				WaitFor(socket, SelectMode.SelectWrite, budget, token);
				try
				{
					int num2 = socket.Send(bytes, num, bytes.Length - num, SocketFlags.None);
					if (num2 <= 0)
					{
						throw new IOException("TCP DNS 连接已关闭。");
					}
					num += num2;
				}
				catch (SocketException ex)
				{
					if (!WouldBlock(ex))
					{
						throw;
					}
				}
			}
		}

		private static byte[] ReceiveExactly(Socket socket, int length, TimeBudget budget, CancellationToken token)
		{
			byte[] array = new byte[length];
			int num = 0;
			while (num < length)
			{
				WaitFor(socket, SelectMode.SelectRead, budget, token);
				try
				{
					int num2 = socket.Receive(array, num, length - num, SocketFlags.None);
					if (num2 <= 0)
					{
						throw new IOException("TCP DNS 响应提前结束。");
					}
					num += num2;
				}
				catch (SocketException ex)
				{
					if (!WouldBlock(ex))
					{
						throw;
					}
				}
			}
			return array;
		}

		private static void WaitFor(Socket socket, SelectMode mode, TimeBudget budget, CancellationToken token)
		{
			int val;
			do
			{
				val = budget.Remaining(token);
				if (socket.Poll(0, SelectMode.SelectError))
				{
					int num = (int)socket.GetSocketOption(SocketOptionLevel.Socket, SocketOptionName.Error);
					throw new SocketException((num == 0) ? (-1) : num);
				}
			}
			while (!socket.Poll(Math.Min(100, val) * 1000, mode));
			budget.Remaining(token);
		}

		private static bool WouldBlock(SocketException ex)
		{
			if (ex.SocketErrorCode != SocketError.WouldBlock && ex.SocketErrorCode != SocketError.InProgress)
			{
				return ex.SocketErrorCode == SocketError.AlreadyInProgress;
			}
			return true;
		}

		private static int InterfaceIndexOption(int index)
		{
			if (index <= 0 || index > 16777215)
			{
				throw new ArgumentOutOfRangeException("index");
			}
			return IPAddress.HostToNetworkOrder(index);
		}

		private static IPAddress Copy(IPAddress address)
		{
			return new IPAddress(address.GetAddressBytes());
		}

		internal static bool IsUnicastIPv4(IPAddress address)
		{
			if (address == null || address.AddressFamily != AddressFamily.InterNetwork)
			{
				return false;
			}
			byte[] addressBytes = address.GetAddressBytes();
			if (addressBytes[0] != 0 && addressBytes[0] != 127 && addressBytes[0] < 224)
			{
				if (addressBytes[0] == 169)
				{
					return addressBytes[1] != 254;
				}
				return true;
			}
			return false;
		}

		private static bool TryStrictIPv4(string text, out IPAddress address)
		{
			address = null;
			if (string.IsNullOrEmpty(text))
			{
				return false;
			}
			string[] array = text.Split('.');
			if (array.Length != 4)
			{
				return false;
			}
			byte[] array2 = new byte[4];
			for (int i = 0; i < 4; i++)
			{
				if (array[i].Length == 0 || array[i].Length > 3 || (array[i].Length > 1 && array[i][0] == '0'))
				{
					return false;
				}
				string text2 = array[i];
				foreach (char c in text2)
				{
					if (c < '0' || c > '9')
					{
						return false;
					}
				}
				if (!byte.TryParse(array[i], NumberStyles.None, CultureInfo.InvariantCulture, out array2[i]))
				{
					return false;
				}
			}
			address = new IPAddress(array2);
			return true;
		}

		private static string NormalizeHost(string hostname, out IPAddress literal)
		{
			literal = null;
			if (string.IsNullOrEmpty(hostname) || hostname != hostname.Trim())
			{
				throw new ArgumentException("DNS 查询主机名为空或含首尾空白。");
			}
			IPAddress address;
			if (TryStrictIPv4(hostname, out address))
			{
				if (!IsUnicastIPv4(address))
				{
					throw new ArgumentException("目标 IPv4 不是可用的单播地址。");
				}
				literal = address;
				return hostname;
			}
			if (IPAddress.TryParse(hostname, out address))
			{
				throw new ArgumentException("仅支持规范的 IPv4 字面量或 DNS 主机名。");
			}
			string unicode = (hostname.EndsWith(".", StringComparison.Ordinal) ? hostname.Substring(0, hostname.Length - 1) : hostname);
			unicode = new IdnMapping().GetAscii(unicode).ToLowerInvariant();
			if (unicode.Length == 0 || unicode.Length > 253)
			{
				throw new ArgumentException("DNS 主机名长度无效。");
			}
			string[] array = unicode.Split('.');
			foreach (string text in array)
			{
				if (text.Length == 0 || text.Length > 63 || text[0] == '-' || text[text.Length - 1] == '-')
				{
					throw new ArgumentException("DNS 主机名标签无效。");
				}
				string text2 = text;
				foreach (char c in text2)
				{
					if ((c < 'a' || c > 'z') && (c < '0' || c > '9') && c != '-')
					{
						throw new ArgumentException("DNS 主机名含不支持的字符。");
					}
				}
			}
			return unicode;
		}

		private static ushort RandomId()
		{
			byte[] array = new byte[2];
			using (RandomNumberGenerator randomNumberGenerator = RandomNumberGenerator.Create())
			{
				randomNumberGenerator.GetBytes(array);
			}
			return (ushort)((array[0] << 8) | array[1]);
		}

		private static byte[] BuildDnsQuery(string host, ushort id)
		{
			IPAddress literal;
			host = NormalizeHost(host, out literal);
			if (literal != null)
			{
				throw new ArgumentException("IPv4 字面量不需要 DNS 查询。");
			}
			List<byte> list = new List<byte>(host.Length + 18);
			list.Add((byte)(id >> 8));
			list.Add((byte)id);
			list.Add(1);
			list.Add(0);
			list.Add(0);
			list.Add(1);
			for (int i = 0; i < 6; i++)
			{
				list.Add(0);
			}
			string[] array = host.Split('.');
			foreach (string text in array)
			{
				list.Add((byte)text.Length);
				list.AddRange(Encoding.ASCII.GetBytes(text));
			}
			list.Add(0);
			list.Add(0);
			list.Add(1);
			list.Add(0);
			list.Add(1);
			return list.ToArray();
		}

		private static DnsReply ParseDnsResponse(byte[] bytes, ushort id, string expectedHost)
		{
			if (bytes == null || bytes.Length < 12 || bytes.Length > 65535)
			{
				throw new FormatException("DNS 响应长度无效。");
			}
			if (ReadUInt16(bytes, 0) != id)
			{
				throw new FormatException("DNS 响应事务编号不匹配。");
			}
			int num = ReadUInt16(bytes, 2);
			if ((num & 0x8000) == 0 || (num & 0x7800) != 0 || (num & 0x40) != 0)
			{
				throw new FormatException("DNS 响应标志无效。");
			}
			if (ReadUInt16(bytes, 4) != 1)
			{
				throw new FormatException("DNS 响应的问题数量无效。");
			}
			int offset = 12;
			string a = ReadDnsName(bytes, ref offset);
			Require(bytes, offset, 4);
			if (!string.Equals(a, expectedHost, StringComparison.OrdinalIgnoreCase) || ReadUInt16(bytes, offset) != 1 || ReadUInt16(bytes, offset + 2) != 1)
			{
				throw new FormatException("DNS 响应的问题与本次 A 查询不一致。");
			}
			offset += 4;
			if ((num & 0xF) != 0)
			{
				throw new IOException("指定网卡 DNS 返回错误代码 " + (num & 0xF).ToString(CultureInfo.InvariantCulture) + "。");
			}
			if ((num & 0x200) != 0)
			{
				DnsReply dnsReply = new DnsReply();
				dnsReply.Truncated = true;
				dnsReply.CanonicalName = expectedHost;
				return dnsReply;
			}
			int num2 = ReadUInt16(bytes, 6);
			int num3 = ReadUInt16(bytes, 8);
			int num4 = ReadUInt16(bytes, 10);
			int num5 = num2 + num3 + num4;
			if (num5 > 4096)
			{
				throw new FormatException("DNS 响应记录数量过多。");
			}
			Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			Dictionary<string, List<IPAddress>> dictionary2 = new Dictionary<string, List<IPAddress>>(StringComparer.OrdinalIgnoreCase);
			for (int i = 0; i < num5; i++)
			{
				string key = ReadDnsName(bytes, ref offset);
				Require(bytes, offset, 10);
				int num6 = ReadUInt16(bytes, offset);
				int num7 = ReadUInt16(bytes, offset + 2);
				int num8 = ReadUInt16(bytes, offset + 8);
				offset += 10;
				Require(bytes, offset, num8);
				int num9 = offset + num8;
				if (i < num2 && num7 == 1)
				{
					switch (num6)
					{
					case 1:
					{
						if (num8 != 4)
						{
							throw new FormatException("DNS A 记录长度无效。");
						}
						byte[] array = new byte[4];
						Buffer.BlockCopy(bytes, offset, array, 0, 4);
						IPAddress iPAddress = new IPAddress(array);
						if (IsUnicastIPv4(iPAddress))
						{
							List<IPAddress> value2;
							if (!dictionary2.TryGetValue(key, out value2))
							{
								value2 = new List<IPAddress>();
								dictionary2.Add(key, value2);
							}
							if (!value2.Contains(iPAddress))
							{
								value2.Add(iPAddress);
							}
						}
						break;
					}
					case 5:
					{
						int offset2 = offset;
						string text = ReadDnsName(bytes, ref offset2);
						if (offset2 != num9 || text.Length == 0)
						{
							throw new FormatException("DNS CNAME 记录长度无效。");
						}
						string value;
						if (dictionary.TryGetValue(key, out value) && !string.Equals(value, text, StringComparison.OrdinalIgnoreCase))
						{
							throw new FormatException("DNS 返回冲突的 CNAME 记录。");
						}
						dictionary[key] = text;
						break;
					}
					}
				}
				offset = num9;
			}
			if (offset != bytes.Length)
			{
				throw new FormatException("DNS 响应含无法确认的尾随数据。");
			}
			string text2 = expectedHost;
			HashSet<string> hashSet = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			for (int j = 0; j < 16; j++)
			{
				if (!hashSet.Add(text2))
				{
					throw new FormatException("DNS CNAME 链存在循环。");
				}
				List<IPAddress> value3;
				bool flag = dictionary2.TryGetValue(text2, out value3);
				string value4;
				bool flag2 = dictionary.TryGetValue(text2, out value4);
				if (flag && flag2)
				{
					throw new FormatException("DNS 同一名称同时返回 A 和 CNAME，拒绝歧义结果。");
				}
				if (flag)
				{
					DnsReply dnsReply2 = new DnsReply();
					dnsReply2.CanonicalName = text2;
					dnsReply2.Addresses = value3.ToArray();
					return dnsReply2;
				}
				if (!flag2)
				{
					DnsReply dnsReply3 = new DnsReply();
					dnsReply3.CanonicalName = text2;
					return dnsReply3;
				}
				text2 = value4;
			}
			throw new FormatException("DNS CNAME 链过长。");
		}

		private static string ReadDnsName(byte[] bytes, ref int offset)
		{
			int num = offset;
			int num2 = -1;
			int num3 = 1;
			StringBuilder stringBuilder = new StringBuilder();
			HashSet<int> hashSet = new HashSet<int>();
			for (int i = 0; i < 128; i++)
			{
				Require(bytes, num, 1);
				if (!hashSet.Add(num))
				{
					throw new FormatException("DNS 压缩指针存在循环。");
				}
				int num4 = bytes[num];
				if ((num4 & 0xC0) == 192)
				{
					Require(bytes, num, 2);
					int num5 = ((num4 & 0x3F) << 8) | bytes[num + 1];
					if (num5 >= bytes.Length)
					{
						throw new FormatException("DNS 压缩指针越界。");
					}
					if (num2 < 0)
					{
						num2 = num + 2;
					}
					num = num5;
					continue;
				}
				if ((num4 & 0xC0) != 0)
				{
					throw new FormatException("DNS 名称标签类型无效。");
				}
				num++;
				if (num4 == 0)
				{
					offset = ((num2 < 0) ? num : num2);
					return stringBuilder.ToString();
				}
				Require(bytes, num, num4);
				num3 += num4 + 1;
				if (num3 > 255)
				{
					throw new FormatException("DNS 展开名称过长。");
				}
				if (stringBuilder.Length != 0)
				{
					stringBuilder.Append('.');
				}
				for (int j = 0; j < num4; j++)
				{
					byte b = bytes[num + j];
					if (b <= 32 || b >= 127 || b == 46)
					{
						throw new FormatException("DNS 名称标签含无效字符。");
					}
					stringBuilder.Append((char)b);
				}
				num += num4;
			}
			throw new FormatException("DNS 压缩指针跳转次数过多。");
		}

		private static void Require(byte[] bytes, int offset, int length)
		{
			if (bytes == null || offset < 0 || length < 0 || offset > bytes.Length - length)
			{
				throw new FormatException("DNS 响应数据不完整。");
			}
		}

		private static ushort ReadUInt16(byte[] bytes, int offset)
		{
			Require(bytes, offset, 2);
			return (ushort)((bytes[offset] << 8) | bytes[offset + 1]);
		}

		private static void WriteUInt16(byte[] bytes, int offset, ushort value)
		{
			bytes[offset] = (byte)(value >> 8);
			bytes[offset + 1] = (byte)value;
		}
	}
}
