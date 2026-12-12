using System;

namespace IscsNas
{
	internal sealed class CampusAccount
	{
		public string Id { get; set; }

		public string Username { get; set; }

		public string Password { get; set; }

		public bool RememberPassword { get; set; }

		public CampusAccount()
		{
			Id = Guid.NewGuid().ToString("N");
			Username = "";
			Password = "";
			RememberPassword = true;
		}

		public CampusAccount Clone()
		{
			CampusAccount campusAccount = new CampusAccount();
			campusAccount.Id = Id;
			campusAccount.Username = Username;
			campusAccount.Password = Password;
			campusAccount.RememberPassword = RememberPassword;
			return campusAccount;
		}

		public override string ToString()
		{
			return Username ?? "";
		}
	}
}
