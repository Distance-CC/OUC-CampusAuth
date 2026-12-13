using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;
using System.Net.NetworkInformation;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using OucCampusGuard;

namespace IscsNas
{
	internal sealed class CampusPage : UserControl
	{
		private sealed class EthernetChoice
		{
			internal readonly string Id;

			internal readonly string Text;

			internal EthernetChoice(string id, string text)
			{
				Id = id;
				Text = text;
			}

			public override string ToString()
			{
				return Text;
			}
		}

		private sealed class AccountChoice
		{
			internal readonly CampusAccount Account;

			internal AccountChoice(CampusAccount account)
			{
				Account = account;
			}

			public override string ToString()
			{
				if (Account != null)
				{
					return Account.Username;
				}
				return "新账号（输入后可保存）";
			}
		}

		private bool summaryStale;

		private readonly bool preview;

		private readonly CampusPreferencesStore store;

		private readonly CampusService service;

		private readonly Func<CancellationToken, InternetConnectivityResult> inspectInternet;

		private readonly Func<CancellationToken, NetworkInternetReport> inspectNetworkInternet;

		private CampusPreferences preferences;

		private readonly ComboBox ssid = new WheelSafeComboBox();

		private readonly ComboBox ethernet = new WheelSafeComboBox();

		private readonly ListBox accounts = new ListBox();

		private readonly ModernButton newAccount = new ModernButton();

		private readonly Label accountsCount = new Label();

		private readonly Label emptyAccounts = new Label();

		private readonly Label selectedAccount = new Label();

		private TableLayoutPanel contentLayout;

		private TableLayoutPanel accountWorkspace;

		private TableLayoutPanel configurationLayout;

		private Control savedAccountsCard;

		private Control configurationCard;

		private bool adaptingAccountLayout;

		private bool accountLayoutQueued;

		private bool? stackedAccounts;

		private readonly ModernButton wirelessMode = new ModernButton();

		private readonly ModernButton wiredMode = new ModernButton();

		private readonly Label targetCaption = new Label();

		private readonly TextBox username = new TextBox();

		private readonly TextBox password = new TextBox();

		private readonly TextBox history = new TextBox();

		private readonly ToggleSwitch remember = new ToggleSwitch();

		private readonly ToggleSwitch automatic = new ToggleSwitch();

		private readonly ModernButton refreshWifi = new ModernButton();

		private readonly ModernButton saveAccount = new ModernButton();

		private readonly ModernButton deleteAccount = new ModernButton();

		private readonly ModernButton query = new ModernButton();

		private readonly ModernButton authenticate = new ModernButton();

		private readonly ModernButton checkInternet = new ModernButton();

		private readonly Label title = new Label();

		private readonly Label detail = new Label();

		private readonly Label network = new Label();

		private readonly Label identity = new Label();

		private readonly Label internet = new Label();

		private readonly Label wifiInternet = new Label();

		private readonly Label wiredInternet = new Label();

		private readonly Label policy = new Label();

		private readonly Label accountNotice = new Label();

		private readonly Label schedule = new Label();

		private readonly ToolTip tips = new ToolTip
		{
			AutoPopDelay = 15000
		};

		private CancellationTokenSource cancellation;

		private CancellationTokenSource wifiRecoveryCancellation;

		private CancellationTokenSource internetCancellation;

		private Task internetTask = Task.FromResult(0);

		private bool internetChecking;

		private bool networkEventsSubscribed;

		private bool internetRefreshQueued;

		private int internetGeneration;

		private DateTime internetCheckedUtc = DateTime.MinValue;

		private Task readTask = Task.FromResult(0);

		private Task automaticTask = Task.FromResult(0);

		private Task<bool> wifiRecoveryTask = Task.FromResult(false);

		private bool busy;

		private bool reading;

		private bool applying;

		private bool stopped;

		private bool pendingTarget;

		private bool automaticChecking;

		private bool wifiRecoveryChecking;

		private bool wifiConnectionIndependent;

		private int selectionVersion;

		private int authenticationIntervalSeconds = 60;

		private string pendingRecoverySsid = "";

		private string lastReport = "";

		private string lastNotification = "";

		private string draftAccountId = "";

		internal string TrayStatus
		{
			get
			{
				if (busy)
				{
					return "操作中";
				}
				if (reading)
				{
					return "检测中";
				}
				if (summaryStale)
				{
					return "需重测";
				}
				string text = title.Text ?? "";
				string text2 = (text.Contains("有线") ? "有线" : (text.Contains("WiFi") ? "无线" : ""));
				if (text.Contains("已认证") || text.Contains("账号正确"))
				{
					return text2 + "已登录";
				}
				if (text.Contains("尚未认证"))
				{
					return text2 + "未登录";
				}
				if (text.Contains("等待检测") || text == "预览模式")
				{
					return "未检测";
				}
				return text2 + "未确认";
			}
		}

		internal Func<bool> CanRun { get; set; }

		internal Func<Task> BeforeAuthenticateAsync { get; set; }

		internal Func<bool> CanRecoverWifi { get; set; }

		internal bool IsOperationBusy
		{
			get
			{
				return busy;
			}
		}

		internal bool IsReadOnlyChecking
		{
			get
			{
				return reading;
			}
		}

		internal bool AutomaticEnabled
		{
			get
			{
				return preferences.AutomaticAuthentication;
			}
		}

		internal event EventHandler SummaryChanged;

		internal event EventHandler OperationStateChanged;

		internal event EventHandler AutomaticChanged;

		internal event Action<string> AuthenticationProblem;

		internal void InvalidateStatusSummary()
		{
			summaryStale = true;
			EventHandler summaryChanged = this.SummaryChanged;
			if (summaryChanged != null)
			{
				summaryChanged(this, EventArgs.Empty);
			}
		}

		internal void SetAuthenticationInterval(int seconds)
		{
			authenticationIntervalSeconds = ((seconds == 30 || seconds == 60 || seconds == 120 || seconds == 300) ? seconds : 60);
			tips.SetToolTip(automatic, "每 " + AuthenticationIntervalText() + "在后台检查；仅通过当前选定的无线或有线网卡认证。账号不同会先注销，再登录预设账号。登录失败会暂停自动认证。可在左下角设置中修改检测间隔。");
			UpdateExternalState();
		}

		private string AuthenticationIntervalText()
		{
			if (authenticationIntervalSeconds >= 60)
			{
				return authenticationIntervalSeconds / 60 + " 分钟";
			}
			return authenticationIntervalSeconds + " 秒";
		}

		internal CampusPage(bool previewMode)
			: this(previewMode, new CampusPreferencesStore(), new CampusService(), false, InternetConnectivityProbe.Check)
		{
		}

		internal CampusPage(bool previewMode, bool officeHosted)
			: this(previewMode, new CampusPreferencesStore(), new CampusService(), officeHosted, InternetConnectivityProbe.Check)
		{
		}

		internal CampusPage(bool previewMode, CampusPreferencesStore preferencesStore, CampusService campusService)
			: this(previewMode, preferencesStore, campusService, false, null)
		{
		}

		internal CampusPage(bool previewMode, CampusPreferencesStore preferencesStore, CampusService campusService, Func<CancellationToken, InternetConnectivityResult> internetProbe)
			: this(previewMode, preferencesStore, campusService, false, internetProbe)
		{
		}

		internal CampusPage(bool previewMode, CampusPreferencesStore preferencesStore, CampusService campusService, Func<CancellationToken, InternetConnectivityResult> internetProbe, Func<CancellationToken, NetworkInternetReport> networkProbe)
			: this(previewMode, preferencesStore, campusService, false, internetProbe)
		{
			inspectNetworkInternet = networkProbe;
		}

