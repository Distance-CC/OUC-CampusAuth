using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Cache;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace IscsNas
{
	internal static class InternetConnectivityProbe
	{
		private sealed class ProbeOperation
		{
			internal readonly TaskCompletionSource<InternetConnectivityResult> Completion = new TaskCompletionSource<InternetConnectivityResult>();

			private readonly object sync = new object();

			private readonly CancellationToken token;

			private readonly InternetProbeDependencies dependencies;

			private readonly Stopwatch clock = Stopwatch.StartNew();

			private IInternetProbeRequest request;

			private bool stopped;

			private bool workerFinished;

			private bool abortPending;

			private bool countryPending;

			private bool countryExpired;

			internal ProbeOperation(CancellationToken token, InternetProbeDependencies dependencies)
			{
				this.token = token;
				this.dependencies = dependencies;
			}

			internal void Start()
			{
				Task.Factory.StartNew(Run, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
			}

			private int Remaining()
			{
				lock (sync)
				{
					if (stopped)
					{
						throw new OperationCanceledException();
					}
				}
				token.ThrowIfCancellationRequested();
				int num = dependencies.TimeoutMilliseconds - (int)Math.Min(2147483647L, clock.ElapsedMilliseconds);
				if (num <= 0)
				{
					throw new TimeoutException();
				}
				return num;
			}

			private void Run()
			{
				InternetConnectivityResult result;
				try
				{
					result = RunCore();
				}
				catch (OperationCanceledException)
				{
					result = Unconfirmed("已取消外网检测。");
				}
				catch (TimeoutException)
				{
					result = Unconfirmed("本次外网检测超时，暂未确认连接；不代表电脑一定断网。");
				}
				catch
				{
					result = Unconfirmed("本次未能确认外网连接，请稍后重试。");
				}
				lock (sync)
				{
					workerFinished = true;
					ReleaseIfFinished();
				}
				Completion.TrySetResult(result);
			}

			private InternetConnectivityResult RunCore()
			{
				Remaining();
				string text = dependencies.Fingerprint();
				if (string.IsNullOrEmpty(text))
				{
					throw new IOException("Network snapshot unavailable.");
				}
				Remaining();
				InternetConnectivityResult internetConnectivityResult = Unconfirmed("本次未能确认外网连接，服务或代理也可能暂时不可用。");
				InternetProbeResponse internetProbeResponse = Fetch(PublicIpEndpoint);
				string normalized;
				if (ValidResponse(internetProbeResponse) && TryPublicIp(internetProbeResponse.Body, out normalized))
				{
					internetConnectivityResult.Reachable = true;
					internetConnectivityResult.PublicIp = normalized;
					internetConnectivityResult.Detail = "已通过当前系统出口访问外网。";
				}
				else
				{
					Remaining();
					internetProbeResponse = Fetch(ConnectivityEndpoint);
					if (ValidResponse(internetProbeResponse) && Text(internetProbeResponse.Body) == "Microsoft Connect Test")
					{
						internetConnectivityResult.Reachable = true;
						internetConnectivityResult.Detail = "外网可访问，公网 IP 暂未取得。";
					}
				}
				if (internetConnectivityResult.Reachable && internetConnectivityResult.PublicIp.Length != 0)
				{
					EnrichCountry(internetConnectivityResult);
				}
				Remaining();
				string text2 = dependencies.Fingerprint();
				Remaining();
				if (string.IsNullOrEmpty(text2))
				{
					return Unconfirmed("无法复核当前网络状态，本次检测结果未采用。");
				}
				if (!string.Equals(text, text2, StringComparison.Ordinal))
				{
					InternetConnectivityResult internetConnectivityResult2 = new InternetConnectivityResult();
					internetConnectivityResult2.NetworkChanged = true;
					internetConnectivityResult2.Detail = "检测期间网络或系统代理已变化，请重新检测。";
					internetConnectivityResult2.CheckedAt = internetConnectivityResult.CheckedAt;
					return internetConnectivityResult2;
				}
				return internetConnectivityResult;
			}

			private void EnrichCountry(InternetConnectivityResult result)
			{
				if (dependencies.CountryCache == null)
				{
					return;
				}
				DateTime now = dependencies.UtcNow();
				string name;
				string code;
				if (dependencies.CountryCache.TryGet(result.PublicIp, now, out name, out code))
				{
					result.CountryName = name;
					result.CountryCode = code;
					return;
				}
				int num = Remaining() - 500;
				if (num <= 0)
				{
					return;
				}
				int budget = Math.Max(1, Math.Min(dependencies.CountryTimeoutMilliseconds, num));
				TaskCompletionSource<InternetProbeResponse> done = new TaskCompletionSource<InternetProbeResponse>();
				lock (sync)
				{
					countryPending = true;
				}
				try
				{
					Task.Factory.StartNew(delegate
					{
						InternetProbeResponse result2 = null;
						try
						{
							result2 = Fetch(CountryEndpoint(result.PublicIp), budget, true);
						}
						catch
						{
						}
						finally
						{
							lock (sync)
							{
								countryPending = false;
								ReleaseIfFinished();
							}
							done.TrySetResult(result2);
						}
					}, CancellationToken.None, TaskCreationOptions.LongRunning, TaskScheduler.Default);
				}
				catch
				{
					lock (sync)
					{
						countryPending = false;
						return;
					}
				}
				bool flag;
				try
				{
					flag = done.Task.Wait(budget, token);
				}
				catch (OperationCanceledException)
				{
					Stop();
					throw;
				}
				InternetProbeResponse internetProbeResponse = (flag ? done.Task.Result : null);
				if (!flag)
				{
					lock (sync)
					{
						countryExpired = true;
						AbortActive();
					}
				}
				now = dependencies.UtcNow();
				if (TryCountry(internetProbeResponse, result.PublicIp, out name, out code))
				{
					result.CountryName = name;
					result.CountryCode = code;
					dependencies.CountryCache.Store(result.PublicIp, name, code, now.AddHours(6.0));
					return;
				}
				dependencies.CountryCache.Store(result.PublicIp, "", "", now.AddMinutes(5.0));
				if (internetProbeResponse != null && internetProbeResponse.StatusCode == 429)
				{
					dependencies.CountryCache.Backoff(now.AddSeconds((internetProbeResponse.RetryAfterSeconds > 0) ? Math.Min(86400, Math.Max(60, internetProbeResponse.RetryAfterSeconds)) : 86400));
				}
			}

			private InternetProbeResponse Fetch(Uri endpoint)
			{
				return Fetch(endpoint, 4500, false);
			}

			private InternetProbeResponse Fetch(Uri endpoint, int limit, bool country)
			{
				IInternetProbeRequest internetProbeRequest = null;
				try
				{
					int arg = Math.Min(limit, Remaining());
					internetProbeRequest = dependencies.CreateRequest(endpoint, arg);
					Remaining();
					lock (sync)
					{
						if (stopped || (country && countryExpired))
						{
							throw new OperationCanceledException();
						}
						request = internetProbeRequest;
					}
					return internetProbeRequest.Read();
				}
				catch (OperationCanceledException)
				{
					throw;
				}
				catch
				{
					Remaining();
					return null;
				}
				finally
				{
					lock (sync)
					{
						request = null;
					}
					if (internetProbeRequest != null)
					{
						internetProbeRequest.Dispose();
					}
				}
			}

			internal void Stop()
			{
				lock (sync)
				{
					if (!stopped)
					{
						stopped = true;
						AbortActive();
						ReleaseIfFinished();
					}
				}
			}

			private void AbortActive()
			{
				IInternetProbeRequest current = request;
				if (current == null || abortPending)
				{
					return;
				}
				abortPending = true;
				ThreadPool.QueueUserWorkItem(delegate
				{
					try
					{
						current.Abort();
					}
					catch
					{
					}
					finally
					{
						lock (sync)
						{
							abortPending = false;
							ReleaseIfFinished();
						}
					}
				});
			}

			private void ReleaseIfFinished()
			{
				if (workerFinished && !countryPending && !abortPending)
				{
					ReleaseOperation(this, dependencies.OperationKey);
				}
			}
		}

		private sealed class SystemProbeRequest : IInternetProbeRequest, IDisposable
		{
			private readonly HttpWebRequest request;

			internal SystemProbeRequest(Uri endpoint, int timeout)
			{
				request = CreateSystemRequest(endpoint, timeout);
			}

			public InternetProbeResponse Read()
			{
				try
				{
					using (HttpWebResponse httpWebResponse = (HttpWebResponse)request.GetResponse())
					{
						if (httpWebResponse.StatusCode != HttpStatusCode.OK || httpWebResponse.ResponseUri != request.RequestUri)
						{
							InternetProbeResponse internetProbeResponse = new InternetProbeResponse();
							internetProbeResponse.StatusCode = (int)httpWebResponse.StatusCode;
							internetProbeResponse.RetryAfterSeconds = RetryAfter(httpWebResponse);
							return internetProbeResponse;
						}
						using (Stream stream = httpWebResponse.GetResponseStream())
						{
							InternetProbeResponse internetProbeResponse2 = new InternetProbeResponse();
							internetProbeResponse2.StatusCode = 200;
							internetProbeResponse2.Body = ReadBoundedBody(stream, httpWebResponse.ContentLength);
							return internetProbeResponse2;
						}
					}
				}
				catch (WebException ex)
				{
					HttpWebResponse httpWebResponse2 = ex.Response as HttpWebResponse;
					if (httpWebResponse2 != null)
					{
						using (httpWebResponse2)
						{
							InternetProbeResponse internetProbeResponse3 = new InternetProbeResponse();
							internetProbeResponse3.StatusCode = (int)httpWebResponse2.StatusCode;
							internetProbeResponse3.RetryAfterSeconds = RetryAfter(httpWebResponse2);
							return internetProbeResponse3;
						}
					}
					if (ex.Response != null)
					{
						ex.Response.Close();
					}
					throw;
				}
			}

			public void Abort()
			{
				request.Abort();
			}

			public void Dispose()
			{
				request.Abort();
			}

			private static int RetryAfter(HttpWebResponse response)
			{
				int result;
				if (int.TryParse(response.Headers["Retry-After"], NumberStyles.None, CultureInfo.InvariantCulture, out result) && result > 0)
				{
					return result;
				}
				return 0;
			}
		}

		[StructLayout(LayoutKind.Explicit, Size = 104)]
		internal struct RouteRow
		{
			[FieldOffset(0)]
			internal ulong InterfaceLuid;

			[FieldOffset(8)]
			internal uint InterfaceIndex;

			[FieldOffset(12)]
			internal SocketAddress Prefix;

			[FieldOffset(40)]
			internal byte PrefixLength;

			[FieldOffset(44)]
			internal SocketAddress NextHop;

			[FieldOffset(84)]
			internal uint Metric;

			[FieldOffset(88)]
			internal uint Protocol;
		}

		[StructLayout(LayoutKind.Explicit, Size = 28)]
		internal struct SocketAddress
		{
			[FieldOffset(0)]
			internal ushort Family;

			[FieldOffset(4)]
			internal uint Ipv4OrFlow;

			[FieldOffset(8)]
			internal uint Part1;

			[FieldOffset(12)]
			internal uint Part2;

			[FieldOffset(16)]
			internal uint Part3;

			[FieldOffset(20)]
			internal uint Part4;

			[FieldOffset(24)]
			internal uint Scope;

			public override string ToString()
			{
				if (Family == 2)
				{
					return new IPAddress(BitConverter.GetBytes(Ipv4OrFlow)).ToString();
				}
				if (Family != 23)
				{
					throw new IOException("Unexpected route address family.");
				}
				byte[] array = new byte[16];
				Buffer.BlockCopy(BitConverter.GetBytes(Part1), 0, array, 0, 4);
				Buffer.BlockCopy(BitConverter.GetBytes(Part2), 0, array, 4, 4);
				Buffer.BlockCopy(BitConverter.GetBytes(Part3), 0, array, 8, 4);
				Buffer.BlockCopy(BitConverter.GetBytes(Part4), 0, array, 12, 4);
				return new IPAddress(array, Scope).ToString();
			}
		}

		[StructLayout(LayoutKind.Explicit, Size = 168)]
		internal struct IpInterfaceRow
		{
			[FieldOffset(0)]
			internal ushort Family;

			[FieldOffset(8)]
			internal ulong InterfaceLuid;

			[FieldOffset(16)]
			internal uint InterfaceIndex;

			[FieldOffset(44)]
			internal byte UseAutomaticMetric;

			[FieldOffset(148)]
			internal uint Metric;

			[FieldOffset(156)]
			internal byte Connected;

			[FieldOffset(166)]
			internal byte DisableDefaultRoutes;
		}

		internal struct IeProxyConfig
		{
			internal int AutoDetect;

			internal IntPtr AutoConfigUrl;

			internal IntPtr Proxy;

			internal IntPtr Bypass;
		}

		internal static readonly Uri PublicIpEndpoint = new Uri("https://api64.ipify.org/");

		internal static readonly Uri ConnectivityEndpoint = new Uri("https://www.msftconnecttest.com/connecttest.txt");

		private static readonly object Gate = new object();

		private static readonly InternetCountryCache CountryCache = new InternetCountryCache();

		private static ProbeOperation active;

		private static readonly Dictionary<string, ProbeOperation> InterfaceOperations = new Dictionary<string, ProbeOperation>(StringComparer.Ordinal);

		internal static InternetConnectivityResult Check(CancellationToken cancellationToken)
		{
			return Check(cancellationToken, new InternetProbeDependencies
			{
				Fingerprint = ReadSystemFingerprint,
				CountryCache = CountryCache,
				CreateRequest = (Uri endpoint, int timeout) => new SystemProbeRequest(endpoint, timeout)
			});
		}

		internal static InternetConnectivityResult Check(CancellationToken token, InternetProbeDependencies dependencies)
		{
			if (token.IsCancellationRequested)
			{
				return Unconfirmed("已取消外网检测。");
			}
			ProbeOperation probeOperation;
			lock (Gate)
			{
				bool flag = !string.IsNullOrEmpty(dependencies.OperationKey);
				bool num;
				if (!flag)
				{
					num = active != null;
				}
				else
				{
					if (InterfaceOperations.ContainsKey(dependencies.OperationKey))
					{
						goto IL_006b;
					}
					num = InterfaceOperations.Count >= 8;
				}
				if (num)
				{
					goto IL_006b;
				}
				probeOperation = new ProbeOperation(token, dependencies);
				if (flag)
				{
					InterfaceOperations.Add(dependencies.OperationKey, probeOperation);
				}
				else
				{
					active = probeOperation;
				}
				goto end_IL_0016;
				IL_006b:
				return Unconfirmed("上次外网检测仍在结束中，请稍后重试。");
				end_IL_0016:;
			}
			try
			{
				probeOperation.Start();
			}
			catch
			{
				ReleaseOperation(probeOperation, dependencies.OperationKey);
				return Unconfirmed("暂时无法启动外网检测，请稍后重试。");
			}
			try
			{
				if (probeOperation.Completion.Task.Wait(dependencies.TimeoutMilliseconds, token) && !token.IsCancellationRequested)
				{
					return probeOperation.Completion.Task.Result;
				}
			}
			catch (OperationCanceledException)
			{
			}
			probeOperation.Stop();
			return Unconfirmed(token.IsCancellationRequested ? "已取消外网检测。" : "本次外网检测超时，暂未确认连接；不代表电脑一定断网。");
		}

		private static InternetConnectivityResult Unconfirmed(string detail)
		{
			InternetConnectivityResult internetConnectivityResult = new InternetConnectivityResult();
			internetConnectivityResult.Detail = detail;
			internetConnectivityResult.CheckedAt = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
			return internetConnectivityResult;
		}

		private static void ReleaseOperation(ProbeOperation operation, string key)
		{
			lock (Gate)
			{
				ProbeOperation value;
				if (string.IsNullOrEmpty(key))
				{
					if (active == operation)
					{
						active = null;
					}
				}
				else if (InterfaceOperations.TryGetValue(key, out value) && object.ReferenceEquals(value, operation))
				{
					InterfaceOperations.Remove(key);
				}
			}
		}

		private static bool ValidResponse(InternetProbeResponse response)
		{
			if (response != null && response.StatusCode == 200 && response.Body != null && response.Body.Length > 0)
			{
				return response.Body.Length < 512;
			}
			return false;
		}

		internal static Uri CountryEndpoint(string publicIp)
		{
			string normalized;
			if (!TryPublicIp(Encoding.ASCII.GetBytes(publicIp ?? ""), out normalized))
			{
				throw new ArgumentException("Invalid public IP.");
			}
			return new Uri("https://ipwho.is/" + normalized + "?fields=success,ip,country,country_code&lang=zh-CN");
		}

		private static bool IsCountryEndpoint(Uri endpoint)
		{
			if (endpoint == null || endpoint.Scheme != "https" || endpoint.Host != "ipwho.is" || endpoint.Port != 443 || endpoint.UserInfo.Length != 0 || endpoint.Fragment.Length != 0)
			{
				return false;
			}
			try
			{
				return endpoint == CountryEndpoint(Uri.UnescapeDataString(endpoint.AbsolutePath.TrimStart('/')));
			}
			catch
			{
				return false;
			}
		}

		internal static bool TryCountry(InternetProbeResponse response, string expectedIp, out string name, out string code)
		{
			name = (code = "");
			if (!ValidResponse(response))
			{
				return false;
			}
			try
			{
				JavaScriptSerializer javaScriptSerializer = new JavaScriptSerializer();
				javaScriptSerializer.MaxJsonLength = 512;
				javaScriptSerializer.RecursionLimit = 4;
				JavaScriptSerializer javaScriptSerializer2 = javaScriptSerializer;
				Dictionary<string, object> dictionary = javaScriptSerializer2.DeserializeObject(new UTF8Encoding(false, true).GetString(response.Body)) as Dictionary<string, object>;
				object value;
				object value2;
				object value3;
				object value4;
				if (dictionary == null || !dictionary.TryGetValue("success", out value) || !(value is bool) || !(bool)value || !dictionary.TryGetValue("ip", out value2) || !(value2 is string) || !dictionary.TryGetValue("country", out value3) || !(value3 is string) || !dictionary.TryGetValue("country_code", out value4) || !(value4 is string))
				{
					return false;
				}
				string normalized;
				if (!TryPublicIp(Encoding.ASCII.GetBytes((string)value2), out normalized) || normalized != expectedIp)
				{
					return false;
				}
				string text = ((string)value3).Trim();
				string text2 = (string)value4;
				if (text.Length == 0 || text.Length > 80 || text2.Length != 2 || text2[0] < 'A' || text2[0] > 'Z' || text2[1] < 'A' || text2[1] > 'Z')
				{
					return false;
				}
				string text3 = text;
				foreach (char c in text3)
				{
					if (!char.IsLetter(c) && c != ' ' && c != '-' && c != '\'' && c != '.' && c != ',' && c != '(' && c != ')' && c != '&')
					{
						return false;
					}
				}
				name = text;
				code = text2;
				return true;
			}
			catch
			{
				return false;
			}
		}

		private static string Text(byte[] bytes)
		{
			if (bytes == null || bytes.Length == 0 || bytes.Length >= 512)
			{
				return "";
			}
			for (int i = 0; i < bytes.Length; i++)
			{
				switch (bytes[i])
				{
				case 9:
				case 10:
				case 13:
				case 32:
				case 33:
				case 34:
				case 35:
				case 36:
				case 37:
				case 38:
				case 39:
				case 40:
				case 41:
				case 42:
				case 43:
				case 44:
				case 45:
				case 46:
				case 47:
				case 48:
				case 49:
				case 50:
				case 51:
				case 52:
				case 53:
				case 54:
				case 55:
				case 56:
				case 57:
				case 58:
				case 59:
				case 60:
				case 61:
				case 62:
				case 63:
				case 64:
				case 65:
				case 66:
				case 67:
				case 68:
				case 69:
				case 70:
				case 71:
				case 72:
				case 73:
				case 74:
				case 75:
				case 76:
				case 77:
				case 78:
				case 79:
				case 80:
				case 81:
				case 82:
				case 83:
				case 84:
				case 85:
				case 86:
				case 87:
				case 88:
				case 89:
				case 90:
				case 91:
				case 92:
				case 93:
				case 94:
				case 95:
				case 96:
				case 97:
				case 98:
				case 99:
				case 100:
				case 101:
				case 102:
				case 103:
				case 104:
				case 105:
				case 106:
				case 107:
				case 108:
				case 109:
				case 110:
				case 111:
				case 112:
				case 113:
				case 114:
				case 115:
				case 116:
				case 117:
				case 118:
				case 119:
				case 120:
				case 121:
				case 122:
				case 123:
				case 124:
				case 125:
				case 126:
				case 127:
					continue;
				}
				return "";
			}
			return Encoding.ASCII.GetString(bytes).Trim(' ', '\t', '\r', '\n');
		}

		internal static bool TryPublicIp(byte[] body, out string normalized)
		{
			normalized = "";
			string text = Text(body);
			if (text.Length == 0 || text.Length > 45)
			{
				return false;
			}
			IPAddress address;
			if (!IPAddress.TryParse(text, out address))
			{
				return false;
			}
			byte[] addressBytes = address.GetAddressBytes();
			if (address.AddressFamily == AddressFamily.InterNetwork)
			{
				if (address.ToString() != text || text.Split('.').Length != 4)
				{
					return false;
				}
				if (addressBytes[0] == 0 || addressBytes[0] == 10 || addressBytes[0] == 127 || addressBytes[0] >= 224 || (addressBytes[0] == 100 && addressBytes[1] >= 64 && addressBytes[1] <= 127) || (addressBytes[0] == 169 && addressBytes[1] == 254) || (addressBytes[0] == 172 && addressBytes[1] >= 16 && addressBytes[1] <= 31) || (addressBytes[0] == 192 && (addressBytes[1] == 168 || (addressBytes[1] == 0 && (addressBytes[2] == 0 || addressBytes[2] == 2)) || (addressBytes[1] == 88 && addressBytes[2] == 99))) || (addressBytes[0] == 198 && (addressBytes[1] == 18 || addressBytes[1] == 19 || (addressBytes[1] == 51 && addressBytes[2] == 100))) || (addressBytes[0] == 203 && addressBytes[1] == 0 && addressBytes[2] == 113))
				{
					return false;
				}
			}
			else
			{
				if (address.AddressFamily != AddressFamily.InterNetworkV6)
				{
					return false;
				}
				string text2 = text;
				foreach (char c in text2)
				{
					if ((c < '0' || c > '9') && (c < 'a' || c > 'f') && (c < 'A' || c > 'F') && c != ':')
					{
						return false;
					}
				}
				if ((addressBytes[0] & 0xE0) != 32 || (addressBytes[0] == 32 && addressBytes[1] == 1 && addressBytes[2] <= 1) || (addressBytes[0] == 32 && addressBytes[1] == 1 && addressBytes[2] == 13 && addressBytes[3] == 184) || (addressBytes[0] == 32 && addressBytes[1] == 2) || (addressBytes[0] == 63 && addressBytes[1] == byte.MaxValue && (addressBytes[2] & 0xF0) == 0))
				{
					return false;
				}
			}
			normalized = address.ToString();
			return true;
		}

		internal static HttpWebRequest CreateSystemRequest(Uri endpoint, int timeout)
		{
			if (endpoint != PublicIpEndpoint && endpoint != ConnectivityEndpoint && !IsCountryEndpoint(endpoint))
			{
				throw new ArgumentException("Unsupported endpoint.");
			}
			ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
			HttpWebRequest httpWebRequest = (HttpWebRequest)WebRequest.Create(endpoint);
			httpWebRequest.Method = "GET";
			httpWebRequest.AllowAutoRedirect = false;
			httpWebRequest.UseDefaultCredentials = false;
			httpWebRequest.Credentials = null;
			httpWebRequest.PreAuthenticate = false;
			httpWebRequest.CookieContainer = null;
			httpWebRequest.Proxy = WebRequest.GetSystemWebProxy();
			httpWebRequest.Proxy.Credentials = null;
			httpWebRequest.CachePolicy = new RequestCachePolicy(RequestCacheLevel.NoCacheNoStore);
			httpWebRequest.KeepAlive = false;
			httpWebRequest.AutomaticDecompression = DecompressionMethods.None;
			httpWebRequest.Timeout = Math.Max(1, timeout);
			httpWebRequest.ReadWriteTimeout = Math.Max(1, timeout);
			httpWebRequest.MaximumResponseHeadersLength = 8;
			httpWebRequest.Accept = (IsCountryEndpoint(endpoint) ? "application/json" : "text/plain");
			return httpWebRequest;
		}

		internal static byte[] ReadBoundedBody(Stream stream, long contentLength)
		{
			if (stream == null || contentLength > 512)
			{
				throw new IOException("Unexpected response size.");
			}
			byte[] array = new byte[512];
			int num;
			for (int i = 0; i < array.Length; i += num)
			{
				num = stream.Read(array, i, array.Length - i);
				if (num == 0)
				{
					byte[] array2 = new byte[i];
					Buffer.BlockCopy(array, 0, array2, 0, i);
					return array2;
				}
			}
			throw new IOException("Response reached size limit.");
		}

		internal static string ReadSystemFingerprint()
		{
			List<string> list = new List<string>();
			NetworkInterface[] allNetworkInterfaces = NetworkInterface.GetAllNetworkInterfaces();
			foreach (NetworkInterface networkInterface in allNetworkInterfaces)
			{
				list.Add(string.Concat("adapter:", networkInterface.Id, ":", networkInterface.OperationalStatus, ":", networkInterface.NetworkInterfaceType));
				if (networkInterface.OperationalStatus != OperationalStatus.Up)
				{
					continue;
				}
				IPInterfaceProperties iPProperties = networkInterface.GetIPProperties();
				foreach (UnicastIPAddressInformation unicastAddress in iPProperties.UnicastAddresses)
				{
					list.Add(string.Concat("ip:", networkInterface.Id, ":", unicastAddress.Address, ":", unicastAddress.PrefixLength));
				}
				foreach (GatewayIPAddressInformation gatewayAddress in iPProperties.GatewayAddresses)
				{
					list.Add("gateway:" + networkInterface.Id + ":" + gatewayAddress.Address);
				}
				foreach (IPAddress dnsAddress in iPProperties.DnsAddresses)
				{
					list.Add("dns:" + networkInterface.Id + ":" + dnsAddress);
				}
			}
			AddRoutes(list);
			AddIpInterfaces(list);
			IeProxyConfig config = default(IeProxyConfig);
			try
			{
				if (!WinHttpGetIEProxyConfigForCurrentUser(ref config))
				{
					int lastWin32Error = Marshal.GetLastWin32Error();
					if (lastWin32Error != 2)
					{
						throw new Win32Exception(lastWin32Error);
					}
					list.Add("proxy:unset");
				}
				else
				{
					list.Add("proxy:" + config.AutoDetect + ":" + Marshal.PtrToStringUni(config.AutoConfigUrl) + ":" + Marshal.PtrToStringUni(config.Proxy) + ":" + Marshal.PtrToStringUni(config.Bypass));
				}
			}
			finally
			{
				if (config.AutoConfigUrl != IntPtr.Zero)
				{
					GlobalFree(config.AutoConfigUrl);
				}
				if (config.Proxy != IntPtr.Zero)
				{
					GlobalFree(config.Proxy);
				}
				if (config.Bypass != IntPtr.Zero)
				{
					GlobalFree(config.Bypass);
				}
			}
			list.Sort(StringComparer.Ordinal);
			using (SHA256 sHA = SHA256.Create())
			{
				return Convert.ToBase64String(sHA.ComputeHash(Encoding.UTF8.GetBytes(string.Join("\n", list))));
			}
		}

		private static void AddRoutes(List<string> parts)
		{
			IntPtr table = IntPtr.Zero;
			try
			{
				uint ipForwardTable = GetIpForwardTable2(0, out table);
				if (ipForwardTable != 0)
				{
					throw new Win32Exception((int)ipForwardTable);
				}
				int num = Marshal.ReadInt32(table);
				if (num < 0 || num > 65536)
				{
					throw new IOException("Invalid route table.");
				}
				for (int i = 0; i < num; i++)
				{
					RouteRow routeRow = (RouteRow)Marshal.PtrToStructure(IntPtr.Add(table, checked(8 + i * 104)), typeof(RouteRow));
					parts.Add(string.Concat("route:", routeRow.InterfaceLuid, ":", routeRow.InterfaceIndex, ":", routeRow.Prefix, ":", routeRow.PrefixLength, ":", routeRow.NextHop, ":", routeRow.Metric, ":", routeRow.Protocol));
				}
			}
			finally
			{
				if (table != IntPtr.Zero)
				{
					FreeMibTable(table);
				}
			}
		}

		private static void AddIpInterfaces(List<string> parts)
		{
			IntPtr table = IntPtr.Zero;
			try
			{
				uint ipInterfaceTable = GetIpInterfaceTable(0, out table);
				if (ipInterfaceTable != 0)
				{
					throw new Win32Exception((int)ipInterfaceTable);
				}
				int num = Marshal.ReadInt32(table);
				if (num < 0 || num > 65536)
				{
					throw new IOException("Invalid IP interface table.");
				}
				for (int i = 0; i < num; i++)
				{
					IpInterfaceRow row = (IpInterfaceRow)Marshal.PtrToStructure(IntPtr.Add(table, checked(8 + i * 168)), typeof(IpInterfaceRow));
					parts.Add(DescribeIpInterface(row));
				}
			}
			finally
			{
				if (table != IntPtr.Zero)
				{
					FreeMibTable(table);
				}
			}
		}

		internal static string DescribeIpInterface(IpInterfaceRow row)
		{
			return "ip-interface:" + row.Family + ":" + row.InterfaceLuid + ":" + row.InterfaceIndex + ":" + row.Metric + ":" + row.UseAutomaticMetric + ":" + row.DisableDefaultRoutes + ":" + row.Connected;
		}

		[DllImport("iphlpapi.dll")]
		private static extern uint GetIpForwardTable2(ushort family, out IntPtr table);

		[DllImport("iphlpapi.dll")]
		private static extern uint GetIpInterfaceTable(ushort family, out IntPtr table);

		[DllImport("iphlpapi.dll")]
		private static extern void FreeMibTable(IntPtr table);

		[DllImport("winhttp.dll", SetLastError = true)]
		[return: MarshalAs(UnmanagedType.Bool)]
		private static extern bool WinHttpGetIEProxyConfigForCurrentUser(ref IeProxyConfig config);

		[DllImport("kernel32.dll")]
		private static extern IntPtr GlobalFree(IntPtr memory);
	}
}
