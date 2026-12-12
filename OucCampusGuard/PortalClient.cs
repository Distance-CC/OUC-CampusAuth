using System;
using System.Collections;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Web.Script.Serialization;

namespace OucCampusGuard
{
	public sealed class PortalClient : IPortalClient
	{
		public const string PortalAddress = "https://xha.ouc.edu.cn/";

		public const string ApiAddress = "https://xha.ouc.edu.cn:802/eportal/portal/";

		public const string StatusAddress = "https://xha.ouc.edu.cn/drcom/chkstatus";

		private const int RequestTimeoutMilliseconds = 8000;

		private const int MaximumResponseBytes = 131072;

		private string confirmedIp = "";

		private string confirmedUsername = "";

		private string confirmedGatewayIP = "";

		private string confirmedGatewayMac = "000000000000";

		private PortalLoginState confirmedState;

		private DateTime confirmedAt = DateTime.MinValue;

		public string LastStatusResponse { get; private set; }

		public PortalClient()
		{
			ServicePointManager.SecurityProtocol |= SecurityProtocolType.Tls12;
		}

		public PortalStatus QueryStatus(string localIPv4)
		{
			ClearConfirmation();
			LastStatusResponse = "";
			IPAddress ip;
			if (!TryLocalIPv4(localIPv4, out ip))
			{
				return Unknown(localIPv4, "所选网卡 没有有效的 IPv4 地址");
			}
			try
			{
				Dictionary<string, string> dictionary = new Dictionary<string, string>();
				dictionary.Add("callback", "oucguard");
				dictionary.Add("jsVersion", "4.1");
				dictionary.Add("lang", "zh");
				dictionary.Add("v", DateTime.UtcNow.Ticks.ToString(CultureInfo.InvariantCulture));
				Dictionary<string, string> parameters = dictionary;
				string body = (LastStatusResponse = Request("chkstatus", parameters, ip));
				PortalStatus portalStatus = ParseKernelStatusResponse(body, "oucguard", ip.ToString());
				if (portalStatus.State != PortalLoginState.Unknown)
				{
					confirmedIp = ip.ToString();
					confirmedState = portalStatus.State;
					confirmedUsername = portalStatus.Username;
					confirmedGatewayIP = portalStatus.GatewayIPv4;
					confirmedGatewayMac = portalStatus.GatewayMac;
					confirmedAt = DateTime.UtcNow;
				}
				return portalStatus;
			}
			catch (Exception ex)
			{
				return Unknown(ip.ToString(), SafeFailure(ex));
			}
		}

		public PortalActionResult Login(string username, string password, string localIPv4)
		{
			IPAddress ip;
			if (!TryLocalIPv4(localIPv4, out ip))
			{
				return Refuse("所选网卡 没有有效的 IPv4 地址");
			}
			if (string.IsNullOrWhiteSpace(username) || string.IsNullOrEmpty(password))
			{
				return Refuse("请先设置校园网账号和密码");
			}
			if (!HasConfirmation(ip.ToString(), PortalLoginState.LoggedOut))
			{
				return Refuse("未获得近期、明确的未登录状态；请重新检查后再登录");
			}
			string value = confirmedGatewayMac;
			ClearConfirmation();
			try
			{
				Dictionary<string, string> dictionary = CommonParameters("dr1003");
				dictionary["login_method"] = "1";
				dictionary["user_account"] = username;
				dictionary["user_password"] = password;
				dictionary["wlan_user_ip"] = "0.0.0.0";
				dictionary["wlan_user_mac"] = value;
				dictionary["wlan_ac_ip"] = "";
				dictionary["wlan_ac_name"] = "";
				dictionary["terminal_type"] = "1";
				return ParseActionResponse(Request("login", dictionary, ip), "dr1003");
			}
			catch (Exception ex)
			{
				return Refuse(SafeFailure(ex));
			}
		}

