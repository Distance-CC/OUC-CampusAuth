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
		private Color fillColor = OfficeTheme.Surface;
		private Color borderColor = OfficeTheme.Border;

		[DefaultValue(14)]
		public int Radius
		{
			get { return radius; }
			set { radius = Math.Max(0, value); Invalidate(true); }
		}

		public Color FillColor
		{
			get { return fillColor; }
			set { fillColor = value; Invalidate(true); }
		}

		public Color BorderColor
		{
			get { return borderColor; }
			set { borderColor = value; Invalidate(true); }
		}

		internal Color GradientEnd { get; set; }

		public CardPanel()
		{
			SetStyle(ControlStyles.UserPaint | ControlStyles.ResizeRedraw |
				ControlStyles.SupportsTransparentBackColor | ControlStyles.AllPaintingInWmPaint |
				ControlStyles.OptimizedDoubleBuffer, true);
			BackColor = Color.Transparent;
		}

		protected override void OnPaintBackground(PaintEventArgs e)
		{
			base.OnPaintBackground(e);
			if (Width < 2 || Height < 2)
				return;

			GraphicsState original = e.Graphics.Save();
			try
			{
				e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
				float scale = NativeStyle.Scale(e.Graphics);
				float stroke = Math.Min(Math.Max(1f, scale), Math.Min(Width, Height) - 1f);
				var bounds = new RectangleF(stroke / 2f, stroke / 2f, Width - stroke, Height - stroke);
				using (GraphicsPath path = NativeStyle.RoundedRectangle(bounds, radius * scale))
				using (Brush fill = GradientEnd.IsEmpty ? (Brush)new SolidBrush(fillColor) :
					new LinearGradientBrush(bounds, fillColor, GradientEnd, 14f))
				{
					e.Graphics.FillPath(fill, path);
					if (borderColor.A != 0)
					{
						using (var outline = new Pen(borderColor, stroke))
							e.Graphics.DrawPath(outline, path);
					}
				}
			}
			finally
			{
				e.Graphics.Restore(original);
			}
		}
	}
}
