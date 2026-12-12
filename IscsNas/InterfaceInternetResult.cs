namespace IscsNas
{
	internal sealed class InterfaceInternetResult
	{
		internal bool Wired;

		internal string Name = "";

		internal string LocalIPv4 = "";

		internal string InterfaceId = "";

		internal InternetConnectivityResult Result = new InternetConnectivityResult();
	}
}
