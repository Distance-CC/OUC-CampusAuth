using System;

namespace OucCampusGuard
{
	public static class GuardPolicy
	{
		public static GuardDecision Evaluate(GuardInput input)
		{
			if (input == null)
			{
				return Decision(GuardAction.Skip, "尚未取得检测数据。");
			}
			if (!input.Enabled)
			{
				return Decision(GuardAction.Skip, "监测已停止。");
			}
			if (!input.UseEthernet && string.IsNullOrEmpty(input.SelectedSsid))
			{
				return Decision(GuardAction.Skip, "请先选择要监测的 WiFi。");
			}
			if (string.IsNullOrWhiteSpace(input.ExpectedAccount))
			{
				return Decision(GuardAction.Skip, "请先设置目标账号。");
			}
			if (!input.IsNetworkReliable)
			{
				return Decision(GuardAction.Skip, "无法可靠确认网络连接，暂停认证操作。");
			}
			if (input.ActiveEthernetCount < 0)
			{
				return Decision(GuardAction.Skip, "以太网连接状态无效，暂停认证操作。");
			}
			if (input.UseEthernet && (string.IsNullOrEmpty(input.SelectedInterfaceId) || input.ActiveInterfaceId != input.SelectedInterfaceId))
			{
				return Decision(GuardAction.Skip, "请选择已连接的有线网卡；所选网卡未就绪或已变化。");
			}
			if (!input.UseEthernet && input.ActiveWifiCount != 1)
			{
				return Decision(GuardAction.Skip, "仅在恰好一个 WiFi 已连接时执行认证操作。");
			}
			if (!input.UseEthernet && !string.Equals(input.ActiveSsid, input.SelectedSsid, StringComparison.Ordinal))
			{
				return Decision(GuardAction.Skip, "当前 WiFi 与所选 WiFi 不一致。");
			}
			if (!input.HasWifiIpv4)
			{
				return Decision(GuardAction.Skip, "所选网卡尚未取得有效 IPv4 地址。");
			}
			switch (input.AuthState)
			{
			case AuthenticationState.LoggedOut:
				return Decision(GuardAction.LogIn, "已确认未登录，可以使用预设账号登录。");
			case AuthenticationState.LoggedIn:
				if (string.IsNullOrWhiteSpace(input.CurrentAccount))
				{
					return Decision(GuardAction.Skip, "已登录但无法确认当前账号，暂停认证操作。");
				}
				if (AccountsEqual(input.CurrentAccount, input.ExpectedAccount))
				{
					return Decision(GuardAction.Keep, "当前登录账号与预设账号一致，无需操作。");
				}
				return Decision(GuardAction.SwitchAccount, "已确认登录了其他账号，需要先注销并确认退出，再登录预设账号。");
			default:
				return Decision(GuardAction.Skip, "认证状态未知，暂停认证操作。");
			}
		}

		internal static bool AccountsEqual(string left, string right)
		{
			return string.Equals(NormalizeAccount(left), NormalizeAccount(right), StringComparison.Ordinal);
		}

		private static string NormalizeAccount(string value)
		{
			if (value != null)
			{
				return value.Trim();
			}
			return string.Empty;
		}

		private static GuardDecision Decision(GuardAction action, string reason)
		{
			return new GuardDecision(action, reason);
		}
	}
}