		public PortalActionResult Logout(PortalStatus current, string localIPv4)
		{
			IPAddress ip;
			if (!TryLocalIPv4(localIPv4, out ip))
			{
				return Refuse("所选网卡 没有有效的 IPv4 地址");
			}
			if (current == null || current.State != PortalLoginState.LoggedIn || !string.Equals(current.IPv4, ip.ToString(), StringComparison.Ordinal) || !HasConfirmation(ip.ToString(), PortalLoginState.LoggedIn) || !string.Equals(current.Username, confirmedUsername, StringComparison.Ordinal) || !string.Equals(current.GatewayIPv4, confirmedGatewayIP, StringComparison.Ordinal) || !string.Equals(current.GatewayMac, confirmedGatewayMac, StringComparison.Ordinal) || string.IsNullOrEmpty(confirmedGatewayIP))
			{
				return Refuse("未获得近期、明确的本机登录状态；请重新检查后再注销");
			}
			string value = confirmedGatewayIP;
			string value2 = confirmedGatewayMac;
			ClearConfirmation();
			try
			{
				Dictionary<string, string> dictionary = CommonParameters("dr1006");
				dictionary["login_method"] = "1";
				dictionary["user_account"] = "drcom";
				dictionary["user_password"] = "123";
				dictionary["ac_logout"] = "0";
				dictionary["register_mode"] = "1";
				dictionary["wlan_user_ip"] = value;
				dictionary["wlan_user_mac"] = value2;
				dictionary["wlan_vlan_id"] = "1";
				dictionary["wlan_ac_ip"] = "";
				dictionary["wlan_ac_name"] = "";
				return ParseActionResponse(Request("logout", dictionary, ip), "dr1006");
			}
			catch (Exception ex)
			{
				return Refuse(SafeFailure(ex));
			}
		}

		public static PortalStatus ParseKernelStatusResponse(string body, string callback, string localIPv4)
		{
			IPAddress ip;
			if (!TryLocalIPv4(localIPv4, out ip))
			{
				return Unknown(localIPv4, "本机 IPv4 地址无效");
			}
			try
			{
				Dictionary<string, object> dictionary = ParseObject(body, callback);
				int result;
				if (!TryInteger(dictionary, "result", out result) || (result != 0 && result != 1))
				{
					return Unknown(ip.ToString(), "认证内核返回了无法识别的在线状态");
				}
				object value;
				bool flag = dictionary.TryGetValue("uid", out value);
				if (flag && !(value is string))
				{
					return Unknown(ip.ToString(), "认证内核的账号字段格式异常");
				}
				string text = (flag ? ((string)value) : "");
				object value2;
				bool flag2 = dictionary.TryGetValue("v4ip", out value2);
				object value3;
				bool flag3 = dictionary.TryGetValue("ss5", out value3);
				if ((flag2 && !(value2 is string)) || (flag3 && !(value3 is string)))
				{
					return Unknown(ip.ToString(), "认证内核的出口 IPv4 字段格式异常");
				}
				string text2 = (flag2 ? ((string)value2) : "");
				string text3 = (flag3 ? ((string)value3) : "");
				if (result == 0)
				{
					if (Regex.IsMatch(text2, "\\A0{1,3}(?:\\.0{1,3}){3}\\z"))
					{
						text2 = "";
					}
					if (Regex.IsMatch(text3, "\\A0{1,3}(?:\\.0{1,3}){3}\\z"))
					{
						text3 = "";
					}
				}
				IPAddress ip2;
				bool flag4 = TryLocalIPv4(text2, out ip2);
				IPAddress ip3;
				bool flag5 = TryLocalIPv4(text3, out ip3);
				if ((!string.IsNullOrEmpty(text2) && !flag4) || (!string.IsNullOrEmpty(text3) && !flag5) || (flag4 && flag5 && !ip2.Equals(ip3)))
				{
					return Unknown(ip.ToString(), "认证内核返回了无效或相互矛盾的出口 IPv4，暂不操作");
				}
				string gatewayIPv = (flag4 ? ip2.ToString() : (flag5 ? ip3.ToString() : ""));
				string gatewayMac = SelectGatewayMac(dictionary);
				if (result == 1)
				{
					if (string.IsNullOrWhiteSpace(text) || text.Length > 256 || Regex.IsMatch(text, "[\\x00-\\x1f\\x7f]") || !flag4 || !flag5)
					{
						return Unknown(ip.ToString(), "认证内核未能完整确认在线账号和出口 IPv4，暂不操作");
					}
					PortalStatus portalStatus = new PortalStatus();
					portalStatus.State = PortalLoginState.LoggedIn;
					portalStatus.Username = text;
					portalStatus.IPv4 = ip.ToString();
					portalStatus.GatewayIPv4 = gatewayIPv;
					portalStatus.GatewayMac = gatewayMac;
					portalStatus.Message = "已登录校园网";
					portalStatus.Protocol = "Dr.COM kernel";
					return portalStatus;
				}
				if (!string.IsNullOrEmpty(text))
				{
					return Unknown(ip.ToString(), "认证内核同时报告未登录和非空账号，暂不操作");
				}
				PortalStatus portalStatus2 = new PortalStatus();
				portalStatus2.State = PortalLoginState.LoggedOut;
				portalStatus2.IPv4 = ip.ToString();
				portalStatus2.GatewayIPv4 = gatewayIPv;
				portalStatus2.GatewayMac = gatewayMac;
				portalStatus2.Message = "当前未登录校园网";
				portalStatus2.Protocol = "Dr.COM kernel";
				return portalStatus2;
			}
			catch (Exception ex)
			{
				if (!(ex is ArgumentException) && !(ex is InvalidOperationException) && !(ex is FormatException))
				{
					throw;
				}
				return Unknown(ip.ToString(), "认证内核未返回有效的状态 JSON；暂不操作");
			}
		}

