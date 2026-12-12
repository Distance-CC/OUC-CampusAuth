namespace OucCampusGuard
{
	public sealed class ReconnectReport
	{
		public NetworkSnapshot Snapshot { get; internal set; }

		public bool Attempted { get; internal set; }

		public string ConnectedSsid { get; internal set; }

		public string PendingSsid { get; internal set; }

		public string Message { get; internal set; }

		public ReconnectReport()
		{
			ConnectedSsid = "";
			PendingSsid = "";
			Message = "";
		}
	}
}
