using System;
using System.Drawing;
using System.Security;
using System.Windows.Forms;
using IscsNas;

namespace IscsCampus
{
	internal sealed class CampusSettings : Form
	{
		private readonly CheckBox startup = new ToggleSwitch
		{
			Text = "登录 Windows 后自动启动到托盘",
			BackColor = OfficeTheme.Background,
			AutoSize = true
		};

		private readonly CheckBox notify = new ToggleSwitch
		{
			Text = "认证异常时显示通知",
			BackColor = OfficeTheme.Background,
			AutoSize = true
		};

		private readonly CheckBox hide = new ToggleSwitch
		{
			Text = "关闭窗口时继续在托盘运行",
			BackColor = OfficeTheme.Background,
			AutoSize = true
		};

		private readonly ComboBox interval = new WheelSafeComboBox
		{
			DropDownStyle = ComboBoxStyle.DropDownList,
			FlatStyle = FlatStyle.Flat,
			BackColor = OfficeTheme.Surface,
			ForeColor = OfficeTheme.Ink,
			Width = 180,
			Margin = new Padding(3, 4, 3, 12)
		};

		private readonly int[] seconds = new int[4] { 30, 60, 120, 300 };

		private readonly OfficePreferences original;

		internal bool StartupEditable
		{
			get
			{
				return startup.Enabled;
			}
		}

		internal OfficePreferences Value
		{
			get
			{
				OfficePreferences officePreferences = original.Clone();
				officePreferences.AuthenticationIntervalSeconds = seconds[interval.SelectedIndex];
				officePreferences.ReconnectLabWifi = false;
				officePreferences.StartWithWindows = startup.Checked;
				officePreferences.NotifyOnProblem = notify.Checked;
				officePreferences.CloseBehavior = (hide.Checked ? OfficeCloseBehavior.MinimizeToTray : OfficeCloseBehavior.Exit);
				return officePreferences;
			}
		}

		internal CampusSettings(OfficePreferences options, OfficeStartup registration)
		{
			original = options;
			Text = "校园网认证设置";
			Font = new Font("Microsoft YaHei UI", 9.5f);
			BackColor = OfficeTheme.Background;
			ForeColor = OfficeTheme.Ink;
			base.AutoScaleMode = AutoScaleMode.Font;
			base.StartPosition = FormStartPosition.CenterParent;
			base.FormBorderStyle = FormBorderStyle.FixedDialog;
			base.MinimizeBox = (base.MaximizeBox = false);
			AutoSize = true;
			base.AutoSizeMode = AutoSizeMode.GrowAndShrink;
			base.ShowInTaskbar = false;
			FlowLayoutPanel flowLayoutPanel = new FlowLayoutPanel
			{
				FlowDirection = FlowDirection.TopDown,
				WrapContents = false,
				Padding = new Padding(22),
				AutoSize = true,
				AutoSizeMode = AutoSizeMode.GrowAndShrink
			};
			base.Controls.Add(flowLayoutPanel);
			flowLayoutPanel.Controls.Add(new Label
			{
				Text = "自动检测间隔",
				Font = new Font(Font, FontStyle.Bold),
				AutoSize = true
			});
			interval.Items.AddRange(new object[4] { "30 秒", "1 分钟", "2 分钟", "5 分钟" });
			int selected = Array.IndexOf(seconds, options.AuthenticationIntervalSeconds);
			interval.SelectedIndex = selected < 0 ? 1 : selected;
			flowLayoutPanel.Controls.Add(interval);
			flowLayoutPanel.Controls.Add(startup);
			flowLayoutPanel.Controls.Add(notify);
			flowLayoutPanel.Controls.Add(hide);
			try
			{
				startup.Checked = registration.Enabled;
			}
			catch (SecurityException)
			{
				ShowStartupUnavailable();
			}
			catch (UnauthorizedAccessException)
			{
				ShowStartupUnavailable();
			}
			notify.Checked = options.NotifyOnProblem;
			hide.Checked = options.CloseBehavior != OfficeCloseBehavior.Exit;
			FlowLayoutPanel flowLayoutPanel2 = new FlowLayoutPanel
			{
				AutoSize = true,
				Margin = new Padding(0, 12, 0, 0)
			};
			var button = new ModernButton
			{
				Text = "保存",
				Primary = true,
				IconName = "check",
				Size = new Size(99, 35),
				DialogResult = DialogResult.OK
			};
			var button2 = new ModernButton
			{
				Text = "取消",
				Size = new Size(86, 35),
				DialogResult = DialogResult.Cancel
			};
			flowLayoutPanel2.Controls.Add(button);
			flowLayoutPanel2.Controls.Add(button2);
			flowLayoutPanel.Controls.Add(flowLayoutPanel2);
			base.AcceptButton = button;
			base.CancelButton = button2;
		}

		private void ShowStartupUnavailable()
		{
			startup.Enabled = false;
			startup.Checked = original.StartWithWindows;
			startup.Text = "自启动设置受 Windows 权限限制";
		}
	}
}
