namespace OucCampusGuard
{
	public sealed class GuardDecision
	{
		public GuardAction Action { get; private set; }

		public string Reason { get; private set; }

		internal GuardDecision(GuardAction action, string reason)
		{
			Action = action;
			Reason = reason;
		}
	}
}
