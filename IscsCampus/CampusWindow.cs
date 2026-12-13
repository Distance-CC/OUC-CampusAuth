using System;
using System.Drawing;
using System.IO;
using System.Net.NetworkInformation;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows.Forms;
using IscsNas;

namespace IscsCampus
{
	internal sealed class CampusWindow : Form
	{
		private readonly CampusPage page;

		private readonly OfficeStartup startup;

		private readonly OfficePreferencesStore store;

		private OfficePreferences options;

		private readonly NotifyIcon tray = new NotifyIcon();

		private readonly ContextMenuStrip menu = new ContextMenuStrip();

		private readonly Timer timer = new Timer();

		private readonly Label status = new Label();

		private readonly bool preview;

		private bool working;

		private bool closing;

		private bool exitRequested;

		private bool initialized;

		private readonly bool startHidden;

		internal CampusWindow(string data, OfficeStartup startupRegistration, bool background, bool previewMode)
		{
			preview = previewMode;
			startHidden = background;
			startup = startupRegistration;
			store = new OfficePreferencesStore(Path.Combine(data, "settings.xml"));
			options = store.Load();
			Text = "OUC校园网自动认证工具 " + typeof(CampusWindow).Assembly.GetName().Version.ToString(3);
			base.Icon = BrandAssets.LoadApplicationIcon();
			Font = new Font("Microsoft YaHei UI", 9f);
			BackColor = OfficeTheme.Background;
			base.AutoScaleDimensions = new SizeF(96f, 96f);
			base.AutoScaleMode = AutoScaleMode.Dpi;
			base.StartPosition = FormStartPosition.CenterScreen;
			Rectangle workingArea = Screen.FromPoint(Cursor.Position).WorkingArea;
			MinimumSize = new Size(Math.Min(620, workingArea.Width), Math.Min(450, workingArea.Height));
			base.Size = new Size(Math.Min(1130, workingArea.Width), Math.Min(900, workingArea.Height));
			if (startHidden)
			{
				base.WindowState = FormWindowState.Minimized;
				base.ShowInTaskbar = false;
			}
			TableLayoutPanel tableLayoutPanel = new TableLayoutPanel
			{
				Dock = DockStyle.Fill,
				ColumnCount = 1,
				RowCount = 2,
				Margin = Padding.Empty
			};
			tableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
			tableLayoutPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
			tableLayoutPanel.RowStyles.Add(new RowStyle(SizeType.AutoSize));
			base.Controls.Add(tableLayoutPanel);
			page = new CampusPage(preview, new CampusPreferencesStore(Path.Combine(data, "campus.json")), new CampusService(), true, InternetConnectivityProbe.Check, false, CreateHeading());
			page.CanRun = () => !closing;
			page.SetAuthenticationInterval(options.AuthenticationIntervalSeconds);
			page.SummaryChanged += delegate
			{
				UpdateStatus();
			};
			page.AutomaticChanged += async delegate
			{
				UpdateTimer();
				await ScheduledAsync();
			};
			page.AuthenticationProblem += delegate(string message)
			{
				if (options.NotifyOnProblem && !closing && !preview)
				{
					tray.ShowBalloonTip(5000, "OUC校园网自动认证工具", message, ToolTipIcon.Warning);
				}
			};
			tableLayoutPanel.Controls.Add(page, 0, 0);
			FlowLayoutPanel flowLayoutPanel = new FlowLayoutPanel
			{
				AutoSize = true,
				Dock = DockStyle.Fill,
				Padding = new Padding(17, 6, 12, 8),
				BackColor = OfficeTheme.Surface
			};
			AddButton(flowLayoutPanel, "设置", delegate
			{
				EditSettings();
			});
			AddButton(flowLayoutPanel, "使用说明", delegate
			{
				ShowGuide();
			});
			status.AutoSize = true;
			status.Margin = new Padding(10, 9, 0, 0);
			status.ForeColor = OfficeTheme.Amber;
			flowLayoutPanel.Controls.Add(status);
			tableLayoutPanel.Controls.Add(flowLayoutPanel, 0, 1);
			menu.Items.Add("打开校园网认证", null, delegate
			{
				RestoreWindow();
			});
			ToolStripItem trayQuery = menu.Items.Add("仅检测认证状态", null, async delegate
			{
				if (CanRefresh())
				{
					await page.RefreshStatusAsync(false);
				}
			});
			menu.Opening += delegate
			{
				trayQuery.Enabled = CanRefresh();
			};
			menu.Items.Add("退出", null, delegate
			{
				exitRequested = true;
				Close();
			});
			tray.Icon = base.Icon;
			tray.ContextMenuStrip = menu;
			tray.DoubleClick += delegate
			{
				RestoreWindow();
			};
			tray.Visible = !preview;
			UpdateStatus();
			timer.Tick += async delegate
			{
				await ScheduledAsync();
			};
			base.Shown += async delegate
			{
				if (!closing && !preview)
				{
					initialized = true;
					if (startHidden)
					{
						Hide();
					}
					try
					{
						startup.UpdateIfEnabled();
					}
					catch
					{
						status.Text = "自启动副本更新失败，请在设置中重新保存。";
					}
					UpdateTimer();
					await page.RefreshStatusAsync(true);
					await ScheduledAsync();
				}
			};
			if (!preview)
			{
				NetworkChange.NetworkAddressChanged += NetworkChanged;
			}
		}

