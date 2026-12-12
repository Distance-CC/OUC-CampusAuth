namespace OucCampusGuard
{
	public sealed class PortalStatus
	{
		public PortalLoginState State { get; set; }

		public string Username { get; set; }

		public string IPv4 { get; set; }

		public string GatewayIPv4 { get; set; }

		public string GatewayMac { get; set; }

		public string Message { get; set; }

		public string Protocol { get; set; }

		public PortalStatus()
		{
			State = PortalLoginState.Unknown;
			Username = "";
			IPv4 = "";
			GatewayIPv4 = "";
			GatewayMac = "000000000000";
			Message = "尚未检查";
			Protocol = "Dr.COM";
		}
	}
}