		public static PortalStatus ParseStatusResponse(string body, string callback, string localIPv4)
		{
			IPAddress ip;
			if (!TryLocalIPv4(localIPv4, out ip))
			{
				return Unknown(localIPv4, "本机 IPv4 地址无效");
			}
			try
			{
				Dictionary<string, object> data = ParseObject(body, callback);
				int result;
				if (!TryInteger(data, "result", out result) || (result != 0 && result != 1))
				{
					return Unknown(ip.ToString(), "认证服务器返回了无法识别的在线状态");
				}
				string text = ReadString(data, "msg");
				IList list = ReadList(data, "list");
				int result2;
				bool flag = TryInteger(data, "total", out result2);
				if (list != null && list.Count > 0)
				{
					string text2 = null;
					for (int i = 0; i < list.Count; i++)
					{
						Dictionary<string, object> dictionary = list[i] as Dictionary<string, object>;
						if (dictionary == null)
						{
							return Unknown(ip.ToString(), "认证服务器的在线列表格式异常");
						}
						string value = ReadString(dictionary, "online_ip");
						if (IsSameIPv4(value, ip))
						{
							string text3 = ReadString(dictionary, "user_account");
							if (string.IsNullOrWhiteSpace(text3))
							{
								return Unknown(ip.ToString(), "已发现本机在线记录，但服务器未提供账号");
							}
							if (text2 != null && !string.Equals(text2, text3, StringComparison.Ordinal))
							{
								return Unknown(ip.ToString(), "本机存在多个不同账号的在线记录，暂不操作");
							}
							text2 = text3;
						}
					}
					if (result == 1 && text2 != null)
					{
						PortalStatus portalStatus = new PortalStatus();
						portalStatus.State = PortalLoginState.LoggedIn;
						portalStatus.Username = text2;
						portalStatus.IPv4 = ip.ToString();
						portalStatus.Message = "已登录校园网";
						portalStatus.Protocol = "Dr.COM";
						return portalStatus;
					}
					return Unknown(ip.ToString(), "在线列表未能唯一确认本机账号，暂不操作");
				}
				bool flag2 = text.IndexOf("获取用户在线信息数据为空", StringComparison.Ordinal) >= 0 || text.IndexOf("获取用户在线信息为空", StringComparison.Ordinal) >= 0;
				bool flag3 = list != null && list.Count == 0 && flag && result2 == 0;
				if ((result == 0 && flag2) || (result == 1 && flag3))
				{
					PortalStatus portalStatus2 = new PortalStatus();
					portalStatus2.State = PortalLoginState.LoggedOut;
					portalStatus2.IPv4 = ip.ToString();
					portalStatus2.Message = "当前未登录校园网";
					portalStatus2.Protocol = "Dr.COM";
					return portalStatus2;
				}
				return Unknown(ip.ToString(), "服务器未能明确确认登录状态：" + DisplayMessage(text));
			}
			catch (Exception ex)
			{
				if (!(ex is ArgumentException) && !(ex is InvalidOperationException) && !(ex is FormatException))
				{
					throw;
				}
				return Unknown(ip.ToString(), "认证服务器未返回有效的 Dr.COM 状态 JSON；暂不操作");
			}
		}

