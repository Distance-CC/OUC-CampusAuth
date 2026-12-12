using System;

namespace OucCampusGuard
{
	public sealed class AccountSwitchWorkflow
	{
		private readonly string selectedSsid;

		private readonly string expectedAccount;

		private readonly string previousAccount;

		private readonly bool useEthernet;

		private readonly string selectedInterfaceId;

		public AccountSwitchState State { get; private set; }

		public string LastReason { get; private set; }

		public AccountSwitchWorkflow(GuardInput initial)
		{
			GuardDecision guardDecision = GuardPolicy.Evaluate(initial);
			LastReason = guardDecision.Reason;
			State = AccountSwitchState.Stopped;
			if (guardDecision.Action == GuardAction.SwitchAccount)
			{
				selectedSsid = initial.SelectedSsid;
				expectedAccount = initial.ExpectedAccount;
				previousAccount = initial.CurrentAccount;
				useEthernet = initial.UseEthernet;
				selectedInterfaceId = initial.SelectedInterfaceId;
				State = AccountSwitchState.AwaitingLogout;
			}
		}

		public bool TryAuthorizeLogout(GuardInput freshInput)
		{
			if (State != AccountSwitchState.AwaitingLogout)
			{
				return StopWithReason("注销操作顺序无效，已停止账号切换。");
			}
			if (!SameConfiguration(freshInput))
			{
				return StopWithReason("监测配置已改变，已停止账号切换。");
			}
			GuardDecision guardDecision = GuardPolicy.Evaluate(freshInput);
			if (guardDecision.Action != GuardAction.SwitchAccount || !GuardPolicy.AccountsEqual(freshInput.CurrentAccount, previousAccount))
			{
				return StopWithReason("网络或当前账号已改变，未授权注销。");
			}
			State = AccountSwitchState.LogoutAuthorized;
			LastReason = "已再次确认当前账号及网络，可以执行一次注销。";
			return true;
		}

		public void RecordLogoutResult(bool success)
		{
			if (State != AccountSwitchState.LogoutAuthorized || !success)
			{
				StopWithReason("注销未成功或操作顺序无效，已停止账号切换。");
				return;
			}
			State = AccountSwitchState.AwaitingLogoutConfirmation;
			LastReason = "注销请求已成功，等待重新查询并确认未登录。";
		}

		public bool ConfirmLoggedOut(GuardInput freshInput)
		{
			if (State != AccountSwitchState.AwaitingLogoutConfirmation)
			{
				return StopWithReason("退出确认顺序无效，已停止账号切换。");
			}
			if (!SameConfiguration(freshInput) || GuardPolicy.Evaluate(freshInput).Action != GuardAction.LogIn)
			{
				return StopWithReason("无法在同一网络及配置下确认退出，已停止账号切换。");
			}
			State = AccountSwitchState.ReadyToLogin;
			LastReason = "已重新查询并确认未登录。";
			return true;
		}

		public bool TryAuthorizeLogin(GuardInput freshInput)
		{
			if (State != AccountSwitchState.ReadyToLogin)
			{
				return StopWithReason("登录操作顺序无效，已停止账号切换。");
			}
			if (!SameConfiguration(freshInput) || GuardPolicy.Evaluate(freshInput).Action != GuardAction.LogIn)
			{
				return StopWithReason("登录前网络、配置或认证状态已改变，未授权登录。");
			}
			State = AccountSwitchState.LoginAuthorized;
			LastReason = "已再次确认未登录，可以执行一次预设账号登录。";
			return true;
		}

		public void RecordLoginResult(bool success)
		{
			if (State != AccountSwitchState.LoginAuthorized || !success)
			{
				StopWithReason("登录未成功或操作顺序无效，已停止账号切换。");
				return;
			}
			State = AccountSwitchState.Completed;
			LastReason = "预设账号登录已完成。";
		}

		public void Stop()
		{
			StopWithReason("账号切换已停止。");
		}

		private bool SameConfiguration(GuardInput input)
		{
			if (input != null && input.Enabled && input.UseEthernet == useEthernet && string.Equals(input.SelectedInterfaceId, selectedInterfaceId, StringComparison.Ordinal) && string.Equals(input.SelectedSsid, selectedSsid, StringComparison.Ordinal))
			{
				return GuardPolicy.AccountsEqual(input.ExpectedAccount, expectedAccount);
			}
			return false;
		}

		private bool StopWithReason(string reason)
		{
			State = AccountSwitchState.Stopped;
			LastReason = reason;
			return false;
		}
	}
}
