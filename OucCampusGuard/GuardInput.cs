namespace OucCampusGuard
{
	public sealed class GuardInput
	{
		public bool Enabled { get; set; }

		public bool UseEthernet { get; set; }

		public string SelectedInterfaceId { get; set; }

		public string ActiveInterfaceId { get; set; }

		public string SelectedSsid { get; set; }

		public string ExpectedAccount { get; set; }

		public bool IsNetworkReliable { get; set; }

		public int ActiveEthernetCount { get; set; }

		public int ActiveWifiCount { get; set; }

		public string ActiveSsid { get; set; }

		public bool HasWifiIpv4 { get; set; }

		public AuthenticationState AuthState { get; set; }

		public string CurrentAccount { get; set; }
	}
}
