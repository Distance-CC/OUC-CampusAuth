namespace OucCampusGuard
{
	public sealed class EthernetConnection : NetworkConnection
	{
		internal uint InterfaceIndex;

		internal ulong InterfaceLuid;

		internal byte NativeFlags;

		public string AddressStatus { get; internal set; }

		public override string ToString()
		{
			return base.InterfaceName + (base.HasUsableIpv4 ? ("  " + base.IPv4) : ("（" + (string.IsNullOrEmpty(AddressStatus) ? "等待 IPv4" : AddressStatus) + "）"));
		}
	}
}
