using System;
using System.IO;
using System.Runtime.Serialization;
using System.Text;
using System.Xml;

namespace IscsNas
{
	internal sealed class OfficePreferencesStore
	{
		private readonly object sync = new object();

		public string DataPath { get; private set; }

		public string LoadError { get; private set; }

		public OfficePreferencesStore()
			: this(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ISCS-OfficeAssistant", "settings.xml"))
		{
		}

		public OfficePreferencesStore(string path)
		{
			if (string.IsNullOrWhiteSpace(path))
			{
				throw new ArgumentException("设置文件路径不能为空。", "path");
			}
			DataPath = Path.GetFullPath(path);
		}

		public OfficePreferences Load()
		{
			lock (sync)
			{
				LoadError = null;
				try
				{
					if (!File.Exists(DataPath))
					{
						return new OfficePreferences();
					}
					if (new FileInfo(DataPath).Length > 65536)
					{
						throw new InvalidDataException("设置文件过大。");
					}
					using (FileStream input = new FileStream(DataPath, FileMode.Open, FileAccess.Read, FileShare.Read))
					{
						using (XmlReader reader = XmlReader.Create(input, new XmlReaderSettings
						{
							DtdProcessing = DtdProcessing.Prohibit,
							XmlResolver = null,
							MaxCharactersInDocument = 65536L
						}))
						{
							OfficePreferences officePreferences = (OfficePreferences)new DataContractSerializer(typeof(OfficePreferences)).ReadObject(reader);
							if (officePreferences == null)
							{
								throw new InvalidDataException("设置文件为空。");
							}
							officePreferences.Normalize();
							return officePreferences;
						}
					}
				}
				catch (Exception ex)
				{
					if (IsFatal(ex))
					{
						throw;
					}
					LoadError = "办公设置无法读取，本次使用默认值。原文件已保留：" + ex.Message;
					return new OfficePreferences();
				}
			}
		}

		public bool TrySave(OfficePreferences preferences, out string error)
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
					OfficePreferences officePreferences = preferences.Clone();
					officePreferences.Normalize();
					string directoryName = Path.GetDirectoryName(DataPath);
					Directory.CreateDirectory(directoryName);
					text = Path.Combine(directoryName, ".office-settings-" + Guid.NewGuid().ToString("N") + ".tmp");
					using (FileStream fileStream = new FileStream(text, FileMode.CreateNew, FileAccess.Write, FileShare.None))
					{
						using (XmlWriter writer = XmlWriter.Create(fileStream, new XmlWriterSettings
						{
							Encoding = new UTF8Encoding(false),
							Indent = true,
							CloseOutput = false
						}))
						{
							new DataContractSerializer(typeof(OfficePreferences)).WriteObject(writer, officePreferences);
						}
						fileStream.Flush(true);
					}
					if (File.Exists(DataPath))
					{
						string destinationBackupFileName = (string.IsNullOrEmpty(LoadError) ? null : Path.Combine(directoryName, Path.GetFileNameWithoutExtension(DataPath) + ".invalid-" + Guid.NewGuid().ToString("N") + ".xml"));
						File.Replace(text, DataPath, destinationBackupFileName);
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
					if (IsFatal(ex))
					{
						throw;
					}
					error = "无法保存办公设置：" + ex.Message;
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

		private static bool IsFatal(Exception ex)
		{
			if (!(ex is OutOfMemoryException) && !(ex is StackOverflowException))
			{
				return ex is AccessViolationException;
			}
			return true;
		}
	}
}
