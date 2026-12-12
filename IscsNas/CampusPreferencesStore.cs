using System;
using System.Collections.Generic;
using System.IO;
using System.Security.Cryptography;
using System.Text;
using System.Web.Script.Serialization;

namespace IscsNas
{
	internal sealed class CampusPreferencesStore
	{
		private sealed class StoredCampus
		{
			public int Version { get; set; }

			public string SelectedSsid { get; set; }

			public string SelectedAccountId { get; set; }

			public bool AutomaticAuthentication { get; set; }

			public bool UseEthernet { get; set; }

			public string EthernetInterfaceId { get; set; }

			public List<StoredAccount> Accounts { get; set; }
		}

		private sealed class StoredAccount
		{
			public string Id { get; set; }

			public string Username { get; set; }

			public string ProtectedPassword { get; set; }

			public bool RememberPassword { get; set; }
		}

		private const int MaximumBytes = 1048576;

		private readonly object sync = new object();

		private static readonly byte[] Entropy = Encoding.UTF8.GetBytes("ISCS-OfficeAssistant/campus/v1/password");

		public string DataPath { get; private set; }

		public string LoadError { get; private set; }

		public CampusPreferencesStore()
			: this(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ISCS-OfficeAssistant", "campus.json"))
		{
		}

		public CampusPreferencesStore(string path)
		{
			if (string.IsNullOrWhiteSpace(path))
			{
				throw new ArgumentException("账号设置路径不能为空。", "path");
			}
			DataPath = Path.GetFullPath(path);
		}

		public CampusPreferences Load(string initialSsid = "ISCS Lab-WIFI_5G")
		{
			lock (sync)
			{
				LoadError = null;
				try
				{
					if (!File.Exists(DataPath))
					{
						CampusPreferences campusPreferences = new CampusPreferences();
						campusPreferences.SelectedSsid = initialSsid;
						return campusPreferences;
					}
					if (new FileInfo(DataPath).Length > 1048576)
					{
						throw new InvalidDataException();
					}
					JavaScriptSerializer javaScriptSerializer = new JavaScriptSerializer();
					javaScriptSerializer.MaxJsonLength = 1048576;
					javaScriptSerializer.RecursionLimit = 20;
					JavaScriptSerializer javaScriptSerializer2 = javaScriptSerializer;
					StoredCampus storedCampus = javaScriptSerializer2.Deserialize<StoredCampus>(File.ReadAllText(DataPath, Encoding.UTF8));
					if (storedCampus == null || (storedCampus.Version != 1 && storedCampus.Version != 2))
					{
						throw new InvalidDataException();
					}
					CampusPreferences campusPreferences2 = new CampusPreferences();
					campusPreferences2.SelectedSsid = storedCampus.SelectedSsid;
					campusPreferences2.SelectedAccountId = storedCampus.SelectedAccountId;
					campusPreferences2.AutomaticAuthentication = storedCampus.AutomaticAuthentication;
					campusPreferences2.UseEthernet = storedCampus.UseEthernet;
					campusPreferences2.EthernetInterfaceId = storedCampus.EthernetInterfaceId;
					CampusPreferences campusPreferences3 = campusPreferences2;
					foreach (StoredAccount item in storedCampus.Accounts ?? new List<StoredAccount>())
					{
						if (item == null)
						{
							continue;
						}
						CampusAccount campusAccount = new CampusAccount();
						campusAccount.Id = item.Id;
						campusAccount.Username = item.Username;
						campusAccount.RememberPassword = item.RememberPassword;
						campusAccount.Password = "";
						CampusAccount campusAccount2 = campusAccount;
						if (item.RememberPassword && !string.IsNullOrEmpty(item.ProtectedPassword))
						{
							try
							{
								campusAccount2.Password = Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(item.ProtectedPassword), Entropy, DataProtectionScope.CurrentUser));
							}
							catch (Exception ex)
							{
								if (Fatal(ex))
								{
									throw;
								}
								LoadError = "部分校园网密码无法读取，请重新输入并保存。原设置已保留。";
								campusPreferences3.AutomaticAuthentication = false;
							}
						}
						campusPreferences3.Accounts.Add(campusAccount2);
					}
					campusPreferences3.Normalize();
					return campusPreferences3;
				}
				catch (Exception ex2)
				{
					if (Fatal(ex2))
					{
						throw;
					}
					LoadError = "校园网账号设置无法读取，已暂停自动认证。原设置文件已保留。";
					CampusPreferences campusPreferences4 = new CampusPreferences();
					campusPreferences4.SelectedSsid = initialSsid;
					return campusPreferences4;
				}
			}
		}

