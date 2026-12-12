using System;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using Microsoft.Win32;

namespace IscsNas
{
	internal sealed class OfficeStartup
	{
		private const string RunKey = "Software\\Microsoft\\Windows\\CurrentVersion\\Run";

		private readonly string source;

		private readonly string root;

		private readonly string productName;

		private readonly Func<string> read;

		private readonly Action<string> write;

		private readonly Version version;

		internal bool Enabled
		{
			get
			{
				return !string.IsNullOrWhiteSpace(read());
			}
		}

		internal string ManagedPath
		{
			get
			{
				return ManagedPathFor(version);
			}
		}

		internal OfficeStartup()
			: this("ISCS实验室办公助手", "ISCS-OfficeAssistant", "ISCSOfficeAssistant")
		{
		}

		internal OfficeStartup(string name, string dataFolder, string registryValue)
			: this(Assembly.GetEntryAssembly().Location, Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), dataFolder, "Startup"), Assembly.GetEntryAssembly().GetName().Version, () => ReadRun(registryValue), delegate(string value)
			{
				WriteRun(registryValue, value);
			}, name)
		{
		}

		internal OfficeStartup(string executable, string directory, Version build, Func<string> readValue, Action<string> writeValue, string name = "ISCS实验室办公助手")
		{
			source = Path.GetFullPath(executable);
			root = Path.GetFullPath(directory);
			version = build;
			read = readValue;
			write = writeValue;
			productName = name;
		}

		private string ManagedPathFor(Version release)
		{
			return Path.Combine(root, release.ToString(), productName + "-" + release.ToString(2) + ".exe");
		}

		internal static string Command(string path)
		{
			if (string.IsNullOrWhiteSpace(path) || path.IndexOf('"') >= 0 || path.IndexOfAny(new char[3] { '\r', '\n', '\0' }) >= 0)
			{
				throw new ArgumentException("自启动程序路径无效。");
			}
			string text = "\"" + Path.GetFullPath(path) + "\" --startup";
			if (text.Length > 260)
			{
				throw new IOException("当前用户目录路径过长，无法登记 Windows 自启动。");
			}
			return text;
		}

		internal void SetEnabled(bool enabled)
		{
			if (!enabled)
			{
				write(null);
				if (Enabled)
				{
					throw new IOException("未能取消自启动登记。");
				}
				return;
			}
			string managedPath = ManagedPath;
			string text = Command(managedPath);
			if (!string.Equals(source, managedPath, StringComparison.OrdinalIgnoreCase))
			{
				Directory.CreateDirectory(Path.GetDirectoryName(managedPath));
				if (!File.Exists(managedPath) || Hash(source) != Hash(managedPath))
				{
					string text2 = managedPath + "." + Guid.NewGuid().ToString("N") + ".tmp";
					try
					{
						File.Copy(source, text2, false);
						if (Hash(source) != Hash(text2))
						{
							throw new IOException("自启动副本校验失败，未登记。");
						}
						if (File.Exists(managedPath))
						{
							File.Replace(text2, managedPath, null);
						}
						else
						{
							File.Move(text2, managedPath);
						}
					}
					finally
					{
						if (File.Exists(text2))
						{
							File.Delete(text2);
						}
					}
				}
			}
			write(text);
			if (string.Equals(read(), text, StringComparison.Ordinal))
			{
				return;
			}
			throw new IOException("自启动登记复核失败。");
		}

		internal void UpdateIfEnabled(Version renumberedFrom = null, string previousName = null)
		{
			string text = read();
			if (string.IsNullOrWhiteSpace(text))
			{
				return;
			}
			int num = text.IndexOf('"', 1);
			if (text.StartsWith("\"", StringComparison.Ordinal) && num > 1)
			{
				string text2 = text.Substring(1, num - 1);
				if (text2.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
				{
					Version result;
					if (Version.TryParse(Path.GetFileName(Path.GetDirectoryName(text2)), out result) && result > version)
					{
						if (result != renumberedFrom)
						{
							return;
						}
						string path = Path.Combine(root, result.ToString(), (previousName ?? productName) + "-" + result.ToString(2) + ".exe");
						if (!string.Equals(text, Command(path), StringComparison.OrdinalIgnoreCase))
						{
							return;
						}
					}
					if (string.Equals(text2, ManagedPath, StringComparison.OrdinalIgnoreCase) && File.Exists(text2) && (string.Equals(source, text2, StringComparison.OrdinalIgnoreCase) || Hash(source) == Hash(text2)))
					{
						return;
					}
				}
			}
			SetEnabled(true);
		}

		private static string Hash(string path)
		{
			using (SHA256 sHA = SHA256.Create())
			{
				using (FileStream inputStream = File.OpenRead(path))
				{
					return Convert.ToBase64String(sHA.ComputeHash(inputStream));
				}
			}
		}

		private static string ReadRun(string name)
		{
			using (RegistryKey registryKey = Registry.CurrentUser.OpenSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run"))
			{
				return (registryKey == null) ? null : (registryKey.GetValue(name) as string);
			}
		}

		private static void WriteRun(string name, string value)
		{
			using (RegistryKey registryKey = Registry.CurrentUser.CreateSubKey("Software\\Microsoft\\Windows\\CurrentVersion\\Run"))
			{
				if (value == null)
				{
					registryKey.DeleteValue(name, false);
				}
				else
				{
					registryKey.SetValue(name, value, RegistryValueKind.String);
				}
			}
		}
	}
}
