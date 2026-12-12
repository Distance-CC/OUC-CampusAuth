using System;
using System.Runtime.Serialization;

namespace IscsNas
{
	[DataContract(Name = "OfficePreferences", Namespace = "urn:iscs:office:preferences:1")]
	internal sealed class OfficePreferences
	{
		[DataMember(Order = 1)]
		public bool BackgroundMonitoring { get; set; }

		[DataMember(Order = 2)]
		public int RefreshIntervalSeconds { get; set; }

		[DataMember(Order = 3)]
		public bool NotifyOnProblem { get; set; }

		[DataMember(Order = 4)]
		public OfficeCloseBehavior CloseBehavior { get; set; }

		[DataMember(Order = 5)]
		public OfficeStartPage StartPage { get; set; }

		[DataMember(Order = 6)]
		public bool LastPrinterPage { get; set; }

		[DataMember(Order = 7)]
		public bool LastCampusPage { get; set; }

		[DataMember(Order = 8)]
		public bool ReconnectLabWifi { get; set; }

		[DataMember(Order = 9)]
		public int AuthenticationIntervalSeconds { get; set; }

		[DataMember(Order = 10)]
		public bool StartWithWindows { get; set; }

		public OfficePreferences()
		{
			SetDefaults();
		}

		private void SetDefaults()
		{
			BackgroundMonitoring = false;
			RefreshIntervalSeconds = 60;
			NotifyOnProblem = true;
			CloseBehavior = OfficeCloseBehavior.Ask;
			StartPage = OfficeStartPage.Last;
			LastPrinterPage = false;
			ReconnectLabWifi = false;
			AuthenticationIntervalSeconds = 60;
		}

		[OnDeserializing]
		private void OnDeserializing(StreamingContext context)
		{
			SetDefaults();
		}

		public void Normalize()
		{
			if (RefreshIntervalSeconds != 30 && RefreshIntervalSeconds != 60 && RefreshIntervalSeconds != 120 && RefreshIntervalSeconds != 300)
			{
				RefreshIntervalSeconds = 60;
			}
			if (AuthenticationIntervalSeconds != 30 && AuthenticationIntervalSeconds != 60 && AuthenticationIntervalSeconds != 120 && AuthenticationIntervalSeconds != 300)
			{
				AuthenticationIntervalSeconds = 60;
			}
			if (!Enum.IsDefined(typeof(OfficeCloseBehavior), CloseBehavior))
			{
				CloseBehavior = OfficeCloseBehavior.Ask;
			}
			if (!Enum.IsDefined(typeof(OfficeStartPage), StartPage))
			{
				StartPage = OfficeStartPage.Last;
			}
		}

		public OfficePreferences Clone()
		{
			OfficePreferences officePreferences = new OfficePreferences();
			officePreferences.BackgroundMonitoring = BackgroundMonitoring;
			officePreferences.RefreshIntervalSeconds = RefreshIntervalSeconds;
			officePreferences.NotifyOnProblem = NotifyOnProblem;
			officePreferences.CloseBehavior = CloseBehavior;
			officePreferences.StartPage = StartPage;
			officePreferences.LastPrinterPage = LastPrinterPage;
			officePreferences.LastCampusPage = LastCampusPage;
			officePreferences.ReconnectLabWifi = ReconnectLabWifi;
			officePreferences.AuthenticationIntervalSeconds = AuthenticationIntervalSeconds;
			officePreferences.StartWithWindows = StartWithWindows;
			return officePreferences;
		}
	}
}
