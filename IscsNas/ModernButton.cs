using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace IscsNas
{
	public class ModernButton : Button
	{
		private bool primary;

		private bool destructive;

		private bool hovered;

		private bool mouseDown;

		private bool keyboardDown;

		private bool showSettingsIcon;

		private string iconName = "";

		private bool ghost;

		private bool navigation;

		[DefaultValue(false)]
		public bool Primary
		{
			get
			{
				return primary;
			}
			set
			{
				primary = value;
				Invalidate();
			}
		}

		[DefaultValue(false)]
		public bool Destructive
		{
			get
			{
				return destructive;
			}
			set
			{
				destructive = value;
				Invalidate();
			}
		}

		[DefaultValue(false)]
		public bool ShowSettingsIcon
		{
			get
			{
				return showSettingsIcon;
			}
			set
			{
				showSettingsIcon = value;
				RefreshIconLayout();
			}
		}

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
				RefreshIconLayout();
			}
		}

		[DefaultValue(false)]
		public bool Ghost
		{
			get
			{
				return ghost;
			}
			set
			{
				ghost = value;
				Invalidate();
			}
		}

		[DefaultValue(false)]
		public bool Navigation
		{
			get
			{
				return navigation;
			}
			set
			{
				navigation = value;
				Invalidate();
			}
		}

		private string EffectiveIconName
		{
			get
			{
				if (!showSettingsIcon)
				{
					return iconName;
				}
				return "settings-2";
			}
		}

		public ModernButton()
		{
			SetStyle(ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
			base.FlatStyle = FlatStyle.Flat;
			base.FlatAppearance.BorderSize = 0;
			base.UseVisualStyleBackColor = false;
			BackColor = Color.Transparent;
			TextAlign = ContentAlignment.MiddleCenter;
			Cursor = Cursors.Hand;
			base.AutoEllipsis = true;
			SetStyle(ControlStyles.Opaque, false);
		}

		private void RefreshIconLayout()
		{
			Invalidate();
			if (AutoSize && base.Parent != null)
			{
				base.Parent.PerformLayout(this, "IconName");
			}
		}

		public override Size GetPreferredSize(Size proposedSize)
		{
			Size preferredSize = base.GetPreferredSize(proposedSize);
			if (!string.IsNullOrEmpty(EffectiveIconName))
			{
				float num = 1f;
				if (base.IsHandleCreated)
				{
					using (Graphics graphics = CreateGraphics())
					{
						num = NativeStyle.Scale(graphics);
					}
				}
				preferredSize.Width += (int)Math.Ceiling(26f * num);
				preferredSize.Height = Math.Max(preferredSize.Height, base.Padding.Vertical + (int)Math.Ceiling(34f * num));
			}
			return preferredSize;
		}

		protected override void OnPaint(PaintEventArgs e)
		{
			if (base.Width < 2 || base.Height < 2)
			{
				return;
			}
			bool flag = keyboardDown || (mouseDown && hovered);
			Color color;
			Color color2;
			Color color3;
			if (!base.Enabled)
			{
				color = Color.FromArgb(241, 245, 249);
				color2 = Color.FromArgb(117, 130, 149);
				color3 = Color.FromArgb(226, 232, 240);
			}
			else if (destructive)
			{
				color = (flag ? Color.FromArgb(254, 226, 226) : (hovered ? Color.FromArgb(255, 237, 239) : Color.FromArgb(255, 247, 248)));
				color2 = Color.FromArgb(190, 53, 68);
				color3 = Color.FromArgb(254, 205, 211);
			}
			else if (navigation)
			{
				color = ((!primary) ? (flag ? Color.FromArgb(231, 237, 245) : (hovered ? Color.FromArgb(241, 245, 249) : Color.Transparent)) : (flag ? Color.FromArgb(219, 234, 254) : Color.FromArgb(234, 242, 255)));
				color2 = (primary ? Color.FromArgb(37, 99, 235) : Color.FromArgb(101, 116, 139));
				color3 = (primary ? Color.FromArgb(208, 225, 253) : Color.Transparent);
			}
			else if (primary)
			{
				color = (flag ? Color.FromArgb(29, 78, 216) : (hovered ? Color.FromArgb(34, 88, 224) : Color.FromArgb(37, 99, 235)));
				color2 = Color.White;
				color3 = color;
			}
			else if (ghost)
			{
				color = (flag ? Color.FromArgb(226, 232, 240) : (hovered ? Color.FromArgb(235, 240, 247) : Color.FromArgb(245, 247, 250)));
				color2 = Color.FromArgb(82, 100, 124);
				color3 = Color.Transparent;
			}
			else
			{
				color = (flag ? Color.FromArgb(237, 243, 252) : (hovered ? Color.FromArgb(248, 250, 253) : Color.White));
				color2 = Color.FromArgb(49, 66, 91);
				color3 = Color.FromArgb(218, 226, 237);
			}
			GraphicsState gstate = e.Graphics.Save();
			float num = NativeStyle.Scale(e.Graphics);
			try
			{
				e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
				float num2 = Math.Min(Math.Max(1f, num), (float)Math.Min(base.Width, base.Height) - 1f);
				RectangleF bounds = new RectangleF(num2 / 2f, num2 / 2f, (float)base.Width - num2, (float)base.Height - num2);
				using (GraphicsPath path = NativeStyle.RoundedRectangle(bounds, 10f * num))
				{
					using (SolidBrush brush = new SolidBrush(color))
					{
						using (Pen pen = new Pen(color3, num2))
						{
							if (color.A != 0)
							{
								e.Graphics.FillPath(brush, path);
							}
							if (color3.A != 0)
							{
								e.Graphics.DrawPath(pen, path);
							}
						}
					}
				}
			}
			finally
			{
				e.Graphics.Restore(gstate);
			}
			int num3 = Math.Max(5, (int)Math.Round(10f * num));
			int num4 = Math.Max(2, (int)Math.Round(3f * num));
			Rectangle bounds2 = new Rectangle(base.Padding.Left + num3, base.Padding.Top + num4, Math.Max(0, base.Width - base.Padding.Horizontal - num3 * 2), Math.Max(0, base.Height - base.Padding.Vertical - num4 * 2));
			TextFormatFlags textFormatFlags = TextFormatFlags.EndEllipsis | TextFormatFlags.HorizontalCenter | TextFormatFlags.SingleLine | TextFormatFlags.VerticalCenter | TextFormatFlags.PreserveGraphicsClipping | TextFormatFlags.NoPadding;
			if (!base.UseMnemonic)
			{
				textFormatFlags |= TextFormatFlags.NoPrefix;
			}
			else if (!ShowKeyboardCues)
			{
				textFormatFlags |= TextFormatFlags.HidePrefix;
			}
			string effectiveIconName = EffectiveIconName;
			int num5 = TextRenderer.MeasureText(e.Graphics, Text, Font, Size.Empty, TextFormatFlags.NoPrefix | TextFormatFlags.SingleLine).Width;
			if (!string.IsNullOrEmpty(effectiveIconName) && bounds2.Height > 0)
			{
				int num6 = Math.Min(bounds2.Height, Math.Max(12, (int)Math.Round(18f * num)));
				int num7 = ((!string.IsNullOrEmpty(Text)) ? Math.Max(4, (int)Math.Round(8f * num)) : 0);
				if (bounds2.Width >= num5 + num6 + num7)
				{
					int num8 = num5 + num6 + num7;
					int num9 = bounds2.Left + (bounds2.Width - num8) / 2;
					Rectangle rectangle = new Rectangle(num9, bounds2.Top + (bounds2.Height - num6) / 2, num6, num6);
					try
					{
						OfficeIcons.Draw(e.Graphics, effectiveIconName, rectangle, color2);
					}
					catch (Exception)
					{
						if (showSettingsIcon)
						{
							DrawSettingsGear(e.Graphics, rectangle, color2, (color.A == 0) ? BackColor : color);
						}
					}
					bounds2 = new Rectangle(num9 + num6 + num7, bounds2.Top, num5, bounds2.Height);
					textFormatFlags &= ~TextFormatFlags.EndEllipsis;
				}
			}
			if (bounds2.Width >= num5)
			{
				textFormatFlags &= ~TextFormatFlags.EndEllipsis;
			}
			TextRenderer.DrawText(e.Graphics, Text, Font, bounds2, color2, textFormatFlags);
			if (!base.Enabled || !Focused || !ShowFocusCues || base.Width <= 12 || base.Height <= 12)
			{
				return;
			}
			GraphicsState gstate2 = e.Graphics.Save();
			try
			{
				e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
				float num10 = 3f * num;
				if ((float)base.Width <= num10 * 2f + 1f || (float)base.Height <= num10 * 2f + 1f)
				{
					return;
				}
				RectangleF bounds3 = new RectangleF(num10, num10, (float)base.Width - 2f * num10, (float)base.Height - 2f * num10);
				Color color4 = ((primary && !navigation && !destructive) ? Color.FromArgb(203, 223, 255) : Color.FromArgb(37, 99, 235));
				using (GraphicsPath path2 = NativeStyle.RoundedRectangle(bounds3, 7f * num))
				{
					using (Pen pen2 = new Pen(color4, Math.Max(1.5f, 1.5f * num)))
					{
						e.Graphics.DrawPath(pen2, path2);
					}
				}
			}
			finally
			{
				e.Graphics.Restore(gstate2);
			}
		}

		private static void DrawSettingsGear(Graphics graphics, RectangleF bounds, Color color, Color background)
		{
			GraphicsState gstate = graphics.Save();
			try
			{
				graphics.SmoothingMode = SmoothingMode.AntiAlias;
				float num = bounds.X + bounds.Width / 2f;
				float num2 = bounds.Y + bounds.Height / 2f;
				float num3 = Math.Min(bounds.Width, bounds.Height) / 2f - 0.5f;
				PointF[] array = new PointF[32];
				for (int i = 0; i < array.Length; i++)
				{
					double num4 = ((double)i - 0.5) * Math.PI / 16.0;
					float num5 = num3 * ((i % 4 == 0 || i % 4 == 3) ? 0.73f : 1f);
					array[i] = new PointF(num + (float)Math.Cos(num4) * num5, num2 + (float)Math.Sin(num4) * num5);
				}
				using (SolidBrush brush = new SolidBrush(color))
				{
					graphics.FillPolygon(brush, array);
				}
				float num6 = num3 * 0.37f;
				using (SolidBrush brush2 = new SolidBrush(background))
				{
					graphics.FillEllipse(brush2, num - num6, num2 - num6, num6 * 2f, num6 * 2f);
				}
			}
			finally
			{
				graphics.Restore(gstate);
			}
		}

		protected override void OnMouseEnter(EventArgs e)
		{
			hovered = true;
			Invalidate();
			base.OnMouseEnter(e);
		}

		protected override void OnMouseLeave(EventArgs e)
		{
			hovered = false;
			Invalidate();
			base.OnMouseLeave(e);
		}

		protected override void OnMouseDown(MouseEventArgs e)
		{
			if (e.Button == MouseButtons.Left)
			{
				mouseDown = true;
				hovered = base.ClientRectangle.Contains(e.Location);
				Invalidate();
			}
			base.OnMouseDown(e);
		}

		protected override void OnMouseUp(MouseEventArgs e)
		{
			mouseDown = false;
			Invalidate();
			base.OnMouseUp(e);
		}

		protected override void OnMouseCaptureChanged(EventArgs e)
		{
			if (!base.Capture)
			{
				mouseDown = false;
				Invalidate();
			}
			base.OnMouseCaptureChanged(e);
		}

		protected override void OnKeyDown(KeyEventArgs e)
		{
			if (e.KeyCode == Keys.Space)
			{
				keyboardDown = true;
				Invalidate();
			}
			base.OnKeyDown(e);
		}

		protected override void OnKeyUp(KeyEventArgs e)
		{
			if (e.KeyCode == Keys.Space)
			{
				keyboardDown = false;
				Invalidate();
			}
			base.OnKeyUp(e);
		}

		protected override void OnGotFocus(EventArgs e)
		{
			Invalidate();
			base.OnGotFocus(e);
		}

		protected override void OnLostFocus(EventArgs e)
		{
			keyboardDown = false;
			mouseDown = false;
			Invalidate();
			base.OnLostFocus(e);
		}

		protected override void OnEnabledChanged(EventArgs e)
		{
			mouseDown = false;
			keyboardDown = false;
			hovered = false;
			Invalidate();
			base.OnEnabledChanged(e);
		}
	}
}