		public bool TrySave(CampusPreferences preferences, out string error)
		{
			if (preferences == null)
			{
				throw new ArgumentNullException("preferences");
			}
			lock (sync)
			{
				error = null;
				string text = null;
				try
				{
					CampusPreferences campusPreferences = preferences.Clone();
					campusPreferences.Normalize();
					StoredCampus storedCampus = new StoredCampus();
					storedCampus.Version = 2;
					storedCampus.SelectedSsid = campusPreferences.SelectedSsid;
					storedCampus.SelectedAccountId = campusPreferences.SelectedAccountId;
					storedCampus.UseEthernet = campusPreferences.UseEthernet;
					storedCampus.EthernetInterfaceId = campusPreferences.EthernetInterfaceId;
					storedCampus.AutomaticAuthentication = campusPreferences.AutomaticAuthentication;
					storedCampus.Accounts = new List<StoredAccount>();
					StoredCampus storedCampus2 = storedCampus;
					foreach (CampusAccount account in campusPreferences.Accounts)
					{
						storedCampus2.Accounts.Add(new StoredAccount
						{
							Id = account.Id,
							Username = account.Username,
							RememberPassword = account.RememberPassword,
							ProtectedPassword = ((account.RememberPassword && account.Password.Length > 0) ? Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(account.Password), Entropy, DataProtectionScope.CurrentUser)) : "")
						});
						if (account.Id == campusPreferences.SelectedAccountId && !account.RememberPassword)
						{
							storedCampus2.AutomaticAuthentication = false;
						}
					}
					string directoryName = Path.GetDirectoryName(DataPath);
					Directory.CreateDirectory(directoryName);
					text = Path.Combine(directoryName, ".campus-" + Guid.NewGuid().ToString("N") + ".tmp");
					byte[] bytes = new UTF8Encoding(false).GetBytes(new JavaScriptSerializer
					{
						MaxJsonLength = 1048576
					}.Serialize(storedCampus2));
					if (bytes.Length > 1048576)
					{
						throw new InvalidDataException();
					}
					using (FileStream fileStream = new FileStream(text, FileMode.CreateNew, FileAccess.Write, FileShare.None))
					{
						fileStream.Write(bytes, 0, bytes.Length);
						fileStream.Flush(true);
					}
					if (File.Exists(DataPath))
					{
						File.Replace(text, DataPath, string.IsNullOrEmpty(LoadError) ? null : Path.Combine(directoryName, "campus.invalid-" + Guid.NewGuid().ToString("N") + ".json"));
					}
					else
					{
						File.Move(text, DataPath);
					}
					text = null;
					LoadError = null;
					return true;
				}
				catch (Exception ex)
				{
					if (Fatal(ex))
					{
						throw;
					}
					error = "无法保存校园网账号设置，请检查文件夹权限或磁盘空间。";
					return false;
				}
				finally
				{
					if (text != null)
					{
						try
						{
							File.Delete(text);
						}
						catch (IOException)
						{
						}
						catch (UnauthorizedAccessException)
						{
						}
					}
				}
			}
		}

		private static bool Fatal(Exception ex)
		{
			if (!(ex is OutOfMemoryException) && !(ex is StackOverflowException))
			{
				return ex is AccessViolationException;
			}
			return true;
		}
	}
}
