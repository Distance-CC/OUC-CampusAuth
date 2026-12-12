using System;
using System.Collections.Generic;

namespace IscsNas
{
	internal sealed class CampusPreferences
	{
		public string SelectedSsid { get; set; }

		public string SelectedAccountId { get; set; }

		public bool AutomaticAuthentication { get; set; }

		public bool UseEthernet { get; set; }

		public string EthernetInterfaceId { get; set; }

		public List<CampusAccount> Accounts { get; set; }

		public CampusPreferences()
		{
			SelectedSsid = "ISCS Lab-WIFI_5G";
			SelectedAccountId = "";
			AutomaticAuthentication = false;
			Accounts = new List<CampusAccount>();
		}

		public CampusPreferences Clone()
		{
			CampusPreferences campusPreferences = new CampusPreferences();
			campusPreferences.SelectedSsid = SelectedSsid;
			campusPreferences.SelectedAccountId = SelectedAccountId;
			campusPreferences.AutomaticAuthentication = AutomaticAuthentication;
			campusPreferences.UseEthernet = UseEthernet;
			campusPreferences.EthernetInterfaceId = EthernetInterfaceId;
			CampusPreferences campusPreferences2 = campusPreferences;
			foreach (CampusAccount item in Accounts ?? new List<CampusAccount>())
			{
				if (item != null)
				{
					campusPreferences2.Accounts.Add(item.Clone());
				}
			}
			return campusPreferences2;
		}

		public void Normalize()
		{
			SelectedSsid = SelectedSsid ?? "";
			SelectedAccountId = SelectedAccountId ?? "";
			if (SelectedSsid.Length > 64 || SelectedSsid.IndexOf('\0') >= 0)
			{
				SelectedSsid = "";
				AutomaticAuthentication = false;
			}
			if (Accounts == null)
			{
				Accounts = new List<CampusAccount>();
			}
			List<CampusAccount> list = new List<CampusAccount>();
			HashSet<string> hashSet = new HashSet<string>(StringComparer.Ordinal);
			foreach (CampusAccount account in Accounts)
			{
				if (account == null || list.Count >= 100)
				{
					continue;
				}
				account.Username = (account.Username ?? "").Trim();
				account.Password = account.Password ?? "";
				if (account.Username.Length != 0 && account.Username.Length <= 256 && account.Password.Length <= 1024)
				{
					if (string.IsNullOrEmpty(account.Id) || account.Id.Length > 64 || !hashSet.Add(account.Id))
					{
						account.Id = Guid.NewGuid().ToString("N");
						hashSet.Add(account.Id);
					}
					list.Add(account);
				}
			}
			Accounts = list;
			Guid result;
			EthernetInterfaceId = (Guid.TryParse(EthernetInterfaceId, out result) ? result.ToString() : "");
			CampusAccount campusAccount = Accounts.Find((CampusAccount a) => string.Equals(a.Id, SelectedAccountId, StringComparison.Ordinal));
			if (campusAccount == null || campusAccount.Password.Length == 0)
			{
				AutomaticAuthentication = false;
			}
			if (UseEthernet ? (EthernetInterfaceId.Length == 0) : (SelectedSsid.Length == 0))
			{
				AutomaticAuthentication = false;
			}
		}
	}
}
