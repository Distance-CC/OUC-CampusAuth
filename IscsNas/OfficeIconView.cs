using System;
using System.ComponentModel;
using System.Drawing;
using System.Windows.Forms;

namespace IscsNas
{
	internal sealed class OfficeIconView : Control
	{
		private string iconName = "";

		private Color iconColor = OfficeTheme.Ink;

		[DefaultValue("")]
		public string IconName
		{
			get
			{
				return iconName;
			}
			set
			{
				iconName = value ?? "";
				Invalidate();
			}
		}

		public Color IconColor
		{
			get
			{
				return iconColor;
			}
			set
			{
				iconColor = value;
				Invalidate();
			}
		}

		internal OfficeIconView()
		{
			SetStyle(ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
			BackColor = Color.Transparent;
			base.TabStop = false;
		}

		protected override void OnPaint(PaintEventArgs e)
		{
			base.OnPaint(e);
			int num = Math.Max(1, (int)Math.Round(4f * e.Graphics.DpiX / 96f));
			int num2 = Math.Min(base.ClientSize.Width, base.ClientSize.Height) - num * 2;
			if (num2 > 0)
			{
				Rectangle bounds = new Rectangle((base.ClientSize.Width - num2) / 2, (base.ClientSize.Height - num2) / 2, num2, num2);
				OfficeIcons.Draw(e.Graphics, iconName, bounds, iconColor);
			}
		}
	}
}
