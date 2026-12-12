using System;
using System.Drawing;
using System.Drawing.Drawing2D;

namespace IscsNas
{
	internal static class NativeStyle
	{
		internal static float Scale(Graphics graphics)
		{
			if (graphics != null)
			{
				return Math.Max(0.5f, graphics.DpiX / 96f);
			}
			return 1f;
		}

		internal static GraphicsPath RoundedRectangle(RectangleF bounds, float radius)
		{
			GraphicsPath graphicsPath = new GraphicsPath();
			float num = Math.Min(Math.Max(0f, radius * 2f), Math.Min(bounds.Width, bounds.Height));
			if (num < 1f)
			{
				graphicsPath.AddRectangle(bounds);
				graphicsPath.CloseFigure();
				return graphicsPath;
			}
			graphicsPath.AddArc(bounds.Left, bounds.Top, num, num, 180f, 90f);
			graphicsPath.AddArc(bounds.Right - num, bounds.Top, num, num, 270f, 90f);
			graphicsPath.AddArc(bounds.Right - num, bounds.Bottom - num, num, num, 0f, 90f);
			graphicsPath.AddArc(bounds.Left, bounds.Bottom - num, num, num, 90f, 90f);
			graphicsPath.CloseFigure();
			return graphicsPath;
		}
	}
}
