using System;
using System.Drawing;

namespace IscsNas
{
	internal static class OfficeTheme
	{
		internal static readonly Color Background = Color.FromArgb(239, 243, 239);
		internal static readonly Color Surface = Color.FromArgb(255, 255, 253);
		internal static readonly Color Ink = Color.FromArgb(26, 43, 39);
		internal static readonly Color Muted = Color.FromArgb(80, 103, 95);
		internal static readonly Color Accent = Color.FromArgb(21, 100, 80);
		internal static readonly Color AccentHover = Color.FromArgb(14, 86, 68);
		internal static readonly Color AccentPressed = Color.FromArgb(11, 66, 53);
		internal static readonly Color Border = Color.FromArgb(213, 225, 218);
		internal static readonly Color SoftBlue = Color.FromArgb(232, 243, 235);
		internal static readonly Color Input = Color.FromArgb(246, 249, 245);
		internal static readonly Color Green = Color.FromArgb(20, 103, 70);
		internal static readonly Color Amber = Color.FromArgb(136, 82, 22);
		internal static readonly Color Danger = Color.FromArgb(167, 54, 59);
		internal static readonly Color Header = Color.FromArgb(17, 43, 43);
		internal static readonly Color HeaderEnd = Color.FromArgb(37, 75, 62);
		internal static readonly Color Highlight = Color.FromArgb(207, 239, 166);

		internal static Color Mix(Color from, Color to, float amount)
		{
			amount = Math.Max(0f, Math.Min(1f, amount));
			return Color.FromArgb(
				(int)Math.Round(from.R + (to.R - from.R) * amount),
				(int)Math.Round(from.G + (to.G - from.G) * amount),
				(int)Math.Round(from.B + (to.B - from.B) * amount));
		}
	}
}
