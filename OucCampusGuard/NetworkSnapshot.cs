using System.Collections.Generic;

namespace OucCampusGuard
{
	public sealed class NetworkSnapshot
	{
		public bool LabWiredRouteAvailable { get; set; }

		public bool LabWifiRouteAvailable { get; set; }

		public string DeviceNetworkKey { get; set; }

		public string DeviceNetworkDetail { get; set; }

		public List<WifiConnection> WifiConnections { get; private set; }

		public List<string> EthernetConnections { get; private set; }

		public List<EthernetConnection> EthernetAdapters { get; private set; }

		public List<string> EthernetErrors { get; private set; }

		public bool IsEthernetReliable
		{
			get
			{
				return EthernetErrors.Count == 0;
			}
		}

		public bool WirelessInventoryNotRequested { get; internal set; }

		public List<string> AvailableSsids { get; private set; }

		public List<string> Errors { get; private set; }

		public List<string> Warnings { get; private set; }

		public bool IsReliable
		{
			get
			{
				return Errors.Count == 0;
			}
		}

		public NetworkSnapshot()
		{
			WifiConnections = new List<WifiConnection>();
			EthernetConnections = new List<string>();
			EthernetAdapters = new List<EthernetConnection>();
			EthernetErrors = new List<string>();
			AvailableSsids = new List<string>();
			Errors = new List<string>();
			Warnings = new List<string>();
		}
	}
}
