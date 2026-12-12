namespace OucCampusGuard
{
	public enum AccountSwitchState
	{
		Stopped,
		AwaitingLogout,
		LogoutAuthorized,
		AwaitingLogoutConfirmation,
		ReadyToLogin,
		LoginAuthorized,
		Completed
	}
}
