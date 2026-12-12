using System;

namespace OucCampusGuard
{
	public class NetworkConnection
	{
		public Guid InterfaceId { get; set; }

		public string InterfaceName { get; set; }

		public bool HasUsableIpv4 { get; set; }

		public string IPv4 { get; set; }
	}
}
