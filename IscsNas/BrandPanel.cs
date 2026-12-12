using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace IscsNas
{
	public class BrandPanel : Panel
	{
		private int radius = 16;

		private bool showChip = true;

		[DefaultValue(16)]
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

		[DefaultValue(true)]
		public bool ShowChip
		{
			get
			{
				return showChip;
			}
			set
			{
				showChip = value;
				Invalidate(true);
			}
		}

		public BrandPanel()
		{
			SetStyle(ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.SupportsTransparentBackColor | ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer, true);
			BackColor = Color.Transparent;
			ForeColor = Color.FromArgb(23, 35, 59);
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
					using (SolidBrush brush = new SolidBrush(Color.FromArgb(252, 253, 255)))
					{
						using (Pen pen = new Pen(Color.FromArgb(226, 232, 240), num2))
						{
							e.Graphics.FillPath(brush, path);
							e.Graphics.DrawPath(pen, path);
						}
					}
				}
				if (showChip)
				{
					DrawChip(e.Graphics, new RectangleF(24f * num, ((float)base.Height - 44f * num) / 2f, 44f * num, 44f * num));
				}
			}
			finally
			{
				e.Graphics.Restore(gstate);
			}
		}

		private static void DrawChip(Graphics graphics, RectangleF bounds)
		{
			float num = bounds.Width / 44f;
			using (GraphicsPath path = NativeStyle.RoundedRectangle(bounds, 11f * num))
			{
				using (SolidBrush brush = new SolidBrush(Color.FromArgb(234, 242, 255)))
				{
					using (Pen pen = new Pen(Color.FromArgb(208, 225, 253), Math.Max(1f, num)))
					{
						graphics.FillPath(brush, path);
						graphics.DrawPath(pen, path);
					}
				}
			}
			RectangleF bounds2 = new RectangleF(bounds.X + 11f * num, bounds.Y + 11f * num, 22f * num, 22f * num);
			using (GraphicsPath path2 = NativeStyle.RoundedRectangle(bounds2, 4f * num))
			{
				using (Pen pen2 = new Pen(Color.FromArgb(37, 99, 235), 1.55f * num))
				{
					graphics.DrawPath(pen2, path2);
					for (int i = 0; i < 3; i++)
					{
						float num2 = (float)(6 + i * 5) * num;
						graphics.DrawLine(pen2, bounds2.Left + num2, bounds2.Top - 4f * num, bounds2.Left + num2, bounds2.Top);
						graphics.DrawLine(pen2, bounds2.Left + num2, bounds2.Bottom, bounds2.Left + num2, bounds2.Bottom + 4f * num);
						graphics.DrawLine(pen2, bounds2.Left - 4f * num, bounds2.Top + num2, bounds2.Left, bounds2.Top + num2);
						graphics.DrawLine(pen2, bounds2.Right, bounds2.Top + num2, bounds2.Right + 4f * num, bounds2.Top + num2);
					}
					graphics.DrawRectangle(pen2, bounds2.X + 6.5f * num, bounds2.Y + 6.5f * num, 9f * num, 9f * num);
				}
			}
		}
	}
}