		private void NetworkChanged(object sender, EventArgs args)
		{
			if (!base.IsHandleCreated || closing)
			{
				return;
			}
			try
			{
				BeginInvoke((Action)delegate
				{
					if (!closing)
					{
						page.InvalidateStatusSummary();
					}
				});
			}
			catch (InvalidOperationException)
			{
			}
		}

		internal void ShowStartupMigrationWarning()
		{
			status.Text = "请在设置中核对自启动选项。";
		}

		private static Control CreateHeading()
		{
			var banner = new CardPanel
			{
				Dock = DockStyle.Fill,
				Radius = 19,
				FillColor = OfficeTheme.Header,
				GradientEnd = OfficeTheme.HeaderEnd,
				BorderColor = Color.Transparent,
				Padding = new Padding(16, 8, 16, 8),
				Margin = new Padding(0, 0, 0, 12)
			};
			var columns = new TableLayoutPanel
			{
				Dock = DockStyle.Fill,
				BackColor = Color.Transparent,
				ColumnCount = 2,
				RowCount = 1,
				Margin = Padding.Empty
			};
			columns.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 58f));
			columns.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
			columns.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

			var emblem = new CardPanel
			{
				Anchor = AnchorStyles.Left,
				Size = new Size(43, 43),
				Radius = 12,
				FillColor = OfficeTheme.Highlight,
				BorderColor = Color.Transparent,
				Margin = Padding.Empty,
				Padding = new Padding(6)
			};
			emblem.Controls.Add(new OfficeIconView
			{
				Dock = DockStyle.Fill,
				IconName = "wifi",
				IconColor = OfficeTheme.Header
			});