		internal CampusPage(bool previewMode, CampusPreferencesStore preferencesStore, CampusService campusService, bool officeHosted, Func<CancellationToken, InternetConnectivityResult> internetProbe, bool includeLabPresets = true, Control pageHeading = null)
		{
			SuspendLayout();
			preview = previewMode;
			store = preferencesStore;
			service = campusService;
			inspectInternet = internetProbe;
			if (internetProbe == new Func<CancellationToken, InternetConnectivityResult>(InternetConnectivityProbe.Check))
			{
				inspectNetworkInternet = PerInterfaceInternetProbe.Check;
			}
			string text = (includeLabPresets ? "ISCS Lab-WIFI_5G" : "");
			preferences = (preview ? new CampusPreferences
			{
				SelectedSsid = text
			} : store.Load(text));
			preferences.Normalize();
			base.Name = "campusPage";
			Dock = DockStyle.Fill;
			Font = new Font("Microsoft YaHei UI", 9.5f);
			BackColor = OfficeTheme.Background;
			ForeColor = OfficeTheme.Ink;
			Panel panel = new Panel
			{
				Name = "campusScroll",
				Dock = DockStyle.Fill,
				AutoScroll = true,
				Padding = new Padding(20, 14, 20, 8)
			};
			TableLayoutPanel tableLayoutPanel = (contentLayout = new TableLayoutPanel
			{
				Name = "campusContent",
				Dock = DockStyle.Top,
				AutoSize = true,
				ColumnCount = 1,
				RowCount = 4,
				Margin = Padding.Empty
			});
			tableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
			int[] array = new int[4] { 88, 261, 366, 139 };
			foreach (int num in array)
			{
				tableLayoutPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, num));
			}
			Control control = pageHeading ?? TextLabel("海大校园网认证", 16f, true);
			control.Name = "campusHeading";
			tableLayoutPanel.Controls.Add(control, 0, 0);
			tableLayoutPanel.Controls.Add(BuildStatus(), 0, 1);
			tableLayoutPanel.Controls.Add(BuildAccountWorkspace(), 0, 2);
			tableLayoutPanel.Controls.Add(BuildHistory(), 0, 3);
			panel.Controls.Add(tableLayoutPanel);
			base.Controls.Add(panel);
			wirelessMode.Click += async delegate
			{
				ChangeConnectionMode(false);
				await RefreshWifiListAsync();
			};
			wiredMode.Click += async delegate
			{
				ChangeConnectionMode(true);
				await RefreshWifiListAsync();
			};
			ethernet.SelectedIndexChanged += delegate
			{
				ChangeEthernetTarget();
			};
			ssid.SelectedIndexChanged += delegate
			{
				ChangeTarget();
			};
			ssid.Validated += delegate
			{
				ChangeTarget();
			};
			ssid.TextChanged += delegate
			{
				OnSsidEdited();
			};
			accounts.SelectedIndexChanged += delegate
			{
				SelectAccount();
			};
			accounts.MouseDoubleClick += async delegate(object sender, MouseEventArgs e)
			{
				int index = accounts.IndexFromPoint(e.Location);
				if (e.Button == MouseButtons.Left && index >= 0 && index < accounts.Items.Count && accounts.GetItemRectangle(index).Contains(e.Location))
				{
					await ActivateSavedAccountAsync(index);
				}
			};
			accounts.KeyDown += async delegate(object sender, KeyEventArgs e)
			{
				if (e.KeyCode == Keys.Return)
				{
					bool handled = (e.SuppressKeyPress = true);
					e.Handled = handled;
					await ActivateSavedAccountAsync(accounts.SelectedIndex);
				}
			};
			newAccount.Click += delegate
			{
				NewAccount();
			};
			username.TextChanged += delegate
			{
				OnCredentialsEdited();
			};
			password.TextChanged += delegate
			{
				OnCredentialsEdited();
			};
			remember.CheckedChanged += delegate
			{
				OnCredentialsEdited();
			};
			automatic.CheckedChanged += delegate
			{
				ChangeAutomatic();
			};
			refreshWifi.Click += async delegate
			{
				await RefreshWifiListAsync();
			};
			saveAccount.Click += delegate
			{
				SaveAccount();
			};
			deleteAccount.Click += delegate
			{
				DeleteAccount();
			};
			query.Click += async delegate
			{
				await RefreshStatusAsync(false);
			};
			checkInternet.Click += async delegate
			{
				await RefreshInternetAsync(true);
			};
			authenticate.Click += async delegate
			{
				await AuthenticateAsync(false);
			};
			applying = true;
			try
			{
				if (includeLabPresets)
				{
					AddSsid("ISCS Lab-WIFI_5G");
					AddSsid("ISCS Lab-WIFI_2.4G");
					if (string.IsNullOrEmpty(preferences.SelectedSsid))
					{
						preferences.SelectedSsid = text;
					}
				}
				AddSsid(preferences.SelectedSsid);
				ssid.Text = preferences.SelectedSsid;
				RebuildEthernet(new NetworkSnapshot());
				RebuildAccounts();
				ApplyCredentials();
				if (preferences.AutomaticAuthentication && !CredentialsReady(BuildRunPreferences()))
				{
					preferences.AutomaticAuthentication = false;
				}
				automatic.Checked = preferences.AutomaticAuthentication;
			}
			finally
			{
				applying = false;
			}
			title.Text = "等待检测";
			detail.Text = "启动后查询认证状态；需要登录时可点击“立即认证”。";
			network.Text = "当前网络：尚未检测";
			identity.Text = "当前认证账号：尚未查询";
			internet.Text = "等待检测";
			tips.SetToolTip(internet, "检测实际公网出口及国家／地区，支持本机 VPN／系统代理和路由器代理；与校园网认证分开判断。");
			if (!preview && inspectInternet != null)
			{
				NetworkChange.NetworkAddressChanged += OnInternetNetworkChanged;
				networkEventsSubscribed = true;
			}
			if (!preview && !string.IsNullOrEmpty(store.LoadError))
			{
				ShowNotice(store.LoadError, true);
			}
			UpdateExternalState();
			base.AutoScaleDimensions = new SizeF(96f, 96f);
			base.AutoScaleMode = (officeHosted ? AutoScaleMode.Inherit : AutoScaleMode.Dpi);
			ResumeLayout(false);
		}

		private Control BuildStatus()
		{
			var section = Grid(1, 2);
			section.RowStyles.Add(new RowStyle(SizeType.Absolute, 124f));
			section.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

			var authCard = Card("campusStatusCard");
			authCard.FillColor = OfficeTheme.SoftBlue;
			var status = Grid(1, 4);
			status.Padding = new Padding(16, 7, 16, 8);
			foreach (int height in new[] { 36, 20, 20, 20 })
				status.RowStyles.Add(new RowStyle(SizeType.Absolute, height));
			ConfigureLabel(title, "campusStatusTitle", 12.5f, true);
			ConfigureLabel(detail, "campusStatusDetail", 9f, false);
			ConfigureLabel(network, "campusCurrentNetwork", 8.5f, false);
			ConfigureLabel(identity, "campusCurrentAccount", 9f, false);
			AddHeadingIcon(title, "shield-check");
			title.TextChanged += delegate { title.ForeColor = OfficeTheme.Ink; };
			detail.ForeColor = OfficeTheme.Muted;
			network.ForeColor = OfficeTheme.Muted;

			var authActions = Grid(3, 1);
			authActions.Name = "campusStatusActions";
			authActions.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
			authActions.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 116f));
			authActions.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 116f));
			ConfigureButton(query, "campusQuery", "仅检测认证状态", false);
			ConfigureButton(authenticate, "campusAuthenticate", "立即认证", true);
			query.AccessibleName = "仅检测认证状态";
			authenticate.AccessibleName = "立即认证";
			tips.SetToolTip(query, "读取当前认证状态和账号。");
			authActions.Controls.Add(title, 0, 0);
			authActions.Controls.Add(query, 1, 0);
			authActions.Controls.Add(authenticate, 2, 0);
			status.Controls.Add(authActions, 0, 0);
			status.Controls.Add(detail, 0, 1);
			status.Controls.Add(network, 0, 2);
			status.Controls.Add(identity, 0, 3);
			authCard.Controls.Add(status);
			section.Controls.Add(authCard, 0, 0);

			var networkCard = Card("campusDiagnosticsCard");
			var diagnostics = Grid(1, 2);
			diagnostics.Padding = new Padding(16, 7, 16, 12);
			diagnostics.RowStyles.Add(new RowStyle(SizeType.Absolute, 34f));
			diagnostics.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));

			var probeHeader = Grid(2, 1);
			probeHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
			probeHeader.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 116f));
			var heading = TextLabel("外网诊断", 11.5f, true);
			AddHeadingIcon(heading, "globe");
			ConfigureButton(checkInternet, "campusCheckInternet", "检测外网", false);
			checkInternet.Ghost = true;
			checkInternet.IconName = "refresh-cw";
			checkInternet.AccessibleName = "检测外网";
			tips.SetToolTip(checkInternet, "分别检测系统出口、WiFi 和物理有线网卡。");
			probeHeader.Controls.Add(heading, 0, 0);
			probeHeader.Controls.Add(checkInternet, 1, 0);
			diagnostics.Controls.Add(probeHeader, 0, 0);

			var probes = Grid(3, 1);
			probes.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
			for (int i = 0; i < 3; i++)
				probes.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f / 3f));
			probes.Controls.Add(BuildProbe(internet, "campusInternet", "系统出口", "globe", true), 0, 0);
			probes.Controls.Add(BuildProbe(wifiInternet, "campusWifiInternet", "WiFi 直连", "wifi", true), 1, 0);
			probes.Controls.Add(BuildProbe(wiredInternet, "campusWiredInternet", "有线直连", "ethernet-port", false), 2, 0);
			wifiInternet.Text = "等待检测";
			wiredInternet.Text = "等待检测";
			diagnostics.Controls.Add(probes, 0, 1);
			networkCard.Controls.Add(diagnostics);
			section.Controls.Add(networkCard, 0, 1);
			return section;
		}

		private static Control BuildProbe(Label value, string name, string heading, string icon, bool spaced)
		{
			var panel = Card(name + "Card");
			panel.FillColor = OfficeTheme.Input;
			panel.Radius = 12;
			panel.Margin = new Padding(0, 4, spaced ? 8 : 0, 0);
			panel.Padding = new Padding(9, 4, 9, 6);
			var layout = Grid(1, 2);
			layout.RowStyles.Add(new RowStyle(SizeType.Absolute, 25f));
			layout.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
			var caption = TextLabel(heading, 8.5f, true);
			AddHeadingIcon(caption, icon);
			ConfigureLabel(value, name, 8.5f, false);
			value.ForeColor = OfficeTheme.Muted;
			value.TextAlign = ContentAlignment.TopLeft;
			layout.Controls.Add(caption, 0, 0);
			layout.Controls.Add(value, 0, 1);
			panel.Controls.Add(layout);
			return panel;
		}

		private Control BuildAccountWorkspace()
		{
			accountWorkspace = Grid(2, 1);
			accountWorkspace.Name = "campusAccountWorkspace";
			accountWorkspace.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
			accountWorkspace.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 248f));
			accountWorkspace.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
			accountWorkspace.ClientSizeChanged += delegate
			{
				QueueAccountLayout();
			};
			savedAccountsCard = BuildSavedAccounts();
			configurationCard = BuildConfiguration();
			accountWorkspace.Controls.Add(configurationCard, 0, 0);
			accountWorkspace.Controls.Add(savedAccountsCard, 1, 0);
			return accountWorkspace;
		}

		private Control BuildSavedAccounts()
		{
			CardPanel cardPanel = Card("campusSavedAccountsCard");
			cardPanel.Padding = new Padding(16, 12, 16, 12);
			TableLayoutPanel tableLayoutPanel = Grid(1, 5);
			tableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
			int[] array = new int[2] { 30, 25 };
			foreach (int num in array)
			{
				tableLayoutPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, num));
			}
			tableLayoutPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
			tableLayoutPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 30f));
			tableLayoutPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 38f));
			Label label = TextLabel("已保存账号", 12f, true);
			AddHeadingIcon(label, "user-round");
			tableLayoutPanel.Controls.Add(label, 0, 0);
			ConfigureLabel(accountsCount, "campusAccountsCount", 8.5f, false);
			accountsCount.ForeColor = OfficeTheme.Muted;
			tableLayoutPanel.Controls.Add(accountsCount, 0, 1);
			accounts.Name = "campusSavedAccounts";
			accounts.Dock = DockStyle.Fill;
			accounts.Margin = Padding.Empty;
			accounts.BorderStyle = BorderStyle.None;
			accounts.BackColor = OfficeTheme.Surface;
			accounts.IntegralHeight = false;
			accounts.DrawMode = DrawMode.OwnerDrawFixed;
			accounts.ItemHeight = 60;
			accounts.DrawItem += DrawSavedAccount;
			accounts.AccessibleName = "已保存校园网账号";
			accounts.AccessibleDescription = "单击填入账号；双击或按回车，使用当前选择的无线或有线网络认证。";
			tips.SetToolTip(accounts, accounts.AccessibleDescription);
			Panel panel = new Panel();
			panel.Dock = DockStyle.Fill;
			panel.Margin = Padding.Empty;
			panel.BackColor = OfficeTheme.Surface;
			Panel panel2 = panel;
			panel2.Controls.Add(accounts);
			ConfigureLabel(emptyAccounts, "campusEmptyAccounts", 9f, false);
			emptyAccounts.Text = "暂无已保存账号\r\n输入账号密码后点击保存";
			emptyAccounts.TextAlign = ContentAlignment.MiddleCenter;
			emptyAccounts.ForeColor = OfficeTheme.Muted;
			panel2.Controls.Add(emptyAccounts);
			tableLayoutPanel.Controls.Add(panel2, 0, 2);
			Label label2 = TextLabel("单击填入 · 双击按当前网络认证", 8f, false);
			label2.ForeColor = OfficeTheme.Muted;
			tableLayoutPanel.Controls.Add(label2, 0, 3);
			TableLayoutPanel tableLayoutPanel2 = Grid(2, 1);
			tableLayoutPanel2.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 60f));
			tableLayoutPanel2.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 40f));
			tableLayoutPanel2.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
			ConfigureButton(newAccount, "campusNewAccount", "添加账号", false);
			newAccount.IconName = "user-round";
			ConfigureButton(deleteAccount, "campusDeleteAccount", "删除", false);
			deleteAccount.IconName = "trash";
			tableLayoutPanel2.Controls.Add(newAccount, 0, 0);
			tableLayoutPanel2.Controls.Add(deleteAccount, 1, 0);
			tableLayoutPanel.Controls.Add(tableLayoutPanel2, 0, 4);
			cardPanel.Controls.Add(tableLayoutPanel);
			return cardPanel;
		}

		protected override void OnLayout(LayoutEventArgs e)
		{
			base.OnLayout(e);
			QueueAccountLayout();
		}

		protected override void OnHandleCreated(EventArgs e)
		{
			base.OnHandleCreated(e);
			QueueAccountLayout();
		}

		private void QueueAccountLayout()
		{
			if (!base.IsHandleCreated || base.IsDisposed || accountLayoutQueued)
			{
				return;
			}
			accountLayoutQueued = true;
			BeginInvoke((Action)delegate
			{
				accountLayoutQueued = false;
				if (!base.IsDisposed && !stopped)
				{
					AdaptAccountLayout();
				}
			});
		}

		private void AdaptAccountLayout()
		{
			if (adaptingAccountLayout || accountWorkspace == null || configurationLayout == null || contentLayout == null)
			{
				return;
			}
			float scale = contentLayout.RowStyles[0].Height / 88f;
			bool stacked = accountWorkspace.ClientSize.Width < 850f * scale;
			float height = (stacked ? 581f : 366f) * scale;
			if (stackedAccounts == stacked && Math.Abs(contentLayout.RowStyles[2].Height - height) < 0.5f)
				return;

			adaptingAccountLayout = true;
			accountWorkspace.SuspendLayout();
			try
			{
				stackedAccounts = stacked;
				accountWorkspace.Controls.Remove(savedAccountsCard);
				accountWorkspace.Controls.Remove(configurationCard);
				accountWorkspace.ColumnStyles.Clear();
				accountWorkspace.RowStyles.Clear();
				accountWorkspace.ColumnCount = stacked ? 1 : 2;
				accountWorkspace.RowCount = stacked ? 2 : 1;
				accountWorkspace.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
				if (stacked)
					accountWorkspace.RowStyles.Add(new RowStyle(SizeType.Absolute, 366f * scale));
				else
					accountWorkspace.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 248f * scale));
				accountWorkspace.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
				accountWorkspace.Controls.Add(configurationCard, 0, 0);
				accountWorkspace.Controls.Add(savedAccountsCard, stacked ? 0 : 1, stacked ? 1 : 0);
				int gap = (int)Math.Round(12f * scale);
				configurationCard.Margin = new Padding(0, 0, stacked ? 0 : gap, gap);
				savedAccountsCard.Margin = new Padding(0, 0, 0, gap);
				contentLayout.RowStyles[2].Height = height;
			}
			finally
			{
				accountWorkspace.ResumeLayout(true);
				adaptingAccountLayout = false;
			}
		}

		private void DrawSavedAccount(object sender, DrawItemEventArgs e)
		{
			if (e.Index < 0 || e.Index >= accounts.Items.Count)
			{
				return;
			}
			CampusAccount account = ((AccountChoice)accounts.Items[e.Index]).Account;
			if (account == null)
			{
				return;
			}
			bool flag = (e.State & DrawItemState.Selected) != 0;
			float scale = (float)e.Bounds.Height / 60f;
			Func<int, int> func = (int value) => (int)Math.Round((float)value * scale);
			using (SolidBrush brush = new SolidBrush(flag ? OfficeTheme.SoftBlue : accounts.BackColor))
			{
				e.Graphics.FillRectangle(brush, e.Bounds);
			}
			if (flag)
			{
				using (SolidBrush brush2 = new SolidBrush(OfficeTheme.Accent))
				{
					e.Graphics.FillRectangle(brush2, e.Bounds.Left, e.Bounds.Top, func(3), e.Bounds.Height);
				}
			}
			Rectangle rectangle = new Rectangle(e.Bounds.Left + func(9), e.Bounds.Top + func(14), func(30), func(30));
			using (SolidBrush brush3 = new SolidBrush(flag ? OfficeTheme.Highlight : OfficeTheme.Background))
			{
				e.Graphics.FillEllipse(brush3, rectangle);
			}
			OfficeIcons.Draw(e.Graphics, "user-round", Rectangle.Inflate(rectangle, -func(7), -func(7)), OfficeTheme.Accent);
			Rectangle bounds = new Rectangle(e.Bounds.Left + func(48), e.Bounds.Top + func(9), Math.Max(1, e.Bounds.Width - func(56)), func(22));
			TextRenderer.DrawText(e.Graphics, account.Username, accounts.Font, bounds, OfficeTheme.Ink, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
			string text = (string.IsNullOrEmpty(account.Password) ? "需要输入密码" : (account.RememberPassword ? "已记住密码" : "密码仅本次可用"));
			bounds.Y += func(24);
			TextRenderer.DrawText(e.Graphics, text, accounts.Font, bounds, OfficeTheme.Muted, TextFormatFlags.EndEllipsis | TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine);
			e.DrawFocusRectangle();
		}

		private Control BuildConfiguration()
		{
			CardPanel cardPanel = Card("campusConfigurationCard");
			TableLayoutPanel tableLayoutPanel = Grid(1, 3);
			tableLayoutPanel.Padding = new Padding(18, 8, 18, 10);
			configurationLayout = tableLayoutPanel;
			tableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
			tableLayoutPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 31f));
			tableLayoutPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 42f));
			tableLayoutPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
			Label label = TextLabel("认证设置", 12f, true);
			AddHeadingIcon(label, "key-round");
			tableLayoutPanel.Controls.Add(label, 0, 0);
			TableLayoutPanel tableLayoutPanel2 = Grid(3, 1);
			tableLayoutPanel2.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 104f));
			tableLayoutPanel2.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 104f));
			tableLayoutPanel2.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
			tableLayoutPanel2.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
			ConfigureButton(wirelessMode, "campusWirelessMode", "无线认证", false);
			ConfigureButton(wiredMode, "campusWiredMode", "有线认证", false);
			wirelessMode.Navigation = true;
			wiredMode.Navigation = true;
			wirelessMode.IconName = "wifi";
			wiredMode.IconName = "ethernet-port";
			tableLayoutPanel2.Controls.Add(wirelessMode, 0, 0);
			tableLayoutPanel2.Controls.Add(wiredMode, 1, 0);
			Label control = TextLabel("仅在所选通道认证", 8.5f, false);
			control.ForeColor = OfficeTheme.Muted;
			control.Margin = new Padding(10, 0, 0, 0);
			tableLayoutPanel2.Controls.Add(control, 2, 0);
			tableLayoutPanel.Controls.Add(tableLayoutPanel2, 0, 1);
			TableLayoutPanel tableLayoutPanel3 = Grid(4, 9);
			tableLayoutPanel3.Padding = new Padding(0, 5, 0, 0);
			tableLayoutPanel3.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 104f));
			tableLayoutPanel3.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
			tableLayoutPanel3.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 92f));
			tableLayoutPanel3.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 112f));
			int[] array = new int[9] { 35, 32, 35, 35, 34, 25, 36, 0, 26 };
			foreach (int num in array)
			{
				tableLayoutPanel3.RowStyles.Add(new RowStyle(SizeType.Absolute, num));
			}
			ConfigureLabel(targetCaption, "campusTargetCaption", 9f, false);
			tableLayoutPanel3.Controls.Add(targetCaption, 0, 0);
			ssid.Name = "campusSsid";
			ssid.DropDownStyle = ComboBoxStyle.DropDown;
			ssid.MaxLength = 32;
			ssid.Dock = DockStyle.Top;
			ssid.Margin = new Padding(0, 5, 8, 0);
			ssid.FlatStyle = FlatStyle.Flat;
			ssid.BackColor = OfficeTheme.Input;
			ssid.ForeColor = OfficeTheme.Ink;
			ssid.AccessibleDescription = "选择自动认证的 WiFi；选择不会切换电脑当前网络，也可输入未显示的 WiFi 名称。";
			tips.SetToolTip(ssid, ssid.AccessibleDescription);
			Panel panel = new Panel();
			panel.Dock = DockStyle.Fill;
			panel.Margin = new Padding(0, 0, 8, 0);
			Panel panel2 = panel;
			panel2.Controls.Add(ssid);
			tableLayoutPanel3.Controls.Add(panel2, 1, 0);
			tableLayoutPanel3.SetColumnSpan(panel2, 2);
			ethernet.Name = "campusEthernetAdapter";
			ethernet.DropDownStyle = ComboBoxStyle.DropDownList;
			ethernet.Dock = DockStyle.Top;
			ethernet.Margin = ssid.Margin;
			ethernet.FlatStyle = FlatStyle.Flat;
			ethernet.BackColor = ssid.BackColor;
			ethernet.AccessibleDescription = "选择已连接的物理有线网卡。认证请求仅使用此网卡的 IPv4 和 DNS。";
			panel2.Controls.Add(ethernet);
			ConfigureButton(refreshWifi, "campusRefreshWifi", "刷新列表", false);
			tableLayoutPanel3.Controls.Add(refreshWifi, 3, 0);
			AddCaption(tableLayoutPanel3, "待认证账号", 1);
			ConfigureLabel(selectedAccount, "campusSelectedAccount", 9f, true);
			tableLayoutPanel3.Controls.Add(selectedAccount, 1, 1);
			tableLayoutPanel3.SetColumnSpan(selectedAccount, 3);
			AddCaption(tableLayoutPanel3, "校园网账号", 2);
			username.Name = "campusUsername";
			username.AccessibleName = "校园网账号";
			username.MaxLength = 128;
			CardPanel control2 = InputSurface(username, "campusUsernameSurface");
			tableLayoutPanel3.Controls.Add(control2, 1, 2);
			tableLayoutPanel3.SetColumnSpan(control2, 2);
			ConfigureButton(saveAccount, "campusSaveAccount", "保存账号", false);
			tableLayoutPanel3.Controls.Add(saveAccount, 3, 2);
			AddCaption(tableLayoutPanel3, "认证密码", 3);
			password.Name = "campusPassword";
			password.AccessibleName = "认证密码";
			password.MaxLength = 256;
			password.UseSystemPasswordChar = true;
			CardPanel control3 = InputSurface(password, "campusPasswordSurface");
			tableLayoutPanel3.Controls.Add(control3, 1, 3);
			tableLayoutPanel3.SetColumnSpan(control3, 3);
			remember.Name = "campusRememberPassword";
			remember.Text = "记住密码（由当前 Windows 用户加密保存）";
			remember.Checked = true;
			remember.Dock = DockStyle.Fill;
			remember.Margin = Padding.Empty;
			tableLayoutPanel3.Controls.Add(remember, 1, 4);
			tableLayoutPanel3.SetColumnSpan(remember, 3);
			tips.SetToolTip(remember, "勾选后，密码由当前 Windows 用户加密保存在本机。取消勾选时，密码仅保留到本次程序退出。");
			ConfigureLabel(policy, "campusCredentialPolicy", 9f, false);
			policy.ForeColor = OfficeTheme.Muted;
			tableLayoutPanel3.Controls.Add(policy, 1, 5);
			tableLayoutPanel3.SetColumnSpan(policy, 3);
			automatic.Name = "campusAutomaticAuthentication";
			automatic.Text = "对所选 WiFi 开启自动认证";
			automatic.Dock = DockStyle.Fill;
			automatic.Margin = Padding.Empty;
			tableLayoutPanel3.Controls.Add(automatic, 1, 6);
			tableLayoutPanel3.SetColumnSpan(automatic, 3);
			tips.SetToolTip(automatic, "每 1 分钟在后台检查；仅当电脑实际连接的 WiFi 与所选名称一致时认证。可在左下角设置中修改检测间隔。");
			ConfigureLabel(accountNotice, "campusAccountNotice", 8.5f, false);
			tableLayoutPanel3.Controls.Add(accountNotice, 1, 8);
			tableLayoutPanel3.SetColumnSpan(accountNotice, 3);
			tableLayoutPanel.Controls.Add(tableLayoutPanel3, 0, 2);
			cardPanel.Controls.Add(tableLayoutPanel);
			return cardPanel;
		}

		private Control BuildHistory()
		{
			CardPanel cardPanel = Card("campusHistoryCard");
			TableLayoutPanel tableLayoutPanel = Grid(1, 2);
			tableLayoutPanel.Padding = new Padding(18, 9, 18, 12);
			tableLayoutPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100f));
			tableLayoutPanel.RowStyles.Add(new RowStyle(SizeType.Absolute, 29f));
			tableLayoutPanel.RowStyles.Add(new RowStyle(SizeType.Percent, 100f));
			ConfigureLabel(schedule, "campusSchedule", 9f, true);
			AddHeadingIcon(schedule, "file-text");
			history.Name = "campusHistory";
			history.Multiline = true;
			history.ReadOnly = true;
			history.ScrollBars = ScrollBars.Vertical;
			history.Dock = DockStyle.Fill;
			history.BorderStyle = BorderStyle.None;
			history.BackColor = OfficeTheme.Surface;
			history.ForeColor = OfficeTheme.Muted;
			history.Font = new Font(Font.FontFamily, 9f);
			tableLayoutPanel.Controls.Add(schedule, 0, 0);
			tableLayoutPanel.Controls.Add(history, 0, 1);
			cardPanel.Controls.Add(tableLayoutPanel);
			return cardPanel;
		}

		private void AddSsid(string value)
		{
			if (!string.IsNullOrEmpty(value) && !ssid.Items.Contains(value))
			{
				ssid.Items.Add(value);
			}
		}

		private void RebuildAccounts()
		{
			accounts.Items.Clear();
			foreach (CampusAccount account in preferences.Accounts)
			{
				accounts.Items.Add(new AccountChoice(account));
			}
			accounts.SelectedIndex = -1;
			for (int i = 0; i < accounts.Items.Count; i++)
			{
				if (((AccountChoice)accounts.Items[i]).Account.Id == preferences.SelectedAccountId)
				{
					accounts.SelectedIndex = i;
				}
			}
			accountsCount.Text = "共 " + preferences.Accounts.Count + " 个账号 · 密码加密保存";
			emptyAccounts.Visible = accounts.Items.Count == 0;
			accounts.Visible = accounts.Items.Count != 0;
			if (emptyAccounts.Visible)
			{
				emptyAccounts.BringToFront();
			}
			UpdateAccountSelection();
			accounts.Invalidate();
		}

		private void ApplyCredentials()
		{
			AccountChoice accountChoice = accounts.SelectedItem as AccountChoice;
			CampusAccount campusAccount = ((accountChoice == null) ? null : accountChoice.Account);
			draftAccountId = ((campusAccount == null) ? "" : campusAccount.Id);
			username.Text = ((campusAccount == null) ? "" : campusAccount.Username);
			password.Text = ((campusAccount == null) ? "" : campusAccount.Password);
			remember.Checked = campusAccount == null || campusAccount.RememberPassword;
			remember.Text = "记住密码（由当前 Windows 用户加密保存）";
			policy.Text = "所有网络均使用你填写或选择的账号。";
			tips.SetToolTip(policy, "切换认证账号前会核对所选网卡。");
			password.UseSystemPasswordChar = true;
			UpdateExternalState();
			UpdateAccountSelection();
		}

		private void ChangeTarget()
		{
			if (!applying && !stopped && !busy)
			{
				OnSsidEdited();
				if (pendingTarget && SavePreferences(false))
				{
					pendingTarget = false;
				}
			}
		}

		private void OnSsidEdited()
		{
			if (!applying && !stopped && !busy && !preferences.UseEthernet)
			{
				string text = ssid.Text;
				if (!string.Equals(text, preferences.SelectedSsid, StringComparison.Ordinal))
				{
					StopAutomaticForChange();
					selectionVersion++;
					preferences.SelectedSsid = text;
					pendingTarget = true;
					title.Text = "目标 WiFi 已更改";
					detail.Text = "点击“仅检测认证状态”查看所选 WiFi。自动认证已关闭，可按需重新勾选。";
					identity.Text = "当前认证账号：等待重新检测";
					lastReport = "";
					UpdateExternalState();
				}
			}
		}

		private void ChangeConnectionMode(bool wired)
		{
			if (!busy && !reading && !stopped && preferences.UseEthernet != wired)
			{
				StopAutomaticForChange();
				CancelWifiRecovery();
				selectionVersion++;
				preferences.UseEthernet = wired;
				SavePreferences(false);
				InvalidateInternetResult();
				title.Text = (wired ? "已切换为有线认证" : "已切换为无线认证");
				detail.Text = "选择目标并检测；此切换不禁用网卡或更改系统路由。自动认证需重新开启。";
				identity.Text = "当前认证账号：等待检测";
				lastReport = "";
				UpdateExternalState();
			}
		}

		private void ChangeEthernetTarget()
		{
			if (!applying && !busy && !stopped && preferences.UseEthernet)
			{
				EthernetChoice ethernetChoice = ethernet.SelectedItem as EthernetChoice;
				string text = ((ethernetChoice == null) ? "" : ethernetChoice.Id);
				if (!(text == preferences.EthernetInterfaceId))
				{
					StopAutomaticForChange();
					selectionVersion++;
					preferences.EthernetInterfaceId = text;
					SavePreferences(false);
					title.Text = "认证网卡已更改";
					identity.Text = "当前认证账号：等待检测";
					lastReport = "";
					UpdateExternalState();
				}
			}
		}

		private void RebuildEthernet(NetworkSnapshot observed)
		{
			bool flag = applying;
			applying = true;
			try
			{
				string text = preferences.EthernetInterfaceId ?? "";
				ethernet.Items.Clear();
				ethernet.Items.Add(new EthernetChoice("", "请选择已连接的有线网卡"));
				foreach (EthernetConnection ethernetAdapter in observed.EthernetAdapters)
				{
					ethernet.Items.Add(new EthernetChoice(ethernetAdapter.InterfaceId.ToString(), ethernetAdapter.ToString()));
				}
				int num = 0;
				for (int i = 1; i < ethernet.Items.Count; i++)
				{
					if (((EthernetChoice)ethernet.Items[i]).Id == text)
					{
						num = i;
					}
				}
				if (num == 0 && text.Length != 0)
				{
					ethernet.Items.Add(new EthernetChoice(text, "上次网卡未连接／请刷新"));
					num = ethernet.Items.Count - 1;
				}
				ethernet.SelectedIndex = num;
			}
			finally
			{
				applying = flag;
			}
		}

		private void SelectAccount()
		{
			if (!applying && !busy && !stopped && (CanRun == null || CanRun()))
			{
				StopAutomaticForChange();
				selectionVersion++;
				AccountChoice accountChoice = accounts.SelectedItem as AccountChoice;
				preferences.SelectedAccountId = ((accountChoice == null || accountChoice.Account == null) ? "" : accountChoice.Account.Id);
				applying = true;
				try
				{
					ApplyCredentials();
				}
				finally
				{
					applying = false;
				}
				SavePreferences(false);
				ShowNotice("已切换预设账号；点击“立即认证”后才会更改当前登录。", false);
			}
		}

		private void NewAccount()
		{
			if (!busy && !stopped && (CanRun == null || CanRun()))
			{
				applying = true;
				try
				{
					accounts.SelectedIndex = -1;
				}
				finally
				{
					applying = false;
				}
				SelectAccount();
				username.Focus();
				ShowNotice("填写新账号和密码后点击“保存账号”，再按所选网络认证。", false);
			}
		}

		internal async Task ActivateSavedAccountAsync(int index)
		{
			if (!stopped && !busy && index >= 0 && index < accounts.Items.Count && (CanRun == null || CanRun()))
			{
				if (accounts.SelectedIndex == index)
				{
					SelectAccount();
				}
				else
				{
					accounts.SelectedIndex = index;
				}
				if (string.IsNullOrWhiteSpace(username.Text) || string.IsNullOrEmpty(password.Text))
				{
					ShowNotice("此账号未记住密码，请先输入密码，再点击“立即认证”。", true);
					password.Focus();
				}
				else if (!CredentialsReady(BuildRunPreferences()))
				{
					ShowNotice("请先选择认证 WiFi 或有线网卡，再双击账号认证。", true);
				}
				else
				{
					await AuthenticateAsync(false);
				}
			}
		}

		private void UpdateAccountSelection()
		{
			AccountChoice accountChoice = accounts.SelectedItem as AccountChoice;
			CampusAccount campusAccount = ((accountChoice == null) ? null : accountChoice.Account);
			bool flag = campusAccount != null && campusAccount.Id == draftAccountId && campusAccount.Username == username.Text.Trim() && campusAccount.Password == password.Text && campusAccount.RememberPassword == remember.Checked;
			selectedAccount.Text = (string.IsNullOrWhiteSpace(username.Text) ? "尚未选择或填写账号" : (username.Text.Trim() + (flag ? "（已保存）" : "（尚未保存）")));
			tips.SetToolTip(selectedAccount, selectedAccount.Text + "\r\n这是待认证账号；当前网络登录身份显示在上方状态区。");
		}

		private void OnCredentialsEdited()
		{
			if (!applying)
			{
				StopAutomaticForChange();
				selectionVersion++;
				UpdateAccountSelection();
				ShowNotice("账号已修改；点击“保存账号”记住，或点击“立即认证”使用本次输入。", false);
			}
		}

		private void StopAutomaticForChange()
		{
			if (preferences.AutomaticAuthentication)
			{
				preferences.AutomaticAuthentication = false;
				CancelWifiRecovery();
				applying = true;
				try
				{
					automatic.Checked = false;
				}
				finally
				{
					applying = false;
				}
				SavePreferences(false);
				RaiseAutomaticChanged();
			}
		}

		private CampusPreferences BuildRunPreferences()
		{
			CampusPreferences campusPreferences = preferences.Clone();
			campusPreferences.SelectedSsid = ssid.Text;
			CampusAccount current = new CampusAccount
			{
				Id = (string.IsNullOrEmpty(draftAccountId) ? "session" : draftAccountId),
				Username = username.Text.Trim(),
				Password = password.Text,
				RememberPassword = remember.Checked
			};
			campusPreferences.Accounts.RemoveAll((CampusAccount a) => a.Id == current.Id);
			campusPreferences.Accounts.Add(current);
			campusPreferences.SelectedAccountId = current.Id;
			return campusPreferences;
		}

		private static bool CredentialsReady(CampusPreferences value)
		{
			GuardSettings credentials = CampusService.GetCredentials(value);
			if ((value.UseEthernet ? (!string.IsNullOrEmpty(value.EthernetInterfaceId)) : (!string.IsNullOrEmpty(value.SelectedSsid))) && !string.IsNullOrWhiteSpace(credentials.Username))
			{
				return !string.IsNullOrEmpty(credentials.Password);
			}
			return false;
		}

		private bool StoreDraftAccount(bool showSuccess)
		{
			if (string.IsNullOrWhiteSpace(username.Text) || string.IsNullOrEmpty(password.Text))
			{
				ShowNotice("请填写校园网账号和密码。", true);
				return false;
			}
			CampusPreferences campusPreferences = preferences.Clone();
			string id = draftAccountId;
			if (string.IsNullOrEmpty(id))
			{
				CampusAccount campusAccount = campusPreferences.Accounts.Find((CampusAccount a) => string.Equals(a.Username, username.Text.Trim(), StringComparison.Ordinal));
				id = ((campusAccount == null) ? Guid.NewGuid().ToString("N") : campusAccount.Id);
			}
			campusPreferences.Accounts.RemoveAll((CampusAccount a) => a.Id == id);
			campusPreferences.Accounts.Add(new CampusAccount
			{
				Id = id,
				Username = username.Text.Trim(),
				Password = password.Text,
				RememberPassword = remember.Checked
			});
			campusPreferences.SelectedAccountId = id;
			if (!Persist(campusPreferences))
			{
				return false;
			}
			preferences = campusPreferences;
			draftAccountId = id;
			applying = true;
			try
			{
				RebuildAccounts();
			}
			finally
			{
				applying = false;
			}
			UpdateExternalState();
			if (showSuccess)
			{
				ShowNotice(remember.Checked ? "账号已保存，密码已加密记忆。" : "账号已保存；密码只保留到本次程序退出。", false);
			}
			return true;
		}

		private void SaveAccount()
		{
			if (!busy && !stopped)
			{
				StoreDraftAccount(true);
			}
		}

		private void DeleteAccount()
		{
			if (busy || stopped || string.IsNullOrEmpty(draftAccountId))
			{
				return;
			}
			CampusPreferences campusPreferences = preferences.Clone();
			campusPreferences.Accounts.RemoveAll((CampusAccount a) => a.Id == draftAccountId);
			campusPreferences.SelectedAccountId = "";
			campusPreferences.AutomaticAuthentication = false;
			if (Persist(campusPreferences))
			{
				preferences = campusPreferences;
				selectionVersion++;
				applying = true;
				try
				{
					RebuildAccounts();
					ApplyCredentials();
					automatic.Checked = false;
				}
				finally
				{
					applying = false;
				}
				ShowNotice("已从本机记忆中删除账号，当前校园网登录不会因此退出。", false);
				RaiseAutomaticChanged();
			}
		}

		private void ChangeAutomatic()
		{
			if (applying || stopped)
			{
				return;
			}
			if (automatic.Checked && (!CredentialsReady(BuildRunPreferences()) || !StoreDraftAccount(false)))
			{
				applying = true;
				try
				{
					automatic.Checked = false;
				}
				finally
				{
					applying = false;
				}
				ShowNotice("请先填写有效账号和密码，再开启自动认证。", true);
				return;
			}
			bool automaticAuthentication = preferences.AutomaticAuthentication;
			CampusPreferences campusPreferences = preferences.Clone();
			campusPreferences.AutomaticAuthentication = automatic.Checked;
			if (!Persist(campusPreferences))
			{
				applying = true;
				try
				{
					automatic.Checked = automaticAuthentication;
					return;
				}
				finally
				{
					applying = false;
				}
			}
			preferences = campusPreferences;
			if (!automatic.Checked && !wifiConnectionIndependent)
			{
				CancelWifiRecovery();
			}
			if (!automatic.Checked && busy && cancellation != null)
			{
				cancellation.Cancel();
			}
			ShowNotice(automatic.Checked ? "已开启：仅通过所选网卡，后台按需恢复所选账号。" : "自动认证已关闭；仍可手动检测和认证。", false);
			UpdateExternalState();
			RaiseAutomaticChanged();
		}

		private bool SavePreferences(bool showSuccess)
		{
			bool flag = Persist(preferences);
			if (flag && showSuccess)
			{
				ShowNotice("设置已保存。", false);
			}
			return flag;
		}

		private bool Persist(CampusPreferences value)
		{
			string error;
			if (preview || store.TrySave(value, out error))
			{
				return true;
			}
			ShowNotice(error, true);
			return false;
		}

		internal Task RefreshStatusAsync(bool silent)
		{
			RefreshInternetInBackground(false);
			if (stopped || base.IsDisposed || busy)
			{
				return Task.FromResult(0);
			}
			if (reading)
			{
				return readTask;
			}
			ChangeTarget();
			TaskCompletionSource<bool> taskCompletionSource = new TaskCompletionSource<bool>();
			readTask = taskCompletionSource.Task;
			ReadStatusCore(silent, taskCompletionSource);
			return readTask;
		}

		private async void ReadStatusCore(bool silent, TaskCompletionSource<bool> completion)
		{
			reading = true;
			int version = selectionVersion;
			CampusPreferences settings = BuildRunPreferences();
			if (!silent)
			{
				title.Text = "正在检测认证状态…";
				detail.Text = "读取所选认证通道的状态，不更改登录账号。";
			}
			if (!silent)
			{
				UpdateExternalState();
			}
			try
			{
				if (preview)
				{
					if (!stopped && version == selectionVersion)
					{
						title.Text = "预览模式";
						detail.Text = "界面预览不会访问校园网，也不会提交认证账号。";
					}
					return;
				}
				NetworkSnapshot observed = await Task.Run(() => service.ReadNetwork(preferences.UseEthernet));
				if (!stopped && !base.IsDisposed && version == selectionVersion && !busy)
				{
					ApplyNetwork(observed);
					GuardReport report = await Task.Run(() => service.Query(settings, CancellationToken.None, true));
					if (!stopped && !base.IsDisposed && version == selectionVersion && !busy)
					{
						ApplyReport(report, settings, false);
					}
				}
			}
			catch (Exception ex)
			{
				if (!stopped && !base.IsDisposed && version == selectionVersion && !busy)
				{
					title.Text = "认证状态暂时无法确认";
					detail.Text = "请检查所选有线或 WiFi 连接后重试。";
					AddHistory("检测未完成：" + ex.GetType().Name, settings);
				}
			}
			finally
			{
				reading = false;
				if (!stopped && !base.IsDisposed)
				{
					UpdateExternalState();
				}
				completion.TrySetResult(true);
			}
		}

		private async Task RefreshWifiListAsync()
		{
			if (busy || reading || stopped || (CanRun != null && !CanRun()))
			{
				return;
			}
			TaskCompletionSource<bool> completion = new TaskCompletionSource<bool>();
			readTask = completion.Task;
			reading = true;
			UpdateExternalState();
			try
			{
				int num = default(int);
				int num2 = num;
				int num3 = 0;
				try
				{
					if (preview)
					{
						ShowNotice("预览模式：WiFi 列表不会访问系统网络。", false);
						return;
					}
					NetworkSnapshot snapshot = await Task.Run(() => service.ReadNetwork(preferences.UseEthernet));
					if (!stopped && !base.IsDisposed && !busy)
					{
						ApplyNetwork(snapshot);
						ShowNotice("网络列表已更新；有线模式请选择已连接的物理网卡。", false);
					}
				}
				catch (Exception ex)
				{
					if (!stopped && !base.IsDisposed)
					{
						ShowNotice("读取 WiFi 列表失败：" + ex.GetType().Name, true);
					}
				}
			}
			finally
			{
				reading = false;
				if (!stopped && !base.IsDisposed)
				{
					UpdateExternalState();
				}
				completion.TrySetResult(true);
			}
		}

		private void ApplyNetwork(NetworkSnapshot observed)
		{
			string text = ssid.Text;
			applying = true;
			try
			{
				foreach (string item in observed.AvailableSsids.OrderBy((string x) => x, StringComparer.Ordinal))
				{
					AddSsid(item);
				}
				foreach (WifiConnection wifiConnection in observed.WifiConnections)
				{
					AddSsid(wifiConnection.Ssid);
				}
				ssid.Text = text;
			}
			finally
			{
				applying = false;
			}
			RebuildEthernet(observed);
			network.Text = "当前网络：" + GuardRunner.Describe(observed);
			tips.SetToolTip(network, network.Text);
		}

		internal Task<bool> RecoverWifiAsync()
		{
			return StartWifiRecovery(false);
		}

		internal Task<bool> ConnectWifiAutomaticallyAsync()
		{
			return StartWifiRecovery(true);
		}

		private Task<bool> StartWifiRecovery(bool connectionOnly)
		{
			if (wifiRecoveryChecking)
			{
				return wifiRecoveryTask;
			}
			if (busy || reading || automaticChecking || !RecoveryAllowed(connectionOnly))
			{
				return Task.FromResult(false);
			}
			TaskCompletionSource<bool> taskCompletionSource = new TaskCompletionSource<bool>();
			wifiRecoveryTask = taskCompletionSource.Task;
			wifiRecoveryChecking = true;
			wifiConnectionIndependent = connectionOnly;
			wifiRecoveryCancellation = new CancellationTokenSource();
			RecoverWifiCore(taskCompletionSource, wifiRecoveryCancellation.Token, connectionOnly);
			return wifiRecoveryTask;
		}

		private bool RecoveryAllowed(bool connectionOnly)
		{
			if (!preview && !stopped && !base.IsDisposed && (connectionOnly || (!preferences.UseEthernet && AutomaticEnabled)) && CanRecoverWifi != null && CanRecoverWifi())
			{
				if (CanRun != null)
				{
					return CanRun();
				}
				return true;
			}
			return false;
		}

		internal void CancelWifiRecovery()
		{
			pendingRecoverySsid = "";
			if (wifiRecoveryCancellation != null)
			{
				wifiRecoveryCancellation.Cancel();
			}
		}

		private async void RecoverWifiCore(TaskCompletionSource<bool> completion, CancellationToken token, bool connectionOnly)
		{
			bool recovered = false;
			bool acquiredBusy = false;
			int version = selectionVersion;
			CampusPreferences previous = preferences.Clone();
			try
			{
				NetworkSnapshot observed = await Task.Run(() => service.ReadNetwork());
				token.ThrowIfCancellationRequested();
				if (!RecoveryAllowed(connectionOnly) || busy || version != selectionVersion || !observed.IsEthernetReliable)
				{
					return;
				}
				if (observed.IsEthernetReliable && observed.EthernetAdapters.Any((EthernetConnection e) => e.HasUsableIpv4 && !string.IsNullOrEmpty(e.IPv4)))
				{
					pendingRecoverySsid = "";
					return;
				}
				if (pendingRecoverySsid.Length != 0 && observed.IsReliable && observed.WifiConnections.Count != 0)
				{
					WifiConnection wifiConnection = ((observed.WifiConnections.Count == 1) ? observed.WifiConnections[0] : null);
					if (wifiConnection != null && string.Equals(wifiConnection.Ssid, pendingRecoverySsid, StringComparison.Ordinal))
					{
						if (wifiConnection.HasUsableIpv4)
						{
							ApplyNetwork(observed);
							FinishWifiConnection(wifiConnection.Ssid);
							recovered = true;
						}
						return;
					}
					pendingRecoverySsid = "";
				}
				if (!observed.IsReliable || observed.WifiConnections.Count != 0)
				{
					return;
				}
				CampusPage campusPage = this;
				bool flag;
				acquiredBusy = (flag = true);
				campusPage.busy = flag;
				RaiseOperationStateChanged();
				UpdateExternalState();
				if (BeforeAuthenticateAsync != null)
				{
					await BeforeAuthenticateAsync();
				}
				await readTask;
				token.ThrowIfCancellationRequested();
				if (!RecoveryAllowed(connectionOnly) || version != selectionVersion)
				{
					return;
				}
				ReconnectReport result = await Task.Run(() => service.RecoverWifi(token, delegate
				{
				}));
				token.ThrowIfCancellationRequested();
				if (!RecoveryAllowed(connectionOnly) || version != selectionVersion)
				{
					return;
				}
				pendingRecoverySsid = ((result.Attempted && CampusService.IsLabSsid(result.PendingSsid)) ? result.PendingSsid : "");
				NetworkSnapshot current = result.Snapshot;
				if (current != null)
				{
					ApplyNetwork(current);
				}
				if (current != null && current.IsReliable && current.WifiConnections.Count == 1 && current.WifiConnections[0].HasUsableIpv4 && CampusService.IsLabSsid(result.ConnectedSsid) && string.Equals(current.WifiConnections[0].Ssid, result.ConnectedSsid, StringComparison.Ordinal))
				{
					FinishWifiConnection(result.ConnectedSsid);
					recovered = true;
				}
				else if (!string.IsNullOrWhiteSpace(result.Message))
				{
					title.Text = "自动连接未完成";
					detail.Text = Safe(result.Message, previous);
					tips.SetToolTip(detail, detail.Text);
					string b = title.Text + "\n" + detail.Text;
					if (!string.Equals(lastReport, b, StringComparison.Ordinal))
					{
						AddHistory(detail.Text, previous);
						lastReport = b;
					}
					if (detail.Text.Contains("尚未保存") || detail.Text.Contains("旧版校园网自动认证程序"))
					{
						NotifyProblem(detail.Text);
					}
				}
			}
			catch (OperationCanceledException)
			{
			}
			catch (Exception ex2)
			{
				if (!stopped && !base.IsDisposed)
				{
					ShowNotice("自动连接未完成，请检查 WiFi 设置。", true);
					AddHistory("自动连接未完成：" + ex2.GetType().Name, previous);
				}
			}
			finally
			{
				if (wifiRecoveryCancellation != null)
				{
					wifiRecoveryCancellation.Dispose();
					wifiRecoveryCancellation = null;
				}
				wifiRecoveryChecking = false;
				wifiConnectionIndependent = false;
				if (acquiredBusy)
				{
					busy = false;
				}
				if (!stopped && !base.IsDisposed)
				{
					UpdateExternalState();
					if (acquiredBusy)
					{
						RaiseOperationStateChanged();
					}
				}
				completion.TrySetResult(recovered);
			}
		}

		private void FinishWifiConnection(string recoveredSsid)
		{
			if (!preferences.UseEthernet && AutomaticEnabled && CampusService.IsLabSsid(preferences.SelectedSsid))
			{
				AdoptRecoveredWifi(recoveredSsid);
				return;
			}
			pendingRecoverySsid = "";
			title.Text = "已自动连接实验室 WiFi";
			detail.Text = "已建立 WiFi 连接；认证通道和账号保持原选择，未提交登录或注销。";
			identity.Text = "当前认证账号：待检测";
			InvalidateInternetResult();
			AddHistory("已连接 " + recoveredSsid + "；本次仅建立网络连接，未更改认证目标。", preferences);
		}

		private void AdoptRecoveredWifi(string recoveredSsid)
		{
			CampusPreferences campusPreferences = preferences.Clone();
			campusPreferences.SelectedSsid = recoveredSsid;
			preferences = campusPreferences;
			selectionVersion++;
			pendingTarget = false;
			pendingRecoverySsid = "";
			applying = true;
			try
			{
				AddSsid(campusPreferences.SelectedSsid);
				ssid.Text = campusPreferences.SelectedSsid;
				RebuildAccounts();
				ApplyCredentials();
				automatic.Checked = campusPreferences.AutomaticAuthentication;
			}
			finally
			{
				applying = false;
			}
			SavePreferences(false);
			title.Text = "已自动连接实验室 WiFi";
			detail.Text = "已切换认证目标，接下来使用你已保存的账号自动认证。";
			identity.Text = "当前认证账号：等待检测";
			InvalidateInternetResult();
			lastReport = "";
			AddHistory("已自动连接 " + recoveredSsid + "，认证目标已更新为此 WiFi。", preferences);
		}

		internal Task RunAutomaticAsync()
		{
			if (AutomaticEnabled)
			{
				RefreshInternetInBackground(false);
			}
			if (automaticChecking)
			{
				return automaticTask;
			}
			ChangeTarget();
			if (!AutomaticEnabled || preview || stopped || busy || reading || (CanRun != null && !CanRun()))
			{
				return Task.FromResult(0);
			}
			TaskCompletionSource<bool> taskCompletionSource = new TaskCompletionSource<bool>();
			automaticTask = taskCompletionSource.Task;
			automaticChecking = true;
			RunAutomaticCore(taskCompletionSource);
			return automaticTask;
		}

		private async void RunAutomaticCore(TaskCompletionSource<bool> completion)
		{
			TaskCompletionSource<bool> readCompletion = new TaskCompletionSource<bool>();
			readTask = readCompletion.Task;
			reading = true;
			int version = selectionVersion;
			CampusPreferences settings = BuildRunPreferences();
			bool shouldAuthenticate = false;
			try
			{
				int num = default(int);
				int num2 = num;
				int num3 = 0;
				try
				{
					GuardReport report = await Task.Run(() => service.Query(settings, CancellationToken.None, true));
					if (!stopped && !base.IsDisposed && AutomaticEnabled && version == selectionVersion && !busy)
					{
						ApplyReport(report, settings, true);
						shouldAuthenticate = report != null && !report.ObservationOnly && (report.Title == "WiFi 尚未认证" || report.Title == "WiFi 已认证其他账号" || report.Title == "有线网络 尚未认证" || report.Title == "有线网络 已认证其他账号");
					}
				}
				catch (Exception ex)
				{
					if (!stopped && !base.IsDisposed && version == selectionVersion)
					{
						AddHistory("后台检测未完成：" + ex.GetType().Name, settings);
					}
				}
			}
			finally
			{
				reading = false;
				if (!stopped && !base.IsDisposed)
				{
					UpdateExternalState();
				}
				readCompletion.TrySetResult(true);
			}
			try
			{
				if (shouldAuthenticate && !stopped && !base.IsDisposed && AutomaticEnabled && version == selectionVersion && !busy && (CanRun == null || CanRun()))
				{
					await AuthenticateAsync(true);
				}
			}
			finally
			{
				automaticChecking = false;
				completion.TrySetResult(true);
			}
		}

		private async Task AuthenticateAsync(bool silent)
		{
			if (stopped || base.IsDisposed || busy || (CanRun != null && !CanRun()))
			{
				return;
			}
			ChangeTarget();
			if (silent && !AutomaticEnabled)
			{
				return;
			}
			CampusPreferences settings = BuildRunPreferences();
			if (!CredentialsReady(settings))
			{
				ShowNotice("请选择认证网络，并填写校园网账号和密码。", true);
				return;
			}
			busy = true;
			cancellation = new CancellationTokenSource();
			CancellationToken token = cancellation.Token;
			try
			{
				UpdateExternalState();
				RaiseOperationStateChanged();
				InvalidateInternetResult();
				if (!silent)
				{
					title.Text = "正在检测并认证…";
					detail.Text = "仅在所选网卡就绪时恢复所选账号，完成后重新确认认证结果。";
				}
				if (BeforeAuthenticateAsync != null)
				{
					await BeforeAuthenticateAsync();
				}
				await readTask;
				token.ThrowIfCancellationRequested();
				if (preview)
				{
					title.Text = "预览模式";
					detail.Text = "界面预览不会发送登录或注销请求。";
					return;
				}
				List<string> logs = new List<string>();
				GuardReport report = await Task.Run(() => service.Authenticate(settings, token, logs.Add));
				if (stopped || base.IsDisposed)
				{
					return;
				}
				if (!silent)
				{
					foreach (string item in logs)
					{
						AddHistory(item, settings);
					}
				}
				ApplyReport(report, settings, silent);
				if (report.PauseRequested)
				{
					preferences.AutomaticAuthentication = false;
					applying = true;
					try
					{
						automatic.Checked = false;
					}
					finally
					{
						applying = false;
					}
					SavePreferences(false);
					RaiseAutomaticChanged();
				}
			}
			catch (OperationCanceledException)
			{
				if (!stopped && !base.IsDisposed)
				{
					ShowNotice("已停止后续认证请求。", false);
				}
			}
			catch (Exception ex2)
			{
				if (!stopped && !base.IsDisposed)
				{
					title.Text = "本次认证未完成";
					detail.Text = "请检查网络后重试；未确认的结果不会显示为认证成功。";
					AddHistory("认证未完成：" + ex2.GetType().Name, settings);
					if (silent)
					{
						NotifyProblem("校园网认证未完成，请打开校园网页面检查。再次认证前会重新查询状态。");
					}
				}
			}
			finally
			{
				if (cancellation != null)
				{
					cancellation.Dispose();
					cancellation = null;
				}
				busy = false;
				if (!stopped && !base.IsDisposed)
				{
					UpdateExternalState();
					RaiseOperationStateChanged();
					InvalidateInternetResult();
					RefreshInternetInBackground(true);
				}
			}
		}

		internal Task RefreshInternetAsync(bool force)
		{
			if (stopped || base.IsDisposed || inspectInternet == null)
			{
				return Task.FromResult(0);
			}
			if (preview)
			{
				internet.Text = "预览模式";
				return Task.FromResult(0);
			}
			if (internetChecking)
			{
				if (force && internetCancellation != null && internetCancellation.IsCancellationRequested)
				{
					internetRefreshQueued = true;
				}
				return internetTask;
			}
			if (!force && DateTime.UtcNow - internetCheckedUtc < TimeSpan.FromSeconds(30.0))
			{
				return internetTask;
			}
			TaskCompletionSource<bool> taskCompletionSource = new TaskCompletionSource<bool>();
			internetTask = taskCompletionSource.Task;
			CancellationTokenSource source = (internetCancellation = new CancellationTokenSource());
			int generation = ++internetGeneration;
			internetChecking = true;
			checkInternet.Enabled = false;
			checkInternet.Text = "检测中…";
			if (force || internetCheckedUtc == DateTime.MinValue)
			{
				internet.Text = "正在检测…";
				internet.ForeColor = OfficeTheme.Muted;
				tips.SetToolTip(internet, "按当前路由与 Windows 代理检测。此操作不会登录或注销校园网。");
			}
			ReadInternetCore(source, generation, taskCompletionSource);
			return internetTask;
		}

		private async void RefreshInternetInBackground(bool force)
		{
			await RefreshInternetAsync(force);
		}

		private async void ReadInternetCore(CancellationTokenSource source, int generation, TaskCompletionSource<bool> completion)
		{
			try
			{
				Task<InternetConnectivityResult> systemProbe = Task.Run(() => inspectInternet(source.Token));
				Task<NetworkInternetReport> networkProbe = ((inspectNetworkInternet == null) ? Task.FromResult<NetworkInternetReport>(null) : Task.Run(() => inspectNetworkInternet(source.Token)));
				InternetConnectivityResult result;
				try
				{
					result = await systemProbe;
				}
				catch
				{
					result = new InternetConnectivityResult
					{
						Detail = "当前系统出口暂未确认。"
					};
				}
				NetworkInternetReport links;
				try
				{
					links = await networkProbe;
				}
				catch
				{
					links = new NetworkInternetReport
					{
						WifiNote = "本轮未确认",
						EthernetNote = "本轮未确认"
					};
				}
				if (!stopped && !base.IsDisposed && !source.IsCancellationRequested && generation == internetGeneration)
				{
					if (links != null)
					{
						ApplyNetworkInternet(links);
					}
					result = result ?? new InternetConnectivityResult
					{
						Detail = "检测未返回有效结果。"
					};
					string checkedAt = (string.IsNullOrEmpty(result.CheckedAt) ? DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") : result.CheckedAt);
					DateTime observedAt;
					string stamp = "上次检测 " + (DateTime.TryParse(checkedAt, out observedAt) ? observedAt.ToString("HH:mm:ss") : DateTime.Now.ToString("HH:mm:ss"));
					if (result.NetworkChanged)
					{
						internet.Text = "网络已变化，请重新检测";
						internet.ForeColor = OfficeTheme.Muted;
						internetCheckedUtc = DateTime.MinValue;
					}
					else
					{
						internetCheckedUtc = DateTime.UtcNow;
						string text = (string.IsNullOrEmpty(result.CountryName) ? "未取得" : (result.CountryName + (string.IsNullOrEmpty(result.CountryCode) ? "" : ("（" + result.CountryCode + "）"))));
						internet.Text = (result.Reachable ? ("可访问 · " + text + "\r\n" + (string.IsNullOrEmpty(result.PublicIp) ? "出口 IP 未取得" : result.PublicIp) + "\r\n" + stamp) : ("暂未确认 · 检查网络或代理\r\n" + stamp));
						internet.ForeColor = (result.Reachable ? OfficeTheme.Green : OfficeTheme.Amber);
					}
					tips.SetToolTip(internet, internet.Text + "\r\n检测时间：" + checkedAt + "\r\n" + result.Detail + "\r\n这是本次检测请求的出口，支持本机 VPN／系统代理和路由器代理；分流时不同网站或应用的出口可能不同。\r\n国家／地区由 IP 数据库估算；仅凭出口 IP 无法判断代理位于本机还是路由器，也不代表设备实际位置。\r\n校园网认证仍单独通过所选网卡检查，外网可访问不代表校园网已认证。");
				}
			}
			catch (OperationCanceledException)
			{
			}
			catch (Exception)
			{
				if (!stopped && !base.IsDisposed && !source.IsCancellationRequested && generation == internetGeneration)
				{
					internetCheckedUtc = DateTime.UtcNow;
					internet.Text = "暂未确认，请稍后重试";
					internet.ForeColor = OfficeTheme.Amber;
					tips.SetToolTip(internet, "本次检测未完成，不代表电脑一定断网；可以检查 VPN／代理后重新检测。");
				}
			}
			finally
			{
				if (internetCancellation == source)
				{
					internetCancellation = null;
				}
				source.Dispose();
				internetChecking = false;
				if (!stopped && !base.IsDisposed)
				{
					checkInternet.Enabled = true;
					checkInternet.Text = "检测外网";
				}
				completion.TrySetResult(true);
				bool flag = internetRefreshQueued;
				internetRefreshQueued = false;
				if (flag && !stopped && !base.IsDisposed)
				{
					RefreshInternetInBackground(true);
				}
			}
		}

		private void OnInternetNetworkChanged(object sender, EventArgs args)
		{
			if (stopped || base.IsDisposed || !base.IsHandleCreated)
			{
				return;
			}
			try
			{
				BeginInvoke((Action)delegate
				{
					if (!stopped && !base.IsDisposed)
					{
						InvalidateInternetResult();
					}
				});
			}
			catch (InvalidOperationException)
			{
			}
		}

		internal void InvalidateInternetResult()
		{
			internetGeneration++;
			internetCheckedUtc = DateTime.MinValue;
			if (internetCancellation != null)
			{
				internetCancellation.Cancel();
			}
			if (!stopped && !base.IsDisposed)
			{
				internet.Text = "待重新检测";
				internet.ForeColor = OfficeTheme.Muted;
				wifiInternet.Text = "待重新检测";
				wiredInternet.Text = "待重新检测";
				Label label = wifiInternet;
				Color foreColor = (wiredInternet.ForeColor = OfficeTheme.Muted);
				label.ForeColor = foreColor;
				tips.SetToolTip(wifiInternet, "旧结果已失效，等待重新检测当前 WiFi。");
				tips.SetToolTip(wiredInternet, "旧结果已失效，等待重新检测当前有线网卡。");
				tips.SetToolTip(internet, "网络或认证状态已变化，旧出口结果已失效。点击“检测外网”可按当前网络／代理重新检测。");
			}
		}

		private void ApplyNetworkInternet(NetworkInternetReport report)
		{
			RenderNetworkInternet(wifiInternet, report.Interfaces.Where((InterfaceInternetResult i) => !i.Wired).ToArray(), report.WifiNote);
			RenderNetworkInternet(wiredInternet, report.Interfaces.Where((InterfaceInternetResult i) => i.Wired).ToArray(), report.EthernetNote);
		}

		private void RenderNetworkInternet(Label label, InterfaceInternetResult[] links, string empty)
		{
			if (links.Length == 0)
			{
				label.Text = empty;
				label.ForeColor = OfficeTheme.Muted;
				tips.SetToolTip(label, label.Text);
				return;
			}
			List<string> list = new List<string>();
			List<string> list2 = new List<string>();
			int num = 0;
			foreach (InterfaceInternetResult interfaceInternetResult in links)
			{
				InternetConnectivityResult internetConnectivityResult = interfaceInternetResult.Result ?? new InternetConnectivityResult();
				bool flag = internetConnectivityResult.Reachable && !internetConnectivityResult.NetworkChanged;
				if (flag)
				{
					num++;
				}
				string text = interfaceInternetResult.Name + "：" + ((!flag) ? (internetConnectivityResult.NetworkChanged ? "网络已变化，待重测" : "暂未确认") : (string.IsNullOrEmpty(internetConnectivityResult.PublicIp) ? "可访问" : internetConnectivityResult.PublicIp));
				if (flag && !string.IsNullOrEmpty(internetConnectivityResult.CountryName))
				{
					text = text + " · " + internetConnectivityResult.CountryName;
				}
				list.Add(text);
				list2.Add(text + "\r\n本地 IPv4：" + interfaceInternetResult.LocalIPv4 + "\r\n检测时间：" + internetConnectivityResult.CheckedAt + "\r\n" + internetConnectivityResult.Detail);
			}
			label.Text = ((links.Length != 1) ? (num + "/" + links.Length + " 个网卡可访问") : ((num == 1) ? "可访问" : "暂未确认")) + "\r\n" + string.Join("\r\n", list.ToArray());
			label.ForeColor = ((num == links.Length) ? OfficeTheme.Green : OfficeTheme.Amber);
			tips.SetToolTip(label, string.Join("\r\n\r\n", list2.ToArray()) + "\r\n按网卡直连检测；Windows 代理／VPN 的系统出口单独显示。多网卡详情可在此查看。");
		}

		private void ApplyReport(GuardReport report, CampusPreferences settings, bool backgroundAuthentication)
		{
			if (report != null)
			{
				summaryStale = false;
				title.Text = Safe(report.Title, settings);
				detail.Text = Safe(report.Detail, settings);
				network.Text = "当前网络：" + Safe(report.Network, settings);
				identity.Text = "当前认证账号：" + Safe(report.Account, settings);
				tips.SetToolTip(identity, identity.Text + "\r\n认证只通过所选网卡；外网出口检测不作为认证成功的依据。");
				title.ForeColor = report.Healthy ? OfficeTheme.Green : OfficeTheme.Ink;
				tips.SetToolTip(detail, detail.Text);
				tips.SetToolTip(network, network.Text);
				string b = title.Text + "\n" + detail.Text + "\n" + identity.Text;
				if (!string.Equals(lastReport, b, StringComparison.Ordinal))
				{
					AddHistory(title.Text + "。" + detail.Text, settings);
					lastReport = b;
				}
				if (report.Healthy)
				{
					lastNotification = "";
				}
				else if (backgroundAuthentication && !report.ObservationOnly && (report.PauseRequested || report.Title == "等待旧校园网程序退出" || report.Title == "WiFi 认证状态无法确认" || report.Title == "有线网络 认证状态无法确认" || report.Title == "认证状态无法确认"))
				{
					NotifyProblem(title.Text + "。" + detail.Text);
				}
			}
		}

		private void NotifyProblem(string text)
		{
			if (!string.Equals(lastNotification, text, StringComparison.Ordinal))
			{
				lastNotification = text;
				Action<string> authenticationProblem = this.AuthenticationProblem;
				if (authenticationProblem != null)
				{
					authenticationProblem(text);
				}
			}
		}

		private void AddHistory(string text, CampusPreferences settings)
		{
			string text2 = DateTime.Now.ToString("HH:mm:ss") + "  " + Safe(text, settings);
			string[] array = ((history.TextLength == 0) ? text2 : (history.Text + Environment.NewLine + text2)).Split(new string[1] { Environment.NewLine }, StringSplitOptions.None);
			int selectionStart = history.SelectionStart;
			int selectionLength = history.SelectionLength;
			int count = Math.Max(0, array.Length - 80);
			int num = array.Take(count).Sum((string value) => value.Length + Environment.NewLine.Length);
			history.Text = string.Join(Environment.NewLine, array.Skip(count).ToArray());
			if (selectionLength > 0)
			{
				int num2 = Math.Min(Math.Max(0, selectionStart - num), history.TextLength);
				int num3 = Math.Min(Math.Max(num2, selectionStart + selectionLength - num), history.TextLength);
				history.Select(num2, num3 - num2);
			}
			else
			{
				history.Select(history.TextLength, 0);
				history.ScrollToCaret();
			}
		}

		private static string Safe(string text, CampusPreferences value)
		{
			return CampusService.Redact(text ?? "", value);
		}

		private void ShowNotice(string text, bool error)
		{
			accountNotice.Text = Safe(text, preferences);
			accountNotice.ForeColor = (error ? OfficeTheme.Danger : OfficeTheme.Accent);
			tips.SetToolTip(accountNotice, accountNotice.Text);
		}

		internal void UpdateExternalState()
		{
			if (!stopped && !base.IsDisposed)
			{
				bool flag = CanRun == null || CanRun();
				bool flag2 = !busy && flag;
				bool useEthernet = preferences.UseEthernet;
				ssid.Visible = !useEthernet;
				ethernet.Visible = useEthernet;
				if (useEthernet)
				{
					ethernet.BringToFront();
				}
				else
				{
					ssid.BringToFront();
				}
				targetCaption.Text = (useEthernet ? "有线网卡" : "认证 WiFi");
				wirelessMode.Primary = !useEthernet;
				wiredMode.Primary = useEthernet;
				ModernButton modernButton = wirelessMode;
				bool enabled = (wiredMode.Enabled = flag2 && !reading);
				modernButton.Enabled = enabled;
				ComboBox comboBox = ssid;
				ComboBox comboBox2 = ethernet;
				ListBox listBox = accounts;
				TextBox textBox = username;
				TextBox textBox2 = password;
				bool flag4 = (remember.Enabled = flag2);
				bool flag6 = (textBox2.Enabled = flag4);
				bool flag8 = (textBox.Enabled = flag6);
				bool flag10 = (listBox.Enabled = flag8);
				bool enabled2 = (comboBox2.Enabled = flag10);
				comboBox.Enabled = enabled2;
				TextBox textBox3 = username;
				bool readOnly = (password.ReadOnly = false);
				textBox3.ReadOnly = readOnly;
				password.UseSystemPasswordChar = true;
				ModernButton modernButton2 = newAccount;
				bool enabled3 = (saveAccount.Enabled = flag2);
				modernButton2.Enabled = enabled3;
				deleteAccount.Enabled = flag2 && !string.IsNullOrEmpty(draftAccountId);
				automatic.Text = (useEthernet ? "对所选有线网卡开启自动认证" : "对所选 WiFi 开启自动认证");
				ModernButton modernButton3 = refreshWifi;
				bool enabled4 = (query.Enabled = flag2 && !reading);
				modernButton3.Enabled = enabled4;
				authenticate.Enabled = flag2;
				query.Text = reading ? "检测中…" : "仅检测认证状态";
				authenticate.Text = busy ? "认证中…" : "立即认证";
				checkInternet.Enabled = !internetChecking;
				automatic.Enabled = flag || (busy && AutomaticEnabled);
				schedule.Text = (AutomaticEnabled ? ("运行记录 · 自动认证已开启（每 " + AuthenticationIntervalText() + "检查）") : "运行记录 · 自动认证已关闭");
				EventHandler summaryChanged = this.SummaryChanged;
				if (summaryChanged != null)
				{
					summaryChanged(this, EventArgs.Empty);
				}
			}
		}

		private void RaiseOperationStateChanged()
		{
			EventHandler operationStateChanged = this.OperationStateChanged;
			if (operationStateChanged != null)
			{
				operationStateChanged(this, EventArgs.Empty);
			}
		}

		private void RaiseAutomaticChanged()
		{
			UpdateExternalState();
			EventHandler automaticChanged = this.AutomaticChanged;
			if (automaticChanged != null)
			{
				automaticChanged(this, EventArgs.Empty);
			}
		}

		internal void Shutdown()
		{
			stopped = true;
			if (cancellation != null)
			{
				cancellation.Cancel();
			}
			CancelWifiRecovery();
			internetGeneration++;
			internetRefreshQueued = false;
			if (internetCancellation != null)
			{
				internetCancellation.Cancel();
			}
			if (networkEventsSubscribed)
			{
				NetworkChange.NetworkAddressChanged -= OnInternetNetworkChanged;
				networkEventsSubscribed = false;
			}
		}

		protected override void Dispose(bool disposing)
		{
			if (disposing)
			{
				Shutdown();
				tips.Dispose();
			}
			base.Dispose(disposing);
		}

		private static CardPanel Card(string name)
		{
			CardPanel cardPanel = new CardPanel();
			cardPanel.Name = name;
			cardPanel.Dock = DockStyle.Fill;
			cardPanel.FillColor = OfficeTheme.Surface;
			cardPanel.BorderColor = OfficeTheme.Border;
			cardPanel.Radius = 16;
			cardPanel.Margin = new Padding(0, 0, 0, 12);
			return cardPanel;
		}

		private static TableLayoutPanel Grid(int columns, int rows)
		{
			TableLayoutPanel tableLayoutPanel = new TableLayoutPanel();
			tableLayoutPanel.Dock = DockStyle.Fill;
			tableLayoutPanel.ColumnCount = columns;
			tableLayoutPanel.RowCount = rows;
			tableLayoutPanel.Margin = Padding.Empty;
			return tableLayoutPanel;
		}

		private static Label TextLabel(string text, float size, bool bold)
		{
			Label label = new Label();
			ConfigureLabel(label, "", size, bold);
			label.Text = text;
			return label;
		}

		private static void ConfigureLabel(Label label, string name, float size, bool bold)
		{
			label.Name = name;
			label.Dock = DockStyle.Fill;
			label.Margin = Padding.Empty;
			label.BackColor = Color.Transparent;
			label.ForeColor = OfficeTheme.Ink;
			label.TextAlign = ContentAlignment.MiddleLeft;
			label.AutoEllipsis = true;
			label.Font = new Font("Microsoft YaHei UI", size, bold ? FontStyle.Bold : FontStyle.Regular);
		}

		private static void AddCaption(TableLayoutPanel form, string text, int row)
		{
			form.Controls.Add(TextLabel(text, 9.5f, false), 0, row);
		}

		private static void ConfigureButton(ModernButton button, string name, string text, bool primary)
		{
			button.Name = name;
			button.Text = text;
			button.Primary = primary;
			button.Dock = DockStyle.Fill;
			button.Margin = new Padding(3, 3, 0, 3);
			button.Font = new Font("Microsoft YaHei UI", 9f);
			switch (name)
			{
			case "campusAuthenticate":
				button.IconName = "shield-check";
				break;
			case "campusQuery":
			case "campusRefreshWifi":
				button.IconName = "refresh-cw";
				break;
			case "campusSaveAccount":
				button.IconName = "check";
				break;
			case "campusDeleteAccount":
				button.IconName = "trash";
				button.Destructive = true;
				break;
			}
			if (name == "campusRefreshWifi" || name == "campusSaveAccount")
			{
				button.Ghost = true;
			}
		}

		private static CardPanel InputSurface(TextBox input, string name)
		{
			CardPanel surface = new CardPanel
			{
				Name = name,
				Dock = DockStyle.Fill,
				FillColor = OfficeTheme.Input,
				BorderColor = OfficeTheme.Border,
				Radius = 10,
				Padding = new Padding(10, 6, 10, 4),
				Margin = new Padding(0, 2, 8, 2)
			};
			input.AutoSize = false;
			input.Dock = DockStyle.Fill;
			input.Margin = Padding.Empty;
			input.BorderStyle = BorderStyle.None;
			input.BackColor = surface.FillColor;
			input.ForeColor = OfficeTheme.Ink;
			input.Enter += delegate
			{
				surface.BorderColor = OfficeTheme.Accent;
			};
			input.Leave += delegate
			{
				surface.BorderColor = OfficeTheme.Border;
			};
			surface.Controls.Add(input);
			return surface;
		}

		private static void AddHeadingIcon(Label label, string name)
		{
			label.Padding = new Padding(25, 0, 0, 0);
			label.Paint += delegate(object sender, PaintEventArgs e)
			{
				int num = Math.Min(Math.Max(12, label.Padding.Left - 7), label.Font.Height);
				OfficeIcons.Draw(e.Graphics, name, new Rectangle(0, (label.Height - num) / 2, num, num), label.ForeColor);
			};
		}
	}
}
