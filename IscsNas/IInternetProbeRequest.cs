using System;

namespace IscsNas
{
	internal interface IInternetProbeRequest : IDisposable
	{
		InternetProbeResponse Read();

		void Abort();
	}
}
