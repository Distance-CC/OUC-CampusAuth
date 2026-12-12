namespace OucCampusGuard
{
	public sealed class PortalActionResult
	{
		public bool Accepted { get; set; }

		public bool CredentialsRejected { get; set; }

		public string Message { get; set; }
	}
}
