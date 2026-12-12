using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace OucCampusGuard
{
	public static class WifiHttpTransport
	{
		private sealed class Deadline
		{
			private readonly Stopwatch elapsed;

			private readonly int timeout;

			public CancellationToken Token { get; private set; }

			public int Remaining
			{
				get
				{
					Check();
					return Math.Max(1, timeout - (int)elapsed.ElapsedMilliseconds);
				}
			}

			public Deadline(Stopwatch elapsed, int timeout, CancellationToken token)
			{
				this.elapsed = elapsed;
				this.timeout = timeout;
				Token = token;
			}

			public void Check()
			{
				Token.ThrowIfCancellationRequested();
				if (elapsed.ElapsedMilliseconds >= timeout)
				{
					throw new TimeoutException("网卡请求超时");
				}
			}

			public void Wait(Task task)
			{
				try
				{
					if (!task.Wait(Remaining, Token))
					{
						throw new TimeoutException("网卡请求超时");
					}
					Check();
				}
				catch
				{
					task.ContinueWith(delegate(Task t)
					{
						AggregateException exception = t.Exception;
					}, CancellationToken.None, TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously, TaskScheduler.Default);
					throw;
				}
			}
		}

		private sealed class HttpInput
		{
			private readonly Stream stream;

			private readonly Deadline deadline;

			private readonly int rawLimit;

			private readonly byte[] buffer = new byte[4096];

			private int offset;

			private int buffered;

			private int rawRead;

			public HttpInput(Stream stream, Deadline deadline, int rawLimit)
			{
				this.stream = stream;
				this.deadline = deadline;
				this.rawLimit = rawLimit;
			}

			private bool Fill()
			{
				if (deadline != null)
				{
					deadline.Check();
				}
				int num;
				if (deadline == null)
				{
					num = stream.Read(buffer, 0, buffer.Length);
				}
				else
				{
					Task<int> task = Task<int>.Factory.FromAsync((AsyncCallback callback, object state) => stream.BeginRead(buffer, 0, buffer.Length, callback, state), stream.EndRead, null);
					deadline.Wait(task);
					num = task.Result;
				}
				rawRead += num;
				if (rawRead > rawLimit)
				{
					throw new InvalidDataException("HTTP 响应超过总长度限制");
				}
				offset = 0;
				buffered = num;
				return num != 0;
			}

			public int ReadByte()
			{
				if (offset == buffered && !Fill())
				{
					return -1;
				}
				return buffer[offset++];
			}

			public int Read(byte[] destination, int start, int count)
			{
				if (count == 0)
				{
					return 0;
				}
				if (offset == buffered && !Fill())
				{
					return 0;
				}
				int num = Math.Min(count, buffered - offset);
				Buffer.BlockCopy(buffer, offset, destination, start, num);
				offset += num;
				return num;
			}

			public string ReadLine(int limit, ref int total)
			{
				using (MemoryStream memoryStream = new MemoryStream())
				{
					while (true)
					{
						int num = ReadByte();
						if (num < 0)
						{
							throw new InvalidDataException("HTTP 响应头或分块意外结束");
						}
						total++;
						if (total > limit)
						{
							break;
						}
						switch (num)
						{
						case 13:
							if (ReadByte() != 10)
							{
								throw new InvalidDataException("HTTP 行终止符无效");
							}
							total++;
							if (total > limit)
							{
								throw new InvalidDataException("HTTP 响应头、尾部或分块行超过限制");
							}
							return Encoding.GetEncoding(28591).GetString(memoryStream.ToArray());
						case 0:
						case 10:
							throw new InvalidDataException("HTTP 响应包含非法行字符");
						}
						memoryStream.WriteByte((byte)num);
					}
					throw new InvalidDataException("HTTP 响应头、尾部或分块行超过限制");
				}
			}

			public void CopyExactly(MemoryStream destination, int count, int limit)
			{
				if (destination.Length + count > limit)
				{
					throw new InvalidDataException("HTTP 响应体超过限制");
				}
				byte[] array = new byte[4096];
				while (count > 0)
				{
					int num = Read(array, 0, Math.Min(count, array.Length));
					if (num == 0)
					{
						throw new InvalidDataException("HTTP 响应体意外结束");
					}
					destination.Write(array, 0, num);
					count -= num;
				}
			}
		}

		private const int HeaderLimit = 16384;

		private const int BodyLimit = 131072;

		public static WifiHttpResponse Get(Uri endpoint, string localIPv4, int timeoutMs, int maxBytes, CancellationToken token)
		{
			return Get(endpoint, localIPv4, timeoutMs, maxBytes, token, Guid.Empty);
		}

		public static WifiHttpResponse Get(Uri endpoint, string localIPv4, int timeoutMs, int maxBytes, CancellationToken token, Guid expectedInterfaceId)
		{
			ValidateArguments(endpoint, timeoutMs, maxBytes);
			string text = "DNS";
			Stopwatch stopwatch = Stopwatch.StartNew();
			using (CancellationTokenSource cancellationTokenSource = CancellationTokenSource.CreateLinkedTokenSource(token))
			{
				cancellationTokenSource.CancelAfter(timeoutMs);
				Deadline deadline = new Deadline(stopwatch, timeoutMs, cancellationTokenSource.Token);
				try
				{
					deadline.Check();
					WifiNetworkRoute wifiNetworkRoute = WifiNetworkRoute.ForLocalIPv4(localIPv4);
					if (expectedInterfaceId != Guid.Empty && wifiNetworkRoute.InterfaceId != expectedInterfaceId)
					{
						throw new IOException("所选网卡身份已变化，未使用其他网卡。");
					}
					IPAddress[] array = wifiNetworkRoute.ResolveIPv4(endpoint.IdnHost, deadline.Remaining, cancellationTokenSource.Token);
					deadline.Check();
					if (array == null || array.Length == 0)
					{
						throw new IOException("选定网卡的 DNS 未返回 IPv4 地址");
					}
					text = "TCP";
					Socket socket = Connect(wifiNetworkRoute, array, endpoint.Port, deadline);
					using (socket)
					{
						using (cancellationTokenSource.Token.Register(delegate
						{
							CloseSocket(socket);
						}))
						{
							using (NetworkStream networkStream = new NetworkStream(socket, false))
							{
								Stream connection = networkStream;
								SslStream ssl = null;
								try
								{
									if (endpoint.Scheme == Uri.UriSchemeHttps)
									{
										text = "TLS";
										ssl = new SslStream(networkStream, true);
										Task task = Task.Factory.FromAsync((AsyncCallback callback, object state) => ssl.BeginAuthenticateAsClient(endpoint.IdnHost, null, SslProtocols.Tls12, false, callback, state), ssl.EndAuthenticateAsClient, null);
										deadline.Wait(task);
										connection = ssl;
									}
									text = "HTTP";
									byte[] request = BuildRequest(endpoint);
									Task task2 = Task.Factory.FromAsync((AsyncCallback callback, object state) => connection.BeginWrite(request, 0, request.Length, callback, state), connection.EndWrite, null);
									deadline.Wait(task2);
									HttpInput input = new HttpInput(connection, deadline, RawLimit(maxBytes));
									return ReadResponse(input, maxBytes, deadline);
								}
								finally
								{
									if (ssl != null)
									{
										ssl.Dispose();
									}
								}
							}
						}
					}
				}
				catch (Exception)
				{
					if (token.IsCancellationRequested)
					{
						throw new OperationCanceledException("网卡请求已取消", token);
					}
					if (cancellationTokenSource.IsCancellationRequested || stopwatch.ElapsedMilliseconds >= timeoutMs)
					{
						throw new TimeoutException("选定网卡的请求超时");
					}
					throw new IOException("选定网卡的请求失败（" + text + "）");
				}
			}
		}

		public static WifiHttpResponse ParseResponse(byte[] response, int maxBytes)
		{
			if (response == null)
			{
				throw new ArgumentNullException("response");
			}
			if (maxBytes <= 0 || maxBytes > 131072)
			{
				throw new ArgumentOutOfRangeException("maxBytes");
			}
			if (response.Length > RawLimit(maxBytes))
			{
				throw new InvalidDataException("HTTP 响应超过总长度限制");
			}
			using (MemoryStream stream = new MemoryStream(response, false))
			{
				return ReadResponse(new HttpInput(stream, null, RawLimit(maxBytes)), maxBytes, null);
			}
		}

		private static void ValidateArguments(Uri endpoint, int timeoutMs, int maxBytes)
		{
			if (endpoint == null || !endpoint.IsAbsoluteUri || (endpoint.Scheme != Uri.UriSchemeHttps && endpoint.Scheme != Uri.UriSchemeHttp) || !string.IsNullOrEmpty(endpoint.UserInfo) || string.IsNullOrEmpty(endpoint.IdnHost))
			{
				throw new ArgumentException("请求地址必须是有效的 HTTP 或 HTTPS 地址");
			}
			if (timeoutMs <= 0 || timeoutMs > 8000)
			{
				throw new ArgumentOutOfRangeException("timeoutMs");
			}
			if (maxBytes <= 0 || maxBytes > 131072)
			{
				throw new ArgumentOutOfRangeException("maxBytes");
			}
		}

		private static Socket Connect(WifiNetworkRoute route, IPAddress[] addresses, int port, Deadline deadline)
		{
			foreach (IPAddress address in addresses)
			{
				deadline.Check();
				if (address == null || address.AddressFamily != AddressFamily.InterNetwork)
				{
					continue;
				}
				WifiNetworkRoute wifiNetworkRoute = WifiNetworkRoute.ForLocalIPv4(route.LocalAddress.ToString());
				if (wifiNetworkRoute.InterfaceIndex != route.InterfaceIndex || wifiNetworkRoute.InterfaceId != route.InterfaceId)
				{
					throw new IOException("网卡已变化");
				}
				Socket socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
				CancellationTokenRegistration cancellationTokenRegistration = deadline.Token.Register(delegate
				{
					CloseSocket(socket);
				});
				try
				{
					socket.SetSocketOption(SocketOptionLevel.IP, (SocketOptionName)31, IPAddress.HostToNetworkOrder(route.InterfaceIndex));
					if ((int)socket.GetSocketOption(SocketOptionLevel.IP, (SocketOptionName)31) != route.InterfaceIndex)
					{
						throw new IOException("无法确认选定网卡 接口绑定");
					}
					socket.Bind(new IPEndPoint(route.LocalAddress, 0));
					Task task = Task.Factory.FromAsync((AsyncCallback callback, object state) => socket.BeginConnect(new IPEndPoint(address, port), callback, state), socket.EndConnect, null);
					deadline.Wait(task);
					return socket;
				}
				catch
				{
					CloseSocket(socket);
					deadline.Check();
				}
				finally
				{
					cancellationTokenRegistration.Dispose();
				}
			}
			throw new IOException("无法通过选定网卡 建立连接");
		}

		private static byte[] BuildRequest(Uri endpoint)
		{
			string text = endpoint.GetComponents(UriComponents.PathAndQuery, UriFormat.UriEscaped);
			if (text.Length == 0 || text[0] != '/')
			{
				text = "/" + text;
			}
			string text2 = endpoint.IdnHost;
			if (!endpoint.IsDefaultPort)
			{
				text2 = text2 + ":" + endpoint.Port.ToString(CultureInfo.InvariantCulture);
			}
			string text3 = "GET " + text + " HTTP/1.1\r\nHost: " + text2 + "\r\nUser-Agent: OUC-CampusGuard/1.0\r\nAccept: */*\r\nAccept-Encoding: gzip, deflate\r\nCache-Control: no-cache, no-store\r\nPragma: no-cache\r\nConnection: close\r\n\r\n";
			if (text3.Length > 16384)
			{
				throw new InvalidDataException("HTTP 请求头超过长度限制");
			}
			return Encoding.ASCII.GetBytes(text3);
		}

		private static WifiHttpResponse ReadResponse(HttpInput input, int maxBytes, Deadline deadline)
		{
			int total = 0;
			string text = input.ReadLine(16384, ref total);
			if (text.Length < 12 || (!text.StartsWith("HTTP/1.1 ", StringComparison.Ordinal) && !text.StartsWith("HTTP/1.0 ", StringComparison.Ordinal)) || text.Substring(9, 3) != "200" || (text.Length > 12 && text[12] != ' '))
			{
				throw new InvalidDataException("HTTP 服务器未返回 200；不跟随重定向");
			}
			Dictionary<string, string> dictionary = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
			while (true)
			{
				string text2 = input.ReadLine(16384, ref total);
				if (text2.Length == 0)
				{
					break;
				}
				string name;
				string value;
				ParseHeader(text2, out name, out value);
				if (dictionary.ContainsKey(name))
				{
					if (name.Equals("Content-Length", StringComparison.OrdinalIgnoreCase) || name.Equals("Transfer-Encoding", StringComparison.OrdinalIgnoreCase) || name.Equals("Content-Encoding", StringComparison.OrdinalIgnoreCase) || name.Equals("Content-Type", StringComparison.OrdinalIgnoreCase))
					{
						throw new InvalidDataException("HTTP 响应包含重复的关键响应头");
					}
				}
				else
				{
					dictionary.Add(name, value);
				}
			}
			string value2;
			bool flag = dictionary.TryGetValue("Transfer-Encoding", out value2);
			string value3;
			bool flag2 = dictionary.TryGetValue("Content-Length", out value3);
			if (flag && flag2)
			{
				throw new InvalidDataException("HTTP 响应长度存在歧义");
			}
			if (flag && !value2.Equals("chunked", StringComparison.OrdinalIgnoreCase))
			{
				throw new InvalidDataException("不支持此 HTTP 传输编码");
			}
			int num = maxBytes * 2 + 4096;
			byte[] array2;
			using (MemoryStream memoryStream = new MemoryStream())
			{
				if (flag)
				{
					ReadChunks(input, memoryStream, num);
				}
				else if (flag2)
				{
					long result;
					if (!long.TryParse(value3, NumberStyles.None, CultureInfo.InvariantCulture, out result) || result < 0 || result > num)
					{
						throw new InvalidDataException("HTTP 响应长度无效或超限");
					}
					input.CopyExactly(memoryStream, (int)result, num);
				}
				else
				{
					byte[] array = new byte[4096];
					int num2;
					while ((num2 = input.Read(array, 0, array.Length)) > 0)
					{
						if (memoryStream.Length + num2 > num)
						{
							throw new InvalidDataException("HTTP 响应体超过限制");
						}
						memoryStream.Write(array, 0, num2);
					}
				}
				array2 = memoryStream.ToArray();
			}
			string value4;
			if (dictionary.TryGetValue("Content-Encoding", out value4))
			{
				string[] array3 = value4.Split(',');
				if (array3.Length > 2)
				{
					throw new InvalidDataException("HTTP 压缩层数超限");
				}
				for (int num3 = array3.Length - 1; num3 >= 0; num3--)
				{
					array2 = DecodeBody(array2, array3[num3].Trim(), maxBytes, deadline);
				}
			}
			if (array2.Length > maxBytes)
			{
				throw new InvalidDataException("HTTP 解压后的响应体超过限制");
			}
			if (deadline != null)
			{
				deadline.Check();
			}
			string value5;
			dictionary.TryGetValue("Content-Type", out value5);
			WifiHttpResponse wifiHttpResponse = new WifiHttpResponse();
			wifiHttpResponse.Body = array2;
			wifiHttpResponse.ContentType = value5 ?? "";
			return wifiHttpResponse;
		}

		private static void ReadChunks(HttpInput input, MemoryStream body, int limit)
		{
			do
			{
				int total = 0;
				string text = input.ReadLine(1024, ref total);
				int num = text.IndexOf(';');
				string text2 = ((num < 0) ? text : text.Substring(0, num));
				if (text2.Length == 0 || text2.Length > 8)
				{
					throw new InvalidDataException("HTTP 分块长度无效");
				}
				for (int i = 0; i < text2.Length; i++)
				{
					if (!IsHex(text2[i]))
					{
						throw new InvalidDataException("HTTP 分块长度无效");
					}
				}
				uint result;
				if (!uint.TryParse(text2, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out result) || result > limit || body.Length + result > limit)
				{
					throw new InvalidDataException("HTTP 分块长度超限");
				}
				if (result == 0)
				{
					int total2 = 0;
					string name;
					do
					{
						string text3 = input.ReadLine(16384, ref total2);
						if (text3.Length == 0)
						{
							return;
						}
						string value;
						ParseHeader(text3, out name, out value);
					}
					while (!name.Equals("Content-Length", StringComparison.OrdinalIgnoreCase) && !name.Equals("Transfer-Encoding", StringComparison.OrdinalIgnoreCase) && !name.Equals("Content-Encoding", StringComparison.OrdinalIgnoreCase));
					throw new InvalidDataException("HTTP 尾部包含非法长度或编码字段");
				}
				input.CopyExactly(body, (int)result, limit);
			}
			while (input.ReadByte() == 13 && input.ReadByte() == 10);
			throw new InvalidDataException("HTTP 分块终止符无效");
		}

		private static byte[] DecodeBody(byte[] encoded, string encoding, int maxBytes, Deadline deadline)
		{
			if (encoding.Equals("identity", StringComparison.OrdinalIgnoreCase))
			{
				return encoded;
			}
			bool flag = encoding.Equals("gzip", StringComparison.OrdinalIgnoreCase);
			bool flag2 = encoding.Equals("deflate", StringComparison.OrdinalIgnoreCase);
			if (!flag && !flag2)
			{
				throw new InvalidDataException("不支持此 HTTP 内容编码");
			}
			if (flag && (encoded.Length < 18 || encoded[0] != 31 || encoded[1] != 139 || encoded[2] != 8 || (encoded[3] & 0xE0) != 0))
			{
				throw new InvalidDataException("HTTP gzip 压缩头无效");
			}
			bool flag3 = flag2 && encoded.Length >= 2 && (encoded[0] & 0xF) == 8 && ((encoded[0] << 8) + encoded[1]) % 31 == 0;
			if (flag3 && (encoded.Length < 6 || (encoded[1] & 0x20) != 0))
			{
				throw new InvalidDataException("HTTP deflate 字典或压缩头不受支持");
			}
			int index = (flag3 ? 2 : 0);
			int count = (flag3 ? (encoded.Length - 6) : encoded.Length);
			using (MemoryStream stream = new MemoryStream(encoded, index, count, false))
			{
				using (Stream stream2 = (flag ? ((Stream)new GZipStream(stream, CompressionMode.Decompress)) : ((Stream)new DeflateStream(stream, CompressionMode.Decompress))))
				{
					using (MemoryStream memoryStream = new MemoryStream())
					{
						byte[] array = new byte[4096];
						int num;
						while ((num = stream2.Read(array, 0, array.Length)) > 0)
						{
							if (deadline != null)
							{
								deadline.Check();
							}
							if (memoryStream.Length + num > maxBytes)
							{
								throw new InvalidDataException("HTTP 解压后的响应体超过限制");
							}
							memoryStream.Write(array, 0, num);
						}
						byte[] array2 = memoryStream.ToArray();
						if (flag)
						{
							uint num2 = LittleEndianUInt32(encoded, encoded.Length - 8);
							uint num3 = LittleEndianUInt32(encoded, encoded.Length - 4);
							uint num4 = uint.MaxValue;
							for (int i = 0; i < array2.Length; i++)
							{
								num4 ^= array2[i];
								for (int j = 0; j < 8; j++)
								{
									num4 = (((num4 & 1) != 0) ? ((num4 >> 1) ^ 0xEDB88320u) : (num4 >> 1));
								}
							}
							if (num3 != array2.Length || num2 != (num4 ^ 0xFFFFFFFFu))
							{
								throw new InvalidDataException("HTTP gzip 校验失败");
							}
						}
						if (flag3)
						{
							uint num5 = (uint)((encoded[encoded.Length - 4] << 24) | (encoded[encoded.Length - 3] << 16) | (encoded[encoded.Length - 2] << 8) | encoded[encoded.Length - 1]);
							uint num6 = 1u;
							uint num7 = 0u;
							for (int k = 0; k < array2.Length; k++)
							{
								num6 = (num6 + array2[k]) % 65521;
								num7 = (num7 + num6) % 65521;
							}
							if (num5 != ((num7 << 16) | num6))
							{
								throw new InvalidDataException("HTTP deflate 校验失败");
							}
						}
						return array2;
					}
				}
			}
		}

		private static void ParseHeader(string line, out string name, out string value)
		{
			int num = line.IndexOf(':');
			if (num <= 0)
			{
				throw new InvalidDataException("HTTP 响应头格式错误");
			}
			name = line.Substring(0, num);
			for (int i = 0; i < name.Length; i++)
			{
				char c = name[i];
				if ((c < 'A' || c > 'Z') && (c < 'a' || c > 'z') && (c < '0' || c > '9') && "!#$%&'*+-.^_`|~".IndexOf(c) < 0)
				{
					throw new InvalidDataException("HTTP 响应头名称无效");
				}
			}
			value = line.Substring(num + 1).Trim(' ', '\t');
			for (int j = 0; j < value.Length; j++)
			{
				if ((value[j] < ' ' && value[j] != '\t') || value[j] == '\u007f')
				{
					throw new InvalidDataException("HTTP 响应头包含非法字符");
				}
			}
		}

		private static bool IsHex(char c)
		{
			if ((c < '0' || c > '9') && (c < 'A' || c > 'F'))
			{
				if (c >= 'a')
				{
					return c <= 'f';
				}
				return false;
			}
			return true;
		}

		private static uint LittleEndianUInt32(byte[] bytes, int offset)
		{
			return (uint)(bytes[offset] | (bytes[offset + 1] << 8) | (bytes[offset + 2] << 16) | (bytes[offset + 3] << 24));
		}

		private static int RawLimit(int maxBytes)
		{
			return maxBytes * 2 + 49152 + 4096;
		}

		private static void CloseSocket(Socket socket)
		{
			try
			{
				socket.Close();
			}
			catch (ObjectDisposedException)
			{
			}
		}
	}
}
