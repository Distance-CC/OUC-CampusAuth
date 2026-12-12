namespace OucCampusGuard
{
	public sealed class GuardSettings
	{
		public string Ssid { get; set; }

		public bool UseEthernet { get; set; }

		public string EthernetInterfaceId { get; set; }

		public string Username { get; set; }

		public string Password { get; set; }

		public int IntervalSeconds { get; set; }

		public bool RememberPassword { get; set; }

		public bool AutoReconnectWifi { get; set; }

		public GuardSettings()
		{
			Ssid = "";
			Username = "";
			Password = "";
			IntervalSeconds = 60;
			AutoReconnectWifi = false;
		}

		public GuardSettings WithSsid(string actualSsid)
		{
			GuardSettings guardSettings = new GuardSettings();
			guardSettings.Ssid = actualSsid;
			guardSettings.UseEthernet = UseEthernet;
			guardSettings.EthernetInterfaceId = EthernetInterfaceId;
			guardSettings.Username = Username;
			guardSettings.Password = Password;
			guardSettings.IntervalSeconds = IntervalSeconds;
			guardSettings.RememberPassword = RememberPassword;
			guardSettings.AutoReconnectWifi = AutoReconnectWifi;
			return guardSettings;
		}
	}
}
