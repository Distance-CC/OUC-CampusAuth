using System;
using System.IO;
using System.Threading;
using System.Windows.Forms;
using IscsNas;

namespace IscsCampus
{
	internal static class Program
	{
		internal const string Product = "OUC校园网自动认证工具";

		internal const string Author = "远方CC";

		internal const string Folder = "OUC-CampusAuth";

		private const string LegacyFolder = "ISCS-CampusAssistant";

		[STAThread]
		private static void Main(string[] args)
		{
			bool flag = Array.Exists(args, (string arg) => string.Equals(arg, "--startup", StringComparison.OrdinalIgnoreCase));
			using (EventWaitHandle eventWaitHandle = new EventWaitHandle(false, EventResetMode.AutoReset, "Local\\ISCS.CampusAssistant.Show." + Environment.UserName))
			{
				bool createdNew;
				using (new Mutex(true, "Local\\ISCS.CampusAssistant.Instance." + Environment.UserName, out createdNew))
				{
					if (!createdNew)
					{
						if (!flag)
						{
							eventWaitHandle.Set();
						}
						return;
					}
					Application.EnableVisualStyles();
					Application.SetCompatibleTextRenderingDefault(false);
					string folderPath = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
					string text = Path.Combine(folderPath, "ISCS-CampusAssistant");
					string data = ((File.Exists(Path.Combine(text, "campus.json")) || File.Exists(Path.Combine(text, "settings.xml"))) ? text : Path.Combine(folderPath, "OUC-CampusAuth"));
					OfficeStartup officeStartup = new OfficeStartup("OUC校园网自动认证工具", "OUC-CampusAuth", "OUC校园网自动认证工具");
					CampusWindow form = new CampusWindow(data, officeStartup, flag, false);
					try
					{
						try
						{
							MigrateStartup(officeStartup, new OfficeStartup("校园网认证助手", "ISCS-CampusAssistant", "ISCSCampusAssistant"));
						}
						catch (Exception)
						{
							form.ShowStartupMigrationWarning();
						}
						IntPtr handle = form.Handle;
						RegisteredWaitHandle registeredWaitHandle = ThreadPool.RegisterWaitForSingleObject(eventWaitHandle, delegate
						{
							try
							{
								form.BeginInvoke(new Action(form.RestoreWindow));
							}
							catch (InvalidOperationException)
							{
							}
						}, null, -1, false);
						try
						{
							Application.Run(form);
						}
						finally
						{
							registeredWaitHandle.Unregister(null);
						}
					}
					finally
					{
						if (form != null)
						{
							((IDisposable)form).Dispose();
						}
					}
				}
			}
		}

		internal static void MigrateStartup(OfficeStartup current, OfficeStartup previous)
		{
			if (previous.Enabled)
			{
				current.SetEnabled(true);
				previous.SetEnabled(false);
			}
		}
	}
}
