using System.Collections.Generic;

namespace IscsNas
{
	internal sealed class NetworkInternetReport
	{
		internal readonly List<InterfaceInternetResult> Interfaces = new List<InterfaceInternetResult>();

		internal string WifiNote = "WiFi 未连接";

		internal string EthernetNote = "有线网络未连接";
	}
}
