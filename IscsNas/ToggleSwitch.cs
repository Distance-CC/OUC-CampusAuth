using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace IscsNas
{
	internal sealed class ToggleSwitch : CheckBox
	{
		private readonly InteractionMotion motion;

		internal ToggleSwitch()
		{
			motion = new InteractionMotion(this);
			SetStyle(ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint |
				ControlStyles.OptimizedDoubleBuffer | ControlStyles.ResizeRedraw |
				ControlStyles.Opaque, true);
			BackColor = OfficeTheme.Surface;
			ForeColor = OfficeTheme.Ink;
			Cursor = Cursors.Hand;
		}

		public override Size GetPreferredSize(Size proposedSize)
		{
			Size size = base.GetPreferredSize(proposedSize);
			size.Width += 30;
			size.Height = Math.Max(size.Height + 10, 34);
			return size;
		}

		protected override void OnCheckedChanged(EventArgs e)
		{
			if (motion != null)
				motion.MoveTo(Checked ? 1f : 0f, Enabled);
			base.OnCheckedChanged(e);
		}

		protected override void OnPaint(PaintEventArgs e)
		{
			// The native checkbox needs an explicit background when owner-drawn.
			Color background = SystemInformation.HighContrast ? SystemColors.Window : BackColor;
			using (var brush = new SolidBrush(background))
				e.Graphics.FillRectangle(brush, e.ClipRectangle);

			float scale = NativeStyle.Scale(e.Graphics);
			float trackWidth = 36f * scale;
			float trackHeight = 20f * scale;
			if (Width < trackWidth || Height < trackHeight)
				return;

			float position = SystemInformation.HighContrast ? (Checked ? 1f : 0f) : motion.Value;
			Color inactive = SystemInformation.HighContrast ? SystemColors.Window : OfficeTheme.Border;
			Color active = SystemInformation.HighContrast ? SystemColors.Highlight : OfficeTheme.Accent;
			Color trackColor = Enabled ? OfficeTheme.Mix(inactive, active, position) : inactive;
			RectangleF track = new RectangleF(1f, (Height - trackHeight) / 2f, trackWidth, trackHeight);
			e.Graphics.SmoothingMode = SmoothingMode.AntiAlias;
			using (GraphicsPath shape = NativeStyle.RoundedRectangle(track, trackHeight / 2f))
			using (var fill = new SolidBrush(trackColor))
			using (var border = new Pen(SystemInformation.HighContrast ? SystemColors.WindowText : trackColor))
			{
				e.Graphics.FillPath(fill, shape);
				e.Graphics.DrawPath(border, shape);
			}

			float inset = 3f * scale;
			float knob = trackHeight - inset * 2f;
			float x = track.Left + inset + (trackWidth - knob - inset * 2f) * position;
			Color knobColor = SystemInformation.HighContrast ? (Checked ? SystemColors.HighlightText : SystemColors.WindowText) : Color.White;
			using (var brush = new SolidBrush(knobColor))
				e.Graphics.FillEllipse(brush, x, track.Top + inset, knob, knob);

			int left = (int)Math.Ceiling(track.Right + 9f * scale);
			var textBounds = new Rectangle(left, 0, Math.Max(0, Width - left), Height);
			Color foreground = Enabled ?
				(SystemInformation.HighContrast ? SystemColors.WindowText : ForeColor) : SystemColors.GrayText;
			TextFormatFlags flags = TextFormatFlags.Left | TextFormatFlags.VerticalCenter |
				TextFormatFlags.SingleLine | TextFormatFlags.EndEllipsis;
			if (!ShowKeyboardCues)
				flags |= TextFormatFlags.HidePrefix;
			TextRenderer.DrawText(e.Graphics, Text, Font, textBounds, foreground, flags);
			if (Focused && ShowFocusCues && Enabled)
				ControlPaint.DrawFocusRectangle(e.Graphics, Rectangle.Inflate(ClientRectangle, -1, -1));
		}

		protected override void Dispose(bool disposing)
		{
			if (disposing && motion != null)
				motion.Dispose();
			base.Dispose(disposing);
		}
	}
}