		public static PortalActionResult ParseActionResponse(string body, string callback)
		{
			try
			{
				Dictionary<string, object> data = ParseObject(body, callback);
				bool flag = string.Equals(ReadString(data, "result"), "ok", StringComparison.Ordinal);
				int result;
				bool flag2 = TryInteger(data, "result", out result);
				if (!flag && (!flag2 || (result != 0 && result != 1)))
				{
					return Refuse("认证服务器返回了无法识别的操作结果；需重新查询状态");
				}
				flag = flag || (flag2 && result == 1);
				string text = ReadString(data, "msg");
				if (string.IsNullOrEmpty(text))
				{
					text = ReadString(data, "ret_msg");
				}
				bool credentialsRejected = !flag && IsCredentialError(text);
				PortalActionResult portalActionResult = new PortalActionResult();
				portalActionResult.Accepted = flag;
				portalActionResult.CredentialsRejected = credentialsRejected;
				portalActionResult.Message = (flag ? "服务器已接受请求，正在复核登录状态" : ("认证服务器拒绝请求：" + DisplayMessage(text)));
				return portalActionResult;
			}
			catch (Exception ex)
			{
				if (!(ex is ArgumentException) && !(ex is InvalidOperationException) && !(ex is FormatException))
				{
					throw;
				}
				return Refuse("认证服务器返回格式异常；需重新查询状态");
			}
		}

		private bool HasConfirmation(string ip, PortalLoginState state)
		{
			if (confirmedState == state && string.Equals(confirmedIp, ip, StringComparison.Ordinal) && DateTime.UtcNow >= confirmedAt)
			{
				return DateTime.UtcNow - confirmedAt <= TimeSpan.FromSeconds(30.0);
			}
			return false;
		}

		private void ClearConfirmation()
		{
			confirmedState = PortalLoginState.Unknown;
			confirmedIp = "";
			confirmedUsername = "";
			confirmedGatewayIP = "";
			confirmedGatewayMac = "000000000000";
			confirmedAt = DateTime.MinValue;
		}

		private static Dictionary<string, string> CommonParameters(string callback)
		{
			Dictionary<string, string> dictionary = new Dictionary<string, string>();
			dictionary.Add("callback", callback);
			dictionary.Add("wlan_user_ipv6", "");
			dictionary.Add("wlan_user_mac", "000000000000");
			dictionary.Add("jsVersion", "4.1");
			dictionary.Add("lang", "zh");
			dictionary.Add("v", DateTime.UtcNow.Ticks.ToString(CultureInfo.InvariantCulture));
			return dictionary;
		}

