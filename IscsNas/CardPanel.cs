using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace IscsNas
{
	public class CardPanel : Panel
	{
		private int radius = 14;

		private Color fillColor = Color.White;

		private Color borderColor = Color.FromArgb(226, 232, 240);

		[DefaultValue(14)]
		public int Radius
		{
			get
			{
				return radius;
			}
			set
			{
				radius = Math.Max(0, value);
				Invalidate(true);
			}
		}

		public Color FillColor
		{
			get
			{
				return fillColor;
			}
			set
			{
				fillColor = value;
				Invalidate(true);
			}
		}

		public Color BorderColor
		{
			get
			{
				return borderColor;
			}
			set
			{
				borderColor = value;
				Invalidate(true);
			}
		}

		public CardPanel()
		{
			SetStyle(ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
			BackColor = Color.Transparent;
		}

		protected override void OnPaintBackground(PaintEventArgs e)
		{
			base.OnPaintBackground(e);
			if (base.Width < 2 || base.Height < 2)
			{
				return;
			}
			GraphicsState gstate = e.Graphics.Save();
			try
			{
				e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
				float num = NativeStyle.Scale(e.Graphics);
				float num2 = Math.Min(Math.Max(1f, num), (float)Math.Min(base.Width, base.Height) - 1f);
				RectangleF bounds = new RectangleF(num2 / 2f, num2 / 2f, (float)base.Width - num2, (float)base.Height - num2);
				using (GraphicsPath path = NativeStyle.RoundedRectangle(bounds, (float)radius * num))
				{
					using (SolidBrush brush = new SolidBrush(fillColor))
					{
						using (Pen pen = new Pen(borderColor, num2))
						{
							e.Graphics.FillPath(brush, path);
							if (borderColor.A != 0)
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
		}
	}
}
