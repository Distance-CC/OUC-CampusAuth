using System.Runtime.Serialization;

namespace IscsNas
{
	[DataContract]
	internal enum OfficeStartPage
	{
		[EnumMember]
		Nas,
		[EnumMember]
		Printer,
		[EnumMember]
		Last,
		[EnumMember]
		Campus
	}
}
