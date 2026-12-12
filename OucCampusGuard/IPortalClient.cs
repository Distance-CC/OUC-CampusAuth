namespace OucCampusGuard
{
	public interface IPortalClient
	{
		PortalStatus QueryStatus(string localIPv4);

		PortalActionResult Login(string username, string password, string localIPv4);

		PortalActionResult Logout(PortalStatus current, string localIPv4);
	}
}
