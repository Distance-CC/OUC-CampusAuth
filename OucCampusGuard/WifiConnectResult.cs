namespace OucCampusGuard
{
	public sealed class WifiConnectResult
	{
		public bool Success { get; set; }

		public bool Attempted { get; set; }

		public bool Cancelled { get; set; }

		public bool StateUncertain { get; set; }

		public string Ssid { get; set; }

		public string Message { get; set; }
	}
}