			var text = new Panel { Dock = DockStyle.Fill, BackColor = Color.Transparent, Margin = Padding.Empty };
			text.Controls.Add(new Label
			{
				Text = "OUC 校园网自动认证工具",
				Name = "productTitle",
				Font = new Font("Microsoft YaHei UI", 17.5f, FontStyle.Bold),
				Dock = DockStyle.Fill,
				Margin = Padding.Empty,
				BackColor = Color.Transparent,
				ForeColor = Color.White,
				TextAlign = ContentAlignment.MiddleLeft,
				AutoEllipsis = true
			});
			columns.Controls.Add(emblem, 0, 0);
			columns.Controls.Add(text, 1, 0);
			banner.Controls.Add(columns);
			return banner;
		}

		private static void AddButton(Control parent, string label, EventHandler click)
		{
			var button = new ModernButton
			{
				Text = label,
				IconName = label == "设置" ? "settings-2" : "circle-question-mark",
				Size = new Size(label == "设置" ? 92 : 112, 33),
				Ghost = true
			};
			button.Click += click;
			parent.Controls.Add(button);
		}

		private void UpdateStatus()
		{
			if (!closing)
			{
				tray.Text = "OUC校园网自动认证工具 · " + page.TrayStatus + (page.AutomaticEnabled ? " · 自动认证开启" : " · 自动认证关闭");
			}
		}

		private bool CanRefresh()
		{
			if (!closing && !working && !page.IsOperationBusy)
			{
				return !page.IsReadOnlyChecking;
			}
			return false;
		}

		private void UpdateTimer()
		{
			timer.Interval = options.AuthenticationIntervalSeconds * 1000;
			timer.Enabled = initialized && !closing && page.AutomaticEnabled;
		}

		private async Task ScheduledAsync()
		{
			if (!initialized || closing || preview || working || page.IsOperationBusy || page.IsReadOnlyChecking)
			{
				return;
			}
			working = true;
			UpdateStatus();
			try
			{
				if (page.AutomaticEnabled)
				{
					await page.RunAutomaticAsync();
				}
			}
			finally
			{
				working = false;
				UpdateStatus();
			}
		}

		private void EditSettings()
		{
			using (CampusSettings campusSettings = new CampusSettings(options, startup))
			{
				if (campusSettings.ShowDialog(this) != DialogResult.OK)
				{
					return;
				}
				OfficePreferences value = campusSettings.Value;
				string error;
				if (!store.TrySave(value, out error))
				{
					MessageBox.Show(this, error);
					return;
				}
				options = value;
				page.SetAuthenticationInterval(value.AuthenticationIntervalSeconds);
				UpdateTimer();
				try
				{
					if (campusSettings.StartupEditable && startup.Enabled != value.StartWithWindows)
					{
						startup.SetEnabled(value.StartWithWindows);
					}
				}
				catch (Exception ex)
				{
					MessageBox.Show(this, "自启动设置未生效。" + ex.Message);
				}
			}
		}

		private void ShowGuide()
		{
			Form form = new Form();
			form.Text = "校园网认证使用说明";
			form.StartPosition = FormStartPosition.CenterParent;
			form.Size = new Size(Math.Min(720, base.Width), Math.Min(640, base.Height));
			form.Icon = base.Icon;
			form.Font = Font;
			form.BackColor = OfficeTheme.Background;
			form.Padding = new Padding(14);
			using (Form form2 = form)
			{
				using (StreamReader streamReader = new StreamReader(Assembly.GetExecutingAssembly().GetManifestResourceStream("Campus.Guide")))
				{
					TextBox textBox = new TextBox();
					textBox.Dock = DockStyle.Fill;
					textBox.Multiline = true;
					textBox.ReadOnly = true;
					textBox.ScrollBars = ScrollBars.Vertical;
					textBox.BackColor = OfficeTheme.Surface;
					textBox.ForeColor = OfficeTheme.Ink;
					textBox.BorderStyle = BorderStyle.None;
					textBox.Text = streamReader.ReadToEnd().Replace("\r\n", "\n").Replace("\n", "\r\n");
					TextBox value = textBox;
					form2.Controls.Add(value);
					form2.ShowDialog(this);
				}
			}
		}

		protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
		{
			if (keyData == Keys.F1)
			{
				ShowGuide();
				return true;
			}
			return base.ProcessCmdKey(ref msg, keyData);
		}

		internal void RestoreWindow()
		{
			if (!closing)
			{
				base.ShowInTaskbar = true;
				Show();
				base.WindowState = FormWindowState.Normal;
				Activate();
			}
		}

		protected override void OnFormClosing(FormClosingEventArgs e)
		{
			if (!preview && e.CloseReason == CloseReason.UserClosing && !exitRequested && options.CloseBehavior != OfficeCloseBehavior.Exit)
			{
				e.Cancel = true;
				Hide();
				return;
			}
			closing = true;
			timer.Stop();
			page.Shutdown();
			base.OnFormClosing(e);
		}

		protected override void Dispose(bool disposing)
		{
			if (disposing && !closing)
			{
				closing = true;
				if (page != null)
				{
					page.Shutdown();
				}
			}
			if (disposing)
			{
				if (!preview)
				{
					NetworkChange.NetworkAddressChanged -= NetworkChanged;
				}
				timer.Dispose();
				tray.Visible = false;
				tray.Dispose();
				menu.Dispose();
			}
			base.Dispose(disposing);
		}
	}
}