		private string Request(string operation, Dictionary<string, string> parameters, IPAddress local)
		{
			if (operation != "chkstatus" && operation != "online_list" && operation != "login" && operation != "logout")
			{
				throw new ArgumentException("Unsupported portal operation");
			}
			StringBuilder stringBuilder = new StringBuilder();
			foreach (KeyValuePair<string, string> parameter in parameters)
			{
				if (stringBuilder.Length != 0)
				{
					stringBuilder.Append('&');
				}
				stringBuilder.Append(Uri.EscapeDataString(parameter.Key));
				stringBuilder.Append('=');
				stringBuilder.Append(Uri.EscapeDataString(parameter.Value));
			}
			string text = ((operation == "chkstatus") ? "https://xha.ouc.edu.cn/drcom/chkstatus" : ("https://xha.ouc.edu.cn:802/eportal/portal/" + operation));
			WifiHttpResponse wifiHttpResponse = WifiHttpTransport.Get(new Uri(text + "?" + stringBuilder), local.ToString(), 8000, 131072, CancellationToken.None);
			return DecodeResponse(wifiHttpResponse.Body, wifiHttpResponse.ContentType);
		}

		private static string DecodeResponse(byte[] bytes, string contentType)
		{
			string text = "";
			Match match = Regex.Match(contentType ?? "", "(?:^|;)\\s*charset\\s*=\\s*[\"']?([A-Za-z0-9_-]+)", RegexOptions.IgnoreCase);
			if (match.Success)
			{
				text = match.Groups[1].Value.ToLowerInvariant();
			}
			switch (text)
			{
			case "gb2312":
			case "gbk":
			case "cp936":
			case "windows-936":
				return Encoding.GetEncoding(936, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback).GetString(bytes);
			case "gb18030":
				return Encoding.GetEncoding("gb18030", EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback).GetString(bytes);
			default:
				try
				{
					return new UTF8Encoding(false, true).GetString(bytes);
				}
				catch (DecoderFallbackException)
				{
					return Encoding.GetEncoding(936, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback).GetString(bytes);
				}
			}
		}

		private static string SelectGatewayMac(Dictionary<string, object> data)
		{
			string text = ReadString(data, "ss4");
			if (Regex.IsMatch(text, "\\A[0-9A-Fa-f]{12}\\z") && text != "000000000000")
			{
				return text.ToLowerInvariant();
			}
			string text2 = ReadString(data, "olmac");
			if (Regex.IsMatch(text2, "\\A[0-9A-Fa-f]{12}\\z") && text2 != "000000000000")
			{
				return text2.ToLowerInvariant();
			}
			return "000000000000";
		}

		private static Dictionary<string, object> ParseObject(string body, string callback)
		{
			if (body == null || body.Length == 0 || body.Length > 131072)
			{
				throw new FormatException("Empty or oversized response");
			}
			string text = body.Trim().TrimStart('\ufeff').Trim();
			if (!text.StartsWith("{", StringComparison.Ordinal))
			{
				if (string.IsNullOrEmpty(callback) || !Regex.IsMatch(callback, "\\A[A-Za-z_$][A-Za-z0-9_$]*\\z"))
				{
					throw new FormatException("Invalid JSONP callback");
				}
				string text2 = callback + "(";
				if (!text.StartsWith(text2, StringComparison.Ordinal))
				{
					throw new FormatException("Unexpected JSONP callback");
				}
				if (text.EndsWith(";", StringComparison.Ordinal))
				{
					text = text.Substring(0, text.Length - 1).TrimEnd();
				}
				if (!text.EndsWith(")", StringComparison.Ordinal))
				{
					throw new FormatException("Invalid JSONP suffix");
				}
				text = text.Substring(text2.Length, text.Length - text2.Length - 1).Trim();
			}
			if (!text.StartsWith("{", StringComparison.Ordinal) || !text.EndsWith("}", StringComparison.Ordinal))
			{
				throw new FormatException("Expected JSON object");
			}
			JavaScriptSerializer javaScriptSerializer = new JavaScriptSerializer();
			javaScriptSerializer.MaxJsonLength = 131072;
			javaScriptSerializer.RecursionLimit = 16;
			Dictionary<string, object> dictionary = javaScriptSerializer.DeserializeObject(text) as Dictionary<string, object>;
			if (dictionary == null)
			{
				throw new FormatException("Expected JSON object");
			}
			return dictionary;
		}

