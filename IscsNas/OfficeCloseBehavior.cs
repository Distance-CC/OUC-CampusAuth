using System.Runtime.Serialization;

namespace IscsNas
{
	[DataContract]
	internal enum OfficeCloseBehavior
	{
		[EnumMember]
		Ask,
		[EnumMember]
		MinimizeToTray,
		[EnumMember]
		Exit
	}
}
