namespace OucCampusGuard
{
	public sealed class GuardReport
	{
		public string Title = "等待检测";

		public string Detail = "";

		public string Network = "尚未检测";

		public string Account = "尚未查询";

		public string Internet = "尚未探测";

		public bool Healthy;

		public bool PauseRequested;

		public bool WaitingForWifi;

		public bool ObservationOnly;
	}
}