		private static string ReadString(Dictionary<string, object> data, string name)
		{
			object value;
			if (!data.TryGetValue(name, out value) || !(value is string))
			{
				return "";
			}
			return (string)value;
		}

		private static IList ReadList(Dictionary<string, object> data, string name)
		{
			object value;
			if (!data.TryGetValue(name, out value))
			{
				return null;
			}
			return value as IList;
		}

		private static bool TryInteger(Dictionary<string, object> data, string name, out int result)
		{
			result = 0;
			object value;
			if (!data.TryGetValue(name, out value) || value == null || value is bool)
			{
				return false;
			}
			if (value is int)
			{
				result = (int)value;
				return true;
			}
			if (value is string)
			{
				return int.TryParse((string)value, NumberStyles.None, CultureInfo.InvariantCulture, out result);
			}
			return false;
		}

		private static bool TryLocalIPv4(string value, out IPAddress ip)
		{
			ip = null;
			if (string.IsNullOrEmpty(value) || !Regex.IsMatch(value, "\\A(?:\\d{1,3}\\.){3}\\d{1,3}\\z") || !IPAddress.TryParse(value, out ip) || ip.AddressFamily != AddressFamily.InterNetwork)
			{
				return false;
			}
			byte[] addressBytes = ip.GetAddressBytes();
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

		private static string IPv4Number(IPAddress ip)
		{
			byte[] addressBytes = ip.GetAddressBytes();
			return ((uint)((addressBytes[0] << 24) | (addressBytes[1] << 16) | (addressBytes[2] << 8) | addressBytes[3])).ToString(CultureInfo.InvariantCulture);
		}

		private static bool IsSameIPv4(string value, IPAddress local)
		{
			IPAddress ip;
			if (TryLocalIPv4(value, out ip))
			{
				return ip.Equals(local);
			}
			return string.Equals(value, IPv4Number(local), StringComparison.Ordinal);
		}

		private static bool IsCredentialError(string message)
		{
			if (message.IndexOf("密码错误", StringComparison.Ordinal) < 0 && message.IndexOf("密码不正确", StringComparison.Ordinal) < 0 && message.IndexOf("账号不存在", StringComparison.Ordinal) < 0 && message.IndexOf("password_error", StringComparison.OrdinalIgnoreCase) < 0)
			{
				return Regex.IsMatch(message, "\\b(?:incorrect|invalid|wrong)\\s+password\\b|\\bpassword\\s+(?:is\\s+)?(?:incorrect|invalid|wrong)\\b", RegexOptions.IgnoreCase);
			}
			return true;
		}

		private static string DisplayMessage(string message)
		{
			if (string.IsNullOrWhiteSpace(message))
			{
				return "无详细原因";
			}
			string input = Regex.Replace(message, "[\\x00-\\x1f\\x7f]", " ");
			input = Regex.Replace(input, "(?i)(user_password|password|密码)\\s*[=:：]\\s*[^\\s&;,，]+", "$1=***");
			if (input.Length <= 180)
			{
				return input;
			}
			return input.Substring(0, 180);
		}

		private static string SafeFailure(Exception ex)
		{
			if (ex is TimeoutException)
			{
				return NetworkFailure("所选网卡 的认证请求超时；请检查所选网卡到校园网的连接");
			}
			if (ex is OperationCanceledException)
			{
				return "所选网卡 的认证请求已取消；请重新检测当前状态";
			}
			if (ex is AuthenticationException)
			{
				return "认证服务器 TLS 或证书验证失败；暂不操作";
			}
			SocketException ex2 = ex as SocketException;
			if (ex2 != null)
			{
				return NetworkFailure("无法通过所选网卡 访问认证服务器（" + ex2.SocketErrorCode.ToString() + "）；暂不操作");
			}
			IOException ex3 = ex as IOException;
			if (ex3 != null)
			{
				if (ex3.Message == "选定网卡的请求失败（DNS）")
				{
					return NetworkFailure("无法通过所选网卡 解析认证域名；请检查该网卡 的 DNS 和校园网连接");
				}
				if (ex3.Message == "选定网卡的请求失败（TCP）")
				{
					return NetworkFailure("所选网卡 无法连接认证服务器；本次没有改用其他网卡");
				}
				if (ex3.Message == "选定网卡的请求失败（TLS）")
				{
					return "所选网卡 的认证服务器 TLS 或证书验证失败；暂不操作";
				}
				if (ex3.Message == "选定网卡的请求失败（HTTP）")
				{
					return "所选网卡 的认证服务器返回异常响应；暂不操作";
				}
			}
			WebException ex4 = ex as WebException;
			if (ex4 != null)
			{
				if (ex4.Response != null)
				{
					ex4.Response.Close();
				}
				if (ex4.Status == WebExceptionStatus.NameResolutionFailure || ex4.Status == WebExceptionStatus.ProxyNameResolutionFailure)
				{
					return NetworkFailure("无法解析认证服务器域名；请确认所选网卡已连接校园网络，暂不操作");
				}
				if (ex4.Status == WebExceptionStatus.TrustFailure || ex4.Status == WebExceptionStatus.SecureChannelFailure)
				{
					return "认证服务器 TLS 或证书验证失败；暂不操作";
				}
				if (ex4.Status == WebExceptionStatus.Timeout)
				{
					return NetworkFailure("认证服务器请求超时；暂不操作");
				}
				if (ex4.Status == WebExceptionStatus.RequestCanceled)
				{
					return "认证服务器请求已取消；请重新检测当前状态";
				}
				if (ex4.Status == WebExceptionStatus.ConnectFailure || ex4.Status == WebExceptionStatus.ConnectionClosed || ex4.Status == WebExceptionStatus.ReceiveFailure || ex4.Status == WebExceptionStatus.SendFailure || ex4.Status == WebExceptionStatus.KeepAliveFailure)
				{
					return NetworkFailure("无法连接认证服务器（" + ex4.Status.ToString() + "）；暂不操作");
				}
				return "无法连接认证服务器（" + ex4.Status.ToString() + "）；暂不操作";
			}
			if (ex is DecoderFallbackException)
			{
				return "认证服务器返回的文本编码异常；暂不操作";
			}
			return "认证服务器通信或响应异常（" + ex.GetType().Name + "）；暂不操作";
		}

		private static string NetworkFailure(string detail)
		{
			return detail + "。办公助手的认证请求会绕过系统代理并绑定所选网卡，但无法保证绕过 VPN/TUN 接管、断网保护或路由器代理。若使用本机或路由器代理，请将 xha.ouc.edu.cn 和校园内网设为直连，或临时停用代理后重试。";
		}

		private static PortalStatus Unknown(string ip, string message)
		{
			PortalStatus portalStatus = new PortalStatus();
			portalStatus.State = PortalLoginState.Unknown;
			portalStatus.IPv4 = ip ?? "";
			portalStatus.Message = message;
			return portalStatus;
		}

		private static PortalActionResult Refuse(string message)
		{
			PortalActionResult portalActionResult = new PortalActionResult();
			portalActionResult.Accepted = false;
			portalActionResult.CredentialsRejected = false;
			portalActionResult.Message = message;
			return portalActionResult;
		}
	}
}
