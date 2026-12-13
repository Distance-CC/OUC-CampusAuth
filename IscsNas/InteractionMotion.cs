using System;
using System.Diagnostics;
using System.Windows.Forms;

namespace IscsNas
{
	internal sealed class InteractionMotion : IDisposable
	{
		private readonly Control owner;
		private readonly Stopwatch elapsed = new Stopwatch();
		private Timer timer;
		private float start;
		private float target;

		internal float Value { get; private set; }

		internal InteractionMotion(Control owner)
		{
			this.owner = owner;
		}

		internal void MoveTo(float value, bool animate)
		{
			if (target == value && elapsed.IsRunning)
				return;

			target = value;
			if (!animate || !owner.IsHandleCreated || !owner.Visible ||
				!SystemInformation.IsMenuAnimationEnabled || SystemInformation.HighContrast)
			{
				Finish();
				return;
			}

			if (Value == target)
			{
				Finish();
				return;
			}

			start = Value;
			if (timer == null)
			{
				timer = new Timer { Interval = 15 };
				timer.Tick += Tick;
			}
			elapsed.Restart();
			timer.Start();
		}

		private void Tick(object sender, EventArgs args)
		{
			float progress = (float)elapsed.Elapsed.TotalMilliseconds / 125f;
			if (progress >= 1f || !owner.Visible || !owner.IsHandleCreated)
			{
				Finish();
				return;
			}
			float remaining = 1f - progress;
			Value = target + (start - target) * remaining * remaining * remaining;
			owner.Invalidate();
		}

		private void Finish()
		{
			if (timer != null)
				timer.Stop();
			elapsed.Reset();
			Value = target;
			owner.Invalidate();
		}

		public void Dispose()
		{
			if (timer != null)
				timer.Dispose();
		}
	}
}
